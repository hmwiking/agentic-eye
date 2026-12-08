using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AgenticEye.Clip;
using AgenticEye.Protocol;

namespace AgenticEye.UI
{
    /// <summary>
    /// Visar exakt vad som lämnar VM:n innan det skickas. Enter skickar, Shift+Enter ger ny rad, Esc avbryter.
    /// Ligger alltid överst, så att man kan dra filer hit och titta i andra fönster medan den är öppen.
    /// Med kod (TIA Portal, SIMOTION SCOUT) samlar den: varje ny kodkopia medan fönstret är öppet läggs
    /// till (se AddCode). Urklippet bevakas bara då, och bara editorernas format läses. Annat läggs till bara när användaren
    /// själv klistrar in: Ctrl+V bifogar bild, filer eller TIA-kod (text klistras i kommentaren som
    /// vanligt), Ctrl+Shift+V bifogar text som fil.
    /// </summary>
    internal sealed class PreviewForm : TerminalForm
    {
        private readonly TextBox comment;
        private readonly Label status;
        private readonly Label hint;
        private readonly Label meta;
        private readonly string metaBase;
        private readonly Image? image;
        private readonly TextBox? listing;
        private readonly List<CodeCopy> codeCopies = new List<CodeCopy>();
        private readonly Timer clipboardDelay = new Timer { Interval = 150 };
        private const string Hint = "enter skicka · ctrl+v bifoga · esc avbryt";
        private bool listening;

        /// <summary>Förhandsvisningen samlar kodkopior.</summary>
        public bool CollectsCode => codeCopies.Count > 0;

        public OutgoingMessage Message { get; }

        public PreviewForm(OutgoingMessage message, Image? image, string? text, StatusSnapshot link, CodeCopy? code = null)
        {
            Message = message;
            this.image = image;
            if (code != null) codeCopies.Add(code);
            TopMost = true;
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
                listing = box;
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
            hint = MakeLabel(code != null ? $"kopiera fler i {(code.Family == "TIA" ? "TIA" : "SCOUT")} · " + Hint : Hint, Theme.Dim, 9f);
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
            clipboardDelay.Tick += (_, _) =>
            {
                clipboardDelay.Stop();
                CollectFromClipboard();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (CollectsCode) Listen();
        }

        /// <summary>Bevaka urklippet efter fler kodkopior. Bara när förhandsvisningen har kod.</summary>
        private void Listen()
        {
            if (listening || !IsHandleCreated) return;
            listening = Native.AddClipboardFormatListener(Handle);
            if (!listening)
            {
                AppLog.Write($"förhandsvisning: kan inte bevaka urklippet (fel {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (listening) Native.RemoveClipboardFormatListener(Handle);
            listening = false;
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            // TIA renderar sina format först när någon frågar: vänta en stund innan urklippet läses.
            if (m.Msg == Native.WM_CLIPBOARDUPDATE && listening)
            {
                clipboardDelay.Stop();
                clipboardDelay.Start();
            }
            base.WndProc(ref m);
        }

        private void CollectFromClipboard()
        {
            CodeCopy? code;
            string? problem;
            try
            {
                code = ClipboardIo.ReadCode(out problem);
            }
            catch (Exception e)
            {
                AppLog.Error("förhandsvisning: urklippet", e);
                return;
            }
            if (code == null)
            {
                // Annat än kod (ett taggnamn, en text) påverkar inte samlingen.
                if (problem != null) Flash("✗ krypterat nätverk, inte tillagt: skicka en skärmdump", Theme.Amber);
                return;
            }
            AddCode(code);
        }

        /// <summary>
        /// Lägger till en kodkopia, om den inte redan finns med, och bygger om bilagorna: en per familj
        /// (tia-clipboard.xml, simotion-clipboard.txt).
        /// </summary>
        public void AddCode(CodeCopy code)
        {
            if (codeCopies.Exists(c => c.Key == code.Key))
            {
                Flash("redan med", Theme.Dim);
                return;
            }
            codeCopies.Add(code);
            Listen();
            Message.Attachments.RemoveAll(a => Array.IndexOf(CodeClipboard.FileNames, a.Name) >= 0);
            var summaries = new List<string>();
            foreach (var family in codeCopies.GroupBy(c => c.Family))
            {
                var (name, type, content, summary) = CodeClipboard.Build(family.ToList());
                Message.Attachments.Add(new Attachment(name, type, System.Text.Encoding.UTF8.GetBytes(content)));
                summaries.Add(summary);
            }
            if (listing != null) listing.Text = string.Join("\n\n", summaries).Replace("\n", "\r\n");
            string? tooBig = OutboxWriter.Problem(Message);
            Flash(tooBig ?? $"+ tillagt · {codeCopies.Count} kopior", tooBig == null ? Theme.Bright : Theme.Amber);
            UpdateMeta();
            AppLog.Write($"förhandsvisning: kodkopia {codeCopies.Count} tillagd ({code.Describe})");
        }

        private void Flash(string text, Color color)
        {
            hint.Text = text + " · " + Hint;
            hint.ForeColor = color;
        }

        /// <summary>
        /// Ctrl+V: bifogar det som ligger i urklippet. Ger false för text utan Shift, som då klistras in
        /// i kommentaren som vanligt (det är användarens egna ord).
        /// </summary>
        private bool PasteAttachment(bool textAsFile)
        {
            ClipContent content;
            try
            {
                content = ClipboardIo.Read();
            }
            catch (Exception e)
            {
                Flash($"✗ {e.Message}", Theme.Amber);
                return true;
            }

            if (content.Code != null)
            {
                AddCode(content.Code);
                return true;
            }
            if (content.CodeProblem != null)
            {
                Flash("✗ krypterat nätverk, inte tillagt: skicka en skärmdump", Theme.Amber);
                return true;
            }

            var taken = Message.Attachments.ConvertAll(a => a.Name);
            string added;
            if (content.Files.Count > 0)
            {
                string listingText = TrayContext.AttachFiles(Message, content.Files);
                TrayContext.WarnAboutFiles(listingText);
                added = $"{content.Files.Count} fil{(content.Files.Count == 1 ? "" : "er")}";
            }
            else if (content.Image != null)
            {
                string name = SafePaths.SanitizeName("clipboard.png", taken);
                Message.Attachments.Add(new Attachment(name, "image/png", AgenticEye.Capture.ScreenCapture.ToPng(content.Image)));
                added = $"{name} ({content.Image.Width}×{content.Image.Height})";
                content.Image.Dispose();
            }
            else if (content.Text != null && textAsFile)
            {
                string name = SafePaths.SanitizeName("clipboard.txt", taken);
                Message.Attachments.Add(new Attachment(name, "text/plain", System.Text.Encoding.UTF8.GetBytes(content.Text)));
                added = $"{name} ({content.Text.Length} tecken)";
            }
            else if (content.Text != null)
            {
                return false;
            }
            else
            {
                Flash("urklippet är tomt", Theme.Dim);
                return true;
            }

            string? problem = OutboxWriter.Problem(Message);
            Flash(problem ?? $"+ {added}", problem == null ? Theme.Bright : Theme.Amber);
            UpdateMeta();
            AppLog.Write($"förhandsvisning: bifogade {added} med Ctrl+V");
            return true;
        }

        /// <summary>Skickar som om Enter tryckts (snabbkommandot för urklippet igen när fönstret samlar).</summary>
        public void Submit()
        {
            Message.Comment = comment.Text.Trim();
            DialogResult = DialogResult.OK;
            Close();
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
                hint.Text = problem ?? Hint;
                hint.ForeColor = problem == null ? Theme.Dim : Theme.Amber;
                TrayContext.WarnAboutFiles(listing);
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

            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert))
            {
                if (PasteAttachment(textAsFile: false)) return true;
            }

            if (keyData == (Keys.Control | Keys.Shift | Keys.V))
            {
                PasteAttachment(textAsFile: true);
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
            if (disposing)
            {
                image?.Dispose();
                clipboardDelay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
