using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AgenticEye.Clip;
using AgenticEye.UI;

namespace AgenticEye.Protocol
{
    /// <summary>
    /// Utför agentens kommandon. Bara vitlistade åtgärder, inget som tas emot startas någonsin, och allt
    /// agenten lägger i urklippet visas med en notis. Filer hamnar i Hämtade filer\agentic-eye med
    /// Mark-of-the-Web och skriver aldrig över något.
    /// </summary>
    internal static class ActionRunner
    {
        /// <summary>Ett svar på en fråga är skrivet som meddelande (ID). Följs för historikens status.</summary>
        public static event Action<string>? AnswerWritten;

        /// <returns>null om det gick bra, annars orsaken (blir .failed med reason=).</returns>
        public static string? Run(IncomingCommand command)
        {
            switch (command.Action)
            {
                case "clip":
                    return Clip(command);
                case "notify":
                    return Notify(command);
                case "ask":
                    return Ask(command);
                default:
                    return $"'{command.Action}' stöds inte av den här versionen av appen";
            }
        }

        private static string? Notify(IncomingCommand command)
        {
            string title = Clean(command.Body.Str("title") ?? "agenten", 80);
            string body = Clean(command.Body.Str("body") ?? "", 2000);
            if (body.Length == 0) return "notisen är tom";
            var level = (command.Body.Str("level") ?? "info") switch
            {
                "warn" => ToastLevel.Warn,
                "error" => ToastLevel.Error,
                _ => ToastLevel.Info,
            };
            // Agentens svar ska hinna läsas: minst 15 s, längre för lång text. Fel stannar tills de klickas bort.
            int seconds = level == ToastLevel.Error ? 0 : Math.Min(60, Math.Max(15, body.Length / 12));
            ToastForm.Show("agent › " + title, body, level, seconds);
            return null;
        }

        /// <summary>
        /// Visar frågan. Svaret skrivs både som &lt;id&gt;.answer (för eye ask --wait) och som ett meddelande
        /// med kind "answer" och in_reply_to (som väcker agenten). Se PROTOCOL.md.
        /// </summary>
        private static string? Ask(IncomingCommand command)
        {
            var body = command.Body;
            string question = Clean(body.Str("question") ?? "", 500);
            if (question.Length == 0) return "frågan är tom";
            var choices = new List<string>();
            if (body.TryGetValue("choices", out object? c) && c is List<object?> list)
            {
                foreach (object? item in list)
                {
                    if (item is string choice && Clean(choice, 40).Length > 0) choices.Add(Clean(choice, 40));
                }
            }

            if (choices.Count > 6) return "fler än 6 val";
            bool free = body.TryGetValue("free_text", out object? f) && f is true;
            if (choices.Count == 0 && !free) return "frågan har varken val eller fritext";
            int timeout = body.TryGetValue("timeout_s", out object? t) && t is double d ? (int)Math.Max(10, Math.Min(d, 86400)) : 600;

            var form = new AskForm(question, choices, free, timeout);
            form.Answered += (choice, text) =>
            {
                string comment = choice == null ? text : text.Length == 0 ? choice : choice + "\n" + text;
                var message = new OutgoingMessage { Kind = "answer", Comment = comment, InReplyTo = command.Id };
                System.Threading.Tasks.Task.Run(() =>
                {
                    string? messageId = null;
                    try
                    {
                        messageId = OutboxWriter.Write(Path.Combine(command.Share, "to-agent"), message);
                        History.RecordOutgoing(messageId, message);
                        AnswerWritten?.Invoke(messageId);
                    }
                    catch (Exception e)
                    {
                        AppLog.Write($"svar på {command.Id}: kunde inte skriva meddelandet: {e.Message}");
                    }

                    var answer = new Dictionary<string, object?>
                    {
                        ["v"] = 1,
                        ["choice"] = choice,
                        ["text"] = text,
                        ["message"] = messageId,
                    };
                    command.Answer(Json.Write(answer));
                    History.SetStatus(command.Id, "answered", comment);
                });
            };
            form.Dismissed += reason => command.Complete(reason);
            System.Media.SystemSounds.Asterisk.Play();
            form.Show();
            return CommandInbox.Pending;
        }

        private static string? Clip(IncomingCommand command)
        {
            var body = command.Body;
            var data = new DataObject();
            string shown;
            if (body.Str("text") is string text)
            {
                data.SetText(text, TextDataFormat.UnicodeText);
                string firstLine = text.Split('\n')[0].TrimEnd('\r');
                shown = $"{text.Length} tecken: {Clean(firstLine, 80)}";
            }
            else if (body.Str("image") is string imageName)
            {
                if (!command.Payload.TryGetValue(imageName, out byte[]? png)) return $"bilden {imageName} saknas i payload";
                Bitmap bitmap;
                try
                {
                    using var stream = new MemoryStream(png);
                    using var decoded = Image.FromStream(stream);
                    bitmap = new Bitmap(decoded);
                }
                catch (ArgumentException)
                {
                    return "bilden gick inte att läsa som PNG";
                }

                // Både PNG (moderna program) och DIB (äldre program).
                data.SetImage(bitmap);
                data.SetData("PNG", false, new MemoryStream(png));
                shown = $"bild {bitmap.Width}×{bitmap.Height}";
            }
            else if (body.TryGetValue("files", out object? f) && f is List<object?> names && names.Count > 0)
            {
                string folder = DownloadFolder();
                var paths = new StringCollection();
                foreach (object? n in names)
                {
                    if (n is not string name || !command.Payload.TryGetValue(name, out byte[]? bytes)) return $"filen {n} saknas i payload";
                    string path = UniquePath(folder, name);
                    File.WriteAllBytes(path, bytes);
                    MarkOfTheWeb(path);
                    paths.Add(path);
                }

                data.SetFileDropList(paths);
                shown = $"{paths.Count} fil{(paths.Count == 1 ? "" : "er")} i {folder}";
            }
            else
            {
                return "clip saknar text, image och files";
            }

            ClipboardIo.WriteFromAgent(data);
            AppLog.Write($"urklipp från agenten: {shown}");
            ToastForm.Show("agent › urklipp", "ligger nu i urklippet: " + shown + "\nCtrl+V klistrar in.", ToastLevel.Ok);
            return null;
        }

        private static string DownloadFolder()
        {
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "agentic-eye");
            Directory.CreateDirectory(downloads);
            return downloads;
        }

        /// <summary>Skriver aldrig över: "rapport.txt" blir "rapport (2).txt" om namnet är taget.</summary>
        private static string UniquePath(string folder, string name)
        {
            string path = Path.Combine(folder, name);
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
            for (int i = 2; File.Exists(path) || Directory.Exists(path); i++)
            {
                path = Path.Combine(folder, $"{stem} ({i}){ext}");
            }

            if (Path.GetDirectoryName(Path.GetFullPath(path)) != Path.GetFullPath(folder)) throw new IOException("ogiltig sökväg");
            return path;
        }

        /// <summary>Zone.Identifier: Windows behandlar filen som hämtad från internet (varning vid körning).</summary>
        private static void MarkOfTheWeb(string path)
        {
            try
            {
                File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=agentic-eye\r\n");
            }
            catch (Exception e)
            {
                AppLog.Write($"kunde inte märka {path} som hämtad: {e.Message}");
            }
        }

        private static string Clean(string text, int max)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in text)
            {
                if (c == '\n' || c == '\t' || !char.IsControl(c)) sb.Append(c);
            }

            string s = sb.ToString().Trim();
            return s.Length > max ? s.Substring(0, max - 1) + "…" : s;
        }
    }
}
