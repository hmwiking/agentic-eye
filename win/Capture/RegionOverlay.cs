using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using AgenticEye.UI;

namespace AgenticEye.Capture
{
    /// <summary>
    /// Utsnitt: skärmen fryses FÖRST, sedan visas den frusna bilden nedtonad i ett fönster per skärm, och
    /// användaren drar en rektangel. Resultatet beskärs ur den frusna bilden, så att varken överlägget
    /// eller olika skalning per skärm hamnar i bilden. Ett fönster per skärm, eftersom ett enda fönster
    /// över skärmar med olika DPI skalas om av Windows. Markeringen kan gå över skärmgränser.
    /// Esc eller högerklick avbryter.
    /// </summary>
    internal sealed class RegionOverlay : IDisposable
    {
        private readonly Bitmap frozen;
        private readonly Rectangle desktop;
        private readonly List<OverlayForm> forms = new List<OverlayForm>();
        private Point? anchor;
        private Point current;

        public event Action<Bitmap, Rectangle>? Selected;
        public event Action? Cancelled;

        public RegionOverlay()
        {
            frozen = ScreenCapture.FullDesktop(out desktop);
        }

        public void Show()
        {
            foreach (var screen in Screen.AllScreens)
            {
                var form = new OverlayForm(this, screen.Bounds);
                forms.Add(form);
                form.Show();
            }

            forms.Find(f => f.Bounds.Contains(Cursor.Position))?.Activate();
        }

        /// <summary>Markeringen i skärmkoordinater, eller tom.</summary>
        private Rectangle Selection => anchor == null
            ? Rectangle.Empty
            : Rectangle.FromLTRB(Math.Min(anchor.Value.X, current.X), Math.Min(anchor.Value.Y, current.Y),
                Math.Max(anchor.Value.X, current.X), Math.Max(anchor.Value.Y, current.Y));

        private void Begin(Point screenPoint)
        {
            anchor = screenPoint;
            current = screenPoint;
            Redraw();
        }

        private void Move(Point screenPoint)
        {
            current = screenPoint;
            Redraw();
        }

        private void End(Point screenPoint)
        {
            current = screenPoint;
            var area = Rectangle.Intersect(Selection, desktop);
            CloseAll();
            if (area.Width < 4 || area.Height < 4)
            {
                Cancelled?.Invoke();
                return;
            }

            var offset = new Rectangle(area.X - desktop.X, area.Y - desktop.Y, area.Width, area.Height);
            Selected?.Invoke(ScreenCapture.Crop(frozen, offset), area);
        }

        private void Cancel()
        {
            CloseAll();
            Cancelled?.Invoke();
        }

        private void Redraw()
        {
            foreach (var form in forms) form.Invalidate();
        }

        private void CloseAll()
        {
            foreach (var form in forms.ToArray())
            {
                form.ClosingByOwner = true;
                form.Close();
                form.Dispose();
            }

            forms.Clear();
        }

        public void Dispose()
        {
            CloseAll();
            frozen.Dispose();
        }

        private sealed class OverlayForm : Form
        {
            private readonly RegionOverlay owner;
            private readonly Rectangle screenBounds;
            private readonly Font font = TerminalForm.MonoFont(10f, FontStyle.Bold);
            public bool ClosingByOwner;

            public OverlayForm(RegionOverlay owner, Rectangle screenBounds)
            {
                this.owner = owner;
                this.screenBounds = screenBounds;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                TopMost = true;
                DoubleBuffered = true;
                Cursor = Cursors.Cross;
                KeyPreview = true;
                Bounds = screenBounds;
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                // Windows kan ha flyttat eller skalat fönstret vid DPI-byte: sätt gränserna igen.
                Bounds = screenBounds;
            }

            private Point ToScreen(Point client) => new Point(client.X + screenBounds.X, client.Y + screenBounds.Y);

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right)
                {
                    owner.Cancel();
                    return;
                }

                if (e.Button == MouseButtons.Left)
                {
                    Capture = true;
                    owner.Begin(ToScreen(e.Location));
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (owner.anchor != null) owner.Move(ToScreen(e.Location));
                else Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && owner.anchor != null)
                {
                    owner.End(ToScreen(e.Location));
                }
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == Keys.Escape)
                {
                    owner.Cancel();
                    return true;
                }

                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override void OnFormClosing(FormClosingEventArgs e)
            {
                // Alt+F4 på ett av fönstren avbryter hela utsnittet.
                if (!ClosingByOwner)
                {
                    e.Cancel = true;
                    owner.Cancel();
                }

                base.OnFormClosing(e);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                // Allt ritas i OnPaint.
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var source = new Rectangle(screenBounds.X - owner.desktop.X, screenBounds.Y - owner.desktop.Y, screenBounds.Width, screenBounds.Height);
                var client = new Rectangle(0, 0, screenBounds.Width, screenBounds.Height);
                g.DrawImage(owner.frozen, client, source, GraphicsUnit.Pixel);
                using (var dim = new SolidBrush(Color.FromArgb(150, 0, 12, 0)))
                {
                    g.FillRectangle(dim, client);
                }

                // Scanlines över det nedtonade: CRT-känsla.
                using (var scan = new Pen(Color.FromArgb(22, Theme.Bright)))
                {
                    for (int y = 0; y < client.Height; y += 3) g.DrawLine(scan, 0, y, client.Width, y);
                }

                var selection = owner.Selection;
                if (!selection.IsEmpty)
                {
                    var local = new Rectangle(selection.X - screenBounds.X, selection.Y - screenBounds.Y, selection.Width, selection.Height);
                    var visible = Rectangle.Intersect(local, client);
                    if (!visible.IsEmpty)
                    {
                        // Inuti markeringen: den frusna bilden i full ljusstyrka.
                        var src = new Rectangle(visible.X + source.X, visible.Y + source.Y, visible.Width, visible.Height);
                        g.DrawImage(owner.frozen, visible, src, GraphicsUnit.Pixel);
                    }

                    using var border = new Pen(Theme.Bright, 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                    g.DrawRectangle(border, local.X, local.Y, Math.Max(local.Width - 1, 0), Math.Max(local.Height - 1, 0));
                    DrawTag(g, $"{selection.Width}×{selection.Height}", new Point(local.X, local.Y - 22));
                }
                else
                {
                    var cursor = PointToClient(Cursor.Position);
                    using var cross = new Pen(Color.FromArgb(120, Theme.Bright), 1);
                    g.DrawLine(cross, cursor.X, 0, cursor.X, client.Height);
                    g.DrawLine(cross, 0, cursor.Y, client.Width, cursor.Y);
                    var p = ToScreen(cursor);
                    DrawTag(g, $"{p.X},{p.Y}", new Point(cursor.X + 12, cursor.Y + 12));
                }

                DrawTag(g, "┌─ UTSNITT ─ dra en ruta · esc eller högerklick avbryter", new Point(16, 16));
            }

            private void DrawTag(Graphics g, string text, Point at)
            {
                var size = TextRenderer.MeasureText(g, text, font);
                at = new Point(Math.Max(2, Math.Min(at.X, ClientSize.Width - size.Width - 2)), Math.Max(2, at.Y));
                using var back = new SolidBrush(Color.FromArgb(220, 0, 0, 0));
                g.FillRectangle(back, new Rectangle(at, size));
                TextRenderer.DrawText(g, text, font, at, Theme.Bright);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) font.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
