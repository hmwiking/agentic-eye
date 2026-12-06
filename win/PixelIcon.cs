using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace AgenticEye
{
    /// <summary>
    /// Ritar pixel-ögat (16×16) i en given färg. Färgen visar bevakarens och agentens status.
    /// Ögat ligger på en mörk ruta med rundade hörn, så att det syns även i Windows ljusa läge.
    /// </summary>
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
                    Color pixel = Eye[y][x] == '#' ? color : Corner(x, y) ? Color.Transparent : Theme.Background;
                    bitmap.SetPixel(x, y, pixel);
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

        // Rundade hörn: tre pixlar i varje hörn lämnas genomskinliga.
        private static bool Corner(int x, int y)
        {
            int cx = Math.Min(x, 15 - x), cy = Math.Min(y, 15 - y);
            return cx + cy < 2;
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
