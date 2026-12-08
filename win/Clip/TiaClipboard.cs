using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AgenticEye.Clip
{
    /// <summary>En kopia ur TIA:s urklipp: formatet, editorn och SimaticML-fragmenten.</summary>
    internal sealed class TiaContent : CodeCopy
    {
        public TiaContent(string format, string editor, List<(string Root, string Xml)> fragments)
        {
            Format = format;
            Editor = editor;
            Fragments = fragments;
            Key = format + "\n" + string.Join("\n", fragments.Select(f => f.Xml));
        }

        public override string Family => "TIA";

        public override string Describe => $"TIA {Editor}, {Fragments.Count} fragment";

        public string Format { get; }

        public string Editor { get; }

        public List<(string Root, string Xml)> Fragments { get; }

        public override string Key { get; }

        /// <summary>XML-filen till agenten, för bara den här kopian.</summary>
        public string Xml => TiaClipboard.Build(new[] { this }).Xml;

        /// <summary>Sammanfattningen för förhandsvisningen, för bara den här kopian.</summary>
        public string Summary => TiaClipboard.Build(new[] { this }).Summary;
    }

    /// <summary>
    /// TIA Portals editorer (LAD, FBD, GRAPH …) lägger det kopierade i urklippet under ett eget format,
    /// "Siemens.Simatic.PlcLanguages.&lt;Editor&gt;.&lt;…&gt;Formatter". Innehållet är ett .NET-paket
    /// (BinaryFormatter) med SimaticML-fragment som strängar: nätverk (FlgNet), GRAPH-strukturen, aktioner,
    /// titlar och kommentarer.
    ///
    /// Paketet deserialiseras ALDRIG: BinaryFormatter kan köra kod. I stället letas längdprefixade
    /// UTF-8-strängar som ser ut som XML upp direkt i byten, och varje fragment kontrolleras med en
    /// XmlReader utan DTD och utan resolver. Det som inte är giltig XML följer med som CDATA.
    /// Resultatet är bara text i en fil, precis som clipboard.txt.
    /// </summary>
    internal static class TiaClipboard
    {
        public const string FormatPrefix = "Siemens.Simatic.PlcLanguages.";
        public const string FileName = "tia-clipboard.xml";

        /// <summary>Kortare fragment än så här är inte intressanta (och längdprefixet är oftast en slump).</summary>
        private const int MinFragment = 20;

        /// <summary>Fragment som bara är brus för agenten: projektets sökväg på disk och layoutdata.</summary>
        private static readonly string[] Dropped = { "ObjectReference", "FLGAdditionalData" };

        /// <summary>Fragment som bara är intressanta när de innehåller text.</summary>
        private static readonly string[] DroppedWhenEmpty = { "TitleCommentXml", "AlarmText" };

        private static readonly Regex Root = new Regex(@"<(?![?!/])([A-Za-z_][\w.\-]*)", RegexOptions.Compiled);
        private static readonly Regex Declaration = new Regex(@"^\s*<\?xml[^>]*\?>\s*", RegexOptions.Compiled);
        private static readonly Regex HasText = new Regex(@">[^<\s]", RegexOptions.Compiled);

        /// <summary>null om formatet inte gav något fragment.</summary>
        public static TiaContent? Parse(string format, byte[] data)
        {
            var fragments = new List<(string Root, string Xml)>();
            foreach (string text in Strings(data))
            {
                string xml = Declaration.Replace(text, "");
                var match = Root.Match(xml);
                if (!match.Success) continue;
                string root = match.Groups[1].Value;
                if (Dropped.Contains(root)) continue;
                if (DroppedWhenEmpty.Contains(root) && !HasText.IsMatch(xml)) continue;
                fragments.Add((root, xml));
            }
            if (fragments.Count == 0) return null;
            return new TiaContent(format, Editor(format), fragments);
        }

        /// <summary>
        /// En eller flera kopior (samlade medan förhandsvisningen var öppen) som en XML-fil och en
        /// sammanfattning. Kopiorna står i den ordning de kopierades.
        /// </summary>
        public static (string Xml, string Summary) Build(IReadOnlyList<TiaContent> copies)
        {
            var output = new StringBuilder();
            output.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            output.Append($"<TiaClipboard copies=\"{copies.Count}\">\n");
            output.Append("  <!-- Ur TIA Portals urklipp: en Copy per Ctrl+C, med SimaticML-fragmenten i den ordning TIA lade dem. ");
            output.Append("Namn är XML-kodade: _x0022_ är \", _x0020_ är mellanslag, _x0023_ är #. -->\n");
            foreach (var copy in copies)
            {
                output.Append($"  <Copy format=\"{Escape(copy.Format)}\" editor=\"{Escape(copy.Editor)}\" fragments=\"{copy.Fragments.Count}\">\n");
                foreach (var (root, xml) in copy.Fragments)
                {
                    output.Append($"    <Fragment root=\"{Escape(root)}\">");
                    if (WellFormed(xml))
                    {
                        output.Append(xml);
                    }
                    else
                    {
                        output.Append("<![CDATA[").Append(xml.Replace("]]>", "]]]]><![CDATA[>")).Append("]]>");
                    }
                    output.Append("</Fragment>\n");
                }
                output.Append("  </Copy>\n");
            }
            output.Append("</TiaClipboard>\n");

            string summary;
            if (copies.Count == 1)
            {
                summary = Summarize(copies[0].Editor, copies[0].Fragments);
            }
            else
            {
                var lines = new List<string> { $"TIA: {copies.Count} kopior, samlade i ordning" };
                for (int i = 0; i < copies.Count; i++)
                {
                    var copyLines = Summarize(copies[i].Editor, copies[i].Fragments).Split('\n');
                    string names = copyLines.Length > 2 ? " · " + copyLines[1] : "";
                    lines.Add($"{i + 1}. {copyLines[0].Replace("TIA ", "")}{Shorten(names, 200)}");
                }
                summary = string.Join("\n", lines);
            }
            return (output.ToString(), summary);
        }

        /// <summary>
        /// Längdprefixade UTF-8-strängar (7-bitars varint, som BinaryFormatter och BinaryWriter skriver dem)
        /// som börjar med '&lt;' och slutar med '&gt;'. Ogiltig UTF-8 hoppas över.
        /// </summary>
        internal static IEnumerable<string> Strings(byte[] data)
        {
            var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
            int i = 0;
            while (i < data.Length)
            {
                int length = 0, shift = 0, j = i;
                bool complete = false;
                for (int k = 0; k < 5 && j < data.Length; k++)
                {
                    byte b = data[j++];
                    length |= (b & 0x7F) << shift;
                    shift += 7;
                    if ((b & 0x80) == 0)
                    {
                        complete = true;
                        break;
                    }
                }
                if (complete && length >= MinFragment && length <= data.Length - j && data[j] == (byte)'<')
                {
                    string? text = null;
                    try
                    {
                        text = utf8.GetString(data, j, length);
                    }
                    catch (DecoderFallbackException)
                    {
                    }
                    if (text != null && text.TrimEnd().EndsWith(">", StringComparison.Ordinal))
                    {
                        yield return text;
                        i = j + length;
                        continue;
                    }
                }
                i++;
            }
        }

        private static bool WellFormed(string xml)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                ConformanceLevel = ConformanceLevel.Document,
            };
            try
            {
                using var reader = XmlReader.Create(new StringReader(xml), settings);
                while (reader.Read()) { }
                return true;
            }
            catch (XmlException)
            {
                return false;
            }
        }

        /// <summary>"Siemens.Simatic.PlcLanguages.GraphEditor.GraphSequenceFormatter" → "GRAPH".</summary>
        private static string Editor(string format)
        {
            string rest = format.StartsWith(FormatPrefix, StringComparison.Ordinal) ? format.Substring(FormatPrefix.Length) : format;
            string first = rest.Split('.')[0];
            return first switch
            {
                "GraphEditor" => "GRAPH",
                "FLGraphicEditor" => "LAD/FBD",
                _ => first,
            };
        }

        private static string Summarize(string editor, List<(string Root, string Xml)> fragments)
        {
            var lines = new List<string>();
            var graph = fragments.FirstOrDefault(f => f.Root == "GraphStructure").Xml;
            if (graph != null)
            {
                var steps = Names(graph, "Step");
                var transitions = Names(graph, "Transition");
                lines.Add($"TIA {editor}: {steps.Count} steg, {transitions.Count} övergångar");
                if (steps.Count > 0) lines.Add("steg: " + Shorten(string.Join(", ", steps), 300));
                if (transitions.Count > 0) lines.Add("övergångar: " + Shorten(string.Join(", ", transitions), 300));
            }
            else
            {
                // LAD/FBD: varje nätverk finns två gånger, en gång med bara id:n (med xmlns) och en gång
                // med namnen utskrivna. Räkna de senare.
                var networks = fragments.Where(f => f.Root == "FlgNet" && !f.Xml.Contains("xmlns=")).ToList();
                var language = Regex.Match(networks.FirstOrDefault().Xml ?? "", "Lang=\"([^\"]+)\"").Groups[1].Value;
                // En kopia är det som var markerat: enstaka kontakter och spolar eller allt i nätverket.
                // Räkna elementen (Part och anrop), inte nätverken, så att ett utdrag inte ser ut som helheten.
                int elements = networks.Sum(n => Regex.Matches(n.Xml, "<(Part|CRef)\\b").Count);
                var gates = networks
                    .SelectMany(n => Regex.Matches(n.Xml, "<Part\\b[^>]*\\b(?:Gate|Name)=\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value))
                    .Concat(networks.SelectMany(n => Regex.Matches(n.Xml, "<CRef\\b").Cast<Match>().Select(_ => "anrop")))
                    .GroupBy(g => g)
                    .Select(g => g.Count() > 1 ? $"{g.Count()}× {g.Key}" : g.Key);
                string from = networks.Count == 1 ? "ur ett nätverk" : $"ur {networks.Count} nätverk";
                lines.Add($"TIA {editor}: {elements} element {from}" + (language.Length > 0 ? $" ({language})" : "")
                    + (elements > 0 ? ": " + string.Join(", ", gates) : ""));
                var names = new List<string>();
                foreach (var (_, xml) in networks)
                {
                    foreach (Match m in Regex.Matches(xml, "<Ident Name=\"([^\"]+)\""))
                    {
                        // Blockets namn står både som "Au2.RewireIn" (gränssnittet) och Au2.RewireIn.
                        string name = Decode(m.Groups[1].Value);
                        if (name.Length > 1 && name[0] == '"' && name.IndexOf('"', 1) == name.Length - 1)
                        {
                            name = name.Substring(1, name.Length - 2);
                        }
                        if (!names.Contains(name)) names.Add(name);
                    }
                }
                if (names.Count > 0) lines.Add("namn: " + Shorten(string.Join(", ", names), 300));
            }
            lines.Add($"{fragments.Count} XML-fragment skickas som {FileName} · kopiera fler i TIA medan det här fönstret är öppet");
            return string.Join("\n", lines);
        }

        private static List<string> Names(string xml, string element) =>
            Regex.Matches(xml, $"<{element}\\b[^>]*>\\s*<Ident Name=\"([^\"]+)\"")
                .Cast<Match>()
                .Select(m => Decode(m.Groups[1].Value))
                .ToList();

        /// <summary>XmlConvert-kodade namn (_x0022_) och XML-entiteter till läsbar text.</summary>
        private static string Decode(string name)
        {
            string text = name.Replace("&quot;", "\"").Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">");
            return XmlConvert.DecodeName(text) ?? text;
        }

        private static string Shorten(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        private static string Escape(string text) =>
            text.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
