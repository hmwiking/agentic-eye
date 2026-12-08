using System;
using System.Collections.Generic;
using System.Drawing;

namespace AgenticEye.UI
{
    /// <summary>
    /// Ögat i Om-rutan: ett pixelöga som ritas i koden, 32×24 pixlar i heltalsskala. Pupillen följer
    /// pekaren, ögat blinkar, kniper ihop av klick och blir blodsprängt. Efter fem klick sluter det sig
    /// och läker. I gudläget lyser det i bärnsten. Som Horus-öga (Wedjat) är ögat mindre och får
    /// ögonbryn, kajalstreck, droppe och spiral. Rodnar det tittar det bort från pekaren.
    /// </summary>
    /// <summary>En min som ögat har en stund, efter ett ord i Om-rutan.</summary>
    internal enum EyeMood { None, Blush, Roll, Flame, Squint, Doze }

    internal sealed class PixelEye
    {
        public const int Width = 32, Height = 24;

        /// <summary>Klick som ögat tål. Ett till och det sluter sig.</summary>
        public const int Levels = 5;

        /// <summary>Själva ögat: vänster och höger kant (pixlar, höger exklusiv), mitten i höjdled och locken.</summary>
        private readonly struct Shape
        {
            public readonly double Left, Right, CenterY, UpperLid, LowerLid, ReachX, ReachY, Scale;

            public Shape(double left, double right, double centerY, double upperLid, double lowerLid, double reachX, double reachY, double scale)
            {
                Left = left; Right = right; CenterY = centerY; UpperLid = upperLid; LowerLid = lowerLid;
                ReachX = reachX; ReachY = reachY; Scale = scale;
            }

            public double Middle => (Left + Right) / 2;

            /// <summary>En punkt i det vanliga ögats koordinater, flyttad till den här formen.</summary>
            public Point Map(Point p) => new Point(
                (int)Math.Round(Left + p.X * (Right - Left) / Width),
                (int)Math.Round(CenterY + (p.Y - 12) * Scale));
        }

        private static readonly Shape Plain = new Shape(0, Width, 12, 9, 7, 6, 2.5, 1);
        private static readonly Shape Horus = new Shape(2, 26, 10, 7, 5, 4, 1.5, 0.8);

        // Horus-ögats markeringar, i pixlar. Ögonbrynet räknas fram, resten är handritat.
        private static readonly Point[] Kohl =
        {
            new Point(26, 9), new Point(27, 9), new Point(28, 9), new Point(29, 9), new Point(30, 9), new Point(31, 9),
            new Point(26, 10), new Point(27, 10), new Point(28, 10), new Point(29, 10), new Point(30, 10), new Point(31, 10),
            new Point(31, 11),
        };

        private static readonly Point[] Tear =
        {
            new Point(10, 16), new Point(11, 16), new Point(10, 17), new Point(11, 17), new Point(10, 18), new Point(11, 18),
            new Point(10, 19), new Point(11, 19), new Point(10, 20), new Point(11, 20), new Point(10, 21), new Point(11, 21),
            new Point(10, 22), new Point(10, 23),
        };

        private static readonly Point[] Spiral =
        {
            new Point(15, 16), new Point(16, 17), new Point(17, 17), new Point(18, 18), new Point(19, 18), new Point(20, 19),
            new Point(21, 19), new Point(22, 20), new Point(23, 20), new Point(24, 21), new Point(25, 21), new Point(26, 21),
            new Point(27, 20), new Point(28, 19), new Point(28, 18), new Point(27, 17), new Point(26, 17), new Point(25, 18),
        };

        private static readonly Color Blush = Color.FromArgb(0xFF, 0x5F, 0x87);
        private static readonly Color Fire = Color.FromArgb(0xFF, 0x5F, 0x00);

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

        /// <summary>Ritas som Horus-öga: belöningen för att ha sagt namnet.</summary>
        public bool Wedjat { get; set; }

        private EyeMood mood;
        private DateTime moodStart, moodUntil;
        /// <summary>Minen just nu (None när tiden har gått ut) och hur länge den har pågått.</summary>
        private EyeMood feeling;
        private double feltMs;
        private bool blushing => feeling == EyeMood.Blush;

        /// <summary>Ögat får en min i så här många sekunder. None tar bort den.</summary>
        public void Feel(EyeMood next, double seconds)
        {
            mood = next;
            moodStart = DateTime.Now;
            moodUntil = moodStart.AddSeconds(seconds);
        }

        private void Sense(DateTime now)
        {
            feeling = now < moodUntil ? mood : EyeMood.None;
            feltMs = (now - moodStart).TotalMilliseconds;
        }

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
            Sense(now);
            var (ox, oy) = Pupil();
            string next = $"{ox},{oy},{(int)(Closed(now) * 24)},{Damage},{GodMode},{Wedjat},{feeling},{Glaring(now)},{Tint.ToArgb()}";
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
            if (feeling == EyeMood.Squint) closed = Math.Max(closed, 0.5);
            // Somnar sakta och slår upp ögat igen: det sov inte, det vilade locket.
            if (feeling == EyeMood.Doze && feltMs < 3000) closed = Math.Max(closed, Math.Min(feltMs / 3000, 0.95));
            return closed;
        }

        private Shape Current => Wedjat ? Horus : Plain;

        /// <summary>Pupillens förskjutning i ögats pixlar: upp till 6 åt sidorna och 2 uppåt och nedåt.</summary>
        private (int, int) Pupil()
        {
            var shape = Current;
            // Ett rodnande öga tittar bort, ner och åt andra hållet.
            if (blushing)
            {
                int away = Toward is Point p && p.X > 0 ? -1 : 1;
                return ((int)(away * shape.ReachX), (int)Math.Round(shape.ReachY));
            }
            // Himlar med ögat: från vänster upp till toppen, stannar där en stund och går ner till höger.
            if (feeling == EyeMood.Roll)
            {
                double phase = feltMs < 500 ? feltMs / 1000 : feltMs < 2500 ? 0.5 : Math.Min(0.5 + (feltMs - 2500) / 1000, 1);
                double angle = Math.PI * (1 - phase);
                return ((int)Math.Round(Math.Cos(angle) * shape.ReachX), (int)Math.Round(-Math.Sin(angle) * (shape.ReachY + 1.5)));
            }
            if (Toward is not Point t)
            {
                var (wx, wy) = wander;
                return ((int)Math.Round(wx * shape.ReachX / 6), (int)Math.Round(wy * shape.ReachY / 2.5));
            }
            double distance = Math.Sqrt((double)t.X * t.X + (double)t.Y * t.Y);
            if (distance < 1) return (0, 0);
            double reach = Math.Min(1, distance / 350);
            return ((int)Math.Round(t.X / distance * reach * shape.ReachX), (int)Math.Round(t.Y / distance * reach * shape.ReachY));
        }

        /// <summary>Pixlarna, rad för rad. Color.Empty är genomskinligt.</summary>
        public Color[,] Render(DateTime now)
        {
            Sense(now);
            var pixels = new Color[Width, Height];
            var shape = Current;
            double closed = Closed(now);
            bool glare = Glaring(now);
            bool tinted = !Tint.IsEmpty && !GodMode;
            bool flame = feeling == EyeMood.Flame;
            Color outline = flame ? Fire : GodMode ? Theme.Amber : tinted ? Tint : IsClosed ? Theme.Dim : Theme.Main;

            // Ögonlocken som två bågar: det övre sjunker ner mot det nedre när ögat sluts.
            int from = (int)shape.Left, to = (int)shape.Right;
            var top = new int[Width];
            var bottom = new int[Width];
            double half = (shape.Right - shape.Left) / 2;
            for (int x = from; x < to; x++)
            {
                double u = (x + 0.5 - shape.Middle) / half;
                double k = Math.Max(1 - u * u, 0);
                double lower = shape.CenterY + shape.LowerLid * k;
                double upper = shape.CenterY - shape.UpperLid * k;
                upper += (lower - upper) * closed;
                top[x] = (int)Math.Floor(upper);
                bottom[x] = (int)Math.Floor(lower);
            }

            var inside = new bool[Width, Height];
            for (int x = from; x < to; x++)
            {
                int prevTop = top[Math.Max(x - 1, from)], nextTop = top[Math.Min(x + 1, to - 1)];
                int prevBottom = bottom[Math.Max(x - 1, from)], nextBottom = bottom[Math.Min(x + 1, to - 1)];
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
                var p = shape.Map(Veins[i]);
                if (p.X >= 0 && p.X < Width && p.Y >= 0 && p.Y < Height && inside[p.X, p.Y]) pixels[p.X, p.Y] = Vein;
            }

            // Iris och pupill, bara där ögat är öppet.
            var (ox, oy) = Pupil();
            double cx = shape.Middle + ox, cy = shape.CenterY + 0.5 + oy;
            Color ring = blushing ? Blush : flame ? Theme.Red : GodMode ? Theme.Amber : glare ? Theme.Red : tinted ? Tint : Theme.Bright;
            Color iris = flame ? Fire : GodMode ? AmberDim : glare ? Color.FromArgb(0x60, 0x00, 0x00)
                : tinted ? Color.FromArgb(Tint.R / 2, Tint.G / 2, Tint.B / 2) : Theme.Dim;
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    if (!inside[x, y]) continue;
                    double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    // I lågorna blir pupillen en smal springa.
                    if (flame ? Math.Abs(dx) < 0.9 && Math.Abs(dy) < 4.2 * shape.Scale : d <= (glare ? 1.6 : 2.4) * shape.Scale) pixels[x, y] = Color.Black;
                    else if (d <= 4.2 * shape.Scale) pixels[x, y] = iris;
                    else if (d <= 5.4 * shape.Scale) pixels[x, y] = ring;
                }
            }
            int hx = (int)Math.Floor(cx - 2), hy = (int)Math.Floor(cy - 2);
            if (hx >= 0 && hx < Width && hy >= 0 && hy < Height && inside[hx, hy] && !flame)
            {
                pixels[hx, hy] = GodMode ? AmberPale : Theme.Pale;
            }

            // Slutet öga: fransar under locket.
            if (closed >= 1)
            {
                foreach (int lash in new[] { 9, 13, 18, 22 })
                {
                    int x = shape.Map(new Point(lash, 12)).X;
                    Set(pixels, x + (x < shape.Middle ? -1 : 1), bottom[x] + 1, outline);
                }
            }

            if (Wedjat) DrawMarkings(pixels, outline);

            // Rodnad: kinder under ögat.
            if (blushing)
            {
                // Horus-ögats kinder går mellan droppen och spiralen.
                int cheek = Wedjat ? 16 : 21;
                int[] xs = Wedjat ? new[] { 3, 4, 5, 6, 7, 19, 20, 21, 22, 23 } : new[] { 3, 4, 5, 6, 25, 26, 27, 28 };
                foreach (int x in xs)
                {
                    Set(pixels, x, cheek, Blush);
                    if (x != xs[0] && x != xs[xs.Length - 1]) Set(pixels, x, cheek + 1, Blush);
                }
            }
            return pixels;
        }

        /// <summary>Horus-ögats ögonbryn, kajalstreck, droppe och spiral, i konturens färg.</summary>
        private static void DrawMarkings(Color[,] pixels, Color color)
        {
            // Ögonbrynet: en tjock båge över ögat som löper ut förbi ögonvrån.
            for (int x = 2; x <= 30; x++)
            {
                double u = (x + 0.5 - 14) / 12;
                int y = (int)Math.Floor(2 * u * u);
                Set(pixels, x, y, color);
                if (x <= 28) Set(pixels, x, y + 1, color);
            }
            foreach (var p in Kohl) Set(pixels, p.X, p.Y, color);
            foreach (var p in Tear) Set(pixels, p.X, p.Y, color);
            foreach (var p in Spiral) Set(pixels, p.X, p.Y, color);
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
