using CMS2026UITKFramework;
using MelonLoader;
using System;
using System.Linq;

[assembly: MelonInfo(typeof(NitroJackpot.NitroJackpotPlugin), "NitroJackpot", "1.0.0", "iBlaster")]
[assembly: MelonGame("Red Dot Games", "Car Mechanic Simulator 2027 Demo")]
[assembly: MelonGame("Red Dot Games", "Car Mechanic Simulator 2027")]

namespace NitroJackpot
{
    /// <summary>
    /// Wejście moda: strona nitrojackpot.com w przeglądarce BlastCoreOS (NJSite), portfel żetonów (NJWallet) i szczęście (NJLuck) per zapis gry (NJSaveSlot).
    /// Kasyno działa tylko w garażu: tam są bank Redline i kopia robocza zapisu.
    /// </summary>
    public class NitroJackpotPlugin : MelonMod
    {
        internal static MelonLogger.Instance Log => Melon<NitroJackpotPlugin>.Logger;

        /// <summary>Id moda w historii banku Redline.</summary>
        public const string BankModId = "nitrojackpot";

        /// <summary>Gracz jest w scenie garażu (spawn auta-nagrody tylko tam, economy.md 5.6).</summary>
        public static bool InGarage { get; private set; }

        private bool _consoleTried;

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (sceneName == null || !sceneName.ToLower().Contains("garage")) return;
            if (!FrameworkAPI.IsReady) { Log.Warning("[NJ] UI framework not ready, casino disabled in this scene."); return; }

            // Nazwa w kolumnie "From" historii banku zamiast samego "Nitrojackpot".
            try { BlastCoreOS.BlastCoreBankAPI.RegisterMod(BankModId, "NitroJackpot Casino"); }
            catch (Exception ex) { Log.Warning($"[NJ] Bank RegisterMod failed: {ex.Message}"); }

            NJSite.EnsureRegistered();

            // Żetony i ustawienia są osobno dla każdego zapisu gry: czekamy, aż BlastCoreOS poda slot (OnUpdate).
            NJSaveSlot.Reset();
            NJWallet.Unload();
            NJSettings.Unload();
            InGarage = true;

            if (!_consoleTried) { _consoleTried = true; NJConsole.TryRegister(); }
        }

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
        {
            if (sceneName == null || !sceneName.ToLower().Contains("garage")) return;
            InGarage = false;
            NJSaveSlot.Reset();
            NJWallet.Unload();
            NJSettings.Unload();
            NJAnim.Clear();
        }

        public override void OnUpdate()
        {
            if (InGarage && NJSaveSlot.TryActivate())
            {
                NJWallet.Load();
                NJSettings.Load();
            }
            NJAnim.Tick(UnityEngine.Time.unscaledDeltaTime);
            RoulettePage.TickFrames();
            if (InGarage) PokerTable.Tick();
        }
    }

    /// <summary>Komendy Simple Console (miękka zależność, refleksja): nj_status, nj_luck, nj_chips.</summary>
    internal static class NJConsole
    {
        public static void TryRegister()
        {
            try
            {
                var api = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } }).FirstOrDefault(t => t.FullName == "CMS2026SimpleConsole.ConsoleAPI");
                if (api == null) return;
                var print = api.GetMethod("Print", new[] { typeof(string), typeof(string) });
                var register = api.GetMethod("RegisterCommand");
                void Print(string msg) => print?.Invoke(null, new object[] { msg, "NJ" });

                register?.Invoke(null, new object[] { "nj_status", "nj_status - NitroJackpot casino: save slot, chips, luck, stats", (Action<string[]>)(_ =>
                {
                    if (!NJSaveSlot.Ready) { Print("Casino account not loaded yet (enter the garage and wait for BlastCoreOS)."); return; }
                    Print($"Slot {NJSaveSlot.Slot} | chips {NJUi.N(NJWallet.Chips)} ({NJUi.N(NJWallet.Chips * NJWallet.ChipValue)} CR) | luck {NJLuck.Current} (+{NJLuck.BonusPercent}%)");
                    Print($"Bought {NJUi.N(NJWallet.TotalBought)} chips, sold {NJUi.N(NJWallet.TotalSold)} chips | bank available {NJUi.N(BlastCoreOS.BlastCoreBankAPI.GetAvailable())} CR");
                }) });

                register?.Invoke(null, new object[] { "nj_luck", "nj_luck [realism|lucky|verylucky] - show or set the casino luck setting", (Action<string[]>)(args =>
                {
                    if (args.Length > 1)
                    {
                        if (!Enum.TryParse(args[1], true, out NJLuck.Level l)) { Print("Usage: nj_luck [realism|lucky|verylucky]"); return; }
                        if (!NJLuck.Set(l)) { Print("Casino account not loaded yet."); return; }
                    }
                    Print($"Luck: {NJLuck.Current} (+{NJLuck.BonusPercent}%)");
                }) });

                register?.Invoke(null, new object[] { "nj_chips", "[CHEAT] nj_chips <N> - add N casino chips for free (negative removes), for testing", (Action<string[]>)(args =>
                {
                    if (args.Length < 2 || !long.TryParse(args[1], out long n)) { Print("Usage: nj_chips <N>"); return; }
                    Print(NJWallet.CheatAdd(n) ? $"Chips: {NJUi.N(NJWallet.Chips)}" : "Casino account not loaded yet, or not enough chips to remove.");
                }) });

                register?.Invoke(null, new object[] { "nj_win_car", "[CHEAT] nj_win_car - win the car of the week now (prize to claim on nitrojackpot.com/prizes), for testing", (Action<string[]>)(_ =>
                {
                    Print(Prizes.CheatWin() ? $"Prize added: {CarPool.Current?.Name}. Open nitrojackpot.com/prizes." : "Casino account or game data not ready yet.");
                }) });

                NitroJackpotPlugin.Log.Msg("[NJ] Registered in Simple Console.");
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ] Console registration failed: {ex.Message}"); }
        }
    }
}
