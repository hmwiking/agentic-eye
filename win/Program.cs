using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AgenticEye
{
    internal static class Program
    {
        private const string MutexName = @"Local\agentic-eye";
        private const string ShowEventName = @"Local\agentic-eye-show-settings";

        [STAThread]
        private static int Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => Fatal("UI-tråden", e.Exception, exit: false);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Fatal("bakgrundstråd", e.ExceptionObject as Exception, exit: true);

            try
            {
                return Run(args);
            }
            catch (Exception e)
            {
                Fatal("start", e, exit: true);
                return 1;
            }
        }

        private static int Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var startConfig = Config.Load();
            AppLog.ShareRoot = startConfig.ShareProblem() == null ? startConfig.SharePath : null;
            string version = typeof(Program).Assembly.GetName().Version.ToString(3);
            AppLog.Write($"start v{version} · {OsInfo.Name} {OsInfo.Version} · {Install.CurrentExe} · args: {string.Join(" ", args)}");

            // Efter installation: vänta tills den gamla kopian har avslutats och släppt mutexen.
            int waitIndex = Array.IndexOf(args, "--wait-pid");
            if (waitIndex >= 0 && waitIndex + 1 < args.Length && int.TryParse(args[waitIndex + 1], out int pid))
            {
                try { Process.GetProcessById(pid).WaitForExit(10000); } catch (ArgumentException) { }
            }

            if (Array.IndexOf(args, "--diagnose") >= 0)
            {
                var problems = new Dictionary<string, string>();
                foreach (var pair in startConfig.Hotkeys)
                {
                    string? error = Hotkeys.Parse(pair.Value, out _, out _);
                    if (error != null) problems[pair.Key] = error;
                }

                string path = Diagnostics.Write(startConfig, problems);
                MessageBox.Show($"Diagnosen sparades i\n{path}\n\n(Registreringen av snabbkommandon testas bara i appen: Inställningar → Diagnos.)",
                    "agentic-eye", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            using var mutex = new Mutex(true, MutexName, out bool first);
            using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            if (!first && !TakeOver(mutex, showSettings))
            {
                return 0;
            }

            try
            {
                Install.UpdateAutostart();
            }
            catch (Exception e)
            {
                AppLog.Error("autostart", e);
            }

            var context = new TrayContext(startHidden: Array.IndexOf(args, Install.TrayFlag) >= 0);
            var listener = new Thread(() =>
            {
                try
                {
                    while (showSettings.WaitOne())
                    {
                        context.ShowMainFromOtherInstance();
                    }
                }
                catch (ObjectDisposedException)
                {
                    // Appen avslutas.
                }
            }) { IsBackground = true, Name = "show-settings" };
            listener.Start();
            Application.Run(context);
            AppLog.Write("avslutad");
            return 0;
        }

        /// <summary>
        /// En annan instans kör redan. Fråga i stället för att tyst avsluta: en gammal kopia (till exempel
        /// den installerade, som autostartar) eller en som hängt sig ska gå att ersätta.
        /// Returnerar true om den här instansen tog över.
        /// </summary>
        private static bool TakeOver(Mutex mutex, EventWaitHandle showSettings)
        {
            var others = new List<Process>();
            // Exe-filen kan heta agentic-eye-<version>-<sha>.exe (se tools/deploy.sh).
            foreach (var p in Process.GetProcesses())
            {
                if (p.Id != Process.GetCurrentProcess().Id
                    && p.ProcessName.StartsWith("agentic-eye", StringComparison.OrdinalIgnoreCase))
                {
                    others.Add(p);
                }
            }

            string where = others.Count == 0 ? "okänd process" : string.Join("\n", others.ConvertAll(Describe));
            AppLog.Write($"en instans kör redan: {where.Replace('\n', ';')}");
            var answer = MessageBox.Show(
                $"agentic-eye körs redan:\n{where}\n\nJa: avsluta den och starta den här.\nNej: visa fönstret i den som kör.",
                "agentic-eye", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.No)
            {
                showSettings.Set();
                return false;
            }

            if (answer != DialogResult.Yes)
            {
                return false;
            }

            foreach (var p in others)
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(5000);
                }
                catch (Exception e)
                {
                    AppLog.Error($"avsluta PID {p.Id}", e);
                }
            }

            try
            {
                if (mutex.WaitOne(5000)) return true;
            }
            catch (AbandonedMutexException)
            {
                // Den gamla dog med mutexen: den är nu vår.
                return true;
            }

            MessageBox.Show("Den gamla instansen gick inte att avsluta. Avsluta agentic-eye.exe i Aktivitetshanteraren.",
                "agentic-eye", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        private static string Describe(Process p)
        {
            string path = "?";
            try { path = p.MainModule?.FileName ?? "?"; } catch (Exception) { }
            string started = "?";
            try { started = p.StartTime.ToString("HH:mm"); } catch (Exception) { }
            return $"PID {p.Id}, startad {started}, {path}";
        }

        private static void Fatal(string where, Exception? e, bool exit)
        {
            AppLog.Write($"FEL i {where}: {e}");
            try
            {
                MessageBox.Show($"agentic-eye stötte på ett fel ({where}):\n\n{e?.Message}\n\nDetaljer i {AppLog.LocalPath}",
                    "agentic-eye", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception)
            {
                // Inget att göra.
            }

            if (exit) Environment.Exit(1);
        }
    }
}
