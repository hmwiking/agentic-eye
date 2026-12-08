using System.Collections.Generic;
using System.Linq;

namespace AgenticEye.Clip
{
    /// <summary>
    /// En kopia av styrsystemskod ur urklippet: TIA Portal (TiaContent) eller SIMOTION SCOUT
    /// (SimotionContent). Förhandsvisningen samlar kopior medan den är öppen, och varje familj blir en
    /// egen bilaga.
    /// </summary>
    internal abstract class CodeCopy
    {
        /// <summary>"TIA" eller "SIMOTION": var kopian kom ifrån, och vilken bilaga den hamnar i.</summary>
        public abstract string Family { get; }

        /// <summary>Samma kopia två gånger (Ctrl+C två gånger) ger samma nyckel.</summary>
        public abstract string Key { get; }

        /// <summary>En kort rad för loggen.</summary>
        public abstract string Describe { get; }
    }

    internal static class CodeClipboard
    {
        /// <summary>Bilagan för kopior ur samma familj: filnamn, MIME-typ, innehåll och sammanfattning.</summary>
        public static (string Name, string Type, string Content, string Summary) Build(IReadOnlyList<CodeCopy> copies)
        {
            var tia = copies.OfType<TiaContent>().ToList();
            if (tia.Count > 0)
            {
                var (xml, summary) = TiaClipboard.Build(tia);
                return (TiaClipboard.FileName, "application/xml", xml, summary);
            }
            var (text, simotionSummary) = SimotionClipboard.Build(copies.OfType<SimotionContent>().ToList());
            return (SimotionClipboard.FileName, "text/plain", text, simotionSummary);
        }

        /// <summary>Bilagornas namn, så att förhandsvisningen kan byta ut dem när en kopia läggs till.</summary>
        public static readonly string[] FileNames = { TiaClipboard.FileName, SimotionClipboard.FileName };
    }
}
