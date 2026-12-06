using Microsoft.Win32;

namespace AgenticEye
{
    /// <summary>Windows-version och några inställningar som påverkar appen. Allt är bästa försök.</summary>
    internal static class OsInfo
    {
        public static int Build { get; }
        public static string Version { get; }
        public static bool IsWindows11 => Build >= 22000;

        static OsInfo()
        {
            var info = new Native.OSVERSIONINFOEX();
            info.dwOSVersionInfoSize = System.Runtime.InteropServices.Marshal.SizeOf(info);
            if (Native.RtlGetVersion(ref info) == 0)
            {
                Build = info.dwBuildNumber;
                Version = $"{info.dwMajorVersion}.{info.dwMinorVersion}.{info.dwBuildNumber}";
            }
            else
            {
                Version = System.Environment.OSVersion.Version.ToString();
            }
        }

        public static string Name => IsWindows11 ? "Windows 11" : Build >= 10240 ? "Windows 10" : "Windows (äldre än 10)";

        /// <summary>Release-nyckeln för .NET Framework 4.x. 528040 eller högre är 4.8.</summary>
        public static int DotNetRelease => ReadInt(Registry.LocalMachine, @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release");

        public static bool ClipboardHistory => ReadInt(Registry.CurrentUser, @"Software\Microsoft\Clipboard", "EnableClipboardHistory") == 1;

        public static bool LightTaskbar => ReadInt(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme") == 1;

        /// <summary>Smart App Control (bara Windows 11): 0 av, 1 på, 2 utvärdering, -1 okänt.</summary>
        public static int SmartAppControl => ReadInt(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState");

        private static int ReadInt(RegistryKey root, string path, string name)
        {
            try
            {
                using var key = root.OpenSubKey(path);
                return key?.GetValue(name) is int value ? value : -1;
            }
            catch (System.Exception)
            {
                return -1;
            }
        }
    }
}
