using System;
using System.Collections.Generic;

namespace NitroJackpot
{
    /// <summary>
    /// Ustawienie szczęścia (economy.md 3): procentowy bonus do wag wyników dobrych dla gracza. Realism = +0% = żadnego wpływu na losowanie
    /// (CLAUDE.md zasada 7). Zapisywane razem z innymi ustawieniami w NJSettings.
    /// </summary>
    public static class NJLuck
    {
        public enum Level { Realism, Lucky, VeryLucky }

        public static Level Current { get; internal set; } = Level.Realism;

        public static int BonusPercentOf(Level l) => l == Level.VeryLucky ? 40 : l == Level.Lucky ? 15 : 0;
        public static int BonusPercent => BonusPercentOf(Current);

        /// <summary>Nazwa dla gracza (site.md, economy.md 3).</summary>
        public static string Title(Level l) => l == Level.VeryLucky ? "I'm a lucky one" : l == Level.Lucky ? "Luck is on my side" : "Realism";

        /// <summary>Zmiana ustawienia (strona /settings, konsola). False, gdy konto kasyna jeszcze się nie wczytało.</summary>
        public static bool Set(Level l)
        {
            if (!NJSaveSlot.Ready) return false;
            var old = Current;
            Current = l;
            NJSettings.Save();
            NitroJackpotPlugin.Log.Msg($"[NJ:LUCK] changed {old} -> {l} (+{BonusPercent}%)");
            return true;
        }
    }

    /// <summary>
    /// Ustawienia kasyna per zapis gry (settings.txt): szczęście i wyświetlanie (użytkownik 2026-12-01): kwota w CR obok żetonów (domyślnie tak)
    /// i style botów w pokerze (domyślnie ukryte).
    /// </summary>
    public static class NJSettings
    {
        private const string File = "settings.txt";

        public static bool ShowCr { get; private set; } = true;
        public static bool ShowArchetypes { get; private set; }

        public static void Unload() { NJLuck.Current = NJLuck.Level.Realism; ShowCr = true; ShowArchetypes = false; }

        public static void Load()
        {
            var kv = NJSaveSlot.ReadKeyValues(File);
            NJLuck.Current = kv.TryGetValue("luck", out var v) && Enum.TryParse(v, true, out NJLuck.Level l) ? l : NJLuck.Level.Realism;
            ShowCr = !kv.TryGetValue("show_cr", out var cr) || cr != "0";
            ShowArchetypes = kv.TryGetValue("show_styles", out var st) && st == "1";
            NitroJackpotPlugin.Log.Msg($"[NJ:SAVE] settings slot {NJSaveSlot.Slot}: luck {NJLuck.Current} (+{NJLuck.BonusPercent}%), show CR {ShowCr}, show poker styles {ShowArchetypes}");
        }

        public static bool SetShowCr(bool on) { if (!NJSaveSlot.Ready) return false; ShowCr = on; Save(); return true; }
        public static bool SetShowArchetypes(bool on) { if (!NJSaveSlot.Ready) return false; ShowArchetypes = on; Save(); return true; }

        public static void Save()
        {
            NJSaveSlot.WriteKeyValues(File, new List<KeyValuePair<string, string>>
            {
                new("version", "2"),
                new("luck", NJLuck.Current.ToString()),
                new("show_cr", ShowCr ? "1" : "0"),
                new("show_styles", ShowArchetypes ? "1" : "0"),
            });
        }
    }
}
