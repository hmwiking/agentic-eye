using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace AgenticEye
{
    /// <summary>
    /// --diagnose: skriver diag-&lt;dator&gt;-&lt;tid&gt;.json till den delade mappen (eller %TEMP%), så att värden
    /// kan jämföra Windows 10 och 11. Ingenting här är hemligt: version, skärmar och inställningar.
    /// </summary>
    internal static class Diagnostics
    {
        public static string Write(Config config, Dictionary<string, string> hotkeyProblems)
        {
            var monitors = new List<object?>();
            foreach (var screen in Screen.AllScreens)
            {
                uint dpi = 0;
                try
                {
                    var center = new Native.POINT(screen.Bounds.Left + screen.Bounds.Width / 2, screen.Bounds.Top + screen.Bounds.Height / 2);
                    Native.GetDpiForMonitor(Native.MonitorFromPoint(center, 2), 0, out dpi, out _);
                }
                catch (Exception)
                {
                    // shcore saknas före Windows 8.1. Inte relevant på 10/11.
                }

                monitors.Add(new Dictionary<string, object?>
                {
                    ["name"] = screen.DeviceName,
                    ["primary"] = screen.Primary,
                    ["bounds"] = new List<object?> { screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height },
                    ["working_area"] = new List<object?> { screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height },
                    ["dpi"] = (int)dpi,
                    ["scale_percent"] = (int)Math.Round(dpi / 96.0 * 100),
                });
            }

            var hotkeys = new Dictionary<string, object?>();
            foreach (var pair in config.Hotkeys)
            {
                hotkeys[pair.Key] = new Dictionary<string, object?>
                {
                    ["keys"] = pair.Value,
                    ["ok"] = !hotkeyProblems.ContainsKey(pair.Key),
                    ["problem"] = hotkeyProblems.TryGetValue(pair.Key, out string? p) ? p : null,
                };
            }

            int awareness = -1;
            try { awareness = Native.GetAwarenessFromDpiAwarenessContext(Native.GetThreadDpiAwarenessContext()); } catch (Exception) { }

            var report = new Dictionary<string, object?>
            {
                ["created"] = SafePaths.IsoNow(),
                ["app_version"] = typeof(Diagnostics).Assembly.GetName().Version.ToString(3),
                ["exe"] = Install.CurrentExe,
                ["installed_copy"] = Install.IsInstalledCopy,
                ["autostart"] = Install.AutostartEnabled,
                ["os"] = new Dictionary<string, object?>
                {
                    ["name"] = OsInfo.Name,
                    ["version"] = OsInfo.Version,
                    ["build"] = OsInfo.Build,
                    ["windows11"] = OsInfo.IsWindows11,
                },
                ["dotnet_release"] = OsInfo.DotNetRelease,
                ["dotnet_48_or_later"] = OsInfo.DotNetRelease >= 528040,
                ["dpi_awareness"] = awareness switch { 0 => "unaware", 1 => "system", 2 => "per-monitor", _ => "okänd" },
                ["virtual_screen"] = new List<object?> { SystemInformation.VirtualScreen.X, SystemInformation.VirtualScreen.Y, SystemInformation.VirtualScreen.Width, SystemInformation.VirtualScreen.Height },
                ["monitors"] = monitors,
                ["hotkeys"] = hotkeys,
                ["clipboard_history"] = OsInfo.ClipboardHistory,
                ["light_taskbar"] = OsInfo.LightTaskbar,
                ["smart_app_control"] = OsInfo.SmartAppControl switch { 0 => "av", 1 => "på", 2 => "utvärdering", _ => "okänt" },
                ["share"] = new Dictionary<string, object?>
                {
                    ["path"] = config.SharePath,
                    ["problem"] = config.ShareProblem(),
                },
            };

            string folder = config.ShareProblem() == null ? config.SharePath : Path.GetTempPath();
            string name = $"diag-{Sanitize(Environment.MachineName)}-{DateTime.UtcNow:yyyyMMdd'T'HHmmss'Z'}.json";
            string path = Path.Combine(folder, name);
            SafePaths.AtomicWrite(path, Encoding.UTF8.GetBytes(Json.Write(report)));
            return path;
        }

        private static string Sanitize(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in text)
            {
                sb.Append(char.IsLetterOrDigit(c) || c == '-' ? c : '_');
            }

            return sb.ToString();
        }
    }
}
