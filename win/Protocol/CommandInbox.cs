using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace AgenticEye.Protocol
{
    /// <summary>Ett validerat kommando från agenten, med payload inläst och kontrollerad.</summary>
    internal sealed class IncomingCommand
    {
        public string Id { get; set; } = "";
        public string Action { get; set; } = "";
        public Dictionary<string, object?> Body { get; set; } = new Dictionary<string, object?>();
        public Dictionary<string, byte[]> Payload { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public List<string> PayloadOrder { get; } = new List<string>();

        /// <summary>Roten i den delade mappen (för svar som skrivs som meddelanden till agenten).</summary>
        public string Share { get; set; } = "";

        /// <summary>Kvitterar ett kommando som besvaras senare (ask): null = .done, annars .failed med orsaken.</summary>
        public Action<string?> Complete { get; set; } = _ => { };

        /// <summary>Skriver &lt;id&gt;.answer (JSON). Bara för ask.</summary>
        public Action<string> Answer { get; set; } = _ => { };
    }

    /// <summary>
    /// Läser to-user/&lt;id&gt;.cmd (PROTOCOL.md). Varje kommando är en ny fil, så Samba-cachen ställer inte
    /// till det. Ålder mäts med VM:ns egen klocka från när kommandot först sågs (ttl_s). Kommandon som
    /// redan låg där när appen startade körs aldrig: ett gammalt urklipp får inte dyka upp efter en omstart.
    /// </summary>
    internal sealed class CommandInbox : IDisposable
    {
        /// <summary>Returneras av execute när kommandot kvitteras senare, via Complete eller Answer.</summary>
        public const string Pending = "\u0000pending";

        private const int StaleRetrySeconds = 30;
        private const long MaxCommand = 1024 * 1024;
        private const long MaxPayload = 25L * 1024 * 1024;
        private static readonly HashSet<string> Actions = new HashSet<string> { "clip", "notify", "ask", "file" };

        private readonly Func<string> share;
        private readonly SynchronizationContext ui;
        private readonly Func<IncomingCommand, string?> execute;
        private readonly Timer timer;
        private readonly Dictionary<string, Stopwatch> firstSeen = new Dictionary<string, Stopwatch>();
        private readonly HashSet<string> handled = new HashSet<string>();
        private string? scannedShare;
        private int busy;
        private int ticks;

        /// <param name="execute">Körs på UI-tråden. Returnerar null om det gick bra, annars orsaken.</param>
        public CommandInbox(Func<string> share, SynchronizationContext ui, Func<IncomingCommand, string?> execute)
        {
            this.share = share;
            this.ui = ui;
            this.execute = execute;
            timer = new Timer(_ => Tick(), null, 1000, 1000);
            AppLog.Write("kommandon: bevakar to-user/ varje sekund");
        }

        private void Tick()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                string root = share();
                string folder = Path.Combine(root, "to-user");
                if (string.IsNullOrEmpty(root) || !Directory.Exists(folder)) return;

                bool initial = scannedShare != root;
                scannedShare = root;
                TouchFolder(folder);
                string[] files = Directory.GetFiles(folder, "*.cmd");
                if (initial || ++ticks % 60 == 0)
                {
                    AppLog.Write($"kommandon: {folder}: {files.Length} .cmd, {handled.Count} hanterade{(initial ? " (första varvet)" : "")}");
                }

                foreach (string file in files)
                {
                    string id = Path.GetFileNameWithoutExtension(file);
                    if (handled.Contains(id)) continue;
                    if (!SafePaths.ValidId(id))
                    {
                        AppLog.Write($"kommandon: ogiltigt id '{id}', hoppar över");
                        handled.Add(id);
                        continue;
                    }
                    if (HasReceipt(folder, id))
                    {
                        handled.Add(id);
                        continue;
                    }

                    if (initial)
                    {
                        Finish(folder, id, "fanns redan när appen startade, körs inte");
                        continue;
                    }

                    if (!firstSeen.TryGetValue(id, out Stopwatch? seen))
                    {
                        seen = Stopwatch.StartNew();
                        firstSeen[id] = seen;
                        AppLog.Write($"kommando {id}: sett");
                    }

                    IncomingCommand command;
                    try
                    {
                        command = Load(folder, id, file, seen);
                    }
                    catch (RetryException e) when (seen.Elapsed.TotalSeconds < StaleRetrySeconds)
                    {
                        AppLog.Write($"kommando {id}: försöker igen: {e.Message}");
                        continue;
                    }
                    catch (Exception e)
                    {
                        Finish(folder, id, e.Message);
                        continue;
                    }

                    handled.Add(id);
                    firstSeen.Remove(id);
                    AppLog.Write($"kommando {id}: {command.Action}");
                    command.Share = root;
                    command.Complete = problem => ThreadPool.QueueUserWorkItem(__ => Finish(folder, id, problem));
                    command.Answer = json => ThreadPool.QueueUserWorkItem(__ => WriteAnswer(folder, id, json));
                    ui.Post(_ =>
                    {
                        string? problem;
                        try
                        {
                            problem = execute(command);
                        }
                        catch (Exception e)
                        {
                            problem = e.Message;
                        }

                        if (problem != Pending) command.Complete(problem);
                    }, null);
                }
            }
            catch (Exception e)
            {
                AppLog.Write($"kommandovarv: {e.GetType().Name}: {e.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
        }

        /// <summary>
        /// Windows SMB-klient cachar mappens innehållslista, och Samba säger inte till när värden skriver
        /// direkt på sin disk: nya kommandon syntes först efter 1–2 minuter. En egen skrivning i mappen
        /// gör listan inaktuell, så nästa GetFiles hämtar den på nytt från servern.
        /// </summary>
        private static void TouchFolder(string folder)
        {
            string probe = Path.Combine(folder, ".vm-probe");
            try
            {
                File.WriteAllBytes(probe, new byte[0]);
                File.Delete(probe);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static bool HasReceipt(string folder, string id) =>
            File.Exists(Path.Combine(folder, id + ".done")) || File.Exists(Path.Combine(folder, id + ".failed"))
            || File.Exists(Path.Combine(folder, id + ".answer"));

        private void Finish(string folder, string id, string? problem)
        {
            handled.Add(id);
            firstSeen.Remove(id);
            if (problem != null) AppLog.Write($"kommando {id}: MISSLYCKADES: {problem}");
            try
            {
                string text = problem == null ? "" : "reason=" + problem.Replace('\n', ' ').Replace('\r', ' ') + "\n";
                SafePaths.AtomicWrite(Path.Combine(folder, id + (problem == null ? ".done" : ".failed")), Encoding.UTF8.GetBytes(text));
            }
            catch (Exception e)
            {
                AppLog.Write($"kommando {id}: kunde inte skriva kvitto: {e.Message}");
            }
        }

        private static void WriteAnswer(string folder, string id, string json)
        {
            try
            {
                SafePaths.AtomicWrite(Path.Combine(folder, id + ".answer"), Encoding.UTF8.GetBytes(json));
                AppLog.Write($"kommando {id}: besvarat");
            }
            catch (Exception e)
            {
                AppLog.Write($"kommando {id}: kunde inte skriva svaret: {e.Message}");
            }
        }

        private sealed class RetryException : Exception
        {
            public RetryException(string message) : base(message) { }
        }

        private static IncomingCommand Load(string folder, string id, string file, Stopwatch seen)
        {
            var info = new FileInfo(file);
            if (info.Length > MaxCommand) throw new InvalidDataException("kommandot är större än 1 MB");
            Dictionary<string, object?> obj;
            try
            {
                obj = Json.ParseObject(File.ReadAllText(file, Encoding.UTF8));
            }
            catch (FormatException)
            {
                throw new RetryException("halvskriven kommandofil");
            }

            if (!(obj.TryGetValue("v", out object? v) && v is double version && version == 1)) throw new InvalidDataException("okänd protokollversion");
            if (obj.Str("id") != id) throw new InvalidDataException("id stämmer inte med filnamnet");
            string action = obj.Str("action") ?? "";
            if (!Actions.Contains(action)) throw new InvalidDataException($"okänd åtgärd '{action}'");
            double ttl = obj.TryGetValue("ttl_s", out object? t) && t is double d ? d : 600;
            if (seen.Elapsed.TotalSeconds > Math.Max(1, Math.Min(ttl, 86400))) throw new InvalidDataException("för gammalt (ttl_s passerad)");

            var command = new IncomingCommand { Id = id, Action = action, Body = obj.Obj(action) ?? new Dictionary<string, object?>() };
            if (obj.TryGetValue("payload", out object? p) && p is List<object?> entries)
            {
                foreach (object? entry in entries)
                {
                    if (entry is not Dictionary<string, object?> e) throw new InvalidDataException("trasig payload");
                    string name = e.Str("name") ?? "";
                    if (!SafePaths.ValidName(name) || command.Payload.ContainsKey(name)) throw new InvalidDataException($"ogiltigt filnamn '{name}'");
                    long bytes = e.TryGetValue("bytes", out object? b) && b is double db ? (long)db : -1;
                    if (bytes < 0 || bytes > MaxPayload) throw new InvalidDataException($"{name}: ogiltig storlek");
                    string path = Path.Combine(folder, id + ".d", name);
                    if (!File.Exists(path)) throw new RetryException($"{name} saknas");
                    byte[] data = File.ReadAllBytes(path);
                    if (data.LongLength != bytes || SafePaths.Sha256(data) != e.Str("sha256"))
                    {
                        throw new RetryException($"{name}: storlek eller sha256 stämmer inte");
                    }

                    command.Payload[name] = data;
                    command.PayloadOrder.Add(name);
                }
            }

            return command;
        }

        public void Dispose()
        {
            timer.Dispose();
        }
    }
}
