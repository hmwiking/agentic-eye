using System;
using System.Runtime.InteropServices;
using System.Text;

namespace AgenticEye
{
    internal static class Native
    {
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;
        public const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetThreadDpiAwarenessContext();

        [DllImport("user32.dll")]
        public static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        [DllImport("ntdll.dll")]
        public static extern int RtlGetVersion(ref OSVERSIONINFOEX info);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X, Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct OSVERSIONINFOEX
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion, dwMinorVersion, dwBuildNumber, dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szCSDVersion;
            public ushort wServicePackMajor, wServicePackMinor, wSuiteMask;
            public byte wProductType, wReserved;
        }

        // ---------------------------------------------------------------- fönstergränser

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hwnd);

        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        /// <summary>Det synliga fönstret, utan den osynliga storleksramen som Windows 10/11 lägger runt.</summary>
        public static System.Drawing.Rectangle WindowBounds(IntPtr hwnd)
        {
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, Marshal.SizeOf(typeof(RECT))) != 0)
            {
                GetWindowRect(hwnd, out r);
            }

            return System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        // ---------------------------------------------------------------- tangentbord och urklipp

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        public const uint CF_ENHMETAFILE = 14;
        public const int WM_CLIPBOARDUPDATE = 0x031D;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool OpenClipboard(IntPtr owner);

        [DllImport("user32.dll")]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        public static extern uint EnumClipboardFormats(uint format);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClipboardFormatName(uint format, StringBuilder name, int max);

        [DllImport("user32.dll")]
        public static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetClipboardData(uint format);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GlobalLock(IntPtr handle);

        [DllImport("kernel32.dll")]
        public static extern bool GlobalUnlock(IntPtr handle);

        [DllImport("kernel32.dll")]
        public static extern UIntPtr GlobalSize(IntPtr handle);

        [DllImport("gdi32.dll")]
        public static extern uint GetEnhMetaFileBits(IntPtr metafile, uint size, byte[]? buffer);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2;
        public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

        /// <summary>True om någon av Ctrl, Shift, Alt eller Win är nedtryckt just nu.</summary>
        public static bool ModifiersDown()
        {
            foreach (int vk in new[] { VK_SHIFT, VK_CONTROL, VK_MENU, VK_LWIN, VK_RWIN })
            {
                if ((GetAsyncKeyState(vk) & 0x8000) != 0) return true;
            }

            return false;
        }

        /// <summary>Skickar Ctrl+C till förgrundsfönstret. Returnerar antalet händelser som Windows tog emot.</summary>
        public static uint SendCtrlC()
        {
            INPUT Key(ushort vk, bool up) => new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } },
            };

            var inputs = new[] { Key(VK_CONTROL, false), Key((ushort)'C', false), Key((ushort)'C', true), Key(VK_CONTROL, true) };
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        // ---------------------------------------------------------------- UIPI: kör målfönstret som administratör?

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// true: förgrundsfönstrets process körs som administratör (då blockerar Windows vår Ctrl+C).
        /// false: den gör det inte. null: det gick inte att ta reda på. Gissar aldrig.
        /// </summary>
        public static bool? ForegroundIsElevated()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            IntPtr process = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                if (!OpenProcessToken(process, 0x8 /* TOKEN_QUERY */, out IntPtr token)) return null;
                try
                {
                    return GetTokenInformation(token, 20 /* TokenElevation */, out int elevated, sizeof(int), out _)
                        ? elevated != 0
                        : (bool?)null;
                }
                finally
                {
                    CloseHandle(token);
                }
            }
            finally
            {
                CloseHandle(process);
            }
        }

        // ---------------------------------------------------------------- mörka rullister

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

        /// <summary>Mörka rullister och listor (Windows 10 1809 och senare). Bästa försök: fel ignoreras.</summary>
        public static void DarkControl(IntPtr hwnd)
        {
            try
            {
                SetWindowTheme(hwnd, "DarkMode_Explorer", null);
            }
            catch (Exception)
            {
            }
        }

        // ---------------------------------------------------------------- titelraden

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19, DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_BORDER_COLOR = 34, DWMWA_CAPTION_COLOR = 35, DWMWA_TEXT_COLOR = 36;

        private static int ColorRef(System.Drawing.Color c) => c.R | (c.G << 8) | (c.B << 16);

        /// <summary>
        /// Mörk titelrad (Windows 10 1809 och senare, attribut 20 eller äldre 19). På Windows 11 även
        /// titelradens, textens och ramens färg i temat. Bästa försök: fel ignoreras.
        /// </summary>
        public static void ThemeTitleBar(IntPtr hwnd)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
                }

                if (OsInfo.IsWindows11)
                {
                    int caption = ColorRef(Theme.Background), text = ColorRef(Theme.Bright), border = ColorRef(Theme.Mid);
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
                    DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref text, sizeof(int));
                    DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
                }
            }
            catch (Exception)
            {
                // dwmapi saknas eller attributet stöds inte: vanlig titelrad.
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);

        public static string ClassName(IntPtr hwnd)
        {
            var sb = new StringBuilder(256);
            GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Titel och processnamn för förgrundsfönstret. Bara data: hamnar i manifestets source.</summary>
        public static (string title, string process) ForegroundInfo() => WindowInfo(GetForegroundWindow());

        public static (string title, string process) WindowInfo(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return ("", "");
            }

            var text = new StringBuilder(512);
            GetWindowText(hwnd, text, text.Capacity);
            string process = "";
            try
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                process = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName + ".exe";
            }
            catch (Exception)
            {
                // Processen kan ha hunnit avslutas, eller köras som en annan användare.
            }

            return (text.ToString(), process);
        }
    }
}
