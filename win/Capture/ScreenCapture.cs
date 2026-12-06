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
            var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            return bitmap;
        }

        public static byte[] ToPng(Image image)
        {
            using var stream = new MemoryStream();
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }
}
