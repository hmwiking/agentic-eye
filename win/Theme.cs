using System.Drawing;

namespace AgenticEye
{
    /// <summary>Grön fosfor: samma palett som host/agentic_eye/style.py.</summary>
    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(0x05, 0x0A, 0x05);
        public static readonly Color Bright = Color.FromArgb(0x00, 0xFF, 0x00);   // 256-färg 46
        public static readonly Color Main = Color.FromArgb(0x00, 0xD7, 0x00);     // 40
        public static readonly Color Mid = Color.FromArgb(0x00, 0xAF, 0x00);      // 34
        public static readonly Color Dim = Color.FromArgb(0x00, 0x87, 0x00);      // 28
        public static readonly Color Dark = Color.FromArgb(0x00, 0x5F, 0x00);     // 22
        public static readonly Color Pale = Color.FromArgb(0xAF, 0xFF, 0xAF);     // 157
        public static readonly Color Amber = Color.FromArgb(0xFF, 0xAF, 0x00);    // 214
        public static readonly Color Red = Color.FromArgb(0xFF, 0x00, 0x00);      // 196
        public static readonly Color Offline = Color.FromArgb(0x60, 0x66, 0x60);

        public const string FontFamily = "Consolas";
    }
}
