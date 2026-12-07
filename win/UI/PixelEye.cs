using System;
using System.Collections.Generic;
using System.Drawing;

namespace AgenticEye.UI
{
    /// <summary>
    /// Ögat i Om-rutan: ett pixelöga som ritas i koden, 32×24 pixlar i heltalsskala. Pupillen följer
    /// pekaren, ögat blinkar, kniper ihop av klick och blir blodsprängt. Efter fem klick sluter det sig
    /// och läker. I gudläget lyser det i bärnsten.
    /// </summary>
    internal sealed class PixelEye
    {
        public const int Width = 32, Height = 24;

        /// <summary>Klick som ögat tål. Ett till och det sluter sig.</summary>
        public const int Levels = 5;

        private const double CenterY = 12, UpperLid = 9, LowerLid = 7;

        private static readonly Color Sclera = Color.FromArgb(0x0C, 0x1C, 0x0C);
        private static readonly Color Vein = Color.FromArgb(0xC0, 0x10, 0x10);
        private static readonly Color AmberDim = Color.FromArgb(0x80, 0x58, 0x00);
        private static readonly Color AmberPale = Color.FromArgb(0xFF, 0xE0, 0xA0);

        // Blodkärl från ögonvrårna in mot iris, i den ordning de syns när irritationen stiger.
        private static readonly Point[] Veins =
        {
            new Point(4, 12), new Point(27, 12), new Point(5, 11), new Point(26, 13),
            new Point(6, 11), new Point(25, 13), new Point(6, 13), new Point(25, 11),
            new Point(7, 10), new Point(24, 14), new Point(7, 14), new Point(24, 10),
            new Point(8, 9), new Point(23, 15), new Point(8, 15), new Point(23, 9),
            new Point(9, 9), new Point(22, 15), new Point(9, 16), new Point(22, 8),
        };

        private readonly Random random = new Random();
        private DateTime winceUntil, nextHeal, nextBlink, blinkStart, nextWander;
        private (int, int) wander;
        private string key = "";

        /// <summary>0 är lugnt, Levels betyder att ögat har slutit sig.</summary>
        public int Damage { get; private set; }

        public bool IsClosed => Damage >= Levels;

        public bool GodMode { get; set; }

        /// <summary>Håller musknappen nere över ögat.</summary>
        public bool Holding { get; set; }

        public DateTime HoldStarted { get; set; }

        /// <summary>Riktningen till pekaren i skärmpixlar från ögats mitt, null om musen stått still en stund.</summary>
        public Point? Toward { get; set; }

        /// <summary>Färgen på kontur och iris, till exempel statusens färg. Tom: grön fosfor.</summary>
        public Color Tint { get; set; } = Color.Empty;

        /// <summary>Hur slutet ögat är i vila, 0–1: ett sömnigt öga när ingen lyssnar.</summary>
        public double Drowsy { get; set; }

        /// <summary>Tålamodet i procent.</summary>
        public int Patience => 100 - Damage * 100 / Levels;

        public PixelEye()
        {
            nextBlink = DateTime.Now.AddSeconds(1.5);
        }

        /// <summary>Ett klick på ögat. Ger true om något ändrades.</summary>
        public bool Poke(DateTime now)
        {
            if (IsClosed) return false;
            winceUntil = now.AddMilliseconds(350);
            if (!GodMode) Damage++;
            nextHeal = now.AddSeconds(6);
            return true;
        }

        /// <summary>Läker, blinkar och vandrar med blicken. Ger true om ögat ser annorlunda ut än förra gången.</summary>
        public bool Tick(DateTime now)
        {
            if (Damage > 0 && now >= nextHeal)
            {
                Damage--;
                nextHeal = now.AddSeconds(Damage == Levels - 1 ? 8 : 4);
            }
            if (now >= nextBlink)
            {
                blinkStart = now;
                nextBlink = now.AddMilliseconds(2500 + random.Next(4000));
            }
            if (Toward == null && now >= nextWander)
            {
                wander = (random.Next(-6, 7), random.Next(-2, 3));
                nextWander = now.AddMilliseconds(700 + random.Next(1500));
            }
            var (ox, oy) = Pupil();
            string next = $"{ox},{oy},{(int)(Closed(now) * 24)},{Damage},{GodMode},{Glaring(now)},{Tint.ToArgb()}";
            if (next == key) return false;
            key = next;
            return true;
        }

        private bool Glaring(DateTime now) => Holding && (now - HoldStarted).TotalMilliseconds > 350;

        /// <summary>Hur slutet ögat är: 0 öppet, 1 stängt.</summary>
        private double Closed(DateTime now)
        {
            if (IsClosed) return 1;
            double closed = Math.Max(Damage * 0.07, Drowsy);
            if (now < winceUntil) closed = Math.Max(closed, 0.65);
            if (Glaring(now)) closed = Math.Max(closed, 0.5);
            double blink = (now - blinkStart).TotalMilliseconds;
            if (blink < 180) closed = Math.Max(closed, 1 - Math.Abs(blink - 90) / 90);
            return closed;
        }

        /// <summary>Pupillens förskjutning i ögats pixlar: upp till 6 åt sidorna och 2 uppåt och nedåt.</summary>
        private (int, int) Pupil()
        {
            if (Toward is not Point t) return wander;
            double distance = Math.Sqrt((double)t.X * t.X + (double)t.Y * t.Y);
            if (distance < 1) return (0, 0);
            double reach = Math.Min(1, distance / 350);
            return ((int)Math.Round(t.X / distance * reach * 6), (int)Math.Round(t.Y / distance * reach * 2.5));
        }

        /// <summary>Pixlarna, rad för rad. Color.Empty är genomskinligt.</summary>
        public Color[,] Render(DateTime now)
        {
            var pixels = new Color[Width, Height];
            double closed = Closed(now);
            bool glare = Glaring(now);
            bool tinted = !Tint.IsEmpty && !GodMode;
            Color outline = GodMode ? Theme.Amber : tinted ? Tint : IsClosed ? Theme.Dim : Theme.Main;

            // Ögonlocken som två bågar: det övre sjunker ner mot det nedre när ögat sluts.
            var top = new int[Width];
            var bottom = new int[Width];
            for (int x = 0; x < Width; x++)
            {
                double u = (x + 0.5 - Width / 2.0) / (Width / 2.0);
                double k = Math.Max(1 - u * u, 0);
                double lower = CenterY + LowerLid * k;
                double upper = CenterY - UpperLid * k;
                upper += (lower - upper) * closed;
                top[x] = (int)Math.Floor(upper);
                bottom[x] = (int)Math.Floor(lower);
            }

            var inside = new bool[Width, Height];
            for (int x = 0; x < Width; x++)
            {
                int prevTop = top[Math.Max(x - 1, 0)], nextTop = top[Math.Min(x + 1, Width - 1)];
                int prevBottom = bottom[Math.Max(x - 1, 0)], nextBottom = bottom[Math.Min(x + 1, Width - 1)];
                // Trappsteg mellan kolumnerna, så att bågen blir sammanhängande.
                int topEnd = Math.Max(top[x], Math.Max(prevTop, nextTop) - 1);
                int bottomStart = Math.Min(bottom[x], Math.Min(prevBottom, nextBottom) + 1);
                for (int y = top[x]; y <= topEnd; y++) Set(pixels, x, y, outline);
                for (int y = bottomStart; y <= bottom[x]; y++) Set(pixels, x, y, outline);
                for (int y = topEnd + 1; y < bottomStart; y++)
                {
                    if (y < 0 || y >= Height) continue;
                    inside[x, y] = true;
                    pixels[x, y] = Sclera;
                }
            }

            // Blodkärlen, fler ju mer irriterat ögat är.
            int veins = Math.Min(Damage * 4, Veins.Length);
            for (int i = 0; i < veins; i++)
            {
                var p = Veins[i];
                if (inside[p.X, p.Y]) pixels[p.X, p.Y] = Vein;
            }

            // Iris och pupill, bara där ögat är öppet.
            var (ox, oy) = Pupil();
            double cx = Width / 2.0 + ox, cy = CenterY + 0.5 + oy;
            Color ring = GodMode ? Theme.Amber : glare ? Theme.Red : tinted ? Tint : Theme.Bright;
            Color iris = GodMode ? AmberDim : glare ? Color.FromArgb(0x60, 0x00, 0x00)
                : tinted ? Color.FromArgb(Tint.R / 2, Tint.G / 2, Tint.B / 2) : Theme.Dim;
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    if (!inside[x, y]) continue;
                    double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (d <= (glare ? 1.6 : 2.4)) pixels[x, y] = Color.Black;
                    else if (d <= 4.2) pixels[x, y] = iris;
                    else if (d <= 5.4) pixels[x, y] = ring;
                }
            }
            int hx = (int)Math.Floor(cx - 2), hy = (int)Math.Floor(cy - 2);
            if (hx >= 0 && hx < Width && hy >= 0 && hy < Height && inside[hx, hy])
            {
                pixels[hx, hy] = GodMode ? AmberPale : Theme.Pale;
            }

            // Slutet öga: fransar under locket.
            if (closed >= 1)
            {
                foreach (int x in new[] { 9, 13, 18, 22 })
                {
                    Set(pixels, x + (x < 16 ? -1 : 1), bottom[x] + 1, outline);
                }
            }
            return pixels;
        }

        private static void Set(Color[,] pixels, int x, int y, Color color)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height) pixels[x, y] = color;
        }

        /// <summary>Ritar ögat i box med heltalsskala, en fylld kvadrat per pixel: inga suddiga kanter.</summary>
        public void Draw(Graphics g, Rectangle box, int scale, DateTime now)
        {
            var pixels = Render(now);
            int left = box.Left + (box.Width - Width * scale) / 2;
            int topEdge = box.Top + (box.Height - Height * scale) / 2;
            var brushes = new Dictionary<Color, SolidBrush>();
            try
            {
                for (int x = 0; x < Width; x++)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        var color = pixels[x, y];
                        if (color.IsEmpty) continue;
                        if (!brushes.TryGetValue(color, out var brush)) brushes[color] = brush = new SolidBrush(color);
                        g.FillRectangle(brush, left + x * scale, topEdge + y * scale, scale, scale);
                    }
                }
            }
            finally
            {
                foreach (var brush in brushes.Values) brush.Dispose();
            }
        }
    }
}
