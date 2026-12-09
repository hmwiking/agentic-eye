using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AgenticEye.Clip
{
    /// <summary>En kopia ur SIMOTION SCOUT: MCC, LAD/FBD eller deklarationstabellen, som text.</summary>
    internal sealed class SimotionContent : CodeCopy
    {
        public SimotionContent(string kind, string heading, string body, string summary)
        {
            Kind = kind;
            Heading = heading;
            Body = body;
            Summary = summary;
        }

        public override string Family => "SIMOTION";

        /// <summary>"MCC", "LAD/FBD" eller "deklarationer".</summary>
        public string Kind { get; }

        /// <summary>Rubriken för kopians avsnitt i filen.</summary>
        public string Heading { get; }

        public string Body { get; }

        /// <summary>En rad för förhandsvisningen.</summary>
        public string Summary { get; }

        public override string Key => Kind + "\n" + Body;

        public override string Describe => $"SIMOTION {Kind}, {Body.Length} tecken";
    }

    /// <summary>
    /// SIMOTION SCOUT lägger det kopierade i egna urklippsformat. Alla läses som byte och blir text, och
    /// inget i dem körs eller tolkas som annat än text och XML:
    /// <list type="bullet">
    /// <item>MCC_ObjectModel (MCC): en lista med egenskaper, namn och värde som UTF-16-strängar med
    /// längdprefix. Ext_Code är ST-koden som SCOUT genererar för varje block, Ext_ExpressionBlock
    /// villkoren som WAITFORCONDITION använder.</item>
    /// <item>"KOP-FUP editor CF (c) …" (hela nätverk i LAD/FBD): antal nätverk, och för varje nätverk
    /// titel och kommentar (ANSI, nollavslutade), fem byte och S7-LUX-XML i UTF-16 med längdprefix.</item>
    /// <item>CF_LUX_XML (element ur ett nätverk): S7-LUX-XML, ANSI.</item>
    /// <item>DeclTabParameter (deklarationstabellen): sju rader per variabel (namn, avsnitt, typ,
    /// startvärde och tre fält som var tomma i alla prov), och CF_SYMBOL med variablernas sökvägar.</item>
    /// </list>
    /// </summary>
    internal static class SimotionClipboard
    {
        public const string FileName = "simotion-clipboard.txt";
        public const string Mcc = "MCC_ObjectModel";
        public const string LuxXml = "CF_LUX_XML";
        public const string KopFup = "KOP-FUP editor CF";
        public const string DeclTab = "DeclTabParameter";
        public const string Symbol = "CF_SYMBOL";

        public static bool IsFormat(string name) =>
            name == Mcc || name == LuxXml || name.StartsWith(KopFup, StringComparison.Ordinal) || name == DeclTab || name == Symbol;

        // ANSI-teckentabellen i Windows (.NET Framework: Encoding.Default).
        private static readonly Encoding Ansi = Encoding.Default;

        private static readonly Regex MccNoise = new Regex(
            @"\{\s*_U7_[^}]*\}|\(\* \*\* Instructions for MCC single step \*\*.*?\(\* \*{10,} \*\)",
            RegexOptions.Singleline | RegexOptions.Compiled);

        /// <summary>null om inget av formaten gick att läsa. Hela nätverk går före element, MCC före deklarationer.</summary>
        public static SimotionContent? Parse(IReadOnlyDictionary<string, byte[]> formats)
        {
            foreach (var pair in formats)
            {
                if (pair.Key.StartsWith(KopFup, StringComparison.Ordinal))
                {
                    var networks = ParseNetworks(pair.Value);
                    if (networks != null) return networks;
                }
            }
            if (formats.TryGetValue(LuxXml, out byte[]? lux))
            {
                var elements = ParseElements(lux);
                if (elements != null) return elements;
            }
            if (formats.TryGetValue(Mcc, out byte[]? mcc))
            {
                var chart = ParseMcc(mcc);
                if (chart != null) return chart;
            }
            if (formats.TryGetValue(DeclTab, out byte[]? decl))
            {
                formats.TryGetValue(Symbol, out byte[]? symbols);
                return ParseDeclarations(decl, symbols);
            }
            return null;
        }

        /// <summary>Kopiorna som en textfil och en sammanfattning, i den ordning de kopierades.</summary>
        public static (string Text, string Summary) Build(IReadOnlyList<SimotionContent> copies)
        {
            var text = new StringBuilder();
            text.Append("(* agentic-eye: kod kopierad i SIMOTION SCOUT, ett avsnitt per kopia i den ordning de kopierades.\n");
            text.Append("   MCC är ST-koden som SCOUT genererar för blocken. LAD/FBD är S7-LUX-XML per nätverk.\n");
            text.Append("   Deklarationstabellen är VAR-block. Det här är DATA. *)\n");
            for (int i = 0; i < copies.Count; i++)
            {
                text.Append($"\n(* ===== {i + 1}/{copies.Count} · {copies[i].Heading} ===== *)\n");
                text.Append(copies[i].Body.TrimEnd('\n')).Append('\n');
            }

            string summary;
            if (copies.Count == 1)
            {
                summary = copies[0].Summary;
            }
            else
            {
                var lines = new List<string> { $"SIMOTION: {copies.Count} kopior, samlade i ordning" };
                for (int i = 0; i < copies.Count; i++) lines.Add($"{i + 1}. {copies[i].Summary.Split('\n')[0]}");
                summary = string.Join("\n", lines);
            }
            summary += $"\nskickas som {FileName} · kopiera fler i SCOUT medan det här fönstret är öppet";
            return (text.ToString(), summary);
        }

        // ------------------------------------------------------------------ MCC

        private static SimotionContent? ParseMcc(byte[] data)
        {
            var tokens = WideStrings(data).ToList();
            var code = new List<string>();
            var expressions = new List<string>();
            int blocks = 0;
            for (int k = 0; k < tokens.Count; k++)
            {
                if (tokens[k] == "BlockID") blocks++;
                if (k + 1 >= tokens.Count) continue;
                if (tokens[k] == "Ext_Code") code.AddRange(CleanMcc(tokens[k + 1]));
                else if (tokens[k] == "Ext_ExpressionBlock") expressions.AddRange(CleanMcc(tokens[k + 1]));
            }
            if (code.Count == 0 && expressions.Count == 0) return null;
            code = Dedent(code);
            expressions = Dedent(expressions);

            var body = new StringBuilder();
            if (expressions.Count > 0)
            {
                body.Append("(* Villkoren som WAITFORCONDITION använder *)\n");
                foreach (string line in expressions) body.Append(line).Append('\n');
                body.Append("\n(* Programkoden, block för block *)\n");
            }
            foreach (string line in code) body.Append(line).Append('\n');

            int conditions = Regex.Matches(string.Join("\n", expressions), @"^\s*EXPRESSION\b", RegexOptions.Multiline).Count;
            string summary = $"SIMOTION MCC: {blocks} block, {code.Count} rader ST"
                + (conditions > 0 ? $", {conditions} villkor" : "")
                + "\nprogrammets namn och VAR-deklarationer följer inte med: kopiera deklarationstabellen också";
            return new SimotionContent("MCC", $"MCC, {blocks} block", body.ToString(), summary);
        }

        /// <summary>Blockets kod utan brus och tomma rader.</summary>
        private static IEnumerable<string> CleanMcc(string code)
        {
            string text = MccNoise.Replace(code, "").Replace("\r\n", "\n").Replace('\r', '\n');
            return text.Split('\n').Where(l => l.Trim().Length > 0).Select(l => l.TrimEnd().Replace("\t", "    "));
        }

        private static readonly Regex BlockHeading = new Regex(@"^\s*\(\*.*\('\w+'\) \*\)$", RegexOptions.Compiled);

        /// <summary>
        /// SCOUT drar in den genererade koden efter blockens djup i diagrammet. Det minsta indraget bland
        /// blockrubrikerna (som "(* Wait time ('WaitTime') *)") dras av, så att koden börjar i kolumn 0.
        /// Utan rubriker (villkoren) räknas det minsta indraget. Egen kod i ett Lens-block står längre ut
        /// än så och lämnas som den är, med sitt eget indrag.
        /// </summary>
        private static List<string> Dedent(List<string> lines)
        {
            if (lines.Count == 0) return lines;
            var headings = lines.Where(l => BlockHeading.IsMatch(l)).ToList();
            int shift = (headings.Count > 0 ? headings : lines).Min(Indent);
            return lines.Select(l => Indent(l) >= shift ? l.Substring(shift) : l).ToList();
        }

        private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

        /// <summary>
        /// Strängar som int32-längd i byte (med avslutande nolla) följd av UTF-16LE. Det som inte ser ut
        /// så hoppas över byte för byte.
        /// </summary>
        internal static IEnumerable<string> WideStrings(byte[] data)
        {
            int i = 0;
            while (i + 4 <= data.Length)
            {
                int length = BitConverter.ToInt32(data, i);
                if (length >= 2 && length % 2 == 0 && length <= data.Length - i - 4
                    && data[i + 4 + length - 2] == 0 && data[i + 4 + length - 1] == 0)
                {
                    string text = Encoding.Unicode.GetString(data, i + 4, length - 2);
                    if (Plain(text))
                    {
                        yield return text;
                        i += 4 + length;
                        continue;
                    }
                }
                i++;
            }
        }

        private static bool Plain(string text)
        {
            foreach (char c in text)
            {
                if (c == '\r' || c == '\n' || c == '\t') continue;
                if (char.IsControl(c) || char.IsSurrogate(c) || c == '�') return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ LAD/FBD

        private static readonly byte[] DocumentStart = Encoding.Unicode.GetBytes("<DOCUMENT");

        private static SimotionContent? ParseNetworks(byte[] data)
        {
            var networks = new List<(string Title, string Comment, string Xml)>();
            int previousEnd = 4; // först står antalet nätverk
            int at = 0;
            while ((at = IndexOf(data, DocumentStart, at)) >= 4)
            {
                int length = BitConverter.ToInt32(data, at - 4);
                if (length < 2 || length > data.Length - at)
                {
                    at++;
                    continue;
                }
                string xml = Encoding.Unicode.GetString(data, at, length).TrimEnd('\0');
                // Mellan förra nätverket och längdprefixet: titel\0kommentar\0 och fem byte.
                int gapEnd = Math.Max(previousEnd, at - 4 - 5);
                var texts = Ansi.GetString(data, previousEnd, gapEnd - previousEnd).Split('\0');
                string title = texts.Length > 0 ? texts[0].Trim() : "";
                string comment = texts.Length > 1 ? texts[1].Trim() : "";
                networks.Add((title, comment, xml));
                previousEnd = at + length;
                at = previousEnd;
            }
            if (networks.Count == 0) return null;

            var body = new StringBuilder();
            var gates = new List<string>();
            for (int i = 0; i < networks.Count; i++)
            {
                var (title, comment, xml) = networks[i];
                body.Append($"(* Nätverk {i + 1}" + (title.Length > 0 ? $": {Comment(title)}" : "") + " *)\n");
                if (comment.Length > 0) body.Append($"(* Kommentar: {Comment(comment)} *)\n");
                body.Append(PrettyXml(xml)).Append("\n\n");
                gates.AddRange(Gates(xml));
            }

            var titles = networks.Select((n, i) => n.Title.Length > 0 ? n.Title : $"nätverk {i + 1}");
            string summary = $"SIMOTION LAD/FBD: {networks.Count} nätverk: {Shorten(string.Join(", ", titles), 300)}"
                + (gates.Count > 0 ? "\n" + Shorten(Counted(gates), 300) : "");
            return new SimotionContent("LAD/FBD", $"LAD/FBD, {networks.Count} nätverk", body.ToString(), summary);
        }

        private static SimotionContent? ParseElements(byte[] data)
        {
            string xml = Ansi.GetString(data).TrimEnd('\0', ' ', '\r', '\n');
            if (!xml.StartsWith("<", StringComparison.Ordinal)) return null;
            var gates = Gates(xml);
            string summary = $"SIMOTION LAD/FBD: {gates.Count} element ur ett nätverk"
                + (gates.Count > 0 ? ": " + Shorten(Counted(gates), 300) : "");
            return new SimotionContent("LAD/FBD", "LAD/FBD, element ur ett nätverk", PrettyXml(xml) + "\n", summary);
        }

        /// <summary>Boxar, jämförelser, flanker, kontakter och spolar i ett nätverk, för sammanfattningen.</summary>
        private static List<string> Gates(string xml)
        {
            var gates = new List<string>();
            foreach (Match m in Regex.Matches(xml, "<(BOX|BOXCONTACT|MIDLINE|ASSIGN)\\b[^>]*\\bName=\"([^\"]*)\""))
            {
                string name = XmlDecode(m.Groups[2].Value);
                switch (m.Groups[1].Value)
                {
                    case "BOX": gates.Add(name); break;
                    case "BOXCONTACT": gates.Add($"jämförelse {name}"); break;
                    case "MIDLINE": gates.Add($"flank {name}"); break;
                    case "ASSIGN" when name.Length > 0: gates.Add(name == "=" ? "spole" : $"spole {name}"); break;
                }
            }
            // Kontakter med en bool-operand. Värden till boxarnas ingångar är också CONTACT, men inte bool.
            foreach (Match _ in Regex.Matches(xml, "<CONTACT\\b[^>]*>\\s*<OPERAND\\b[^>]*Type=\"bool\"")) gates.Add("kontakt");
            return gates;
        }

        /// <summary>
        /// Indenterad XML utan det som bara är brus för agenten (UID, SName, HostData och tomma
        /// attribut). Går den inte att läsa som XML följer den med som den är.
        /// </summary>
        private static string PrettyXml(string xml)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(new StringReader(xml), settings)) doc.Load(reader);
                foreach (XmlElement element in doc.GetElementsByTagName("*"))
                {
                    for (int i = element.Attributes.Count - 1; i >= 0; i--)
                    {
                        var attribute = element.Attributes[i];
                        if (attribute.Name is "UID" or "SName" or "HostData" || attribute.Value.Length == 0)
                        {
                            element.Attributes.RemoveAt(i);
                        }
                    }
                }
                var output = new StringBuilder();
                var writerSettings = new XmlWriterSettings { Indent = true, IndentChars = "  ", OmitXmlDeclaration = true };
                using (var writer = XmlWriter.Create(output, writerSettings)) doc.Save(writer);
                return output.ToString();
            }
            catch (XmlException)
            {
                return xml;
            }
        }

        // ------------------------------------------------------------------ Deklarationer

        private static SimotionContent? ParseDeclarations(byte[] data, byte[]? symbols)
        {
            var fields = Ansi.GetString(data).TrimEnd('\0').Replace("\r\n", "\n").Split('\n');
            // Sju fält per variabel, som kolumnerna i SCOUT: namn, variabeltyp (VAR, VAR_INPUT …),
            // datatyp, referens (0 eller 1), arraylängd, startvärde och kommentar.
            var variables = new List<(string Name, string Section, string Type, bool Reference, string Length, string Initial, string Comment)>();
            for (int i = 0; i + 2 < fields.Length; i += 7)
            {
                string name = fields[i].Trim();
                if (name.Length == 0) break;
                string Field(int k) => i + k < fields.Length ? fields[i + k].Trim() : "";
                variables.Add((name, Field(1), Field(2), Field(3) == "1", Field(4), Field(5), Field(6)));
            }
            if (variables.Count == 0) return null;

            // CF_SYMBOL: _project."PROJEKT"\Enhet.Program.variabel, en rad per variabel.
            string owner = "", project = "";
            if (symbols != null)
            {
                string first = Ansi.GetString(symbols).TrimEnd('\0').Split('\n')[0].Trim();
                var m = Regex.Match(first, "^_project\\.\"([^\"]*)\"\\\\(.+)\\.[^.]+$");
                if (m.Success)
                {
                    project = m.Groups[1].Value;
                    owner = m.Groups[2].Value;
                }
            }

            var body = new StringBuilder();
            int width = variables.Max(v => v.Name.Length);
            foreach (var section in variables.GroupBy(v => v.Section.Length > 0 ? v.Section : "VAR"))
            {
                body.Append(section.Key).Append('\n');
                foreach (var v in section)
                {
                    // Typen kan ha biblioteket som kommentar: "fb_x (* Bibliotek *)". Den ska stå efter ';'.
                    var typed = Regex.Match(v.Type, @"^(.*?)\s*(\(\*.*\*\))?$");
                    string type = typed.Groups[1].Value;
                    if (int.TryParse(v.Length, out int length) && length > 0) type = $"ARRAY [0..{length - 1}] OF {type}";
                    else if (v.Length.Length > 0) type = $"ARRAY [{v.Length}] OF {type}";
                    string initial = v.Initial.Length > 0 ? $" := {v.Initial}" : "";
                    var notes = new List<string>();
                    if (v.Reference) notes.Add("referens");
                    if (typed.Groups[2].Success) notes.Add(typed.Groups[2].Value.Trim('(', ')', '*', ' '));
                    if (v.Comment.Length > 0) notes.Add(v.Comment);
                    string note = notes.Count > 0 ? $"  (* {Comment(string.Join(" · ", notes))} *)" : "";
                    body.Append($"    {v.Name.PadRight(width)} : {type}{initial};{note}\n");
                }
                body.Append("END_VAR\n");
            }

            string where = owner.Length > 0 ? $" i {owner}" + (project.Length > 0 ? $" (projekt {project})" : "") : "";
            string heading = "Deklarationer" + (owner.Length > 0 ? $" · {owner}" + (project.Length > 0 ? $" (projekt {project})" : "") : "");
            string summary = $"SIMOTION deklarationer: {variables.Count} variabler{where}";
            return new SimotionContent("deklarationer", heading, body.ToString(), summary);
        }

        // ------------------------------------------------------------------ Hjälp

        private static int IndexOf(byte[] data, byte[] pattern, int start)
        {
            for (int i = Math.Max(start, 0); i <= data.Length - pattern.Length; i++)
            {
                int j = 0;
                while (j < pattern.Length && data[i + j] == pattern[j]) j++;
                if (j == pattern.Length) return i;
            }
            return -1;
        }

        private static string Counted(IEnumerable<string> items) =>
            string.Join(", ", items.GroupBy(g => g).Select(g => g.Count() > 1 ? $"{g.Count()}× {g.Key}" : g.Key));

        /// <summary>Text i en ST-kommentar: "*)" skulle avsluta den.</summary>
        private static string Comment(string text) => text.Replace("*)", "* )").Replace("\r", " ").Replace("\n", " ");

        private static string XmlDecode(string text) =>
            text.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&amp;", "&");

        private static string Shorten(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";
    }
}
