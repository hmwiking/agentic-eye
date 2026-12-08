using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AgenticEye
{
    /// <summary>%APPDATA%\agentic-eye\config.json. Ligger utanför den delade mappen: agenten når den inte.</summary>
    internal sealed class Config
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "agentic-eye");

        public static readonly string FilePath = Path.Combine(Folder, "config.json");

        public static readonly string[] Actions = { "region", "window", "full", "clipboard", "selection", "message" };

        public static readonly Dictionary<string, string> ActionLabels = new Dictionary<string, string>
        {
            ["region"] = "Skärmdump, utsnitt",
            ["window"] = "Skärmdump, aktivt fönster",
            ["full"] = "Skärmdump, hela skärmen",
            ["clipboard"] = "Skicka urklippet",
            ["selection"] = "Skicka markerad text",
            ["message"] = "Skriv ett meddelande",
        };

        public static readonly Dictionary<string, string> DefaultHotkeys = new Dictionary<string, string>
        {
            ["region"] = "Ctrl+Shift+Alt+S",
            ["window"] = "Ctrl+Shift+Alt+W",
            ["full"] = "Ctrl+Shift+Alt+F",
            ["clipboard"] = "Ctrl+Shift+Alt+K",
            ["selection"] = "Ctrl+Shift+Alt+X",
            ["message"] = "Ctrl+Shift+Alt+N",
        };

        /// <summary>Roten i den delade mappen, som VM:n ser den. Beror på hur mappen delas (hgfs, nätverksenhet …).</summary>
        public string SharePath { get; set; } = "";

        public Dictionary<string, string> Hotkeys { get; } = new Dictionary<string, string>(DefaultHotkeys);

        public bool ShownWelcome { get; set; }

        /// <summary>Huvudfönstret (ögat) ligger över andra fönster. Inställningar, historik och Om följer med.</summary>
        public bool MainOnTop { get; set; }

        /// <summary>Gudläget från Om-rutan: ögat är ett Horus-öga, också i huvudfönstret.</summary>
        public bool HorusEye { get; set; }

        /// <summary>Historiken: poster äldre än så här många dagar tas bort. 0 = ingen gräns.</summary>
        public int HistoryDays { get; set; } = 30;

        /// <summary>Historiken: de äldsta posterna tas bort när den blir större än så här. 0 = ingen gräns.</summary>
        public int HistoryMegabytes { get; set; } = 500;

        /// <summary>Minsta tak (utom 0): ett helt meddelande (OutboxWriter.MaxMessage) ska alltid få plats.</summary>
        public const int MinHistoryMegabytes = (int)(Protocol.OutboxWriter.MaxMessage / (1024 * 1024));

        public bool Exists => File.Exists(FilePath);

        public string ToAgent => Path.Combine(SharePath, "to-agent");

        public static Config Load()
        {
            var config = new Config();
            try
            {
                if (!File.Exists(FilePath))
                {
                    return config;
                }

                var obj = Json.ParseObject(File.ReadAllText(FilePath, Encoding.UTF8));
                config.SharePath = obj.Str("sharePath") ?? config.SharePath;
                config.ShownWelcome = obj.TryGetValue("shownWelcome", out object? welcome) && welcome is true;
                config.MainOnTop = obj.TryGetValue("mainOnTop", out object? onTop) && onTop is true;
                config.HorusEye = obj.TryGetValue("horusEye", out object? horus) && horus is true;
                if (obj.TryGetValue("historyDays", out object? days) && days is double d && d >= 0) config.HistoryDays = (int)d;
                if (obj.TryGetValue("historyMegabytes", out object? mb) && mb is double m && m >= 0) config.HistoryMegabytes = m == 0 ? 0 : Math.Max(MinHistoryMegabytes, (int)m);
                var hotkeys = obj.Obj("hotkeys");
                if (hotkeys != null)
                {
                    foreach (var pair in hotkeys)
                    {
                        if (DefaultHotkeys.ContainsKey(pair.Key) && pair.Value is string value)
                        {
                            // v0.1.0 hade Ctrl+Shift+Alt+M, som FreeRDP tar själv (Ctrl+Alt+M minimerar).
                            if (pair.Key == "message" && value == "Ctrl+Shift+Alt+M") value = DefaultHotkeys["message"];
                            config.Hotkeys[pair.Key] = value;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // En trasig konfiguration ger standardvärden. Inställningar sparar en ny.
            }

            return config;
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            var hotkeys = new Dictionary<string, object?>();
            foreach (var pair in Hotkeys)
            {
                hotkeys[pair.Key] = pair.Value;
            }

            var obj = new Dictionary<string, object?>
            {
                ["sharePath"] = SharePath,
                ["hotkeys"] = hotkeys,
                ["shownWelcome"] = ShownWelcome,
                ["mainOnTop"] = MainOnTop,
                ["horusEye"] = HorusEye,
                ["historyDays"] = HistoryDays,
                ["historyMegabytes"] = HistoryMegabytes,
            };
            SafePaths.AtomicReplace(FilePath, Encoding.UTF8.GetBytes(Json.Write(obj)));
        }

        /// <summary>Null om den delade mappen går att använda, annars varför inte.</summary>
        public string? ShareProblem()
        {
            if (string.IsNullOrWhiteSpace(SharePath))
            {
                return "ingen delad mapp vald";
            }

            if (!Directory.Exists(SharePath))
            {
                return $"{SharePath} finns inte (är den delade mappen monterad?)";
            }

            if (!Directory.Exists(ToAgent))
            {
                return $"{ToAgent} saknas: skapa to-agent och to-user i roten";
            }

            return null;
        }
    }
}
