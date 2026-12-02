using System;
using System.Collections.Generic;
using System.Globalization;
using BlastCoreOS;

namespace NitroJackpot
{
    /// <summary>
    /// Żetony gracza. JEDYNE miejsce, które zmienia ich liczbę (CLAUDE.md zasada 3): każda zmiana z logiem i od razu w pliku wallet.txt.
    /// Kupno i sprzedaż to transakcje z bankiem Redline: przy błędzie banku żetony ani pieniądze nie znikają i nie powstają (economy.md 1).
    /// Stan gier (rozdanie w toku, but) leży w tym samym pliku: zakład, wynik i stan stołu zapisują się jednym zapisem (zasada 4).
    /// </summary>
    public static class NJWallet
    {
        /// <summary>1 żeton = 100 CR (decyzja użytkownika 2026-12-01).</summary>
        public const long ChipValue = 100;

        private const string File = "wallet.txt", StatePrefix = "state.";

        public static bool Loaded { get; private set; }
        public static long Chips { get; private set; }
        public static long TotalBought { get; private set; }
        public static long TotalSold { get; private set; }
        public static long Rounds { get; private set; }
        public static long Wagered { get; private set; }
        public static long Returned { get; private set; }
        public static long BiggestWin { get; private set; }

        /// <summary>Rośnie przy każdym wczytaniu: gry wiedzą, że muszą odtworzyć stół z pliku (inny zapis gry).</summary>
        public static int LoadVersion { get; private set; }

        private static readonly Dictionary<string, string> _state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Najwięcej żetonów w jednej operacji, żeby żetony x 100 nie przekroczyło long.</summary>
        public static long MaxChips => long.MaxValue / ChipValue - 1;

        public static void Unload()
        {
            Loaded = false; Chips = TotalBought = TotalSold = Rounds = Wagered = Returned = BiggestWin = 0;
            _state.Clear();
            LoadVersion++;
        }

        public static void Load()
        {
            var kv = NJSaveSlot.ReadKeyValues(File);
            Chips = Get(kv, "chips");
            TotalBought = Get(kv, "bought");
            TotalSold = Get(kv, "sold");
            Rounds = Get(kv, "rounds");
            Wagered = Get(kv, "wagered");
            Returned = Get(kv, "returned");
            BiggestWin = Get(kv, "biggest");
            _state.Clear();
            foreach (var p in kv) if (p.Key.StartsWith(StatePrefix, StringComparison.OrdinalIgnoreCase)) _state[p.Key.Substring(StatePrefix.Length)] = p.Value;
            Loaded = NJSaveSlot.Ready;
            LoadVersion++;
            NitroJackpotPlugin.Log.Msg($"[NJ:WALLET] loaded slot {NJSaveSlot.Slot}: chips {Chips}, bought {TotalBought}, sold {TotalSold}, rounds {Rounds}");
        }

        public static string GetState(string key) => _state.TryGetValue(key, out var v) ? v : "";

        /// <summary>
        /// Ruch w grze: pobiera staked żetonów, wypłaca paid, zapisuje stan gry (klucze state) i statystyki jednym zapisem pliku.
        /// roundNet != null = rozdanie się skończyło (wynik netto rozdania do statystyk). False = za mało żetonów, nic się nie zmieniło.
        /// </summary>
        public static bool Commit(string tag, long staked, long paid, long? roundNet, IEnumerable<KeyValuePair<string, string>> state)
        {
            if (!Loaded || staked < 0 || paid < 0 || staked > Chips) return false;
            Chips += paid - staked;
            Wagered += staked;
            Returned += paid;
            if (roundNet.HasValue) { Rounds++; BiggestWin = Math.Max(BiggestWin, roundNet.Value); }
            if (state != null) foreach (var s in state) _state[s.Key] = s.Value ?? "";
            Save();
            if (staked != 0 || paid != 0) NitroJackpotPlugin.Log.Msg($"[NJ:WALLET] {tag}: staked {staked}, paid {paid}, chips now {Chips}");
            return true;
        }

        /// <summary>Kupno żetonów: bank pobiera chips x 100 CR. False = nic się nie zmieniło, message mówi graczowi dlaczego.</summary>
        public static bool Buy(long chips, out string message)
        {
            if (!CanTrade(chips, out message)) return false;
            long cr = chips * ChipValue;
            if (!BlastCoreBankAPI.TryCharge(NitroJackpotPlugin.BankModId, cr, $"NitroJackpot: {NJUi.N(chips)} chips", out string reason))
            {
                message = string.IsNullOrEmpty(reason) ? "Redline Bank refused the payment." : reason;
                NitroJackpotPlugin.Log.Msg($"[NJ:WALLET] buy {chips} chips ({cr} CR) refused by bank: {message}");
                return false;
            }
            Chips += chips;
            TotalBought += chips;
            Save();
            NitroJackpotPlugin.Log.Msg($"[NJ:WALLET] bought {chips} chips for {cr} CR, chips now {Chips}");
            message = $"You bought {NJUi.N(chips)} chips for {NJUi.N(cr)} CR.";
            return true;
        }

        /// <summary>Sprzedaż żetonów: najpierw zdjęte i zapisane, potem wpłata do banku; gdy bank odmówi, żetony wracają.</summary>
        public static bool Sell(long chips, out string message)
        {
            if (!CanTrade(chips, out message)) return false;
            if (chips > Chips) { message = $"You only have {NJUi.N(Chips)} chips."; return false; }
            long cr = chips * ChipValue;
            Chips -= chips;
            Save();
            if (!BlastCoreBankAPI.Credit(NitroJackpotPlugin.BankModId, cr, "NitroJackpot: cash out"))
            {
                Chips += chips;
                Save();
                NitroJackpotPlugin.Log.Warning($"[NJ:WALLET] sell {chips} chips: bank credit of {cr} CR failed, chips returned ({Chips})");
                message = "Redline Bank did not accept the transfer. Your chips are back, try again later.";
                return false;
            }
            TotalSold += chips;
            Save();
            NitroJackpotPlugin.Log.Msg($"[NJ:WALLET] sold {chips} chips for {cr} CR, chips now {Chips}");
            message = $"{NJUi.N(cr)} CR sent to your Redline account.";
            return true;
        }

        /// <summary>Komenda konsoli nj_chips (test bez banku). Ujemne zdejmuje, ale nie poniżej zera.</summary>
        public static bool CheatAdd(long chips)
        {
            if (!Loaded || Chips + chips < 0 || chips > MaxChips) return false;
            Chips += chips;
            Save();
            NitroJackpotPlugin.Log.Msg($"[NJ:WALLET] CHEAT nj_chips {chips}, chips now {Chips}");
            return true;
        }

        private static bool CanTrade(long chips, out string message)
        {
            message = "";
            if (!Loaded || !BlastCoreBankAPI.IsReady) { message = "Your casino account is still loading. Try again in a moment."; return false; }
            if (chips <= 0) { message = "Enter how many chips."; return false; }
            if (chips > MaxChips) { message = "That is more chips than the casino can count."; return false; }
            return true;
        }

        private static void Save()
        {
            var ic = CultureInfo.InvariantCulture;
            var lines = new List<KeyValuePair<string, string>>
            {
                new("version", "1"),
                new("chips", Chips.ToString(ic)),
                new("bought", TotalBought.ToString(ic)),
                new("sold", TotalSold.ToString(ic)),
                new("rounds", Rounds.ToString(ic)),
                new("wagered", Wagered.ToString(ic)),
                new("returned", Returned.ToString(ic)),
                new("biggest", BiggestWin.ToString(ic)),
            };
            foreach (var s in _state) lines.Add(new(StatePrefix + s.Key, s.Value));
            NJSaveSlot.WriteKeyValues(File, lines);
        }

        private static long Get(Dictionary<string, string> kv, string key) => kv.TryGetValue(key, out var v) && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? Math.Max(0, n) : 0;
    }
}
