using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AgenticEye.Protocol
{
    /// <summary>En bilaga i minnet, innan den skrivs till den delade mappen.</summary>
    internal sealed class Attachment
    {
        public Attachment(string name, string type, byte[] data)
        {
            if (!SafePaths.ValidName(name))
            {
                throw new ArgumentException($"ogiltigt filnamn: {name}");
            }

            Name = name;
            Type = type;
            Data = data;
        }

        public string Name { get; }
        public string Type { get; }
        public byte[] Data { get; }
    }

    /// <summary>Det användaren skickar: en sorts fångst, en kommentar och bilagor. Se PROTOCOL.md.</summary>
    internal sealed class OutgoingMessage
    {
        public string Kind { get; set; } = "note";
        public string Comment { get; set; } = "";
        public List<Attachment> Attachments { get; } = new List<Attachment>();
        public string? Capture { get; set; }
        public string? WindowTitle { get; set; }
        public string? Process { get; set; }
        public int[]? Rect { get; set; }

        /// <summary>Kommandot (ask) som meddelandet svarar på.</summary>
        public string? InReplyTo { get; set; }
    }

    internal static class OutboxWriter
    {
        // Samma gränser som värdens standardvärden: fel ska synas direkt i förhandsvisningen.
        public const long MaxAttachment = 25L * 1024 * 1024;
        public const long MaxMessage = 60L * 1024 * 1024;
        public const int MaxAttachments = 20;

        public static string? Problem(OutgoingMessage message)
        {
            if (message.Attachments.Count > MaxAttachments) return $"fler än {MaxAttachments} bilagor";
            long total = 0;
            foreach (var a in message.Attachments)
            {
                if (a.Data.LongLength > MaxAttachment) return $"{a.Name} är större än 25 MB";
                total += a.Data.LongLength;
            }

            return total > MaxMessage ? "meddelandet är större än 60 MB" : null;
        }

        /// <summary>Bilagorna först, manifestet sist. Returnerar meddelandets ID.</summary>
        public static string Write(string toAgent, OutgoingMessage message)
        {
            string? problem = Problem(message);
            if (problem != null)
            {
                throw new InvalidOperationException(problem);
            }

            if (!Directory.Exists(toAgent))
            {
                throw new DirectoryNotFoundException($"{toAgent} finns inte");
            }

            string id = SafePaths.NewId();
            var attachments = new List<object?>();
            if (message.Attachments.Count > 0)
            {
                string folder = Path.Combine(toAgent, id);
                Directory.CreateDirectory(folder);
                foreach (var a in message.Attachments)
                {
                    SafePaths.AtomicWrite(Path.Combine(folder, a.Name), a.Data);
                    attachments.Add(new Dictionary<string, object?>
                    {
                        ["name"] = a.Name,
                        ["type"] = a.Type,
                        ["bytes"] = a.Data.LongLength,
                        ["sha256"] = SafePaths.Sha256(a.Data),
                    });
                }
            }

            var source = new Dictionary<string, object?>();
            if (message.Capture != null) source["capture"] = message.Capture;
            if (!string.IsNullOrEmpty(message.WindowTitle)) source["window_title"] = message.WindowTitle;
            if (!string.IsNullOrEmpty(message.Process)) source["process"] = message.Process;
            if (message.Rect != null) source["rect"] = new List<object?> { message.Rect[0], message.Rect[1], message.Rect[2], message.Rect[3] };

            var manifest = new Dictionary<string, object?>
            {
                ["v"] = 1,
                ["id"] = id,
                ["created"] = SafePaths.IsoNow(),
                ["kind"] = message.Kind,
                ["comment"] = message.Comment,
                ["source"] = source,
                ["attachments"] = attachments,
                ["in_reply_to"] = message.InReplyTo,
            };
            SafePaths.AtomicWrite(Path.Combine(toAgent, id + ".msg"), Encoding.UTF8.GetBytes(Json.Write(manifest)));
            return id;
        }
    }
}
