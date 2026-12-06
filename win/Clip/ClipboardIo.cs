using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AgenticEye.Clip
{
    /// <summary>Det som låg i urklippet: text, en bild eller filer (bara en sort åt gången).</summary>
    internal sealed class ClipContent
    {
        public string? Text { get; set; }
        public Image? Image { get; set; }
        public List<string> Files { get; } = new List<string>();

        public bool IsEmpty => Text == null && Image == null && Files.Count == 0;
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

        public static ClipContent Read()
        {
            var content = new ClipContent();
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
                else if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    content.Text = Clipboard.GetText(TextDataFormat.UnicodeText);
                }
            });
            return content;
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
