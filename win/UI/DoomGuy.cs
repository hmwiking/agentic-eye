using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AgenticEye.UI
{
    /// <summary>
    /// Ansiktet i Om-rutan: rutorna ur doomguy.png (inbäddad resurs) och vilken ruta som visas.
    /// Cyan i arket är genomskinligt. Ritas alltid med heltalsskala och närmaste granne, så att
    /// pixlarna förblir skarpa.
    /// </summary>
    internal sealed class DoomGuy : IDisposable
    {
        /// <summary>Hälsonivåer: 0 är frisk, 4 svårt skadad. Ett klick till efter 4 är döden.</summary>
        public const int Levels = 5;

        /// <summary>Rutan som ansiktet ritas i, i arkets pixlar: plats för de bredaste rutorna.</summary>
        public const int BoxWidth = 32, BoxHeight = 32;

        private static readonly Rectangle[] Glance =
        {
            // Rad för hälsonivå, kolumn för blicken: åt höger, rakt fram, åt vänster (sett av betraktaren).
            new Rectangle(14, 13, 24, 29), new Rectangle(40, 13, 24, 29), new Rectangle(66, 13, 24, 29),
            new Rectangle(14, 44, 24, 29), new Rectangle(40, 44, 24, 29), new Rectangle(66, 44, 24, 29),
            new Rectangle(14, 75, 24, 30), new Rectangle(40, 75, 24, 30), new Rectangle(66, 75, 24, 30),
            new Rectangle(14, 107, 24, 31), new Rectangle(40, 107, 24, 31), new Rectangle(66, 107, 24, 31),
            new Rectangle(14, 140, 24, 31), new Rectangle(40, 140, 24, 31), new Rectangle(66, 140, 24, 31),
        };

        // En ruta per hälsonivå.
        private static readonly Rectangle[] Rampage = Row(173, 30, 24, 14, 40, 66, 92, 118);
        private static readonly Rectangle[] Ouch = Row(270, 31, 24, 14, 40, 66, 92, 118);
        private static readonly Rectangle[] Grin = Row(303, 30, 24, 14, 40, 66, 92, 118);
        private static readonly Rectangle[] TurnLeft =
        {
            new Rectangle(14, 205, 26, 30), new Rectangle(42, 205, 26, 30), new Rectangle(70, 205, 27, 30),
            new Rectangle(99, 205, 29, 31), new Rectangle(130, 205, 30, 31),
        };
        private static readonly Rectangle[] TurnRight =
        {
            new Rectangle(14, 238, 26, 30), new Rectangle(42, 238, 26, 30), new Rectangle(70, 238, 27, 30),
            new Rectangle(99, 238, 28, 30), new Rectangle(129, 238, 28, 30),
        };
        private static readonly Rectangle Dead = new Rectangle(14, 335, 24, 31);
        private static readonly Rectangle God = new Rectangle(40, 335, 24, 29);

        private static Rectangle[] Row(int y, int height, int width, params int[] xs)
        {
            var row = new Rectangle[xs.Length];
            for (int i = 0; i < xs.Length; i++) row[i] = new Rectangle(xs[i], y, width, height);
            return row;
        }

        private readonly Bitmap? sheet;
        private readonly Random random = new Random();
        private DateTime ouchUntil, grinUntil, nextHeal, nextGlance;
        private int glance = 1;

        /// <summary>0–4 är hälsonivåer, 5 är död.</summary>
        public int Damage { get; private set; }

        public bool IsDead => Damage >= Levels;

        public bool GodMode { get; set; }

        /// <summary>Håller musknappen nere över ansiktet.</summary>
        public bool Holding { get; set; }

        public DateTime HoldStarted { get; set; }

        /// <summary>Var muspekaren är, sett från ansiktet: −2 långt åt vänster till 2 långt åt höger, null om stilla.</summary>
        public int? Look { get; set; }

        public bool Loaded => sheet != null;

        public DoomGuy()
        {
            using var stream = typeof(DoomGuy).Assembly.GetManifestResourceStream("doomguy.png");
            if (stream == null) return;
            using var raw = new Bitmap(stream);
            sheet = new Bitmap(raw.Width, raw.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(sheet)) g.DrawImageUnscaled(raw, 0, 0);
            sheet.MakeTransparent(Color.FromArgb(0, 255, 255));
        }

        /// <summary>Hälsan i procent, som i statusraden.</summary>
        public int Health => IsDead ? 0 : 100 - Damage * 20;

        public void Greet(DateTime now) => grinUntil = now.AddMilliseconds(1600);

        /// <summary>Ett klick på ansiktet. Ger true om något ändrades.</summary>
        public bool Hit(DateTime now)
        {
            if (IsDead) return false;
            ouchUntil = now.AddMilliseconds(450);
            if (!GodMode) Damage++;
            nextHeal = now.AddSeconds(6);
            return true;
        }

        /// <summary>Läker ett steg i taget när ingen slår på honom, också från döden.</summary>
        public bool Tick(DateTime now)
        {
            if (Damage > 0 && now >= nextHeal)
            {
                Damage--;
                nextHeal = now.AddSeconds(IsDead ? 8 : 4);
                if (Damage == 0) Greet(now);
                return true;
            }
            if (Look == null && now >= nextGlance)
            {
                // Står musen stilla tittar han sig omkring, som i spelet.
                glance = random.Next(3);
                nextGlance = now.AddMilliseconds(500 + random.Next(1200));
                return true;
            }
            return false;
        }

        public Rectangle Frame(DateTime now)
        {
            if (IsDead) return Dead;
            if (GodMode) return God;
            int level = Math.Min(Damage, Levels - 1);
            if (now < ouchUntil) return Ouch[level];
            if (Holding && (now - HoldStarted).TotalMilliseconds > 350) return Rampage[level];
            if (now < grinUntil) return Grin[level];
            return Look switch
            {
                -2 => TurnLeft[level],
                -1 => Glance[level * 3 + 2],
                0 => Glance[level * 3 + 1],
                1 => Glance[level * 3],
                2 => TurnRight[level],
                _ => Glance[level * 3 + glance],
            };
        }

        /// <summary>Ritar rutan nederst och centrerat i box, med heltalsskala.</summary>
        public void Draw(Graphics g, Rectangle box, int scale, DateTime now)
        {
            if (sheet == null) return;
            var src = Frame(now);
            int w = src.Width * scale, h = src.Height * scale;
            var dest = new Rectangle(box.Left + (box.Width - w) / 2, box.Bottom - h, w, h);
            var mode = g.InterpolationMode;
            var offset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(sheet, dest, src, GraphicsUnit.Pixel);
            g.InterpolationMode = mode;
            g.PixelOffsetMode = offset;
        }

        public void Dispose() => sheet?.Dispose();
    }
}
