using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace AgenticEye.Protocol
{
    internal enum AgentLink { Offline, NoAgent, Idle, Working, Blocked }

    internal sealed class StatusSnapshot
    {
        public AgentLink State { get; set; } = AgentLink.Offline;
        public string AgentName { get; set; } = "";
        public string Detail { get; set; } = "ingen kontakt med värden";
    }

    /// <summary>
    /// Bakgrundstråd: läser status.json, skriver vm.json och följer kvittona för skickade meddelanden.
    /// hgfs ger inga filhändelser, så den pollar. Händelserna skickas till UI-tråden.
    /// </summary>
    internal sealed class StatusPoller : IDisposable
    {
        private readonly Func<string> share;
        private readonly SynchronizationContext ui;
        private readonly Timer timer;
        private readonly Dictionary<string, string> tracked = new Dictionary<string, string>();
        private readonly object gate = new object();
        private int ticks;
        private int busy;

        public event Action<StatusSnapshot>? StatusChanged;

        /// <summary>(id, kvitto, orsak) när ett skickat meddelande byter tillstånd.</summary>
        public event Action<string, string, string?>? Receipt;

        public StatusSnapshot Current { get; private set; } = new StatusSnapshot();

        public StatusPoller(Func<string> share, SynchronizationContext ui)
        {
            this.share = share;
            this.ui = ui;
            timer = new Timer(_ => Tick(), null, 500, 2000);
        }

        public void Track(string id)
        {
            lock (gate)
            {
                tracked[id] = "msg";
            }
        }

        private void Tick()
        {
            // Ett hängande hgfs-anrop får inte stapla trådar.
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                string root = share();
                StatusSnapshot? snapshot;
                try
                {
                    snapshot = ReadStatus(root);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
                {
                    // En fil som byts ut just nu, eller en nätverksdelning som hackar: behåll förra
                    // statusen. Först när inget har ändrats på 20 s räknas värden som borta.
                    snapshot = null;
                }

                if (snapshot == null && lastChange.Elapsed.TotalSeconds > 20)
                {
                    snapshot = new StatusSnapshot { Detail = "ingen kontakt med värden" };
                }

                if (snapshot != null && (snapshot.State != Current.State || snapshot.Detail != Current.Detail))
                {
                    AppLog.Write($"status: {Current.State} → {snapshot.State} ({snapshot.Detail})");
                    Current = snapshot;
                    ui.Post(_ => StatusChanged?.Invoke(snapshot), null);
                }

                if (ticks++ % 3 == 0)
                {
                    WriteHeartbeat(root);
                }

                CheckReceipts(root);
            }
            catch (Exception e)
            {
                // Den delade mappen kan försvinna när som helst. Nästa varv försöker igen.
                // Loggas bara när felet byter text, så att loggen inte fylls.
                if (e.Message != lastError)
                {
                    lastError = e.Message;
                    AppLog.Write($"statusvarv: {e.GetType().Name}: {e.Message}");
                }
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
        }

        private string lastUpdated = "";
        private string? lastError;
        private readonly System.Diagnostics.Stopwatch lastChange = System.Diagnostics.Stopwatch.StartNew();

        /// <summary>Null när filen inte gick att läsa just nu (se Tick).</summary>
        private StatusSnapshot? ReadStatus(string root)
        {
            var result = new StatusSnapshot();
            if (string.IsNullOrEmpty(root))
            {
                result.Detail = "ingen delad mapp vald";
                return result;
            }

            // Värden skriver en ny status-<ms>.json varje gång och tar bort de gamla (samma princip som
            // tia-connectors kö). En fil som skrivs om under samma namn kan Samba visa en gammal kopia av.
            string? path = null;
            foreach (string file in Directory.GetFiles(root, "status-*.json"))
            {
                if (path == null || string.CompareOrdinal(Path.GetFileName(file), Path.GetFileName(path)) > 0)
                {
                    path = file;
                }
            }

            if (path == null)
            {
                return null;
            }

            var obj = Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
            var watcher = obj.Obj("watcher");
            bool running = watcher != null && watcher.TryGetValue("running", out object? r) && r is true;

            // Jämför aldrig värdens tid med VM:ns klocka: de kan skilja timmar (fel tidszon i VM:n).
            // Ett nytt filnamn betyder att värden lever, mätt med VM:ns egen monotona klocka.
            string updated = Path.GetFileName(path);
            if (updated != lastUpdated)
            {
                lastUpdated = updated;
                lastChange.Restart();
            }

            if (!running || lastChange.Elapsed.TotalSeconds > 20)
            {
                result.Detail = running ? "värden har inte hörts av på en stund" : "bevakaren på värden är stoppad";
                return result;
            }

            var agent = obj.Obj("agent");
            if (agent == null)
            {
                result.State = AgentLink.NoAgent;
                result.Detail = "bevakaren kör men har ingen agent";
                return result;
            }

            result.AgentName = agent.Str("name") ?? "?";
            string status = agent.Str("status") ?? "unknown";
            result.State = status switch
            {
                "idle" => AgentLink.Idle,
                "done" => AgentLink.Idle,
                "working" => AgentLink.Working,
                "blocked" => AgentLink.Blocked,
                _ => AgentLink.NoAgent,
            };
            result.Detail = $"{result.AgentName} · {status}";
            return result;
        }

        private static void WriteHeartbeat(string root)
        {
            if (!Directory.Exists(root)) return;
            var obj = new Dictionary<string, object?>
            {
                ["v"] = 1,
                ["updated"] = SafePaths.IsoNow(),
                ["app_version"] = typeof(StatusPoller).Assembly.GetName().Version.ToString(3),
                ["os"] = $"{OsInfo.Name} ({OsInfo.Version})",
            };
            SafePaths.AtomicReplace(Path.Combine(root, "vm.json"), Encoding.UTF8.GetBytes(Json.Write(obj)));
        }

        private void CheckReceipts(string root)
        {
            List<KeyValuePair<string, string>> items;
            lock (gate)
            {
                items = new List<KeyValuePair<string, string>>(tracked);
            }

            string outbox = Path.Combine(root, "to-agent");
            foreach (var item in items)
            {
                foreach (string state in new[] { "failed", "read", "sent", "queued" })
                {
                    string path = Path.Combine(outbox, $"{item.Key}.{state}");
                    if (!File.Exists(path)) continue;
                    if (state != item.Value)
                    {
                        string? reason = null;
                        if (state == "failed")
                        {
                            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                            {
                                if (line.StartsWith("reason=", StringComparison.Ordinal)) reason = line.Substring(7);
                            }
                        }

                        lock (gate)
                        {
                            if (state == "failed" || state == "read") tracked.Remove(item.Key);
                            else tracked[item.Key] = state;
                        }

                        string id = item.Key;
                        ui.Post(_ => Receipt?.Invoke(id, state, reason), null);
                    }

                    break;
                }
            }
        }

        public void Dispose()
        {
            timer.Dispose();
        }
    }
}
