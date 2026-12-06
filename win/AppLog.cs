using System;
using System.IO;
using System.Text;

namespace AgenticEye
{
    /// <summary>
    /// Enkel logg: %APPDATA%\agentic-eye\agentic-eye.log, och en kopia i den delade mappen (vm-log.txt)
    /// så att värden kan läsa den. Innehåller bara händelser och fel, aldrig det användaren skickar.
    /// </summary>
    internal static class AppLog
    {
        private static readonly object Gate = new object();
        private const long MaxBytes = 512 * 1024;
        public static string? ShareRoot { get; set; }

        public static readonly string LocalPath = Path.Combine(Config.Folder, "agentic-eye.log");

        public static void Write(string text)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{System.Diagnostics.Process.GetCurrentProcess().Id}] {text}{Environment.NewLine}";
            lock (Gate)
            {
                Append(LocalPath, line);
                string? root = ShareRoot;
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                {
                    Append(Path.Combine(root!, "vm-log.txt"), line);
                }
            }
        }

        public static void Error(string where, Exception e) => Write($"FEL i {where}: {e}");

        private static void Append(string path, string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Delete(path + ".old");
                    File.Move(path, path + ".old");
                }

                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch (Exception)
            {
                // Loggen får aldrig krascha appen.
            }
        }
    }
}
