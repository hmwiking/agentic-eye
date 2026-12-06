using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace AgenticEye
{
    /// <summary>Globala snabbkommandon via RegisterHotKey. Ett misslyckat kommando stoppar inte de andra.</summary>
    internal sealed class Hotkeys : NativeWindow, IDisposable
    {
        private readonly Dictionary<int, string> actions = new Dictionary<int, string>();
        private int nextId = 1;

        public event Action<string>? Pressed;

        public Hotkeys()
        {
            CreateHandle(new CreateParams());
        }

        /// <summary>Tolkar "Ctrl+Shift+Alt+F". Returnerar ett felmeddelande, eller null om det gick bra.</summary>
        public static string? Parse(string text, out uint modifiers, out uint key)
        {
            modifiers = 0;
            key = 0;
            if (string.IsNullOrWhiteSpace(text))
            {
                return "tomt";
            }

            foreach (string raw in text.Split('+'))
            {
                string part = raw.Trim();
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": case "control": modifiers |= Native.MOD_CONTROL; break;
                    case "shift": modifiers |= Native.MOD_SHIFT; break;
                    case "alt": modifiers |= Native.MOD_ALT; break;
                    case "win": case "windows": modifiers |= Native.MOD_WIN; break;
                    default:
                        if (key != 0)
                        {
                            return $"två tangenter: {text}";
                        }

                        if (part.Length == 1 && char.IsLetterOrDigit(part[0]))
                        {
                            key = char.ToUpperInvariant(part[0]);
                        }
                        else if (Enum.TryParse(part, true, out Keys parsed) && parsed != Keys.None)
                        {
                            key = (uint)parsed;
                        }
                        else
                        {
                            return $"okänd tangent '{part}'";
                        }

                        break;
                }
            }

            if (key == 0) return "ingen tangent";
            if (modifiers == 0) return "behöver minst en av Ctrl, Shift och Alt";
            if ((modifiers & Native.MOD_WIN) != 0) return "Win-kombinationer tillhör Windows (Win+Shift+S, Win+V …)";
            if (key == (uint)Keys.PrintScreen) return "PrintScreen öppnar Klippverktyget i Windows 11";
            if ((modifiers & (Native.MOD_CONTROL | Native.MOD_ALT)) == (Native.MOD_CONTROL | Native.MOD_ALT)
                && (key == (uint)Keys.M || key == (uint)Keys.Enter))
            {
                return "FreeRDP (RDP-klienten) tar Ctrl+Alt+M och Ctrl+Alt+Enter själv: välj en annan tangent";
            }
            if ((modifiers & (Native.MOD_CONTROL | Native.MOD_ALT)) == (Native.MOD_CONTROL | Native.MOD_ALT)
                && (modifiers & Native.MOD_SHIFT) == 0)
            {
                return "Ctrl+Alt är AltGr på svenskt tangentbord (och VMwares släpp-kombination): lägg till Shift";
            }

            return null;
        }

        /// <summary>Registrerar alla. Returnerar fel per åtgärd (tom om allt gick bra).</summary>
        public Dictionary<string, string> RegisterAll(Dictionary<string, string> hotkeys)
        {
            UnregisterAll();
            var problems = new Dictionary<string, string>();
            foreach (var pair in hotkeys)
            {
                string? error = Parse(pair.Value, out uint modifiers, out uint key);
                if (error != null)
                {
                    problems[pair.Key] = error;
                    continue;
                }

                int id = nextId++;
                if (Native.RegisterHotKey(Handle, id, modifiers | Native.MOD_NOREPEAT, key))
                {
                    actions[id] = pair.Key;
                }
                else
                {
                    int code = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    problems[pair.Key] = code == 1409 ? $"{pair.Value} används redan av ett annat program" : $"Windows-fel {code}";
                }
            }

            return problems;
        }

        public void UnregisterAll()
        {
            foreach (int id in actions.Keys)
            {
                Native.UnregisterHotKey(Handle, id);
            }

            actions.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && actions.TryGetValue(m.WParam.ToInt32(), out string? action))
            {
                AppLog.Write($"snabbkommando tryckt: {action}");
                Pressed?.Invoke(action);
                return;
            }

            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            DestroyHandle();
        }
    }
}
