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
            var meta = MakeLabel($"{size}{source}", Theme.Dim, 9f);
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
            Shown += (_, _) =>
            {
                Activate();
                comment.Focus();
            };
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
