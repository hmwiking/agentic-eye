using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AgenticEye.Clip;

namespace AgenticEye.UI
{
    /// <summary>
    /// Historiken: lista till vänster (egenritad, följer temat), detaljvy till höger, sök och filter
    /// överst, rensning nederst. Listan läser bara meta.json; bilder läses in först när en post markeras.
    /// Inget i historiken startas: filer visas i Utforskaren, aldrig öppnade.
    /// </summary>
    internal sealed class HistoryForm : TerminalForm
    {
        private static readonly (string Key, string Label)[] Filters =
        {
            ("all", "alla"),
            ("out", "skickat"),
            ("in", "från agenten"),
            ("screenshot", "skärmdumpar"),
            ("clip", "urklipp och markeringar"),
            ("notify", "notiser"),
            ("ask", "frågor och svar"),
        };

        private readonly TextBox search;
        private readonly ComboBox filter;
        private readonly Label count;
        private readonly ListBox list;
        private readonly Label header;
        private readonly PictureBox picture;
        private readonly TextBox detail;
        private readonly Button copy;
        private readonly Button reveal;
        private readonly Button delete;
        private readonly Timer reload = new Timer { Interval = 300 };
        private List<HistoryEntry> all = new List<HistoryEntry>();
        private List<HistoryEntry> shown = new List<HistoryEntry>();

        public HistoryForm()
        {
            Heading = "AGENTIC-EYE · HISTORIK";
            Text = "agentic-eye · historik";
            KeyPreview = true;
            ShowInTaskbar = true;
            PlaceOnCursorScreen(0.75, 0.75);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            // Sök och filter.
            var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false };
            search = MakeTextBox();
            search.Width = 320;
            filter = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Black,
                ForeColor = Theme.Bright,
                Font = MonoFont(10f),
                Width = 240,
            };
            foreach (var f in Filters) filter.Items.Add(f.Label);
            filter.SelectedIndex = 0;
            count = MakeLabel("", Theme.Dim, 9f);
            count.Margin = new Padding(8, 6, 0, 0);
            top.Controls.Add(MakeLabel("sök", Theme.Dim, 9f));
            top.Controls.Add(search);
            top.Controls.Add(filter);
            top.Controls.Add(count);
            root.Controls.Add(top, 0, 0);

            // Lista och detaljer.
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Dark,
                SplitterWidth = 3,
                FixedPanel = FixedPanel.Panel1,
            };
            split.Panel1.BackColor = Theme.Background;
            split.Panel2.BackColor = Theme.Background;
            root.Controls.Add(split, 0, 1);

            list = new ListBox
            {
                Dock = DockStyle.Fill,
                DrawMode = DrawMode.OwnerDrawFixed,
                BackColor = Color.Black,
                ForeColor = Theme.Pale,
                BorderStyle = BorderStyle.None,
                Font = MonoFont(9.5f),
                IntegralHeight = false,
                SelectionMode = SelectionMode.One,
            };
            list.ItemHeight = list.Font.Height * 2 + 8;
            list.DrawItem += DrawItem;
            list.SelectedIndexChanged += (_, _) => ShowSelected();
            list.HandleCreated += (_, _) => Native.DarkControl(list.Handle);
            split.Panel1.Controls.Add(list);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Color.Transparent, Padding = new Padding(8, 0, 0, 0) };
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            split.Panel2.Controls.Add(right);

            header = MakeLabel("", Theme.Bright, 9.5f);
            header.MaximumSize = new Size(2000, 0);
            right.Controls.Add(header, 0, 0);
            picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black, BorderStyle = BorderStyle.FixedSingle };
            right.Controls.Add(picture, 0, 1);
            detail = MakeTextBox(multiline: true);
            detail.ReadOnly = true;
            detail.ScrollBars = ScrollBars.Both;
            detail.WordWrap = true;
            detail.ForeColor = Theme.Pale;
            detail.Dock = DockStyle.Fill;
            detail.HandleCreated += (_, _) => Native.DarkControl(detail.Handle);
            right.Controls.Add(detail, 0, 2);

            var actions = new FlowLayoutPanel { AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 6, 0, 0) };
            copy = MakeButton("KOPIERA IGEN");
            copy.Click += (_, _) => CopyAgain();
            reveal = MakeButton("VISA I UTFORSKAREN");
            reveal.Click += (_, _) => Reveal();
            delete = MakeButton("TA BORT");
            delete.Click += (_, _) => DeleteSelected();
            actions.Controls.AddRange(new Control[] { copy, reveal, delete });
            right.Controls.Add(actions, 0, 3);

            // Rensa och stäng.
            var bottom = new FlowLayoutPanel { AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 8, 0, 0) };
            var clean = MakeButton("RENSA…");
            var cleanMenu = new ContextMenuStrip { Renderer = new TerminalMenuRenderer(), BackColor = Color.Black, ForeColor = Theme.Pale, Font = MonoFont(9.5f) };
            cleanMenu.Items.Add("äldre än 1 dag", null, (_, _) => Clean("äldre än 1 dag", all.Where(e => e.Time < DateTime.UtcNow.AddDays(-1))));
            cleanMenu.Items.Add("äldre än 7 dagar", null, (_, _) => Clean("äldre än 7 dagar", all.Where(e => e.Time < DateTime.UtcNow.AddDays(-7))));
            cleanMenu.Items.Add("bara skärmdumpar", null, (_, _) => Clean("alla skärmdumpar", all.Where(e => e.Kind == "screenshot")));
            cleanMenu.Items.Add("det som visas nu", null, (_, _) => Clean("det som visas nu", shown));
            cleanMenu.Items.Add(new ToolStripSeparator());
            cleanMenu.Items.Add("allt", null, (_, _) => Clean("hela historiken", all));
            clean.Click += (_, _) => cleanMenu.Show(clean, new Point(0, clean.Height));
            var close = MakeButton("STÄNG");
            close.Click += (_, _) => Close();
            var where = MakeLabel(History.Folder, Theme.Dark, 8.5f);
            where.Margin = new Padding(12, 8, 0, 0);
            bottom.Controls.AddRange(new Control[] { clean, close, where });
            root.Controls.Add(bottom, 0, 2);

            search.TextChanged += (_, _) => ApplyFilter();
            filter.SelectedIndexChanged += (_, _) => ApplyFilter();
            reload.Tick += (_, _) =>
            {
                reload.Stop();
                Reload();
            };
            History.Changed += OnHistoryChanged;
            Shown += (_, _) =>
            {
                split.SplitterDistance = Math.Max(300, ClientSize.Width * 2 / 5);
                Reload();
                search.Focus();
            };
        }

        /// <summary>Kan komma från en bakgrundstråd: läs om lite senare, på UI-tråden.</summary>
        private void OnHistoryChanged()
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    reload.Stop();
                    reload.Start();
                }));
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void Reload()
        {
            string? selected = Selected?.Id;
            all = History.List();
            ApplyFilter(selected);
        }

        private void ApplyFilter(string? keep = null)
        {
            keep ??= Selected?.Id;
            string key = Filters[Math.Max(0, filter.SelectedIndex)].Key;
            string[] words = search.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            shown = all.Where(e => Matches(e, key) && words.All(w => e.SearchText.Contains(w))).ToList();

            list.BeginUpdate();
            list.Items.Clear();
            foreach (var e in shown) list.Items.Add(e);
            list.EndUpdate();
            int index = keep == null ? -1 : shown.FindIndex(e => e.Id == keep);
            if (index < 0 && shown.Count > 0) index = 0;
            list.SelectedIndex = index;
            ShowSelected(); // också när markeringen är densamma: statusen kan ha ändrats

            long bytes = all.Sum(e => e.Bytes);
            count.Text = shown.Count == all.Count
                ? $"{all.Count} poster · {Bytes(bytes)}"
                : $"{shown.Count} av {all.Count} poster · {Bytes(bytes)}";
        }

        private static bool Matches(HistoryEntry e, string key) => key switch
        {
            "out" => e.Outgoing,
            "in" => !e.Outgoing,
            "screenshot" => e.Kind == "screenshot",
            "clip" => e.Kind == "clipboard" || e.Kind == "selection" || e.Kind == "clip",
            "notify" => e.Kind == "notify",
            "ask" => e.Kind == "ask" || e.Kind == "answer",
            _ => true,
        };

        private HistoryEntry? Selected => list.SelectedItem as HistoryEntry;

        // ------------------------------------------------------------ listan

        private void DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            var entry = (HistoryEntry)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(selected ? Theme.Dark : Color.Black))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            var g = e.Graphics;
            int x = e.Bounds.X + 6, y = e.Bounds.Y + 4, line = list.Font.Height;
            // Mät utan EndEllipsis: med en tom storlek kortas texten till nästan ingenting, och delarna
            // ritades då ovanpå varandra.
            var measure = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            var flags = measure | TextFormatFlags.EndEllipsis;
            var unbounded = new Size(int.MaxValue, int.MaxValue);
            string time = entry.Time == DateTime.MinValue ? "?" : entry.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            string kind = $"{(entry.Outgoing ? "→" : "←")} {KindLabel(entry)}";
            string status = StatusLabel(entry);
            int timeWidth = TextRenderer.MeasureText(g, time, list.Font, unbounded, measure).Width;
            int gap = TextRenderer.MeasureText(g, "  ", list.Font, unbounded, measure).Width;
            int statusWidth = TextRenderer.MeasureText(g, status, list.Font, unbounded, measure).Width;
            int right = e.Bounds.Right - 6;
            int statusX = right - statusWidth;
            int kindX = x + timeWidth + gap;
            TextRenderer.DrawText(g, time, list.Font, new Rectangle(x, y, timeWidth, line), Theme.Dim, measure);
            TextRenderer.DrawText(g, kind, list.Font, new Rectangle(kindX, y, Math.Max(0, statusX - gap - kindX), line), KindColor(entry), flags);
            TextRenderer.DrawText(g, status, list.Font, new Rectangle(statusX, y, statusWidth, line), StatusColor(entry), measure);

            string summary = Summary(entry);
            var rect = new Rectangle(x, y + line + 1, e.Bounds.Width - 12, line);
            TextRenderer.DrawText(g, summary, list.Font, rect, selected ? Theme.Bright : Theme.Pale, flags);

            using var sep = new Pen(Color.FromArgb(40, Theme.Dim));
            g.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        private static string KindLabel(HistoryEntry e) => e.Kind switch
        {
            "screenshot" => "skärmdump",
            "clipboard" => "urklipp",
            "selection" => "markering",
            "note" => "meddelande",
            "answer" => "svar",
            "notify" => "notis",
            "clip" => "urklipp från agenten",
            "ask" => "fråga",
            _ => e.Kind,
        };

        private static Color KindColor(HistoryEntry e) => e.Kind switch
        {
            "screenshot" => Theme.Main,
            "notify" => e.Level == "warn" || e.Level == "error" ? Theme.Amber : Theme.Bright,
            "ask" or "answer" => Theme.Pale,
            _ => e.Outgoing ? Theme.Mid : Theme.Bright,
        };

        private static string StatusLabel(HistoryEntry e) => e.Status switch
        {
            "written" => "skickat",
            "queued" => "hos värden",
            "sent" => "levererat",
            "read" => "läst",
            "failed" => e.Outgoing ? "inte levererat" : "misslyckades",
            "received" => "mottaget",
            "done" => "visat",
            "answered" => "besvarat",
            _ => e.Status,
        };

        private static Color StatusColor(HistoryEntry e) => e.Status switch
        {
            "failed" => Theme.Amber,
            "read" or "done" or "answered" => Theme.Dim,
            _ => Theme.Main,
        };

        private static string Summary(HistoryEntry e)
        {
            string text = e.Title != null && e.Kind == "notify" ? $"{e.Title}: {e.Text}" : e.Text;
            if (text.Length == 0 && e.Files.Count > 0) text = string.Join(", ", e.Files);
            if (text.Length == 0 && e.WindowTitle != null) text = e.WindowTitle;
            return text.Replace("\r", " ").Replace("\n", " ");
        }

        // ------------------------------------------------------------ detaljer

        private void ShowSelected()
        {
            var old = picture.Image;
            picture.Image = null;
            old?.Dispose();
            var e = Selected;
            copy.Enabled = reveal.Enabled = delete.Enabled = e != null;
            if (e == null)
            {
                header.Text = all.Count == 0 ? "historiken är tom" : "inget matchar sökningen";
                detail.Text = "";
                picture.Visible = false;
                return;
            }

            string time = e.Time == DateTime.MinValue ? "?" : e.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            header.Text = $"{time} · {(e.Outgoing ? "→ skickat" : "← från agenten")} · {KindLabel(e)} · {StatusLabel(e)}";

            string? image = e.Files.FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
            if (image != null && File.Exists(e.FilePath(image)))
            {
                try
                {
                    // Läses till minnet: filen ska inte vara låst om posten tas bort.
                    using var stream = new MemoryStream(File.ReadAllBytes(e.FilePath(image)));
                    using var decoded = Image.FromStream(stream);
                    picture.Image = new Bitmap(decoded);
                }
                catch (Exception)
                {
                    picture.Image = null;
                }
            }

            picture.Visible = picture.Image != null;

            var lines = new List<string>();
            if (e.Title != null) lines.Add($"RUBRIK  {e.Title}");
            if (e.WindowTitle != null || e.Process != null) lines.Add($"FÖNSTER {e.WindowTitle} ({e.Process})");
            string text = TextOf(e);
            if (text.Length > 0)
            {
                if (lines.Count > 0) lines.Add("");
                lines.Add(text);
            }
            if (e.Detail != null)
            {
                lines.Add("");
                lines.Add(e.Status == "answered" ? $"SVAR    {e.Detail}" : $"ORSAK   {e.Detail}");
            }

            if (e.Files.Count > 0)
            {
                lines.Add("");
                lines.Add("FILER");
                foreach (string f in e.Files)
                {
                    long size = File.Exists(e.FilePath(f)) ? new FileInfo(e.FilePath(f)).Length : 0;
                    lines.Add($"  {f}  ({Bytes(size)})");
                }
            }

            detail.Text = string.Join("\r\n", lines).Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        /// <summary>Texten i posten: kommentaren eller agentens text, annars innehållet i clipboard.txt.</summary>
        private static string TextOf(HistoryEntry e)
        {
            if (e.Text.Length > 0) return e.Text;
            string? txt = e.Files.FirstOrDefault(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
            if (txt == null || !File.Exists(e.FilePath(txt))) return "";
            var info = new FileInfo(e.FilePath(txt));
            if (info.Length > 512 * 1024) return $"({txt} är {Bytes(info.Length)}: för stor att visa här)";
            return File.ReadAllText(e.FilePath(txt), System.Text.Encoding.UTF8);
        }

        // ------------------------------------------------------------ åtgärder

        /// <summary>Text, bild eller filer tillbaka i urklippet, i den ordningen.</summary>
        private void CopyAgain()
        {
            var e = Selected;
            if (e == null) return;
            try
            {
                var data = new DataObject();
                string text = TextOf(e);
                string? png = e.Files.FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
                string what;
                if (text.Length > 0 && !(e.Kind == "screenshot" && png != null))
                {
                    data.SetText(text, TextDataFormat.UnicodeText);
                    what = $"{text.Length} tecken";
                }
                else if (png != null && File.Exists(e.FilePath(png)))
                {
                    byte[] bytes = File.ReadAllBytes(e.FilePath(png));
                    using var decoded = Image.FromStream(new MemoryStream(bytes));
                    data.SetImage(new Bitmap(decoded));
                    data.SetData("PNG", false, new MemoryStream(bytes));
                    what = "bilden";
                }
                else if (e.Files.Count > 0)
                {
                    var paths = new StringCollection();
                    foreach (string f in e.Files) if (File.Exists(e.FilePath(f))) paths.Add(e.FilePath(f));
                    data.SetFileDropList(paths);
                    what = $"{paths.Count} fil{(paths.Count == 1 ? "" : "er")}";
                }
                else
                {
                    ToastForm.Show("historik", "posten har inget att kopiera", ToastLevel.Warn);
                    return;
                }

                ClipboardIo.WriteFromAgent(data);
                ToastForm.Show("historik › urklipp", $"ligger nu i urklippet: {what}", ToastLevel.Ok);
            }
            catch (Exception ex)
            {
                ToastForm.Show("historik", ex.Message, ToastLevel.Error);
            }
        }

        /// <summary>Visar postens fil (eller mapp) i Utforskaren. Öppnar aldrig filen.</summary>
        private void Reveal()
        {
            var e = Selected;
            if (e == null) return;
            string? file = e.Files.Select(e.FilePath).FirstOrDefault(File.Exists);
            string args = file != null ? $"/select,\"{file}\"" : $"\"{e.Folder}\"";
            System.Diagnostics.Process.Start("explorer.exe", args);
        }

        private void DeleteSelected()
        {
            var e = Selected;
            if (e == null) return;
            int index = list.SelectedIndex;
            History.Delete(new[] { e });
            all.RemoveAll(x => x.Id == e.Id);
            ApplyFilter(index + 1 < shown.Count ? shown[index + 1].Id : index > 0 ? shown[index - 1].Id : null);
        }

        private void Clean(string what, IEnumerable<HistoryEntry> entries)
        {
            var targets = entries.ToList();
            if (targets.Count == 0)
            {
                ToastForm.Show("rensa", $"{what}: inga poster", ToastLevel.Info);
                return;
            }

            long bytes = targets.Sum(e => e.Bytes);
            string question = $"Ta bort {targets.Count} poster ({Bytes(bytes)}), {what}?\n\n"
                + "Det tas bort på riktigt, inte till papperskorgen, och går inte att ångra.\n"
                + "Rensningen gäller bara VM:n: meddelanden som levererats finns kvar hos värden.";
            if (MessageBox.Show(this, question, "agentic-eye · rensa historiken", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            var (count, freed) = History.Delete(targets);
            Reload();
            ToastForm.Show("rensat", $"{count} poster borttagna ({Bytes(freed)})", ToastLevel.Ok);
        }

        /// <summary>Rensa allt utan att öppna fönstret (från menyn i systemfältet).</summary>
        public static void CleanAll(IWin32Window? owner)
        {
            var targets = History.List();
            if (targets.Count == 0)
            {
                ToastForm.Show("rensa", "historiken är redan tom", ToastLevel.Info);
                return;
            }

            long bytes = targets.Sum(e => e.Bytes);
            string question = $"Ta bort hela historiken, {targets.Count} poster ({Bytes(bytes)})?\n\n"
                + "Det tas bort på riktigt, inte till papperskorgen, och går inte att ångra.\n"
                + "Rensningen gäller bara VM:n: meddelanden som levererats finns kvar hos värden.";
            if (MessageBox.Show(owner, question, "agentic-eye · rensa historiken", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            var (count, freed) = History.Delete(targets);
            ToastForm.Show("rensat", $"{count} poster borttagna ({Bytes(freed)})", ToastLevel.Ok);
        }

        private static string Bytes(long bytes) =>
            bytes < 1024 ? $"{bytes} B" : bytes < 1024 * 1024 ? $"{bytes / 1024.0:0.#} KB" : $"{bytes / 1024.0 / 1024.0:0.#} MB";

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    Close();
                    return true;
                case Keys.Delete when list.Focused:
                    DeleteSelected();
                    return true;
                case Keys.Control | Keys.F:
                    search.Focus();
                    search.SelectAll();
                    return true;
                case Keys.Control | Keys.C when list.Focused:
                    CopyAgain();
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            History.Changed -= OnHistoryChanged;
            reload.Dispose();
            picture.Image?.Dispose();
            base.OnFormClosed(e);
        }
    }
}
