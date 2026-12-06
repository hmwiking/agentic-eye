using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AgenticEye.Protocol;

namespace AgenticEye
{
    /// <summary>En post i historiken, läst från meta.json.</summary>
    internal sealed class HistoryEntry
    {
        public string Id { get; set; } = "";
        public string Folder { get; set; } = "";
        public DateTime Time { get; set; }
        public bool Outgoing { get; set; }
        public string Kind { get; set; } = "";
        public string? Title { get; set; }
        public string Text { get; set; } = "";
        public string Status { get; set; } = "";
        public string? Detail { get; set; }
        public string? Level { get; set; }
        public string? WindowTitle { get; set; }
        public string? Process { get; set; }
        public List<string> Files { get; } = new List<string>();
        public long Bytes { get; set; }

        public string FilePath(string name) => Path.Combine(Folder, "files", name);

        /// <summary>Allt som sökningen jämför med, i gemener.</summary>
        public string SearchText =>
            string.Join("\n", Kind, Title ?? "", Text, Detail ?? "", WindowTitle ?? "", Process ?? "", string.Join(" ", Files)).ToLowerInvariant();
    }

    /// <summary>
    /// Historik över allt som skickas och tas emot, lokalt i VM:n: %APPDATA%\agentic-eye\history\&lt;id&gt;\
    /// med meta.json och filerna i files\. Allt innehåll sparas (texter, urklipp, markeringar, skärmdumpar
    /// och filer), i klartext. Den delade mappen räcker inte: det användaren skickar flyttas till värden,
    /// och to-user\ städas av värden. ID:na sorteras i tidsordning, så de äldsta tas bort först.
    ///
    /// Historiken får aldrig stoppa ett meddelande eller ett kommando: alla fel loggas och sväljs.
    /// </summary>
    internal static class History
    {
        public static readonly string Folder = Path.Combine(Config.Folder, "history");

        private static readonly object Gate = new object();

        /// <summary>Historiken har ändrats (ny post, ny status, borttagning). Kan komma från vilken tråd som helst.</summary>
        public static event Action? Changed;

        /// <summary>Gränser från inställningarna. 0 betyder ingen gräns.</summary>
        public static int KeepDays { get; set; } = 30;

        public static int MaxMegabytes { get; set; } = 500;

        /// <summary>Det användaren skickade, efter att det skrivits till den delade mappen.</summary>
        public static void RecordOutgoing(string id, OutgoingMessage message)
        {
            Safe($"historik {id}", () =>
            {
                var meta = Meta(id, "out", message.Kind, null, message.Comment, "written");
                var source = new Dictionary<string, object?>();
                if (message.Capture != null) source["capture"] = message.Capture;
                if (!string.IsNullOrEmpty(message.WindowTitle)) source["window_title"] = message.WindowTitle;
                if (!string.IsNullOrEmpty(message.Process)) source["process"] = message.Process;
                meta["source"] = source;
                meta["in_reply_to"] = message.InReplyTo;
                var files = new List<KeyValuePair<string, byte[]>>();
                foreach (var a in message.Attachments) files.Add(new KeyValuePair<string, byte[]>(a.Name, a.Data));
                Save(id, meta, files);
            });
        }

        /// <summary>Ett kommando från agenten (notis, urklipp, fråga), när det börjar utföras.</summary>
        public static void RecordIncoming(IncomingCommand command)
        {
            Safe($"historik {command.Id}", () =>
            {
                var body = command.Body;
                string? title = null;
                string text;
                switch (command.Action)
                {
                    case "notify":
                        title = body.Str("title");
                        text = body.Str("body") ?? "";
                        break;
                    case "ask":
                        text = body.Str("question") ?? "";
                        if (body.TryGetValue("choices", out object? c) && c is List<object?> choices && choices.Count > 0)
                        {
                            var names = new List<string>();
                            foreach (object? choice in choices) if (choice is string s) names.Add(s);
                            text += "\n[" + string.Join(" · ", names) + "]";
                        }
                        break;
                    case "clip":
                        text = body.Str("text") ?? "";
                        break;
                    default:
                        text = "";
                        break;
                }

                var meta = Meta(command.Id, "in", command.Action, title, text, "received");
                if (body.Str("level") is string level) meta["level"] = level;
                var files = new List<KeyValuePair<string, byte[]>>();
                foreach (string name in command.PayloadOrder)
                {
                    if (command.Payload.TryGetValue(name, out byte[]? data)) files.Add(new KeyValuePair<string, byte[]>(name, data));
                }

                Save(command.Id, meta, files);
            });
        }

        /// <summary>
        /// Ny status för en post. Skickat (direction out): written, sedan kvittona queued, sent, read eller
        /// failed. Mottaget (in): received, sedan done, failed eller (fråga) answered. detail är orsaken
        /// vid failed, eller svaret vid answered. Okända ID:n ignoreras.
        /// </summary>
        public static void SetStatus(string id, string status, string? detail = null)
        {
            Safe($"historik {id}", () =>
            {
                lock (Gate)
                {
                    string? path = MetaPath(id);
                    if (path == null || !File.Exists(path)) return;
                    var meta = Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
                    meta["status"] = status;
                    meta["updated"] = SafePaths.IsoNow();
                    if (detail != null) meta["detail"] = detail;
                    SafePaths.AtomicReplace(path, Encoding.UTF8.GetBytes(Json.Write(meta)));
                }

                Changed?.Invoke();
            });
        }

        /// <summary>Tar bort poster äldre än KeepDays och de äldsta tills historiken ryms i MaxMegabytes.</summary>
        public static void Prune()
        {
            Safe("historik: städning", () =>
            {
                lock (Gate)
                {
                    if (!Directory.Exists(Folder)) return;
                    var entries = new List<(string Path, string Id, long Bytes)>();
                    foreach (string dir in Directory.GetDirectories(Folder))
                    {
                        string id = Path.GetFileName(dir);
                        if (!SafePaths.ValidId(id)) continue;
                        entries.Add((dir, id, Size(dir)));
                    }

                    // ID:n börjar med tiden (20261206T183906Z-…): ordinal sortering ger äldst först.
                    entries.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                    string? cutoff = KeepDays > 0 ? SafePaths.IsoTime(DateTime.UtcNow.AddDays(-KeepDays)) : null;
                    long limit = MaxMegabytes > 0 ? MaxMegabytes * 1024L * 1024L : long.MaxValue;
                    long total = 0;
                    foreach (var e in entries) total += e.Bytes;
                    int removed = 0;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var e = entries[i];
                        bool old = cutoff != null && string.CompareOrdinal(IdTime(e.Id), cutoff) < 0;
                        // Taket tar aldrig den nyaste posten: det som just skickades finns kvar, även om den
                        // ensam är över taket. Dagarna gäller den också.
                        bool newest = i == entries.Count - 1;
                        if (!old && (total <= limit || newest)) break;
                        Directory.Delete(e.Path, true);
                        total -= e.Bytes;
                        removed++;
                    }

                    if (removed > 0) Changed?.Invoke();
                    if (removed > 0) AppLog.Write($"historik: {removed} gamla poster borttagna");
                }
            });
        }

        /// <summary>Alla poster, nyast först. Trasiga poster hoppas över.</summary>
        public static List<HistoryEntry> List()
        {
            var result = new List<HistoryEntry>();
            Safe("historik: läsning", () =>
            {
                lock (Gate)
                {
                    if (!Directory.Exists(Folder)) return;
                    foreach (string dir in Directory.GetDirectories(Folder))
                    {
                        string id = Path.GetFileName(dir);
                        if (!SafePaths.ValidId(id)) continue;
                        var entry = Read(id, dir);
                        if (entry != null) result.Add(entry);
                    }
                }
            });
            result.Sort((a, b) => string.CompareOrdinal(b.Id, a.Id));
            return result;
        }

        /// <summary>Tar bort posterna på riktigt (inte till papperskorgen). Returnerar antal och byte.</summary>
        public static (int Count, long Bytes) Delete(IEnumerable<HistoryEntry> entries)
        {
            int count = 0;
            long bytes = 0;
            lock (Gate)
            {
                foreach (var e in entries)
                {
                    if (!SafePaths.ValidId(e.Id)) continue;
                    string dir = Path.Combine(Folder, e.Id);
                    try
                    {
                        if (!Directory.Exists(dir)) continue;
                        long size = Size(dir);
                        Directory.Delete(dir, true);
                        count++;
                        bytes += size;
                    }
                    catch (Exception ex)
                    {
                        AppLog.Write($"historik {e.Id}: kunde inte tas bort: {ex.Message}");
                    }
                }
            }

            if (count > 0)
            {
                AppLog.Write($"historik: {count} poster borttagna av användaren");
                Changed?.Invoke();
            }

            return (count, bytes);
        }

        private static HistoryEntry? Read(string id, string dir)
        {
            try
            {
                var meta = Json.ParseObject(File.ReadAllText(Path.Combine(dir, "meta.json"), Encoding.UTF8));
                var entry = new HistoryEntry
                {
                    Id = id,
                    Folder = dir,
                    Time = DateTime.TryParse(meta.Str("time"), System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime t)
                        ? t : DateTime.MinValue,
                    Outgoing = meta.Str("direction") == "out",
                    Kind = meta.Str("kind") ?? "?",
                    Title = meta.Str("title"),
                    Text = meta.Str("text") ?? "",
                    Status = meta.Str("status") ?? "",
                    Detail = meta.Str("detail"),
                    Level = meta.Str("level"),
                    WindowTitle = meta.Obj("source")?.Str("window_title"),
                    Process = meta.Obj("source")?.Str("process"),
                    Bytes = Size(dir),
                };
                if (meta.TryGetValue("files", out object? f) && f is List<object?> files)
                {
                    foreach (object? item in files)
                    {
                        if (item is Dictionary<string, object?> file && file.Str("name") is string name && SafePaths.ValidName(name))
                        {
                            entry.Files.Add(name);
                        }
                    }
                }

                return entry;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------ hjälp

        private static Dictionary<string, object?> Meta(string id, string direction, string kind, string? title, string text, string status) =>
            new Dictionary<string, object?>
            {
                ["v"] = 1,
                ["id"] = id,
                ["time"] = SafePaths.IsoNow(),
                ["direction"] = direction,
                ["kind"] = kind,
                ["title"] = title,
                ["text"] = text,
                ["status"] = status,
                ["updated"] = SafePaths.IsoNow(),
            };

        private static void Save(string id, Dictionary<string, object?> meta, List<KeyValuePair<string, byte[]>> files)
        {
            if (!SafePaths.ValidId(id)) throw new ArgumentException($"ogiltigt ID: {id}");
            lock (Gate)
            {
                string folder = Path.Combine(Folder, id);
                if (Directory.Exists(folder)) return; // redan sparad
                string work = folder + ".tmp";
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(Path.Combine(work, "files"));
                var list = new List<object?>();
                foreach (var f in files)
                {
                    if (!SafePaths.ValidName(f.Key)) continue;
                    File.WriteAllBytes(Path.Combine(work, "files", f.Key), f.Value);
                    list.Add(new Dictionary<string, object?> { ["name"] = f.Key, ["bytes"] = f.Value.LongLength });
                }

                meta["files"] = list;
                File.WriteAllBytes(Path.Combine(work, "meta.json"), Encoding.UTF8.GetBytes(Json.Write(meta)));
                Directory.Move(work, folder);
            }

            Changed?.Invoke();
            // Gränserna gäller hela tiden, inte bara vid start: städa efter varje ny post, i bakgrunden.
            System.Threading.Tasks.Task.Run(Prune);

            Prune();
        }

        private static string? MetaPath(string id) =>
            SafePaths.ValidId(id) ? Path.Combine(Folder, id, "meta.json") : null;

        /// <summary>"20261206T183906Z-ab12cd" → "2026-12-06T18:39:06Z", samma format som IsoTime.</summary>
        private static string IdTime(string id)
        {
            if (id.Length < 16) return "";
            string t = id.Substring(0, 16);
            return $"{t.Substring(0, 4)}-{t.Substring(4, 2)}-{t.Substring(6, 2)}T{t.Substring(9, 2)}:{t.Substring(11, 2)}:{t.Substring(13, 2)}Z";
        }

        private static long Size(string dir)
        {
            long total = 0;
            foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                total += new FileInfo(file).Length;
            }

            return total;
        }

        private static void Safe(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                AppLog.Write($"{what}: {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
