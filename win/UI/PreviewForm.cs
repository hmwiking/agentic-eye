using System;
using System.Drawing;
using System.Windows.Forms;
using AgenticEye.Protocol;

namespace AgenticEye.UI
{
    /// <summary>
    /// Visar exakt vad som lämnar VM:n innan det skickas. Enter skickar, Shift+Enter ger ny rad, Esc avbryter.
    /// </summary>
    internal sealed class PreviewForm : TerminalForm
    {
        private readonly TextBox comment;
        private readonly Label status;
        private readonly Label hint;
        private readonly Label meta;
        private readonly string metaBase;
        private readonly Image? image;

        public OutgoingMessage Message { get; }

        public PreviewForm(OutgoingMessage message, Image? image, string? text, StatusSnapshot link)
        {
            Message = message;
            this.image = image;
            Heading = message.Kind switch
            {
                "screenshot" => "SKICKA SKÄRMDUMP TILL AGENTEN",
                "clipboard" => "SKICKA URKLIPPET TILL AGENTEN",
                "selection" => "SKICKA MARKERINGEN TILL AGENTEN",
                _ => "MEDDELANDE TILL AGENTEN",
            };
            KeyPreview = true;
            ShowInTaskbar = true;
            Text = "agentic-eye · " + Heading.ToLowerInvariant();
            bool hasContent = image != null || text != null;
            PlaceOnCursorScreen(hasContent ? 0.6 : 0.4, hasContent ? 0.7 : 0.3);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.Transparent,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, hasContent ? 100 : 0));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, hasContent ? 80 : 140));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            if (image != null)
            {
                var picture = new PictureBox
                {
                    Image = image,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    Dock = DockStyle.Fill,
                    BackColor = Color.Black,
                    BorderStyle = BorderStyle.FixedSingle,
                };
                layout.Controls.Add(picture, 0, 0);
            }
            else if (text != null)
            {
                var box = MakeTextBox(multiline: true);
                box.ReadOnly = true;
                box.ScrollBars = ScrollBars.Both;
                box.WordWrap = false;
                box.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
                box.ForeColor = Theme.Pale;
                box.Dock = DockStyle.Fill;
                layout.Controls.Add(box, 0, 0);
            }
            else
            {
                layout.Controls.Add(new Panel { Height = 0, BackColor = Color.Transparent }, 0, 0);
            }

            var size = image != null ? $"{image.Width}×{image.Height} px · " : text != null ? $"{text.Length} tecken · " : "";
            var source = string.IsNullOrEmpty(message.WindowTitle) ? "" : $"fönster: {Trim(message.WindowTitle!, 60)}";
            metaBase = $"{size}{source}";
            meta = MakeLabel(metaBase, Theme.Dim, 9f);
            meta.Margin = new Padding(0, 6, 0, 4);
            layout.Controls.Add(meta, 0, 1);

            var commentRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = new Padding(0) };
            commentRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            commentRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var prompt = MakeLabel(">", Theme.Bright, 12f, FontStyle.Bold);
            prompt.Margin = new Padding(0, 2, 4, 0);
            comment = MakeTextBox(multiline: true);
            comment.Dock = DockStyle.Fill;
            comment.BorderStyle = BorderStyle.None;
            comment.AcceptsReturn = false;
            comment.ScrollBars = ScrollBars.Vertical;
            commentRow.Controls.Add(prompt, 0, 0);
            commentRow.Controls.Add(comment, 1, 0);
            layout.Controls.Add(commentRow, 0, 2);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, BackColor = Color.Transparent };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hint = MakeLabel("enter skicka · shift+enter ny rad · esc avbryt", Theme.Dim, 9f);
            status = MakeLabel("", Theme.Dim, 9f);
            footer.Controls.Add(hint, 0, 0);
            footer.Controls.Add(status, 1, 0);
            layout.Controls.Add(footer, 0, 3);

            ShowLink(link);
            UpdateMeta();

            // Dra filer från Utforskaren till fönstret för att bifoga dem.
            AllowDrop = true;
            foreach (Control c in AllControls(this)) c.AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            foreach (Control c in AllControls(this))
            {
                c.DragEnter += OnDragEnter;
                c.DragDrop += OnDragDrop;
            }
            Shown += (_, _) =>
            {
                Activate();
                comment.Focus();
            };
        }

        private static System.Collections.Generic.IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control child in AllControls(c)) yield return child;
            }
        }

        private void OnDragEnter(object? sender, DragEventArgs e)
        {
            e.Effect = e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object? sender, DragEventArgs e)
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files) return;
            try
            {
                string listing = TrayContext.AttachFiles(Message, files);
                AppLog.Write($"bifogade {files.Length} filer via dra och släpp");
                string? problem = OutboxWriter.Problem(Message);
                hint.Text = problem ?? "enter skicka · shift+enter ny rad · esc avbryt";
                hint.ForeColor = problem == null ? Theme.Dim : Theme.Amber;
                if (listing.Contains("✗")) ToastForm.Show("bifoga", listing, ToastLevel.Warn);
                UpdateMeta();
            }
            catch (Exception ex)
            {
                ToastForm.Show("bifoga", ex.Message, ToastLevel.Error);
            }
        }

        private void UpdateMeta()
        {
            int count = Message.Attachments.Count;
            string files = count == 0 ? "dra filer hit för att bifoga" : $"{count} bilag{(count == 1 ? "a" : "or")}: " + string.Join(", ", Message.Attachments.ConvertAll(a => a.Name));
            meta.Text = (metaBase.Length > 0 ? metaBase + " · " : "") + Trim(files, 120);
        }

        private static string Trim(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        public void ShowLink(StatusSnapshot link)
        {
            (string text, Color color) = link.State switch
            {
                AgentLink.Idle => ($"● {link.AgentName} är ledig", Theme.Bright),
                AgentLink.Working => ($"◐ {link.AgentName} arbetar, väcks när den blir ledig", Theme.Main),
                AgentLink.Blocked => ($"▲ {link.AgentName} väntar på dig i terminalen", Theme.Amber),
                AgentLink.NoAgent => ("○ ingen agent vald på värden", Theme.Amber),
                _ => ("○ ingen kontakt med värden, meddelandet väntar", Theme.Amber),
            };
            status.Text = text;
            status.ForeColor = color;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }

            if (keyData == Keys.Enter)
            {
                Message.Comment = comment.Text.Trim();
                if (Message.Kind == "note" && Message.Comment.Length == 0 && Message.Attachments.Count == 0)
                {
                    hint.Text = "skriv något först";
                    hint.ForeColor = Theme.Amber;
                    return true;
                }

                DialogResult = DialogResult.OK;
                Close();
                return true;
            }

            if (keyData == (Keys.Shift | Keys.Enter))
            {
                comment.SelectedText = Environment.NewLine;
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) image?.Dispose();
            base.Dispose(disposing);
        }
    }
}
