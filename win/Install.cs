using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AgenticEye
{
    /// <summary>
    /// Kopierar exe-filen till %LOCALAPPDATA%\Programs\agentic-eye och lägger in autostart (HKCU, ingen
    /// administratör). Att köra från Z: ger säkerhetsvarningar och låser filen när den byggs om, och en
    /// fast sökväg gör att Windows kommer ihåg att ikonen är fäst i systemfältet.
    /// </summary>
    internal static class Install
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "agentic-eye");

        public static readonly string ExePath = Path.Combine(Folder, "agentic-eye.exe");

        public static string CurrentExe => Process.GetCurrentProcess().MainModule!.FileName;

        public static bool IsInstalledCopy =>
            string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase);

        /// <summary>Kopierar, sätter autostart och startar den installerade kopian (som väntar på den här).</summary>
        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            string tmp = ExePath + ".new";
            File.Copy(CurrentExe, tmp, true);
            if (File.Exists(ExePath)) File.Delete(ExePath);
            File.Move(tmp, ExePath);
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                key!.SetValue("agentic-eye", $"\"{ExePath}\"");
            }

            Process.Start(new ProcessStartInfo(ExePath, $"--wait-pid {Process.GetCurrentProcess().Id}") { UseShellExecute = false });
        }

        public static bool AutostartEnabled
        {
            get
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue("agentic-eye") != null;
            }
        }
    }
}
