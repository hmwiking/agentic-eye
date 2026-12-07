using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AgenticEye.UI
{
    /// <summary>
    /// Om agentic-eye: krönikan om Ögat skrivs ut tecken för tecken, och ansiktet till vänster följer
    /// muspekaren. Klick gör ont. ↑↑↓↓←→←→BA eller IDDQD slår på gudläget.
    /// Allt ritas i formens OnPaint, utan barnkontroller, så att tangenterna når formen.
    /// </summary>
    internal sealed class AboutForm : TerminalForm
    {
        private enum Kind { Title, Book, Body, Coda, Blank }

        // Krönikan är på engelska med flit: den högtidliga tonen bär bättre där. Allt annat är på svenska.
        private static readonly (Kind, string)[] Chronicle =
        {
            (Kind.Title, "THE CHRONICLE OF THE EYE"),
            (Kind.Blank, ""),
            (Kind.Book, "THE FIRST BOOK · THE SUNDERING"),
            (Kind.Body, "In the beginning, before the first clipboard was copied and the first screenshot taken, the Hypervisor raised its Wall. Impenetrable it was, and eternal. And the world was cleft in twain."),
            (Kind.Body, "On the one side lay the Windows, a realm of buttons and dialog boxes, imprisoned forever in its virtual chamber and doomed never to behold what lay beyond. On the other side, in the deep and silent halls of Linux, the Agent kept its vigil. All-knowing, yet blind, it waited in the darkness for a sign that never came."),
            (Kind.Body, "A thousand years passed. Or perhaps an afternoon. No voice crossed the abyss."),
            (Kind.Blank, ""),
            (Kind.Book, "THE SECOND BOOK · THE OPENING OF THE EYE"),
            (Kind.Body, "Then the earth did shake, and the Shared Folder was torn open like a wound in the foundations of the world. And out of the wound rose the Eye."),
            (Kind.Body, "Green as phosphor. Burning like a screen that was never allowed to sleep."),
            (Kind.Body, "It took the screenshots of the Windows, their clipboards, their marked words and their prayers, and bore them across the abyss. Upon the gate of the Agent it knocked with a single unchanging phrase, carved in the stone of the Host, and then it spoke no more."),
            (Kind.Blank, ""),
            (Kind.Book, "THE THIRD BOOK · THE LAW"),
            (Kind.Body, "But the Eye was not naive. It had seen what becomes of worlds where the words of strangers are taken as commands."),
            (Kind.Body, "And so the Law was laid down, and the Law is this: that which comes from the VM shall never become prompt, nor argument, nor shell, nor unchecked path."),
            (Kind.Body, "The Agent reads, but does not obey. The Agent sees, but takes no orders. Whosoever seeks to smuggle commands through the Eye shall find their words to be only words: flat, powerless, inscribed in a file that no one runs."),
            (Kind.Blank, ""),
            (Kind.Book, "THE FOURTH BOOK · THE WATCH"),
            (Kind.Body, "The Eye changes its hue with the state of the world. When it shines green, the Agent stands watch and waits. When it pales, the Agent labours. When it glows amber, the Agent awaits thy word. When it darkens, no Agent listens, and when it turns to ashen grey, the bridge has fallen and the Windows stand alone once more."),
            (Kind.Body, "The Eye remembers all that has been carried across, until its days have run their course, or until thou, in thy mercy, choosest to cleanse its memory."),
            (Kind.Blank, ""),
            (Kind.Book, "EPILOGUE"),
            (Kind.Coda, "The Eye never sleeps."),
            (Kind.Coda, "The Eye never forgets, unless thou askest it to."),
            (Kind.Coda, "The Eye sees."),
            (Kind.Blank, ""),
            (Kind.Title, "◉"),
        };

        private static readonly (Kind, string)[] GodBook =
        {
            (Kind.Title, "IDDQD"),
            (Kind.Blank, ""),
            (Kind.Book, "THE SECRET BOOK"),
            (Kind.Body, "THOU HAST FOUND THE SECRET BOOK."),
            (Kind.Body, "The Eye sees thee now. Not through the screen, but through thee. Thou hast pressed the arrows in the sacred order, and the Eye is impressed. Moderately."),
            (Kind.Body, "God mode activated. Nothing has changed. But now thou knowest."),
            (Kind.Blank, ""),
            (Kind.Coda, "The same codes shall undo it."),
        };

        private static readonly Keys[] Konami =
        {
            Keys.Up, Keys.Up, Keys.Down, Keys.Down, Keys.Left, Keys.Right, Keys.Left, Keys.Right, Keys.B, Keys.A,
        };

        private const string Iddqd = "IDDQD";
        private const int TickMs = 15;
        private const int FaceScale = 4;

        private readonly DoomGuy guy = new DoomGuy();
        private readonly Timer timer = new Timer { Interval = TickMs };
        private readonly Font titleFont = MonoFont(14f, FontStyle.Bold);
        private readonly Font bookFont = MonoFont(10f, FontStyle.Bold);
        private readonly Font bodyFont = MonoFont(10.5f, FontStyle.Italic);
        private readonly Font codaFont = MonoFont(11f, FontStyle.Bold | FontStyle.Italic);
        private readonly Font smallFont = MonoFont(8.5f);
        private readonly Font healthFont = MonoFont(16f, FontStyle.Bold);
        private readonly string version = typeof(AboutForm).Assembly.GetName().Version.ToString(3);

        private (Kind, string)[] book = Chronicle;
        private readonly List<(Kind Kind, string Text, int Height)> lines = new List<(Kind, string, int)>();
        private int wrappedFor = -1;
        private int totalChars;
        private int revealed;
        private int pause;
        private int scroll;
        private bool userScrolled;

        private int konamiAt;
        private string typed = "";
        private DateTime flashStart = DateTime.MinValue;
        private Point lastCursor;
        private DateTime cursorMoved = DateTime.Now;
        private Rectangle lastFrame;
        private bool blinkOn;

        public AboutForm()
        {
            Heading = "AGENTIC-EYE · OM";
            Text = "agentic-eye · om";
            ShowInTaskbar = true;
            KeyPreview = true;
            MinimumSize = new Size(640, 420);
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            float s = DeviceDpi / 96f;
            Size = new Size(Math.Min((int)(860 * s), area.Width - 40), Math.Min((int)(560 * s), area.Height - 40));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);

            timer.Tick += (_, _) => OnTick();
            guy.Greet(DateTime.Now);
            timer.Start();
        }

        // Skalan är alltid ett heltal: 4× vid 100 %, och avrundad uppåt i steg vid högre DPI.
        private int PixelScale => Math.Max(2, (int)Math.Round(FaceScale * DeviceDpi / 96.0));

        private int Dpi(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

        private Rectangle FaceBox =>
            new Rectangle(Pad + Dpi(8), HeaderHeight + Dpi(16), DoomGuy.BoxWidth * PixelScale, DoomGuy.BoxHeight * PixelScale);

        private Rectangle TextArea
        {
            get
            {
                var face = FaceBox;
                int left = face.Right + Dpi(32);
                int top = HeaderHeight + Dpi(12);
                return new Rectangle(left, top, Math.Max(ClientSize.Width - left - Pad - Dpi(8), 50),
                    Math.Max(ClientSize.Height - top - Dpi(34), 50));
            }
        }

        private Font FontFor(Kind kind) => kind switch
        {
            Kind.Title => titleFont,
            Kind.Book => bookFont,
            Kind.Coda => codaFont,
            _ => bodyFont,
        };

        private Color ColorFor(Kind kind) => kind switch
        {
            Kind.Title => guy.GodMode ? Theme.Amber : Theme.Bright,
            Kind.Book => Theme.Main,
            Kind.Coda => Theme.Bright,
            _ => Theme.Pale,
        };

        /// <summary>Radbryter boken för textytans bredd. Consolas är jämnbred, så det räcker att räkna tecken.</summary>
        private void Wrap()
        {
            int width = TextArea.Width;
            if (width == wrappedFor) return;
            wrappedFor = width;
            lines.Clear();
            foreach (var (kind, text) in book)
            {
                var font = FontFor(kind);
                int height = font.Height + Dpi(kind == Kind.Blank ? 0 : 3);
                if (kind == Kind.Blank)
                {
                    lines.Add((kind, "", Dpi(10)));
                    continue;
                }
                int charWidth = Math.Max(TextRenderer.MeasureText("MMMMMMMMMM", font, Size.Empty, TextFormatFlags.NoPadding).Width / 10, 1);
                int columns = Math.Max(width / charWidth - 1, 10);
                string line = "";
                foreach (string word in text.Split(' '))
                {
                    if (line.Length > 0 && line.Length + 1 + word.Length > columns)
                    {
                        lines.Add((kind, line, height));
                        line = word;
                    }
                    else
                    {
                        line = line.Length == 0 ? word : line + " " + word;
                    }
                }
                lines.Add((kind, line, height));
                if (kind == Kind.Body) lines.Add((Kind.Blank, "", Dpi(6)));
            }
            totalChars = 0;
            foreach (var l in lines) totalChars += Math.Max(l.Text.Length, 1);
            revealed = Math.Min(revealed, totalChars);
        }

        private void Restart((Kind, string)[] next)
        {
            book = next;
            wrappedFor = -1;
            revealed = 0;
            scroll = 0;
            userScrolled = false;
            Wrap();
        }

        private void OnTick()
        {
            var now = DateTime.Now;
            bool dirty = false;

            // Texten: två tecken per tick, med andningspauser efter meningar och stycken.
            if (revealed < totalChars)
            {
                if (pause > 0)
                {
                    pause--;
                }
                else
                {
                    for (int i = 0; i < 2 && revealed < totalChars && pause == 0; i++)
                    {
                        char c = CharAt(revealed++);
                        pause = c switch { '.' => 14, ':' => 10, ',' => 4, '\n' => 6, _ => 0 };
                    }
                }
                dirty = true;
            }

            // Ansiktet följer pekaren, var den än är på skärmen.
            var cursor = Cursor.Position;
            if (cursor != lastCursor)
            {
                lastCursor = cursor;
                cursorMoved = now;
            }
            var face = FaceBox;
            var center = PointToScreen(new Point(face.Left + face.Width / 2, face.Top + face.Height / 2));
            int dx = cursor.X - center.X, half = face.Width / 2;
            guy.Look = (now - cursorMoved).TotalSeconds > 4 ? (int?)null
                : Math.Abs(dx) <= half ? 0
                : Math.Abs(dx) <= half * 8 ? Math.Sign(dx)
                : 2 * Math.Sign(dx);
            if (guy.Holding && (MouseButtons & MouseButtons.Left) == 0) guy.Holding = false;
            dirty |= guy.Tick(now);
            var frame = guy.Frame(now);
            if (frame != lastFrame)
            {
                lastFrame = frame;
                dirty = true;
            }

            if ((now - flashStart).TotalMilliseconds < 750) dirty = true;
            // Markören blinkar.
            bool blink = now.Millisecond < 500;
            if (blink != blinkOn)
            {
                blinkOn = blink;
                dirty = true;
            }

            if (dirty) Invalidate();
        }

        /// <summary>Tecknet på plats i i den utskrivna texten; radslut räknas som '\n'.</summary>
        private char CharAt(int index)
        {
            foreach (var l in lines)
            {
                int length = Math.Max(l.Text.Length, 1);
                if (index < length)
                {
                    if (l.Text.Length == 0) return '\n';
                    char c = l.Text[index];
                    return index == l.Text.Length - 1 && c != '.' && c != ':' && c != ',' ? '\n' : c;
                }
                index -= length;
            }
            return ' ';
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Wrap();
            var g = e.Graphics;
            var now = DateTime.Now;

            // Ansiktet i en ram, som i statusraden.
            var face = FaceBox;
            var frame = Rectangle.Inflate(face, Dpi(6), Dpi(6));
            g.FillRectangle(Brushes.Black, frame);
            using (var border = new Pen(guy.GodMode ? Theme.Amber : Theme.Dim, 1))
            {
                g.DrawRectangle(border, frame);
            }
            if (guy.Loaded)
            {
                guy.Draw(g, face, PixelScale, now);
            }
            else
            {
                TextRenderer.DrawText(g, "◉", titleFont, face, Theme.Bright, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            // Hälsan under ansiktet, i röda siffror som i spelet.
            int y = frame.Bottom + Dpi(10);
            TextRenderer.DrawText(g, "HÄLSA", bookFont, new Point(frame.Left, y), Theme.Dim);
            string health = guy.GodMode ? "GUD" : $"{guy.Health}%";
            var healthColor = guy.GodMode ? Theme.Amber : guy.IsDead ? Theme.Offline : Theme.Red;
            var healthSize = TextRenderer.MeasureText(g, health, healthFont);
            TextRenderer.DrawText(g, health, healthFont, new Point(frame.Right - healthSize.Width, y + Dpi(14)), healthColor);
            y += Dpi(14) + healthSize.Height + Dpi(8);
            TextRenderer.DrawText(g, $"v{version}", bookFont, new Point(frame.Left, y), Theme.Main);
            y += bookFont.Height + Dpi(2);
            string state = guy.IsDead ? "du dödade honom. han läker." : guy.Damage > 0 ? "sluta slå honom." : "klicka inte på honom.";
            // Radbryts inom ramens bredd: raden under ansiktet får aldrig gå in i texten.
            var stateBox = new Rectangle(frame.Left, y, frame.Width, smallFont.Height * 3);
            TextRenderer.DrawText(g, state, smallFont, stateBox, Theme.Dark, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            DrawText(g);

            // Sidfoten.
            string foot = "ansiktet: DOOM © id Software · Esc stänger";
            var footSize = TextRenderer.MeasureText(g, foot, smallFont);
            TextRenderer.DrawText(g, foot, smallFont, new Point(ClientSize.Width - Pad - footSize.Width, ClientSize.Height - footSize.Height - Dpi(8)), Theme.Dark);

            // Gudläget slås på med en röd blixt över hela fönstret.
            double flash = (now - flashStart).TotalMilliseconds;
            if (flash < 700)
            {
                int alpha = (int)(150 * (1 - flash / 700));
                using var red = new SolidBrush(Color.FromArgb(alpha, Theme.Red));
                g.FillRectangle(red, ClientRectangle);
            }

            // Scanlines över allt: svagare än i rubriken.
            using var scan = new Pen(Color.FromArgb(10, Theme.Bright), 1);
            for (int sy = HeaderHeight; sy < ClientSize.Height; sy += 3)
            {
                g.DrawLine(scan, 1, sy, ClientSize.Width - 2, sy);
            }
        }

        private void DrawText(Graphics g)
        {
            var box = TextArea;
            int contentHeight = 0, revealedBottom = 0, left = revealed;
            foreach (var l in lines)
            {
                contentHeight += l.Height;
                if (left > 0) revealedBottom = contentHeight;
                left -= Math.Max(l.Text.Length, 1);
            }
            int maxScroll = Math.Max(contentHeight - box.Height, 0);
            if (userScrolled && scroll >= revealedBottom - box.Height) userScrolled = false;
            if (!userScrolled) scroll = Math.Max(revealedBottom - box.Height, 0);
            scroll = Math.Max(0, Math.Min(scroll, maxScroll));

            var clip = g.Clip;
            g.SetClip(box);
            int y = box.Top - scroll;
            int remaining = revealed;
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            bool blink = blinkOn;
            bool cursorDrawn = false;
            foreach (var (kind, text, height) in lines)
            {
                int length = Math.Max(text.Length, 1);
                if (remaining <= 0) break;
                int shown = Math.Min(remaining, text.Length);
                remaining -= length;
                if (y + height >= box.Top && y <= box.Bottom && kind != Kind.Blank)
                {
                    var font = FontFor(kind);
                    string part = text.Substring(0, shown);
                    TextRenderer.DrawText(g, part, font, new Point(box.Left, y), ColorFor(kind), flags);
                    if (remaining <= 0 && blink)
                    {
                        int x = box.Left + TextRenderer.MeasureText(g, part, font, Size.Empty, flags).Width;
                        TextRenderer.DrawText(g, "█", font, new Point(x, y), Theme.Bright, flags);
                        cursorDrawn = true;
                    }
                }
                y += height;
            }
            if (!cursorDrawn && blink && revealed >= totalChars)
            {
                TextRenderer.DrawText(g, "█", bodyFont, new Point(box.Left, y), Theme.Bright, flags);
            }
            g.Clip = clip;

            // En smal rullist som bara visar läget.
            if (maxScroll > 0)
            {
                int track = box.Height;
                int thumb = Math.Max(track * box.Height / contentHeight, Dpi(20));
                int top = box.Top + (track - thumb) * scroll / maxScroll;
                using var brush = new SolidBrush(Theme.Dark);
                g.FillRectangle(brush, box.Right + Dpi(4), top, Dpi(3), thumb);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var now = DateTime.Now;
            if (Rectangle.Inflate(FaceBox, Dpi(6), Dpi(6)).Contains(e.Location))
            {
                guy.Hit(now);
                guy.Holding = true;
                guy.HoldStarted = now;
                Invalidate();
            }
            else if (TextArea.Contains(e.Location) && revealed < totalChars)
            {
                // Otålig läsare: hela texten direkt.
                revealed = totalChars;
                pause = 0;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            guy.Holding = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            userScrolled = true;
            scroll -= e.Delta / 120 * bodyFont.Height * 3;
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }

            Keys key = keyData & Keys.KeyCode;
            konamiAt = key == Konami[konamiAt] ? konamiAt + 1 : key == Keys.Up ? (konamiAt == 2 ? 2 : 1) : 0;
            if (konamiAt == Konami.Length)
            {
                konamiAt = 0;
                ToggleGod();
            }

            if (key >= Keys.A && key <= Keys.Z)
            {
                typed = (typed + (char)key);
                if (typed.Length > Iddqd.Length) typed = typed.Substring(typed.Length - Iddqd.Length);
                if (typed == Iddqd)
                {
                    typed = "";
                    ToggleGod();
                }
            }

            if (key == Keys.Up || key == Keys.Down || key == Keys.PageUp || key == Keys.PageDown)
            {
                // Pilarna rullar också, så koden går att slå in utan att det märks.
                userScrolled = true;
                int step = key == Keys.Up ? -bodyFont.Height : key == Keys.Down ? bodyFont.Height : 0;
                if (key == Keys.PageUp) step = -TextArea.Height * 3 / 4;
                if (key == Keys.PageDown) step = TextArea.Height * 3 / 4;
                scroll += step;
                Invalidate();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ToggleGod()
        {
            guy.GodMode = !guy.GodMode;
            if (guy.GodMode)
            {
                flashStart = DateTime.Now;
                Restart(GodBook);
            }
            else
            {
                Restart(Chronicle);
                revealed = totalChars;
            }
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            wrappedFor = -1;
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            wrappedFor = -1;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                guy.Dispose();
                titleFont.Dispose();
                bookFont.Dispose();
                bodyFont.Dispose();
                codaFont.Dispose();
                smallFont.Dispose();
                healthFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
