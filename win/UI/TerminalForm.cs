using System;
using System.Drawing;
using System.Windows.Forms;

namespace AgenticEye.UI
{
    /// <summary>
    /// Fönster i terminalstil: svart yta, grön text, en rubrikrad "┌─ TITEL ─" överst i fönstret.
    /// Vanliga Windows-fönster med titelrad, så att de går att flytta, ändra storlek på, fästa och stänga.
    /// Titelraden färgas mörk (Windows 10 och 11) och grön (bara Windows 11). Notiserna är ramlösa.
    /// </summary>
    internal class TerminalForm : Form
    {
        protected const int Pad = 12;
        protected const int HeaderHeight = 30;

        public static Font MonoFont(float size = 10f, FontStyle style = FontStyle.Regular) =>
            new Font(Theme.FontFamily, size, style, GraphicsUnit.Point);

        /// <summary>
        /// Ögat i alla storlekar (agentic-eye.ico, från tools/make-icon.py), delat av alla fönster: Windows
        /// väljer 16 px för titelraden och större för aktivitetsfältet. Ritas om saknas resursen.
        /// </summary>
        private static readonly Lazy<Icon> WindowIcon = new Lazy<Icon>(() =>
        {
            using var stream = typeof(TerminalForm).Assembly.GetManifestResourceStream("agentic-eye.ico");
            return stream != null ? new Icon(stream) : PixelIcon.Create(Theme.Bright);
        });

        public string Heading { get; set; } = "AGENTIC-EYE";

        public Color BorderColor { get; set; } = Theme.Mid;

        /// <summary>Ramlöst fönster utan titelrad. Bara för notiser.</summary>
        protected virtual bool Chromeless => false;

        public TerminalForm()
        {
            FormBorderStyle = Chromeless ? FormBorderStyle.None : FormBorderStyle.Sizable;
            Icon = WindowIcon.Value;
            BackColor = Theme.Background;
            ForeColor = Theme.Pale;
            Font = MonoFont();
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Padding = new Padding(Pad, HeaderHeight + 6, Pad, Pad);
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(360, 220);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Chromeless)
            {
                Native.ThemeTitleBar(Handle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            if (Chromeless)
            {
                using var border = new Pen(BorderColor, 1);
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            using var headerFont = MonoFont(10f, FontStyle.Bold);
            string title = $"┌─ {Heading} ";
            var size = TextRenderer.MeasureText(g, title, headerFont);
            TextRenderer.DrawText(g, title, headerFont, new Point(6, 7), Theme.Bright);
            using var line = new Pen(Theme.Dark, 1);
            int y = 7 + size.Height / 2;
            g.DrawLine(line, 6 + size.Width, y, ClientSize.Width - 10, y);
            // Svaga scanlines i rubriken: lite CRT-känsla utan att störa läsbarheten.
            using var scan = new Pen(Color.FromArgb(18, Theme.Bright), 1);
            for (int sy = 2; sy < HeaderHeight; sy += 3)
            {
                g.DrawLine(scan, 1, sy, ClientSize.Width - 2, sy);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        public static Label MakeLabel(string text, Color color, float size = 10f, FontStyle style = FontStyle.Regular) =>
            new Label
            {
                Text = text,
                ForeColor = color,
                BackColor = Color.Transparent,
                Font = MonoFont(size, style),
                AutoSize = true,
                UseMnemonic = false,
            };

        public static TextBox MakeTextBox(bool multiline = false) =>
            new TextBox
            {
                BackColor = Color.Black,
                ForeColor = Theme.Bright,
                BorderStyle = BorderStyle.FixedSingle,
                Font = MonoFont(10.5f),
                Multiline = multiline,
            };

        public static Button MakeButton(string text)
        {
            var button = new Button
            {
                Text = text,
                ForeColor = Theme.Bright,
                BackColor = Color.Black,
                FlatStyle = FlatStyle.Flat,
                Font = MonoFont(9.5f, FontStyle.Bold),
                AutoSize = true,
                Padding = new Padding(6, 2, 6, 2),
                UseMnemonic = false,
            };
            button.FlatAppearance.BorderColor = Theme.Mid;
            button.FlatAppearance.MouseOverBackColor = Theme.Dark;
            button.FlatAppearance.MouseDownBackColor = Theme.Dim;
            return button;
        }

        /// <summary>Centrerar på skärmen där muspekaren är, med en storlek i andel av arbetsytan.</summary>
        protected void PlaceOnCursorScreen(double widthShare, double heightShare)
        {
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size((int)(area.Width * widthShare), (int)(area.Height * heightShare));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        }
    }
}
