using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AgenticEye.UI
{
    internal enum ToastLevel { Info, Ok, Warn, Error }

    /// <summary>
    /// Egen notis i stället för Windows toast: tar aldrig fokus, ser likadan ut på Windows 10 och 11,
    /// döljs inte av Stör ej, och kan få temat. Staplas nere till höger på skärmen med muspekaren.
    /// </summary>
    internal sealed class ToastForm : TerminalForm
    {
        private static readonly List<ToastForm> Open = new List<ToastForm>();
        private readonly Timer life = new Timer();

        private ToastForm(string title, string body, ToastLevel level, int seconds)
        {
            MinimumSize = Size.Empty;
            Heading = title.ToUpperInvariant();
            BorderColor = LevelColor(level);
            ShowInTaskbar = false;
            TopMost = true;
            Padding = new Padding(Pad, HeaderHeight + 2, Pad, 10);

            var text = MakeLabel(body, level == ToastLevel.Error ? Theme.Amber : Theme.Pale, 9.5f);
            text.AutoSize = false;
            text.Dock = DockStyle.Fill;
            Controls.Add(text);

            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int width = Math.Min(440, area.Width / 3);
            using (var g = CreateGraphics())
            {
                var measured = TextRenderer.MeasureText(g, body, text.Font, new Size(width - 2 * Pad, 1000),
                    TextFormatFlags.WordBreak);
                Size = new Size(width, Math.Min(HeaderHeight + measured.Height + 26, 260));
            }

            Click += (_, _) => Close();
            text.Click += (_, _) => Close();
            if (seconds > 0)
            {
                life.Interval = seconds * 1000;
                life.Tick += (_, _) => Close();
                life.Start();
            }
        }

        private static Color LevelColor(ToastLevel level) => level switch
        {
            ToastLevel.Ok => Theme.Bright,
            ToastLevel.Warn => Theme.Amber,
            ToastLevel.Error => Theme.Red,
            _ => Theme.Mid,
        };

        protected override bool Chromeless => true;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        /// <summary>Fel stannar tills man klickar bort dem. Annat försvinner efter några sekunder.</summary>
        /// <param name="seconds">Hur länge den visas. null: efter nivån. 0: tills man klickar bort den.</param>
        public static void Show(string title, string body, ToastLevel level = ToastLevel.Info, int? seconds = null)
        {
            int shown = seconds ?? level switch { ToastLevel.Error => 0, ToastLevel.Warn => 10, _ => 5 };
            var toast = new ToastForm(title, body, level, shown);
            toast.FormClosed += (_, _) =>
            {
                Open.Remove(toast);
                Restack();
            };
            Open.Add(toast);
            Restack();
            toast.Show();
        }

        private static void Restack()
        {
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int y = area.Bottom - 12;
            for (int i = Open.Count - 1; i >= 0; i--)
            {
                var t = Open[i];
                y -= t.Height;
                t.Location = new Point(area.Right - t.Width - 12, y);
                y -= 8;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) life.Dispose();
            base.Dispose(disposing);
        }
    }
}
