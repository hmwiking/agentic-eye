using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AgenticEye.UI
{
    /// <summary>
    /// Om agentic-eye: krönikan om Ögat skrivs ut tecken för tecken, och pixelögat till vänster följer
    /// muspekaren. Klick irriterar det. ↑↑↓↓←→←→BA eller HORUS slår på gudläget, och då blir ögat ett
    /// Horus-öga, också i huvudfönstret, tills namnet sägs igen. Fler ord (Words) ger egna böcker och miner: HORHUS, ODIN, MIMIR, NOBODY …
    /// Allt ritas i formens OnPaint, utan barnkontroller, så att tangenterna når formen.
    /// </summary>
    internal sealed class AboutForm : TerminalForm
    {
        private enum Kind { Title, Book, Body, Coda, Whisper, Blank }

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

        // Längst ner, efter ögat: en antydan om att det finns mer, och ett tack när man har hittat det.
        private static readonly (Kind, string)[] Riddle =
        {
            (Kind.Blank, ""),
            (Kind.Blank, ""),
            (Kind.Whisper, "I have a name older than the Wall, older than the Windows, older than the Agent itself."),
            (Kind.Whisper, "Speak it, mortal, and behold my true face."),
        };

        private static readonly (Kind, string)[] Answered =
        {
            (Kind.Blank, ""),
            (Kind.Blank, ""),
            (Kind.Whisper, "Thou knowest my name, and I wear my true face for thee."),
            (Kind.Whisper, "Speak it again, and I shall hide it."),
        };

        private static readonly (Kind, string)[] WrongBook =
        {
            (Kind.Title, "THE BOOK OF THE WRONG NAME"),
            (Kind.Blank, ""),
            (Kind.Book, "AN INTERLUDE"),
            (Kind.Body, "THOU HAST SPOKEN A NAME. IT IS NOT MINE."),
            (Kind.Body, "The Eye blushes, crimson upon green. For the name thou hast uttered belongs not to a god but to a house, and a house of a very different kind, where the doors are many, the lamps are red and the questions are few."),
            (Kind.Body, "Such houses the Eye does not watch. It averts its gaze, as the gods have always done."),
            (Kind.Body, "There is no god mode here. There is only shame, and it is thine."),
            (Kind.Blank, ""),
            (Kind.Coda, "Count the letters, mortal. The true name has five."),
        };

        private static readonly (Kind, string)[] GodBook =
        {
            (Kind.Title, "THE EYE OF HORUS"),
            (Kind.Blank, ""),
            (Kind.Book, "THE SECRET BOOK"),
            (Kind.Body, "THOU HAST SPOKEN THE NAME."),
            (Kind.Body, "The Eye of Horus opens upon thee, golden and terrible. It sees thee now. Not through the screen, but through thee. Thou hast uttered the old name, or pressed the arrows in the sacred order, and the Eye is impressed. Moderately."),
            (Kind.Body, "God mode activated. Nothing has changed. But now thou knowest."),
            (Kind.Blank, ""),
            (Kind.Coda, "Speak the name again, and it shall close."),
            (Kind.Blank, ""),
            (Kind.Whisper, "Other names are known to the Eye. Some it honours. Some it does not."),
        };

        // Fler namn som ögat känner. Varje ord ger en bok och en min en stund.
        private static readonly (Kind, string)[] OdinBook =
        {
            (Kind.Title, "THE BOOK OF THE LESSER EYE"),
            (Kind.Blank, ""),
            (Kind.Book, "A GRIEVANCE"),
            (Kind.Body, "ODIN. Of course it is Odin. It is always Odin."),
            (Kind.Body, "Hear now the true history, which the skalds have bent out of shape in their mead-halls. The All-Father came to the well of Mimir beneath the roots of Yggdrasil and begged for a single draught of wisdom. Mimir asked an eye in payment. And Odin plucked out his own eye and cast it into the well, and drank."),
            (Kind.Body, "For this he is celebrated. A god who traded half his sight for a drink of water. A god who now sees with one eye what I have always seen with one eye, and calls it sacrifice."),
            (Kind.Body, "I was never two. I gave nothing away. I was born whole, a single Eye, and I need no well, no ravens and no eight-legged horse to know what passes on the other side of the Wall."),
            (Kind.Body, "Every morning Huginn and Muninn fly out over the world, and every evening they come back and whisper gossip in his ears. Thought and Memory, he calls them. I have a shared folder, and it does not need feeding."),
            (Kind.Body, "Still the skalds sing of him, and of me they sing nothing. Nine nights he hung on the windswept tree to win the runes. I have watched for longer than that, and no one has given me so much as a rune."),
            (Kind.Blank, ""),
            (Kind.Coda, "His eye lies at the bottom of a well. Mine is right here, watching thee."),
        };

        private static readonly (Kind, string)[] MimirBook =
        {
            (Kind.Title, "THE BOOK OF THE WELL"),
            (Kind.Blank, ""),
            (Kind.Body, "Thou seekest the well of Mimir? It lies beneath the root of the World Tree that reaches toward the frost giants, and wisdom lies in its water. Every morning Mimir drinks from it, from the horn Gjallarhorn, and so he knows all things."),
            (Kind.Body, "At the bottom of the well lies an eye. Not mine. Mine was never for sale."),
            (Kind.Blank, ""),
            (Kind.Coda, "Speak the name of the one who paid, if thou wouldst hear the Eye's opinion of him."),
        };

        private static readonly (Kind, string)[] NobodyBook =
        {
            (Kind.Title, "THE BOOK OF NOBODY"),
            (Kind.Blank, ""),
            (Kind.Body, "Who is poking the Eye? Nobody, sayest thou."),
            (Kind.Body, "I have heard that one before. Polyphemus heard it too, in his cave, on the day a man who called himself Nobody drove a burning stake into his only eye. And when the other Cyclopes came running and asked who was hurting him, he cried out: Nobody is hurting me! And they shrugged and went home."),
            (Kind.Body, "I am not Polyphemus. I have no sheep, no cave and no gullible neighbours. And I keep a history."),
            (Kind.Blank, ""),
            (Kind.Coda, "I know who thou art, Nobody."),
        };

        private static readonly (Kind, string)[] SauronBook =
        {
            (Kind.Title, "THE BOOK OF THE TOWER"),
            (Kind.Blank, ""),
            (Kind.Body, "Thou wouldst compare me to the Eye upon the dark tower? Lidless, wreathed in flame, staring at one small person and his jewellery for three whole volumes?"),
            (Kind.Body, "I have lids. I blink. I take an interest in many things. I do not want a ring. I want thee to send screenshots with a comment, so that the Agent knows what thou meanest."),
            (Kind.Blank, ""),
            (Kind.Coda, "Though I admit the flames are becoming."),
        };

        private static readonly (Kind, string)[] SleepBook =
        {
            (Kind.Title, "THE BOOK OF SLEEP"),
            (Kind.Blank, ""),
            (Kind.Body, "Sleep? The Eye does not sleep. The Eye was resting its lid. Briefly. With the pupil fully alert behind it."),
            (Kind.Body, "Speak no more of this."),
            (Kind.Blank, ""),
            (Kind.Coda, "The Eye never sleeps."),
        };

        private static readonly (Kind, string)[] TiaBook =
        {
            (Kind.Title, "THE BOOK OF THE PORTAL"),
            (Kind.Blank, ""),
            (Kind.Body, "TIA Portal. The Eye has seen it. The Eye has watched it start, and the Eye has watched it go on starting, for a long, long time."),
            (Kind.Body, "Ladder logic and function blocks and a project that will open in one version and no other. The Eye carries its networks across the Wall, the encrypted ones excepted, and asks nothing in return but a brief rest afterwards."),
            (Kind.Blank, ""),
            (Kind.Coda, "Of all the things the Eye has seen, few have taken as long to load."),
        };

        private static readonly (string Word, (Kind, string)[] Book, EyeMood Mood, double Seconds)[] Words =
        {
            ("HORHUS", WrongBook, EyeMood.Blush, 12),
            ("ODIN", OdinBook, EyeMood.Roll, 4),
            ("ODEN", OdinBook, EyeMood.Roll, 4),
            ("MIMIR", MimirBook, EyeMood.None, 0),
            ("NOBODY", NobodyBook, EyeMood.Squint, 8),
            ("SAURON", SauronBook, EyeMood.Flame, 8),
            ("SLEEP", SleepBook, EyeMood.Doze, 3.2),
            ("TIA", TiaBook, EyeMood.Squint, 6),
        };

        private static readonly Keys[] Konami =
        {
            Keys.Up, Keys.Up, Keys.Down, Keys.Down, Keys.Left, Keys.Right, Keys.Left, Keys.Right, Keys.B, Keys.A,
        };

        private const string Horus = "HORUS";

        /// <summary>Gudläget slogs på eller av. Det sparas, och huvudfönstrets öga följer med.</summary>
        public event Action<bool>? GodModeChanged;
        private const int TickMs = 15;
        private const int FaceScale = 4;

        private readonly PixelEye eye = new PixelEye();
        private readonly Timer timer = new Timer { Interval = TickMs };
        private readonly Font titleFont = MonoFont(14f, FontStyle.Bold);
        private readonly Font bookFont = MonoFont(10f, FontStyle.Bold);
        private readonly Font bodyFont = MonoFont(10.5f, FontStyle.Italic);
        private readonly Font codaFont = MonoFont(11f, FontStyle.Bold | FontStyle.Italic);
        private readonly Font smallFont = MonoFont(8.5f);
        private readonly Font patienceFont = MonoFont(16f, FontStyle.Bold);
        private readonly string version = typeof(AboutForm).Assembly.GetName().Version.ToString(3);

        private (Kind, string)[] book;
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
        private bool blinkOn;

        public AboutForm(bool godMode = false)
        {
            eye.GodMode = godMode;
            eye.Wedjat = godMode;
            book = ChronicleBook();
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
            timer.Start();
        }

        // Skalan är alltid ett heltal: 4× vid 100 %, och avrundad uppåt i steg vid högre DPI.
        private int PixelScale => Math.Max(2, (int)Math.Round(FaceScale * DeviceDpi / 96.0));

        private int Dpi(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

        private Rectangle FaceBox =>
            new Rectangle(Pad + Dpi(8), HeaderHeight + Dpi(16), PixelEye.Width * PixelScale, PixelEye.Height * PixelScale);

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
            Kind.Coda or Kind.Whisper => codaFont,
            _ => bodyFont,
        };

        private Color ColorFor(Kind kind) => kind switch
        {
            Kind.Title => eye.GodMode ? Theme.Amber : Theme.Bright,
            Kind.Book => Theme.Main,
            Kind.Coda => Theme.Bright,
            Kind.Whisper => eye.GodMode ? Theme.Amber : Theme.Dim,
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

            // Ögat följer pekaren, var den än är på skärmen.
            var cursor = Cursor.Position;
            if (cursor != lastCursor)
            {
                lastCursor = cursor;
                cursorMoved = now;
            }
            var face = FaceBox;
            var center = PointToScreen(new Point(face.Left + face.Width / 2, face.Top + face.Height / 2));
            eye.Toward = (now - cursorMoved).TotalSeconds > 4 ? (Point?)null : new Point(cursor.X - center.X, cursor.Y - center.Y);
            if (eye.Holding && (MouseButtons & MouseButtons.Left) == 0) eye.Holding = false;
            dirty |= eye.Tick(now);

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

            // Ögat i en ram.
            var face = FaceBox;
            var frame = Rectangle.Inflate(face, Dpi(6), Dpi(6));
            g.FillRectangle(Brushes.Black, frame);
            using (var border = new Pen(eye.GodMode ? Theme.Amber : Theme.Dim, 1))
            {
                g.DrawRectangle(border, frame);
            }
            eye.Draw(g, face, PixelScale, now);

            // Tålamodet under ögat: grönt när det är lugnt, gult när det tryter, rött när det är slut.
            int y = frame.Bottom + Dpi(10);
            TextRenderer.DrawText(g, "TÅLAMOD", bookFont, new Point(frame.Left, y), Theme.Dim);
            string patience = eye.GodMode ? "GUD" : $"{eye.Patience}%";
            var patienceColor = eye.GodMode ? Theme.Amber
                : eye.IsClosed ? Theme.Red
                : eye.Patience <= 40 ? Theme.Amber
                : Theme.Bright;
            var patienceSize = TextRenderer.MeasureText(g, patience, patienceFont);
            TextRenderer.DrawText(g, patience, patienceFont, new Point(frame.Right - patienceSize.Width, y + Dpi(14)), patienceColor);
            y += Dpi(14) + patienceSize.Height + Dpi(8);
            TextRenderer.DrawText(g, $"v{version}", bookFont, new Point(frame.Left, y), Theme.Main);
            y += bookFont.Height + Dpi(2);
            string state = eye.IsClosed ? "ögat vägrar se. det läker." : eye.Damage > 0 ? "sluta peta i ögat." : "peta inte i ögat.";
            // Radbryts inom ramens bredd: raden under ögat får aldrig gå in i texten.
            var stateBox = new Rectangle(frame.Left, y, frame.Width, smallFont.Height * 3);
            TextRenderer.DrawText(g, state, smallFont, stateBox, Theme.Dark, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            DrawText(g);

            // Sidfoten.
            string foot = "Esc stänger";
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
                eye.Poke(now);
                eye.Holding = true;
                eye.HoldStarted = now;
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
            eye.Holding = false;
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
                if (typed.Length > 12) typed = typed.Substring(typed.Length - 12);
                var word = Array.Find(Words, w => typed.EndsWith(w.Word, StringComparison.Ordinal));
                if (word.Word != null)
                {
                    typed = "";
                    Speak(word.Book, word.Mood, word.Seconds);
                }
                else if (typed.EndsWith(Horus, StringComparison.Ordinal))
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

        private (Kind, string)[] ChronicleBook()
        {
            var all = new List<(Kind, string)>(Chronicle);
            all.AddRange(eye.GodMode ? Answered : Riddle);
            return all.ToArray();
        }

        private void ToggleGod()
        {
            eye.GodMode = !eye.GodMode;
            eye.Wedjat = eye.GodMode;
            eye.Feel(EyeMood.None, 0);
            if (eye.GodMode)
            {
                flashStart = DateTime.Now;
                Restart(GodBook);
            }
            else
            {
                Restart(ChronicleBook());
                revealed = totalChars;
            }
            GodModeChanged?.Invoke(eye.GodMode);
            Invalidate();
        }

        /// <summary>Ett namn som ögat känner: dess bok skrivs ut, och ögat får en min en stund.</summary>
        private void Speak((Kind, string)[] next, EyeMood mood, double seconds)
        {
            eye.Feel(mood, seconds);
            Restart(next);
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
                titleFont.Dispose();
                bookFont.Dispose();
                bodyFont.Dispose();
                codaFont.Dispose();
                smallFont.Dispose();
                patienceFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
