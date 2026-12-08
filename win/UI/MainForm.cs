using System;
using System.Drawing;
using System.Windows.Forms;
using AgenticEye.Protocol;

namespace AgenticEye.UI
{
    /// <summary>
    /// Huvudfönstret: ögat som följer musen, statusen och knappar till det vanligaste. Krysset döljer
    /// fönstret, och appen lever vidare i systemfältet tills man väljer Avsluta där.
    /// </summary>
    internal sealed class MainForm : TerminalForm
    {
        private const int TickMs = 15;
        private const int EyeScale = 4;

        private readonly PixelEye eye = new PixelEye();
        private readonly Timer timer = new Timer { Interval = TickMs };
        private readonly FlowLayoutPanel sendRow;
        private readonly FlowLayoutPanel appRow;
        private readonly Font statusFont = MonoFont(9.5f);
        private string statusLine = "○ ingen kontakt med värden";
        private Color statusColor = Theme.Offline;
        private Point lastCursor;
        private DateTime cursorMoved = DateTime.Now;

        /// <summary>Sätts av TrayContext vid Avsluta: då stängs fönstret på riktigt.</summary>
        public bool AllowClose { get; set; }

        /// <summary>Knapparna: "message", "screenshot", "settings", "history" eller "about".</summary>
        public event Action<string>? Requested;

        /// <summary>Användaren stängde fönstret med krysset eller Esc, och det döljs.</summary>
        public event Action? HiddenByUser;

        public MainForm()
        {
            Heading = "AGENTIC-EYE";
            Text = "agentic-eye";
            ShowInTaskbar = true;
            KeyPreview = true;
            // Fast storlek: inget att vinna på ett större fönster, och ingen maximering.
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            float s = DeviceDpi / 96f;
            MinimumSize = new Size((int)(420 * s), (int)(330 * s));
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = MinimumSize;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);

            sendRow = Row(("MEDDELANDE", "message"), ("SKÄRMDUMP", "screenshot"));
            appRow = Row(("INSTÄLLNINGAR", "settings"), ("HISTORIK", "history"), ("OM", "about"));
            Controls.Add(sendRow);
            Controls.Add(appRow);

            timer.Tick += (_, _) => OnTick();
        }

        private FlowLayoutPanel Row(params (string Label, string Action)[] buttons)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Color.Transparent,
            };
            foreach (var (label, action) in buttons)
            {
                var button = MakeButton($"[ {label} ]");
                button.Margin = new Padding(4);
                button.Click += (_, _) => Requested?.Invoke(action);
                row.Controls.Add(button);
            }
            return row;
        }

        private int Dpi(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

        // Heltalsskala som i Om-rutan, så att pixlarna förblir skarpa.
        private int PixelScale => Math.Max(2, (int)Math.Round(EyeScale * DeviceDpi / 96.0));

        private Rectangle EyeBox
        {
            get
            {
                int w = PixelEye.Width * PixelScale, h = PixelEye.Height * PixelScale;
                return new Rectangle((ClientSize.Width - w) / 2, HeaderHeight + Dpi(14), w, h);
            }
        }

        /// <summary>Horus-ögat, belöningen från Om-rutan. Färgen följer fortfarande statusen.</summary>
        public bool Wedjat
        {
            get => eye.Wedjat;
            set
            {
                eye.Wedjat = value;
                Invalidate();
            }
        }

        /// <summary>Statusen från värden: ögats färg och raden under det, samma som i tray-menyn.</summary>
        public void ShowStatus(AgentLink state, string line, Color color)
        {
            statusLine = line;
            statusColor = color;
            eye.Tint = color;
            eye.Drowsy = state switch { AgentLink.Offline => 0.6, AgentLink.NoAgent => 0.35, _ => 0 };
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (sendRow == null || appRow == null) return;
            int bottom = ClientSize.Height - Pad;
            appRow.Location = new Point((ClientSize.Width - appRow.Width) / 2, bottom - appRow.Height);
            sendRow.Location = new Point((ClientSize.Width - sendRow.Width) / 2, appRow.Top - sendRow.Height);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            // Ingen animation när ingen ser den.
            if (Visible) timer.Start();
            else timer.Stop();
        }

        private void OnTick()
        {
            var now = DateTime.Now;
            var cursor = Cursor.Position;
            if (cursor != lastCursor)
            {
                lastCursor = cursor;
                cursorMoved = now;
            }
            var box = EyeBox;
            var center = PointToScreen(new Point(box.Left + box.Width / 2, box.Top + box.Height / 2));
            eye.Toward = (now - cursorMoved).TotalSeconds > 4 ? (Point?)null : new Point(cursor.X - center.X, cursor.Y - center.Y);
            if (eye.Tick(now)) Invalidate(Rectangle.Inflate(box, 2, 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var box = EyeBox;
            eye.Draw(g, box, PixelScale, DateTime.Now);

            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            var line = new Rectangle(Pad, box.Bottom + Dpi(12), ClientSize.Width - 2 * Pad, statusFont.Height + Dpi(4));
            TextRenderer.DrawText(g, statusLine, statusFont, line, statusColor, flags);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Krysset döljer bara. Avsluta i tray-menyn, utloggning och avstängning stänger på riktigt.
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                HiddenByUser?.Invoke();
                return;
            }
            base.OnFormClosing(e);
        }

        /// <summary>Visar fönstret och lägger det överst.</summary>
        public void Reveal()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                statusFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
