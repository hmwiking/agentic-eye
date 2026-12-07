using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AgenticEye
{
    /// <summary>Samma regler som host/agentic_eye/protocol.py: ID, filnamn och säker skrivning.</summary>
    internal static class SafePaths
    {
        /// <summary>
        /// Skript och körbara filer. De får skickas, men förhandsvisningen varnar, och eye read på värden
        /// märker dem. Samma lista som RISKY_SUFFIXES i host/agentic_eye/protocol.py.
        /// </summary>
        public static readonly string[] RiskySuffixes =
        {
            ".exe", ".dll", ".msi", ".scr", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".js",
            ".jse", ".wsf", ".hta", ".lnk", ".jar", ".sh", ".bash", ".zsh", ".fish", ".py", ".pl", ".rb",
            ".php", ".appimage", ".deb", ".rpm", ".run", ".bin", ".elf", ".so", ".desktop",
        };

        public static bool IsRisky(string name) =>
            System.Array.Exists(RiskySuffixes, s => name.EndsWith(s, System.StringComparison.OrdinalIgnoreCase));

        private static readonly Regex IdRe = new Regex(@"^\d{8}T\d{6}Z-[a-z0-9]{6}$", RegexOptions.CultureInvariant);
        private static readonly Regex NameRe = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._ ()-]{0,99}$", RegexOptions.CultureInvariant);
        private static readonly Regex Reserved = new Regex(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\..*)?$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private const string Alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

        public static string NewId()
        {
            var bytes = new byte[6];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            var sb = new StringBuilder(DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'-", System.Globalization.CultureInfo.InvariantCulture));
            foreach (byte b in bytes)
            {
                sb.Append(Alphabet[b % Alphabet.Length]);
            }

            return sb.ToString();
        }

        public static bool ValidId(string? id) => id != null && IdRe.IsMatch(id);

        public static bool ValidName(string? name) =>
            name != null && NameRe.IsMatch(name) && !name.EndsWith(".", StringComparison.Ordinal)
            && !name.EndsWith(" ", StringComparison.Ordinal) && !name.Contains("..") && !Reserved.IsMatch(name);

        /// <summary>
        /// Gör ett godtyckligt filnamn (från Utforskaren eller urklippet) giltigt enligt protokollet:
        /// otillåtna tecken blir '_', och namnet kortas med ändelsen kvar. Unikt mot taken.
        /// </summary>
        public static string SanitizeName(string original, System.Collections.Generic.ICollection<string> taken)
        {
            string name = Path.GetFileName(original ?? "");
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                sb.Append(c < 128 && (char.IsLetterOrDigit(c) || "._ ()-".IndexOf(c) >= 0) ? c : '_');
            }

            string clean = sb.ToString().Trim(' ', '.');
            while (clean.Contains("..")) clean = clean.Replace("..", ".");
            if (clean.Length == 0 || !char.IsLetterOrDigit(clean[0])) clean = "fil" + clean;
            string ext = Path.GetExtension(clean);
            if (ext.Length > 12) ext = "";
            string stem = clean.Substring(0, clean.Length - ext.Length);
            if (stem.Length > 90) stem = stem.Substring(0, 90).TrimEnd(' ', '.');
            string candidate = stem + ext;
            for (int i = 2; !ValidName(candidate) || Contains(taken, candidate); i++)
            {
                candidate = $"{stem} ({i}){ext}";
                if (i > 999) candidate = NewId() + ext;
            }

            taken.Add(candidate);
            return candidate;
        }

        private static bool Contains(System.Collections.Generic.ICollection<string> taken, string name)
        {
            foreach (string t in taken)
            {
                if (string.Equals(t, name, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        public static string IsoNow() => IsoTime(DateTime.UtcNow);

        public static string IsoTime(DateTime utc) =>
            utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

        public static string Sha256(byte[] data)
        {
            using var sha = SHA256.Create();
            var sb = new StringBuilder(64);
            foreach (byte b in sha.ComputeHash(data))
            {
                sb.Append(b.ToString("x2"));
            }

            return sb.ToString();
        }

        /// <summary>Skriver till en .tmp-fil och döper om. Skriver aldrig över en befintlig fil.</summary>
        public static void AtomicWrite(string path, byte[] data)
        {
            if (File.Exists(path))
            {
                throw new IOException($"finns redan: {Path.GetFileName(path)}");
            }

            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }

            File.Move(tmp, path);
        }

        /// <summary>Skriver över en hjärtslagsfil: först .tmp, sedan ersätts den gamla.</summary>
        public static void AtomicReplace(string path, byte[] data)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllBytes(tmp, data);
            try
            {
                if (File.Exists(path))
                {
                    // File.Replace fungerar inte alltid på hgfs: ta bort och flytta i stället.
                    File.Delete(path);
                }

                File.Move(tmp, path);
            }
            catch
            {
                try { File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}
