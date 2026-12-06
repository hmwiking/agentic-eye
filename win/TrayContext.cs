using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AgenticEye.Capture;
using AgenticEye.Protocol;
using AgenticEye.UI;

namespace AgenticEye
{
    /// <summary>Ikonen i systemfältet, menyn, snabbkommandona och flödet fånga → förhandsvisa → skicka.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem statusItem;
        private readonly Hotkeys hotkeys;
        private readonly StatusPoller poller;
        private readonly Dictionary<AgentLink, Icon> icons = new Dictionary<AgentLink, Icon>();
        private readonly SynchronizationContext ui;
        private Config config;
        private Dictionary<string, string> hotkeyProblems = new Dictionary<string, string>();
        private PreviewForm? preview;
        private SettingsForm? settings;

        public TrayContext()
        {
            // En dold kontroll ger UI-tråden en SynchronizationContext innan Application.Run.
            using (new Control()) { }
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            config = Config.Load();

            icons[AgentLink.Offline] = PixelIcon.Create(Theme.Offline);
            icons[AgentLink.NoAgent] = PixelIcon.Create(Theme.Dim);
            icons[AgentLink.Idle] = PixelIcon.Create(Theme.Bright);
            icons[AgentLink.Working] = PixelIcon.Create(Theme.Pale);
            icons[AgentLink.Blocked] = PixelIcon.Create(Theme.Amber);

            var menu = new ContextMenuStrip { Renderer = new TerminalMenuRenderer(), BackColor = Color.Black, ForeColor = Theme.Pale };
            menu.Font = TerminalForm.MonoFont(9.5f);
            statusItem = new ToolStripMenuItem("○ ingen kontakt med värden") { Enabled = false };
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            foreach (string action in Config.Actions)
            {
                string a = action;
                menu.Items.Add(new ToolStripMenuItem(Config.ActionLabels[action], null, (_, _) => Run(a)) { Tag = a });
            }

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Inställningar…", null, (_, _) => ShowSettings());
            menu.Items.Add("Avsluta", null, (_, _) => ExitThread());
            menu.Opening += (_, _) => UpdateMenuHotkeys(menu);

            tray = new NotifyIcon
            {
                Icon = icons[AgentLink.Offline],
                Text = "agentic-eye · ingen kontakt med värden",
                ContextMenuStrip = menu,
                Visible = true,
            };
            tray.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) Run("message");
            };

            hotkeys = new Hotkeys();
            hotkeys.Pressed += Run;
            RegisterHotkeys();

            poller = new StatusPoller(() => config.SharePath, ui);
            poller.StatusChanged += OnStatus;
            poller.Receipt += OnReceipt;

            if (!config.Exists || config.ShareProblem() != null)
            {
                ui.Post(_ => ShowSettings(), null);
            }

            if (!config.ShownWelcome)
            {
                config.ShownWelcome = true;
                TrySave();
                string pin = OsInfo.IsWindows11
                    ? "Windows 11 gömmer nya ikoner: Inställningar → Anpassning → Aktivitetsfältet → Andra ikoner, slå på agentic-eye."
                    : "Dra ikonen från överflödet (^) till aktivitetsfältet så syns statusen.";
                ToastForm.Show("agentic-eye är igång", $"Ctrl+Shift+Alt+F skickar en skärmdump, Ctrl+Shift+Alt+N ett meddelande.\n{pin}", ToastLevel.Ok);
            }
        }

        public void ShowSettingsFromOtherInstance() => ui.Post(_ => ShowSettings(), null);

        private void TrySave()
        {
            try { config.Save(); } catch (Exception) { }
        }

        private void RegisterHotkeys()
        {
            hotkeyProblems = hotkeys.RegisterAll(config.Hotkeys);
            foreach (var pair in config.Hotkeys)
            {
                AppLog.Write(hotkeyProblems.TryGetValue(pair.Key, out string? problem)
                    ? $"snabbkommando {pair.Key} ({pair.Value}): MISSLYCKADES: {problem}"
                    : $"snabbkommando {pair.Key} ({pair.Value}): registrerat");
            }
            if (hotkeyProblems.Count > 0)
            {
                var lines = new List<string>();
                foreach (var pair in hotkeyProblems) lines.Add($"{Config.ActionLabels[pair.Key]}: {pair.Value}");
                ToastForm.Show("snabbkommandon", string.Join("\n", lines), ToastLevel.Warn);
            }
        }

        private void UpdateMenuHotkeys(ContextMenuStrip menu)
        {
            foreach (ToolStripItem item in menu.Items)
            {
                if (item is ToolStripMenuItem menuItem && menuItem.Tag is string action)
                {
                    menuItem.ShortcutKeyDisplayString = hotkeyProblems.ContainsKey(action) ? "" : config.Hotkeys[action];
                }
            }
        }

        private void OnStatus(StatusSnapshot status)
        {
            tray.Icon = icons[status.State];
            string text = $"agentic-eye · {status.Detail}";
            tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
            statusItem.Text = status.State switch
            {
                AgentLink.Idle => $"● {status.Detail}",
                AgentLink.Working => $"◐ {status.Detail}",
                AgentLink.Blocked => $"▲ {status.Detail}",
                _ => $"○ {status.Detail}",
            };
            preview?.ShowLink(status);
        }

        private void OnReceipt(string id, string state, string? reason)
        {
            switch (state)
            {
                case "sent":
                    ToastForm.Show("levererat", "Agenten är väckt och läser det du skickade.", ToastLevel.Ok);
                    break;
                case "read":
                    ToastForm.Show("läst", "Agenten har läst meddelandet.", ToastLevel.Info);
                    break;
                case "failed":
                    ToastForm.Show("inte levererat", reason ?? "värden avvisade meddelandet", ToastLevel.Error);
                    break;
            }
        }

        private void Run(string action)
        {
            if (preview != null)
            {
                preview.Activate();
                return;
            }

            try
            {
                switch (action)
                {
                    case "full":
                        CaptureFull();
                        break;
                    case "message":
                        Preview(new OutgoingMessage { Kind = "note" }, null, null);
                        break;
                    default:
                        ToastForm.Show(Config.ActionLabels[action], "Kommer i nästa version av agentic-eye.", ToastLevel.Info);
                        break;
                }
            }
            catch (Exception e)
            {
                AppLog.Error(action, e);
                ToastForm.Show("fel", e.Message, ToastLevel.Error);
            }
        }

        private void CaptureFull()
        {
            var (title, process) = Native.ForegroundInfo();
            var bitmap = ScreenCapture.FullDesktop(out Rectangle bounds);
            var message = new OutgoingMessage
            {
                Kind = "screenshot",
                Capture = "full",
                WindowTitle = title,
                Process = process,
                Rect = new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height },
            };
            message.Attachments.Add(new Attachment("screenshot.png", "image/png", ScreenCapture.ToPng(bitmap)));
            Preview(message, bitmap, null);
        }

        private void Preview(OutgoingMessage message, Image? image, string? text)
        {
            string? problem = OutboxWriter.Problem(message);
            if (problem != null)
            {
                image?.Dispose();
                ToastForm.Show("för stort", problem, ToastLevel.Error);
                return;
            }

            preview = new PreviewForm(message, image, text, poller.Current);
            preview.FormClosed += (_, _) =>
            {
                var form = preview;
                preview = null;
                if (form?.DialogResult == DialogResult.OK) Send(form.Message);
                form?.Dispose();
            };
            preview.Show();
        }

        private void Send(OutgoingMessage message)
        {
            string toAgent = config.ToAgent;
            string? shareProblem = config.ShareProblem();
            if (shareProblem != null)
            {
                ToastForm.Show("inte skickat", shareProblem, ToastLevel.Error);
                return;
            }

            // hgfs kan vara långsamt: skriv i bakgrunden så att UI:t inte fryser.
            Task.Run(() => OutboxWriter.Write(toAgent, message)).ContinueWith(t => ui.Post(_ =>
            {
                if (t.IsFaulted)
                {
                    ToastForm.Show("inte skickat", t.Exception?.GetBaseException().Message ?? "okänt fel", ToastLevel.Error);
                    return;
                }

                poller.Track(t.Result);
                string where = poller.Current.State == AgentLink.Idle ? "" : " Agenten väcks när den blir ledig.";
                ToastForm.Show("skickat", $"{t.Result}{where}", ToastLevel.Info);
            }, null));
        }

        private void ShowSettings()
        {
            if (settings != null)
            {
                settings.Activate();
                return;
            }

            settings = new SettingsForm(config, hotkeyProblems);
            settings.InstallRequested += () =>
            {
                try
                {
                    Install.Run();
                    ExitThread();
                }
                catch (Exception e)
                {
                    ToastForm.Show("installation misslyckades", e.Message, ToastLevel.Error);
                }
            };
            settings.DiagnoseRequested += () =>
            {
                try
                {
                    string path = Diagnostics.Write(config, hotkeyProblems);
                    ToastForm.Show("diagnos sparad", path, ToastLevel.Ok);
                }
                catch (Exception e)
                {
                    ToastForm.Show("diagnos misslyckades", e.Message, ToastLevel.Error);
                }
            };
            settings.FormClosed += (_, _) =>
            {
                bool saved = settings?.DialogResult == DialogResult.OK;
                settings = null;
                if (saved)
                {
                    config = Config.Load();
                    AppLog.ShareRoot = config.ShareProblem() == null ? config.SharePath : null;
                    AppLog.Write($"inställningar sparade, delad mapp: {config.SharePath}");
                    RegisterHotkeys();
                    ToastForm.Show("sparat", config.ShareProblem() ?? $"Delad mapp: {config.SharePath}", config.ShareProblem() == null ? ToastLevel.Ok : ToastLevel.Warn);
                }
            };
            settings.Show();
            settings.Activate();
        }

        protected override void ExitThreadCore()
        {
            poller.Dispose();
            hotkeys.Dispose();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    /// <summary>Menyn i samma stil: svart, grönt, ingen Windows-gradient.</summary>
    internal sealed class TerminalMenuRenderer : ToolStripProfessionalRenderer
    {
        public TerminalMenuRenderer() : base(new TerminalColors()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Theme.Main : e.Item.Selected ? Theme.Bright : Theme.Pale;
            base.OnRenderItemText(e);
        }

        private sealed class TerminalColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Color.Black;
            public override Color ImageMarginGradientBegin => Color.Black;
            public override Color ImageMarginGradientMiddle => Color.Black;
            public override Color ImageMarginGradientEnd => Color.Black;
            public override Color MenuBorder => Theme.Mid;
            public override Color MenuItemBorder => Theme.Dim;
            public override Color MenuItemSelected => Theme.Dark;
            public override Color SeparatorDark => Theme.Dark;
            public override Color SeparatorLight => Color.Black;
        }
    }
}
