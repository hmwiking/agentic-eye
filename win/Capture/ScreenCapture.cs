using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace AgenticEye.Capture
{
    /// <summary>
    /// Skärmdumpar i fysiska pixlar. Manifestet (PerMonitorV2) gör att alla koordinater redan är
    /// fysiska, så CopyFromScreen blir exakt även när skärmarna har olika skalning.
    /// </summary>
    internal static class ScreenCapture
    {
        /// <summary>Hela det virtuella skrivbordet, alla skärmar.</summary>
        public static Bitmap FullDesktop(out Rectangle bounds)
        {
            bounds = SystemInformation.VirtualScreen;
            return Area(bounds);
        }

        /// <summary>Ett område i skärmkoordinater.</summary>
        public static Bitmap Area(Rectangle bounds)
        {
            var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            return bitmap;
        }

        /// <summary>
        /// Ett fönster så som det syns på skärmen (DWM-gränserna, utan den osynliga ramen). Det som
        /// ligger ovanpå fönstret kommer med: det är det användaren ser.
        /// </summary>
        public static Bitmap Window(IntPtr hwnd, out Rectangle bounds)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
            {
                throw new InvalidOperationException("inget synligt fönster att fånga");
            }

            bounds = Rectangle.Intersect(Native.WindowBounds(hwnd), SystemInformation.VirtualScreen);
            if (bounds.Width < 2 || bounds.Height < 2)
            {
                throw new InvalidOperationException("fönstret syns inte på skärmen");
            }

            return Area(bounds);
        }

        public static Bitmap Crop(Bitmap source, Rectangle area)
        {
            var result = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.DrawImage(source, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel);
            }

            return result;
        }

        public static byte[] ToPng(Image image)
        {
            using var stream = new MemoryStream();
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }
}
