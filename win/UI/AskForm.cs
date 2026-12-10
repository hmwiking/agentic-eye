using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AgenticEye.UI
{
    /// <summary>
    /// Agenten frågar (eye ask). Knappar för svarsalternativen, en ruta för fritext om agenten tillåter
    /// det, och en nedräkning. Fönstret tar inte fokus när det dyker upp, så att det inte stjäl
    /// tangenttryck från det användaren skriver i. Ett klick på ett val skickar valet (och fritexten,
    /// om något är skrivet). Esc eller krysset stänger utan att svara.
    /// </summary>
    internal sealed class AskForm : TerminalForm
    {
        private readonly TextBox? freeText;
        private readonly Label countdown;
        private readonly Label questionLabel;
        private readonly Panel questionPanel;
        private readonly FlowLayoutPanel buttons;
        private readonly TableLayoutPanel layout;
        private readonly bool hasChoices;
        private readonly Timer tick = new Timer { Interval = 1000 };
        private readonly DateTime deadline;
        private bool answered;

        /// <summary>Valet (eller null) och fritexten. Anropas en gång, på UI-tråden.</summary>
        public event Action<string?, string>? Answered;

        /// <summary>Stängd utan svar: orsaken.</summary>
        public event Action<string>? Dismissed;

        public AskForm(string question, IList<string> choices, bool allowFree, int timeoutSeconds)
        {
            Heading = "AGENTEN FRÅGAR";
            Text = "agentic-eye · agenten frågar";
            ShowInTaskbar = true;
            TopMost = true;
            KeyPreview = true;
            deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

            hasChoices = choices.Count > 0;
            layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.Transparent,
            };
            // Kolumnen följer fönstrets bredd. Utan stilen växer den till det bredaste innehållet, och
            // då hamnar textrutan och raden längst ner utanför fönstret.
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            // Frågans höjd sätts i FitQuestion, så att en lång fråga aldrig trycker ut knapparna.
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            questionLabel = MakeLabel("> " + question, Theme.Bright, 11f, FontStyle.Bold);
            questionLabel.Location = Point.Empty;
            questionPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 4, 0, QuestionGap),
            };
            questionPanel.Controls.Add(questionLabel);
            layout.Controls.Add(questionPanel, 0, 0);

            if (allowFree)
            {
                freeText = MakeTextBox(multiline: true);
                freeText.Dock = DockStyle.Fill;
                freeText.ScrollBars = ScrollBars.Vertical;
                freeText.AcceptsReturn = false;
                layout.Controls.Add(freeText, 0, 1);
            }

            buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 8, 0, 0),
            };
            for (int i = 0; i < choices.Count; i++)
            {
                string choice = choices[i];
                var button = MakeButton($"[{i + 1}] {choice}");
                button.Click += (_, _) => Answer(choice);
                buttons.Controls.Add(button);
            }

            if (allowFree)
            {
                var send = MakeButton(choices.Count > 0 ? "skicka bara texten ⏎" : "skicka ⏎");
                send.Click += (_, _) => Answer(null);
                buttons.Controls.Add(send);
            }

            layout.Controls.Add(buttons, 0, 2);

            countdown = MakeLabel("", Theme.Dim, 9f);
            countdown.AutoSize = false;
            countdown.AutoEllipsis = true;
            countdown.Dock = DockStyle.Fill;
            countdown.Height = countdown.Font.Height + 6;
            countdown.Margin = new Padding(0, 8, 0, 0);
            layout.Controls.Add(countdown, 0, 3);
            UpdateCountdown();
            tick.Tick += (_, _) => UpdateCountdown();
            tick.Start();
        }

        private const int QuestionGap = 10;

        /// <summary>Fönstret blir så högt som frågan kräver, men ryms alltid på skärmen.</summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int maxHeight = (int)(area.Height * 0.85);
            Width = Math.Min(560, area.Width - 40);
            FitQuestion();

            int line = questionLabel.Font.Height;
            int chrome = Height - layout.ClientSize.Height;
            int fixedPart = chrome + BelowQuestion() + QuestionMargin;
            // Minst tre rader av frågan syns alltid, hur litet användaren än gör fönstret.
            MinimumSize = new Size(Width, Math.Min(fixedPart + 3 * line + FreeTextMin, maxHeight));
            int wanted = fixedPart + QuestionHeight() + (freeText != null ? 100 : 0);
            Height = Math.Min(Math.Max(wanted, 230), maxHeight);
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            FitQuestion();
        }

        private int QuestionMargin => questionPanel.Margin.Vertical;

        private int FreeTextMin => freeText != null ? 64 : 0;

        /// <summary>Frågans hela höjd, radbruten efter bredden som FitQuestion satt.</summary>
        private int QuestionHeight() =>
            questionLabel.GetPreferredSize(new Size(questionLabel.MaximumSize.Width, 0)).Height;

        /// <summary>Höjden på knapparna och nedräkningen.</summary>
        private int BelowQuestion()
        {
            int width = Math.Max(layout.ClientSize.Width - buttons.Margin.Horizontal, 50);
            return buttons.GetPreferredSize(new Size(width, 0)).Height + buttons.Margin.Vertical
                + countdown.Height + countdown.Margin.Vertical;
        }

        /// <summary>
        /// Frågan radbryts efter fönstrets bredd och får den höjd den behöver, men bara det som blir över
        /// när fritexten, knapparna och nedräkningen fått sitt. Resten går att rulla fram.
        /// </summary>
        private void FitQuestion()
        {
            // Anropas även av basklassens konstruktor, innan något är skapat.
            if (layout == null || countdown == null) return;

            int width = layout.ClientSize.Width - questionPanel.Margin.Horizontal
                - SystemInformation.VerticalScrollBarWidth - 2;
            questionLabel.MaximumSize = new Size(Math.Max(width, 50), 0);

            int room = layout.ClientSize.Height - BelowQuestion() - FreeTextMin;
            int wanted = QuestionHeight() + QuestionMargin;
            float height = Math.Max(Math.Min(wanted, room), questionLabel.Font.Height + QuestionMargin);
            if (layout.RowStyles[0].Height != height) layout.RowStyles[0].Height = height;
        }

        /// <summary>Dyker upp utan att ta fokus från fönstret användaren arbetar i.</summary>
        protected override bool ShowWithoutActivation => true;

        private void UpdateCountdown()
        {
            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                Dismiss("ingen svarade innan frågan gick ut");
                return;
            }

            string keys = freeText != null ? "enter skickar texten · shift+enter ny rad · " : "";
            string digits = hasChoices ? "1–9 väljer · " : "";
            countdown.Text = $"svara inom {(int)left.TotalMinutes}:{left.Seconds:00} · {keys}{digits}esc stänger utan svar";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }

            if (freeText != null && freeText.Focused && keyData == Keys.Enter)
            {
                Answer(null);
                return true;
            }

            if (freeText != null && freeText.Focused && keyData == (Keys.Shift | Keys.Enter))
            {
                freeText.SelectedText = Environment.NewLine;
                return true;
            }

            // Sifferknapparna väljer, men bara när man inte skriver i fritextrutan.
            if ((freeText == null || !freeText.Focused) && keyData >= Keys.D1 && keyData <= Keys.D9)
            {
                int index = keyData - Keys.D1;
                if (index < buttons.Controls.Count)
                {
                    var button = (Button)buttons.Controls[index];
                    if (button.Text.StartsWith("[")) button.PerformClick();
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Answer(string? choice)
        {
            string text = freeText?.Text.Trim() ?? "";
            if (choice == null && text.Length == 0)
            {
                freeText?.Focus();
                return;
            }

            if (answered) return;
            answered = true;
            Answered?.Invoke(choice, text);
            Close();
        }

        private void Dismiss(string reason)
        {
            if (answered) return;
            answered = true;
            Dismissed?.Invoke(reason);
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tick.Stop();
            if (!answered)
            {
                answered = true;
                Dismissed?.Invoke("användaren stängde frågan utan att svara");
            }

            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tick.Dispose();
            base.Dispose(disposing);
        }
    }
}
