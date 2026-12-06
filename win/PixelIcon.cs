using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace AgenticEye
{
    /// <summary>Ritar pixel-ögat (16×16) i en given färg. Färgen visar bevakarens och agentens status.</summary>
    internal static class PixelIcon
    {
        private static readonly string[] Eye =
        {
            "................",
            "................",
            "................",
            ".....######.....",
            "...##......##...",
            "..#....##....#..",
            ".#....####....#.",
            "#....##..##....#",
            "#....##..##....#",
            ".#....####....#.",
            "..#....##....#..",
            "...##......##...",
            ".....######.....",
            "................",
            "................",
            "................",
        };

        public static Icon Create(Color color)
        {
            using var bitmap = new Bitmap(16, 16);
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    bitmap.SetPixel(x, y, Eye[y][x] == '#' ? color : Color.Transparent);
                }
            }

            IntPtr handle = bitmap.GetHicon();
            try
            {
                return (Icon)Icon.FromHandle(handle).Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
