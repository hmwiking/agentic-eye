using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AgenticEye.Clip
{
    /// <summary>Det som låg i urklippet: kod (TIA, SIMOTION), text, en bild eller filer (bara en sort åt gången).</summary>
    internal sealed class ClipContent
    {
        public string? Text { get; set; }
        public Image? Image { get; set; }
        public List<string> Files { get; } = new List<string>();

        /// <summary>Kod kopierad i TIA Portal eller SIMOTION SCOUT (se TiaClipboard och SimotionClipboard).</summary>
        public CodeCopy? Code { get; set; }

        /// <summary>TIA lade något i urklippet som inte går att läsa, och varför. Visas i stället för "tomt".</summary>
        public string? CodeProblem { get; set; }

        public bool IsEmpty => Text == null && Image == null && Files.Count == 0 && Code == null;
    }

    /// <summary>
    /// Läser, sparar och återställer urklippet. Kräver UI-tråden (STA). Urklippet kan vara låst av ett
    /// annat program en kort stund (till exempel VMware Tools eller RDP:s urklippssynk), så varje
    /// anrop försöker igen.
    /// </summary>
    internal static class ClipboardIo
    {
        // Windows urklippshistorik (Win+V) och molnsynk hoppar över innehåll som har det här formatet.
        private const string ExcludeFromHistory = "ExcludeClipboardContentFromMonitorProcessing";

        /// <summary>
        /// I den här ordningen: kod (TIA, SIMOTION), filer, bild (också EMF, som ritas om till en bild),
        /// text. Koden går före eftersom editorerna inte lägger något annat användbart bredvid den.
        /// </summary>
        public static ClipContent Read()
        {
            var content = new ClipContent();
            content.Code = ReadCode(out string? problem);
            content.CodeProblem = problem;
            if (content.Code != null) return content;

            Retry(() =>
            {
                if (Clipboard.ContainsFileDropList())
                {
                    foreach (string file in Clipboard.GetFileDropList()) content.Files.Add(file);
                }
                else if (Clipboard.ContainsImage())
                {
                    content.Image = Clipboard.GetImage();
                }
                else if (Native.IsClipboardFormatAvailable(Native.CF_ENHMETAFILE))
                {
                    content.Image = ReadMetafile();
                    // Gick inte EMF:en att rita: försök med texten i stället.
                    if (content.Image == null && Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        content.Text = Clipboard.GetText(TextDataFormat.UnicodeText);
                    }
                }
                else if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    content.Text = Clipboard.GetText(TextDataFormat.UnicodeText);
                }
            });
            if (content.IsEmpty && content.CodeProblem == null) AppLog.Write($"urklipp: inget att skicka, formaten var: {FormatNames()}");
            return content;
        }

        /// <summary>
        /// Kod i urklippet (TIA Portal eller SIMOTION SCOUT), eller null. problem är satt när TIA lade
        /// något i urklippet som inte gick att läsa (till exempel krypterade nätverk), annars null.
        /// TIA lägger ibland flera format bredvid varandra (till exempel BlockIdentifier och Network):
        /// det första som ger XML-fragment används.
        /// </summary>
        public static CodeCopy? ReadCode(out string? problem)
        {
            problem = null;
            var all = ReadFormats(name => name.StartsWith(TiaClipboard.FormatPrefix, StringComparison.Ordinal) || SimotionClipboard.IsFormat(name));

            var simotion = new Dictionary<string, byte[]>();
            foreach (var (format, data) in all)
            {
                if (SimotionClipboard.IsFormat(format)) simotion[format] = data;
            }
            if (simotion.Count > 0)
            {
                var copy = SimotionClipboard.Parse(simotion);
                AppLog.Write($"urklipp: {string.Join(", ", simotion.Keys)} → " + (copy == null ? "inget läsbart" : copy.Describe));
                if (copy != null) return copy;
            }

            var formats = all.FindAll(f => f.Format.StartsWith(TiaClipboard.FormatPrefix, StringComparison.Ordinal));
            foreach (var (format, data) in formats)
            {
                var tia = TiaClipboard.Parse(format, data);
                AppLog.Write($"urklipp: {format}, {data.Length} byte → " + (tia == null ? "inga XML-fragment" : tia.Describe));
                if (tia != null) return tia;
            }
            if (formats.Count > 0)
            {
                problem = formats.Exists(f => f.Format.EndsWith(".Network", StringComparison.Ordinal))
                    ? "TIA krypterade nätverket i urklippet. Det händer bland annat i GRAPH-blockens för- och efterinstruktioner. Vanliga FB och GRAPH-sekvensen går att skicka. Här: skicka en skärmdump."
                    : "TIA lade inget läsbart i urklippet. Markera elementen i editorn (inte i projektträdet) och kopiera igen, eller skicka en skärmdump.";
            }
            return null;
        }

        /// <summary>Alla format i urklippet, för loggen när inget gick att använda.</summary>
        private static string FormatNames()
        {
            var names = new List<string>();
            try
            {
                WithClipboard(() =>
                {
                    uint format = 0;
                    var name = new StringBuilder(256);
                    while ((format = Native.EnumClipboardFormats(format)) != 0)
                    {
                        name.Clear();
                        names.Add(Native.GetClipboardFormatName(format, name, name.Capacity) > 0 ? name.ToString() : $"#{format}");
                    }
                });
            }
            catch (ExternalException e)
            {
                return $"(gick inte att läsa: {e.Message})";
            }
            return names.Count == 0 ? "(inga)" : string.Join(", ", names);
        }

        /// <summary>Största bild som en EMF ritas till, per sida: skyddar mot en metafil med orimliga mått.</summary>
        private const int MaxMetafileSide = 8000;

        /// <summary>
        /// De registrerade format som wanted godtar, lästa rått via Win32. .NET:s GetData ger bara nollor
        /// för TIA:s format, därför inte Clipboard-klassen.
        /// </summary>
        private static List<(string Format, byte[] Data)> ReadFormats(Func<string, bool> wanted)
        {
            var found = new List<(string Format, byte[] Data)>();
            WithClipboard(() =>
            {
                uint format = 0;
                var name = new StringBuilder(256);
                while ((format = Native.EnumClipboardFormats(format)) != 0)
                {
                    name.Clear();
                    if (Native.GetClipboardFormatName(format, name, name.Capacity) <= 0) continue;
                    string text = name.ToString();
                    if (!wanted(text)) continue;
                    IntPtr handle = Native.GetClipboardData(format);
                    byte[]? data = GlobalBytes(handle);
                    if (data == null)
                    {
                        AppLog.Write($"urklipp: {text} gick inte att läsa (handtag {handle}, fel {Marshal.GetLastWin32Error()})");
                        continue;
                    }
                    found.Add((text, data));
                }
            });
            return found;
        }

        private static byte[]? GlobalBytes(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return null;
            IntPtr pointer = Native.GlobalLock(handle);
            if (pointer == IntPtr.Zero) return null;
            try
            {
                ulong size = Native.GlobalSize(handle).ToUInt64();
                if (size == 0 || size > Protocol.OutboxWriter.MaxMessage) return null;
                var data = new byte[size];
                Marshal.Copy(pointer, data, 0, (int)size);
                return data;
            }
            finally
            {
                Native.GlobalUnlock(handle);
            }
        }

        /// <summary>
        /// En EMF i urklippet (TIA:s HMI-editor, Visio, en del Office-kopior) ritad till en bild på vit
        /// botten. Clipboard.GetImage ser bara bitmappar. Null om den inte går att läsa eller rita.
        /// </summary>
        private static Image? ReadMetafile()
        {
            byte[]? bits = null;
            WithClipboard(() =>
            {
                IntPtr handle = Native.GetClipboardData(Native.CF_ENHMETAFILE);
                if (handle == IntPtr.Zero) return;
                uint size = Native.GetEnhMetaFileBits(handle, 0, null);
                if (size == 0 || size > Protocol.OutboxWriter.MaxMessage) return;
                var buffer = new byte[size];
                if (Native.GetEnhMetaFileBits(handle, size, buffer) == size) bits = buffer;
            });
            if (bits == null) return null;

            try
            {
                using var stream = new MemoryStream(bits);
                using var metafile = new Metafile(stream);
                var header = metafile.GetMetafileHeader();
                int width = (int)Math.Round(header.Bounds.Width * 96.0 / header.DpiX);
                int height = (int)Math.Round(header.Bounds.Height * 96.0 / header.DpiY);
                if (width < 1 || height < 1 || width > MaxMetafileSide || height > MaxMetafileSide) return null;
                var bitmap = new Bitmap(width, height);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.DrawImage(metafile, 0, 0, width, height);
                }
                return bitmap;
            }
            catch (Exception e) when (e is ArgumentException || e is ExternalException)
            {
                AppLog.Write($"urklipp: EMF gick inte att rita ({e.Message})");
                return null;
            }
        }

        /// <summary>Öppnar urklippet via Win32 och stänger det alltid igen. Försöker om det är låst.</summary>
        private static void WithClipboard(Action action)
        {
            for (int attempt = 0; ; attempt++)
            {
                if (Native.OpenClipboard(IntPtr.Zero)) break;
                if (attempt >= 10) throw new ExternalException("urklippet är låst av ett annat program");
                Thread.Sleep(50);
            }
            try
            {
                action();
            }
            finally
            {
                Native.CloseClipboard();
            }
        }

        /// <summary>
        /// Sparar de format som går att spara (text, RTF, HTML, bild, filer). Andra format, till exempel
        /// ett programs egna, går förlorade vid återställningen. Det är dokumenterat.
        /// </summary>
        public static DataObject? Snapshot()
        {
            DataObject? copy = null;
            Retry(() =>
            {
                var source = Clipboard.GetDataObject();
                if (source == null) return;
                copy = new DataObject();
                bool any = false;
                foreach (string format in new[] { DataFormats.UnicodeText, DataFormats.Rtf, DataFormats.Html, DataFormats.Bitmap, DataFormats.FileDrop })
                {
                    try
                    {
                        if (!source.GetDataPresent(format, false)) continue;
                        object? data = source.GetData(format, false);
                        if (data == null) continue;
                        copy.SetData(format, false, data);
                        any = true;
                    }
                    catch (Exception)
                    {
                        // Ett format som inte går att läsa hoppas över.
                    }
                }

                if (!any) copy = null;
            });
            return copy;
        }

        /// <summary>Återställer en ögonblicksbild, eller tömmer urklippet om det var tomt. Syns inte i Win+V.</summary>
        public static void Restore(DataObject? snapshot)
        {
            Retry(() =>
            {
                if (snapshot == null)
                {
                    Clipboard.Clear();
                    return;
                }

                snapshot.SetData(ExcludeFromHistory, false, new MemoryStream(new byte[0]));
                Clipboard.SetDataObject(snapshot, true, 10, 100);
            });
        }

        /// <summary>
        /// Lägger agentens innehåll i urklippet. Det syns i Win+V (användaren ska kunna se det), men
        /// laddas aldrig upp till molnurklippet.
        /// </summary>
        public static void WriteFromAgent(DataObject data)
        {
            data.SetData("CanUploadToCloudClipboard", false, new MemoryStream(new byte[4]));
            Retry(() => Clipboard.SetDataObject(data, true, 10, 100));
        }

        private static void Retry(Action action)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (ExternalException) when (attempt < 10)
                {
                    Thread.Sleep(50);
                }
            }
        }
    }
}
