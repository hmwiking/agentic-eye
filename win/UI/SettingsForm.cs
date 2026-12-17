using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AgenticEye.UI
{
    /// <summary>Delad mapp, snabbkommandon, installation och diagnos.</summary>
    internal sealed class SettingsForm : TerminalForm
    {
        private readonly Config config;
        private readonly Panel scroll;
        private readonly TableLayoutPanel layout;
        private readonly TextBox share;
        private readonly Label shareStatus;
        private readonly Dictionary<string, TextBox> hotkeyBoxes = new Dictionary<string, TextBox>();
        private readonly Dictionary<string, Label> hotkeyStatus = new Dictionary<string, Label>();
        private readonly TextBox historyDays;
        private readonly TextBox historyMegabytes;

        public event Action? InstallRequested;
        public event Action? DiagnoseRequested;

        public SettingsForm(Config config, Dictionary<string, string> problems)
        {
            this.config = config;
            Heading = "AGENTIC-EYE · INSTÄLLNINGAR";
            Text = "agentic-eye · inställningar";
            KeyPreview = true;
            ShowInTaskbar = true;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(760, area.Width - 40), Math.Min(560, area.Height - 40));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);

            // Panelen rullar, inte tabellen: tabellen är precis så hög som sitt innehåll och så bred som
            // panelen, så det går varken att rulla förbi slutet eller i sidled.
            scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.Transparent };
            layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                BackColor = Color.Transparent,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(layout);
            Controls.Add(scroll);

            Section(layout, "DELAD MAPP", "roten som värden ser, med to-agent och to-user i · dra en mapp hit eller välj");
            share = MakeTextBox();
            share.Text = config.SharePath;
            share.Dock = DockStyle.Fill;
            var browse = MakeButton("välj…");
            browse.Click += (_, _) =>
            {
                using var dialog = new FolderBrowserDialog { SelectedPath = share.Text, Description = "Roten för agentic-eye i den delade mappen" };
                if (dialog.ShowDialog(this) == DialogResult.OK) share.Text = dialog.SelectedPath;
            };
            layout.Controls.Add(MakeLabel("mapp", Theme.Dim));
            layout.Controls.Add(share);
            layout.Controls.Add(browse);
            shareStatus = MakeLabel("", Theme.Dim, 9f);
            layout.Controls.Add(new Label { AutoSize = true });
            layout.Controls.Add(shareStatus);
            layout.SetColumnSpan(shareStatus, 2);
            share.TextChanged += (_, _) => CheckShare();
            // Dra en mapp från Utforskaren till rutan. En fil ger mappen den ligger i.
            share.AllowDrop = true;
            share.DragEnter += (_, e) =>
            {
                e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
            };
            share.DragDrop += (_, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
                string path = paths[0];
                share.Text = System.IO.Directory.Exists(path) ? path : System.IO.Path.GetDirectoryName(path) ?? path;
            };
            CheckShare();

            Section(layout, "SNABBKOMMANDON", "Ctrl/Shift/Alt + tangent · inga Win-kombinationer · Ctrl+Alt kräver Shift (AltGr)");
            foreach (string action in Config.Actions)
            {
                var box = MakeTextBox();
                box.Text = config.Hotkeys[action];
                box.Dock = DockStyle.Fill;
                var label = MakeLabel(problems.TryGetValue(action, out string? p) ? $"✗ {p}" : "✓", problems.ContainsKey(action) ? Theme.Amber : Theme.Bright, 9f);
                box.TextChanged += (_, _) =>
                {
                    string? error = Hotkeys.Parse(box.Text, out _, out _);
                    label.Text = error == null ? "· sparas" : $"✗ {error}";
                    label.ForeColor = error == null ? Theme.Dim : Theme.Amber;
                };
                layout.Controls.Add(MakeLabel(Config.ActionLabels[action], Theme.Pale));
                layout.Controls.Add(box);
                layout.Controls.Add(label);
                hotkeyBoxes[action] = box;
                hotkeyStatus[action] = label;
            }

            Section(layout, "HISTORIK", $"allt som skickas och tas emot sparas i klartext i {History.Folder}");
            historyDays = LimitRow(layout, "dagar", config.HistoryDays, 1, "äldre poster tas bort · 0 = ingen gräns");
            historyMegabytes = LimitRow(layout, "MB", config.HistoryMegabytes, Config.MinHistoryMegabytes,
                $"de äldsta tas bort när historiken blir större · minst {Config.MinHistoryMegabytes} · 0 = ingen gräns");

            Section(layout, "SYSTEM", $"{OsInfo.Name} · build {OsInfo.Build} · .NET release {OsInfo.DotNetRelease}");
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
            var save = MakeButton("SPARA");
            save.Click += (_, _) => SaveAndClose();
            var install = MakeButton("INSTALLERA + AUTOSTART");
            install.Click += (_, _) => InstallRequested?.Invoke();
            var diagnose = MakeButton("DIAGNOS");
            diagnose.Click += (_, _) => DiagnoseRequested?.Invoke();
            var close = MakeButton("STÄNG");
            close.Click += (_, _) => Close();
            buttons.Controls.AddRange(new Control[] { save, install, diagnose, close });
            // Knapparna ligger utanför det som rullar, så att SPARA alltid syns.
            Controls.Add(buttons);
            if (Install.IsInstalledCopy)
            {
                install.Enabled = false;
                install.Text = "INSTALLERAD";
            }

            AcceptButton = save;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (layout != null && scroll != null) WrapLabels();
        }

        /// <summary>Radbryter texterna efter fönstrets bredd. Rullningslisten räknas alltid bort.</summary>
        private void WrapLabels()
        {
            int total = scroll.Width - SystemInformation.VerticalScrollBarWidth;
            int[] columns = layout.GetColumnWidths();
            if (columns.Length < 3) return;
            foreach (Control control in layout.Controls)
            {
                if (control is not Label label) continue;
                int span = layout.GetColumnSpan(label);
                int column = layout.GetColumn(label);
                if (column < 0) column = layout.GetPositionFromControl(label).Column;
                if (column == 0 && span == 1) continue;
                int left = column == 0 ? 0 : column == 1 ? columns[0] : columns[0] + columns[1];
                var max = new Size(Math.Max(total - left - label.Margin.Horizontal, 80), 0);
                if (label.MaximumSize != max) label.MaximumSize = max;
            }
        }

        private static void Section(TableLayoutPanel layout, string title, string note)
        {
            var label = MakeLabel($"» {title}", Theme.Bright, 10f, FontStyle.Bold);
            label.Margin = new Padding(0, 12, 0, 0);
            layout.Controls.Add(label);
            layout.SetColumnSpan(label, 3);
            var sub = MakeLabel(note, Theme.Dim, 9f);
            layout.Controls.Add(sub);
            layout.SetColumnSpan(sub, 3);
        }

        private static TextBox LimitRow(TableLayoutPanel layout, string name, int value, int min, string note)
        {
            var box = MakeTextBox();
            box.Text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            box.Dock = DockStyle.Fill;
            var label = MakeLabel(note, Theme.Dim, 9f);
            box.TextChanged += (_, _) =>
            {
                bool ok = ParseLimit(box.Text, min) != null;
                label.Text = ok ? note : min > 1 ? $"✗ 0 eller ett heltal från {min}" : "✗ ett heltal, 0 eller större";
                label.ForeColor = ok ? Theme.Dim : Theme.Amber;
            };
            layout.Controls.Add(MakeLabel(name, Theme.Pale));
            layout.Controls.Add(box);
            layout.Controls.Add(label);
            return box;
        }

        /// <summary>0 (ingen gräns) eller ett heltal från min.</summary>
        private static int? ParseLimit(string text, int min) =>
            int.TryParse(text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n)
                && (n == 0 || n >= min) ? n : null;

        private void CheckShare()
        {
            var probe = new Config { SharePath = share.Text.Trim() };
            string? problem = probe.ShareProblem();
            shareStatus.Text = problem == null ? "✓ hittad" : $"✗ {problem}";
            shareStatus.ForeColor = problem == null ? Theme.Bright : Theme.Amber;
        }

        private void SaveAndClose()
        {
            foreach (var pair in hotkeyBoxes)
            {
                if (Hotkeys.Parse(pair.Value.Text, out _, out _) != null)
                {
                    pair.Value.Focus();
                    return;
                }
            }

            int? days = ParseLimit(historyDays.Text, 1), megabytes = ParseLimit(historyMegabytes.Text, Config.MinHistoryMegabytes);
            if (days == null)
            {
                historyDays.Focus();
                return;
            }

            if (megabytes == null)
            {
                historyMegabytes.Focus();
                return;
            }

            config.HistoryDays = days.Value;
            config.HistoryMegabytes = megabytes.Value;
            config.SharePath = share.Text.Trim();
            foreach (var pair in hotkeyBoxes)
            {
                config.Hotkeys[pair.Key] = pair.Value.Text.Trim();
            }

            config.Save();
            DialogResult = DialogResult.OK;
            Close();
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
    }
}
