using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AgenticEye.Capture;
using AgenticEye.Clip;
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
        private AboutForm? about;
        private readonly MainForm main;
        /// <summary>Huvudfönstret doldes för en skärmdump och tas fram igen när den är klar.</summary>
        private bool restoreMain;
        /// <summary>Notisen om att appen lever kvar visas första gången fönstret döljs, en gång per start.</summary>
        private bool shownHideHint;
        private SettingsForm? settings;
        private HistoryForm? history;
        private RegionOverlay? overlay;
        private readonly CommandInbox commands;

        /// <summary>Meddelanden som följs bara för historiken: svar på frågor ger inga notiser om kvitton.</summary>
        private readonly HashSet<string> quiet = new HashSet<string>();
        private readonly System.Windows.Forms.Timer foregroundTimer = new System.Windows.Forms.Timer { Interval = 400 };

        public TrayContext(bool startHidden)
        {
            // En dold kontroll ger UI-tråden en SynchronizationContext innan Application.Run.
            using (new Control()) { }
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            config = Config.Load();
            ApplyHistoryLimits();
            Task.Run(History.Prune);

            foreach (AgentLink link in Enum.GetValues(typeof(AgentLink)))
            {
                icons[link] = PixelIcon.Create(StatusColor(link));
            }

            main = new MainForm { TopMost = config.MainOnTop, Wedjat = config.HorusEye };
            var menu = new ContextMenuStrip { Renderer = new TerminalMenuRenderer(), BackColor = Color.Black, ForeColor = Theme.Pale };
            menu.Font = TerminalForm.MonoFont(9.5f);
            menu.Items.Add(new ToolStripMenuItem("Visa ögat", null, (_, _) => main.Reveal()) { Font = TerminalForm.MonoFont(9.5f, FontStyle.Bold) });
            statusItem = new ToolStripMenuItem("○ ingen kontakt med värden") { Enabled = false };
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            foreach (string action in Config.Actions)
            {
                string a = action;
                menu.Items.Add(new ToolStripMenuItem(Config.ActionLabels[action], null, (_, _) => Run(a)) { Tag = a });
            }

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Historik…", null, (_, _) => ShowHistory());
            menu.Items.Add("Rensa historiken…", null, (_, _) => HistoryForm.CleanAll(null));
            menu.Items.Add(new ToolStripSeparator());
            var onTop = new ToolStripMenuItem("Ögat alltid överst") { Checked = config.MainOnTop };
            onTop.Click += (_, _) =>
            {
                config.MainOnTop = !config.MainOnTop;
                onTop.Checked = config.MainOnTop;
                main.TopMost = config.MainOnTop;
                foreach (Form? f in new Form?[] { settings, history, about }) if (f != null) f.TopMost = config.MainOnTop;
                TrySave();
            };
            menu.Items.Add(onTop);
            menu.Items.Add("Inställningar…", null, (_, _) => ShowSettings());
            menu.Items.Add("Om agentic-eye…", null, (_, _) => ShowAbout());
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
                if (e.Button == MouseButtons.Left) main.Reveal();
            };

            main.Requested += OnMainRequest;
            main.HiddenByUser += () =>
            {
                AppLog.Write("huvudfönstret doldes");
                if (shownHideHint) return;
                shownHideHint = true;
                ToastForm.Show("agentic-eye lever kvar", "Ögat vakar i systemfältet. Visa ögat eller Avsluta finns i menyn där.", ToastLevel.Info);
            };
            if (!startHidden)
            {
                ui.Post(_ => main.Reveal(), null);
            }

            foregroundTimer.Tick += (_, _) => TrackForeground();
            foregroundTimer.Start();

            hotkeys = new Hotkeys();
            hotkeys.Pressed += Run;
            RegisterHotkeys();

            poller = new StatusPoller(() => config.SharePath, ui);
            poller.StatusChanged += OnStatus;
            poller.Receipt += OnReceipt;
            commands = new CommandInbox(() => config.SharePath, ui, RunCommand);
            ActionRunner.AnswerWritten += id => ui.Post(_ =>
            {
                quiet.Add(id);
                poller.Track(id);
            }, null);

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

        public void ShowMainFromOtherInstance() => ui.Post(_ => main.Reveal(), null);

        /// <summary>Färgen för statusen: i ikonen och i huvudfönstrets öga.</summary>
        private static Color StatusColor(AgentLink link) => link switch
        {
            AgentLink.NoAgent => Theme.Dim,
            AgentLink.Idle => Theme.Bright,
            AgentLink.Working => Theme.Pale,
            AgentLink.Blocked => Theme.Amber,
            _ => Theme.Offline,
        };

        private void OnMainRequest(string what)
        {
            switch (what)
            {
                case "message":
                    Run("message");
                    break;
                case "screenshot":
                    // Fönstret ska inte med på bilden: dölj det och vänta tills Windows har ritat om.
                    restoreMain = true;
                    main.Hide();
                    var wait = new System.Windows.Forms.Timer { Interval = 250 };
                    wait.Tick += (_, _) =>
                    {
                        wait.Dispose();
                        Run("region");
                        if (overlay == null) RestoreMain();
                    };
                    wait.Start();
                    break;
                case "settings":
                    ShowSettings();
                    break;
                case "history":
                    ShowHistory();
                    break;
                case "about":
                    ShowAbout();
                    break;
            }
        }

        private void RestoreMain()
        {
            if (!restoreMain) return;
            restoreMain = false;
            main.Reveal();
        }

        private void ApplyHistoryLimits()
        {
            History.KeepDays = config.HistoryDays;
            History.MaxMegabytes = config.HistoryMegabytes;
        }

        /// <summary>Utför agentens kommando och för in det och utfallet i historiken.</summary>
        private static string? RunCommand(IncomingCommand command)
        {
            History.RecordIncoming(command);
            var complete = command.Complete;
            command.Complete = problem =>
            {
                History.SetStatus(command.Id, problem == null ? "done" : "failed", problem);
                complete(problem);
            };
            return ActionRunner.Run(command);
        }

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
            main.ShowStatus(status.State, statusItem.Text, StatusColor(status.State));
        }

        private void OnReceipt(string id, string state, string? reason)
        {
            Task.Run(() => History.SetStatus(id, state, reason));
            if (quiet.Contains(id))
            {
                if (state == "read" || state == "failed") quiet.Remove(id);
                return;
            }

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
            if (preview != null && preview.CollectsCode && (action == "clipboard" || action == "selection"))
            {
                // Samlar förhandsvisningen kod skickar samma snabbkommando allt som samlats.
                AppLog.Write($"{action}: skickar de samlade kodkopiorna");
                preview.Submit();
                return;
            }

            if (preview != null)
            {
                AppLog.Write($"{action}: ignorerat, en förhandsvisning är redan öppen");
                preview.Activate();
                return;
            }

            if (overlay != null)
            {
                AppLog.Write($"{action}: ignorerat, utsnittet är redan öppet");
                return;
            }

            try
            {
                switch (action)
                {
                    case "full":
                        CaptureFull();
                        break;
                    case "window":
                        CaptureWindow();
                        break;
                    case "region":
                        CaptureRegion();
                        break;
                    case "clipboard":
                        SendContent("clipboard", ClipboardIo.Read(), "urklippet är tomt (eller innehåller något annat än TIA-kod, text, bild eller filer)");
                        break;
                    case "selection":
                        var grabbed = SelectionGrabber.Grab();
                        if (grabbed.Problem != null)
                        {
                            AppLog.Write($"markering: {grabbed.Problem}");
                            ToastForm.Show("markering", grabbed.Problem, ToastLevel.Warn);
                            return;
                        }

                        SendContent("selection", grabbed.Content, "inget markerat");
                        break;
                    case "message":
                        Preview(new OutgoingMessage { Kind = "note" }, null, null);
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
            PreviewScreenshot("full", bitmap, bounds, title, process);
        }

        /// <summary>
        /// Förgrundsfönstret. Från menyn är förgrunden aktivitetsfältet, så då används fönstret som
        /// hade fokus innan (se TrackForeground).
        /// </summary>
        private void CaptureWindow()
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (!IsUserWindow(hwnd)) hwnd = lastForeground;
            var (title, process) = Native.WindowInfo(hwnd);
            var bitmap = ScreenCapture.Window(hwnd, out Rectangle bounds);
            PreviewScreenshot("window", bitmap, bounds, title, process);
        }

        private void CaptureRegion()
        {
            var (title, process) = Native.ForegroundInfo();
            overlay = new RegionOverlay();
            overlay.Selected += (bitmap, bounds) =>
            {
                overlay?.Dispose();
                overlay = null;
                PreviewScreenshot("region", bitmap, bounds, title, process);
            };
            overlay.Cancelled += () =>
            {
                AppLog.Write("utsnitt: avbrutet");
                overlay?.Dispose();
                overlay = null;
                RestoreMain();
            };
            overlay.Show();
        }

        private void PreviewScreenshot(string capture, Bitmap bitmap, Rectangle bounds, string title, string process)
        {
            var message = new OutgoingMessage
            {
                Kind = "screenshot",
                Capture = capture,
                WindowTitle = title,
                Process = process,
                Rect = new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height },
            };
            message.Attachments.Add(new Attachment("screenshot.png", "image/png", ScreenCapture.ToPng(bitmap)));
            Preview(message, bitmap, null);
        }

        /// <summary>Urklipp eller markering: text blir clipboard.txt, en bild clipboard.png, filer bifogas.</summary>
        private void SendContent(string kind, ClipContent content, string emptyMessage)
        {
            if (content.IsEmpty && content.CodeProblem != null)
            {
                ToastForm.Show("TIA Portal", content.CodeProblem, ToastLevel.Warn);
                return;
            }

            if (content.IsEmpty)
            {
                ToastForm.Show(Config.ActionLabels[kind], emptyMessage, ToastLevel.Warn);
                return;
            }

            var (title, process) = Native.ForegroundInfo();
            var message = new OutgoingMessage { Kind = kind, WindowTitle = title, Process = process };
            string? listing = null;
            if (content.Code != null)
            {
                var (name, type, code, summary) = CodeClipboard.Build(new[] { content.Code });
                message.Attachments.Add(new Attachment(name, type, System.Text.Encoding.UTF8.GetBytes(code)));
                listing = summary;
            }
            else if (content.Text != null)
            {
                message.Attachments.Add(new Attachment("clipboard.txt", "text/plain", System.Text.Encoding.UTF8.GetBytes(content.Text)));
                listing = content.Text;
            }
            else if (content.Image != null)
            {
                message.Attachments.Add(new Attachment("clipboard.png", "image/png", ScreenCapture.ToPng(content.Image)));
            }
            else
            {
                listing = AttachFiles(message, content.Files);
                WarnAboutFiles(listing);
            }

            Preview(message, content.Image, listing, content.Code);
        }

        /// <summary>
        /// En notis när något inte kunde bifogas (✗) eller är ett skript eller en körbar fil (⚠). Det
        /// senare stoppas inte: det kan finnas skäl att skicka det, men det ska inte ske av misstag.
        /// </summary>
        public static void WarnAboutFiles(string listing)
        {
            if (!listing.Contains("✗") && !listing.Contains("⚠")) return;
            string note = listing.Contains("⚠")
                ? "\n⚠ skript och körbara filer skickas som data: agenten kör dem inte, men kontrollera att du menade att skicka dem"
                : "";
            ToastForm.Show("bifoga", listing + note, ToastLevel.Warn);
        }

        /// <summary>Bifogar vanliga filer (inte mappar) och returnerar en lista att visa i förhandsvisningen.</summary>
        public static string AttachFiles(OutgoingMessage message, IEnumerable<string> files)
        {
            var taken = new List<string>();
            foreach (var a in message.Attachments) taken.Add(a.Name);
            var lines = new List<string>();
            foreach (string file in files)
            {
                var info = new System.IO.FileInfo(file);
                if (!info.Exists)
                {
                    lines.Add($"  ✗ {file} (mappar och saknade filer skickas inte)");
                    continue;
                }

                if (info.Length > OutboxWriter.MaxAttachment)
                {
                    lines.Add($"  ✗ {file} (större än 25 MB)");
                    continue;
                }

                string name = SafePaths.SanitizeName(info.Name, taken);
                message.Attachments.Add(new Attachment(name, MimeType(info.Extension), System.IO.File.ReadAllBytes(file)));
                bool risky = SafePaths.IsRisky(name);
                lines.Add($"  {(risky ? "⚠" : "✓")} {name}  ({info.Length / 1024.0:0.#} KB)  ← {file}"
                    + (risky ? "  (skript eller körbar fil)" : ""));
            }

            return "BIFOGADE FILER\n" + string.Join("\n", lines);
        }

        private static string MimeType(string extension) => extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".txt" or ".log" or ".csv" or ".md" or ".xml" or ".json" or ".scl" or ".awl" or ".st" or ".udt" or ".db" => "text/plain",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream",
        };

        private IntPtr lastForeground;

        /// <summary>Minns senaste riktiga fönster med fokus, så att "aktivt fönster" fungerar från menyn.</summary>
        private void TrackForeground()
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (IsUserWindow(hwnd)) lastForeground = hwnd;
        }

        private static bool IsUserWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            string cls = Native.ClassName(hwnd);
            return cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd" && cls != "NotifyIconOverflowWindow"
                && cls != "TopLevelWindowForOverflowXamlIsland" && cls != "Progman" && cls != "WorkerW";
        }

        private void Preview(OutgoingMessage message, Image? image, string? text, CodeCopy? code = null)
        {
            string? problem = OutboxWriter.Problem(message);
            if (problem != null)
            {
                image?.Dispose();
                ToastForm.Show("för stort", problem, ToastLevel.Error);
                return;
            }

            preview = new PreviewForm(message, image, text, poller.Current, code);
            preview.FormClosed += (_, _) =>
            {
                var form = preview;
                preview = null;
                if (form?.DialogResult == DialogResult.OK) Send(form.Message);
                else AppLog.Write($"förhandsvisning ({form?.Message.Kind}): avbruten");
                form?.Dispose();
                RestoreMain();
            };
            preview.Show();
        }

        private void Send(OutgoingMessage message)
        {
            string toAgent = config.ToAgent;
            string? shareProblem = config.ShareProblem();
            if (shareProblem != null)
            {
                AppLog.Write($"skicka ({message.Kind}): MISSLYCKADES: {shareProblem}");
                ToastForm.Show("inte skickat", shareProblem, ToastLevel.Error);
                return;
            }

            // hgfs kan vara långsamt: skriv i bakgrunden så att UI:t inte fryser.
            Task.Run(() =>
            {
                string id = OutboxWriter.Write(toAgent, message);
                History.RecordOutgoing(id, message);
                return id;
            }).ContinueWith(t => ui.Post(_ =>
            {
                if (t.IsFaulted)
                {
                    AppLog.Write($"skicka ({message.Kind}): MISSLYCKADES: {t.Exception?.GetBaseException()}");
                    ToastForm.Show("inte skickat", t.Exception?.GetBaseException().Message ?? "okänt fel", ToastLevel.Error);
                    return;
                }

                AppLog.Write($"skicka ({message.Kind}): {t.Result}, {message.Attachments.Count} bilagor");
                poller.Track(t.Result);
                string where = poller.Current.State == AgentLink.Idle ? "" : " Agenten väcks när den blir ledig.";
                ToastForm.Show("skickat", $"{t.Result}{where}", ToastLevel.Info);
            }, null));
        }

        private void ShowAbout()
        {
            if (about != null)
            {
                about.Activate();
                return;
            }

            about = new AboutForm(config.HorusEye);
            about.GodModeChanged += on =>
            {
                config.HorusEye = on;
                main.Wedjat = on;
                TrySave();
            };
            about.FormClosed += (_, _) =>
            {
                about?.Dispose();
                about = null;
            };
            // Ett fönster som ligger överst skulle annars täcka det som öppnas från det.
            about.TopMost = config.MainOnTop;
            about.Show();
            about.Activate();
        }

        private void ShowHistory()
        {
            if (history != null)
            {
                history.Activate();
                return;
            }

            history = new HistoryForm();
            history.FormClosed += (_, _) =>
            {
                history?.Dispose();
                history = null;
            };
            // Ett fönster som ligger överst skulle annars täcka det som öppnas från det.
            history.TopMost = config.MainOnTop;
            history.Show();
            history.Activate();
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
                    ApplyHistoryLimits();
                    Task.Run(History.Prune);
                    AppLog.ShareRoot = config.ShareProblem() == null ? config.SharePath : null;
                    AppLog.Write($"inställningar sparade, delad mapp: {config.SharePath}");
                    RegisterHotkeys();
                    ToastForm.Show("sparat", config.ShareProblem() ?? $"Delad mapp: {config.SharePath}", config.ShareProblem() == null ? ToastLevel.Ok : ToastLevel.Warn);
                }
            };
            // Ett fönster som ligger överst skulle annars täcka det som öppnas från det.
            settings.TopMost = config.MainOnTop;
            settings.Show();
            settings.Activate();
        }

        protected override void ExitThreadCore()
        {
            main.AllowClose = true;
            main.Close();
            main.Dispose();
            poller.Dispose();
            commands.Dispose();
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
