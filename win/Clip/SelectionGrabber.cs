using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace AgenticEye.Clip
{
    /// <summary>
    /// "Skicka markering": kopierar det som är markerat i förgrundsfönstret utan att användarens urklipp
    /// ändras. Snabbkommandots tangenter måste släppas först, annars blir vår Ctrl+C till
    /// Ctrl+Shift+Alt+C.
    /// </summary>
    internal static class SelectionGrabber
    {
        public sealed class Result
        {
            public ClipContent Content { get; set; } = new ClipContent();
            public string? Problem { get; set; }
        }

        public static Result Grab()
        {
            // 1. Vänta tills Ctrl, Shift, Alt och Win är uppe (högst 1,5 s).
            var wait = Stopwatch.StartNew();
            while (Native.ModifiersDown())
            {
                if (wait.ElapsedMilliseconds > 1500)
                {
                    return new Result { Problem = "släpp snabbkommandots tangenter, så kopieras markeringen" };
                }

                Thread.Sleep(15);
            }

            // 2. Spara urklippet och sekvensnumret, 3. skicka Ctrl+C.
            var snapshot = ClipboardIo.Snapshot();
            uint before = Native.GetClipboardSequenceNumber();
            if (Native.SendCtrlC() != 4)
            {
                return new Result { Problem = "Windows tog inte emot tangenttrycken" };
            }

            // 4. Vänta på att urklippet ändras (högst 0,8 s), läs och återställ.
            var timer = Stopwatch.StartNew();
            while (Native.GetClipboardSequenceNumber() == before && timer.ElapsedMilliseconds < 800)
            {
                Thread.Sleep(20);
                Application.DoEvents();
            }

            if (Native.GetClipboardSequenceNumber() == before)
            {
                string problem = Native.ForegroundIsElevated()
                    ? "fönstret körs som administratör, så Windows släpper inte igenom Ctrl+C. Kopiera själv och skicka urklippet."
                    : "inget markerat (eller så kopierar programmet inte med Ctrl+C). Kopiera själv och skicka urklippet.";
                return new Result { Problem = problem };
            }

            // Vissa program skriver urklippet i flera steg: ge dem en stund.
            Thread.Sleep(60);
            var content = ClipboardIo.Read();
            ClipboardIo.Restore(snapshot);
            return new Result
            {
                Content = content,
                Problem = content.IsEmpty ? "markeringen gick inte att läsa som text, bild eller filer" : null,
            };
        }
    }
}
