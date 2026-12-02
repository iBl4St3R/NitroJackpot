// Prizes.cs
// Nagrody do odbioru: auto z jackpotu slotów (economy.md 5, decyzja użytkownika 2026-12-01). 5 dni gry na odbiór, przycisk CLAIM spawnuje auto
// na parkingu (wzór CMS2026_OXL/GameBridge.DoSpawn) i sprawdza, że auto naprawdę stoi w grze. Dopiero wtedy status Claimed, zapisany od razu;
// potem żadnej drogi do ponownego spawnu (CLAUDE.md zasada 6). Nagrody leżą w wallet.txt (state.prizes): wygrana zapisuje się razem ze stawką spinu.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MelonLoader;
using UnityEngine;

namespace NitroJackpot
{
    public enum PrizeStatus { Pending, Claimed, Expired }

    public sealed class Prize
    {
        public string Id = "", CarId = "", Name = "";
        public int Version, WonDay = -1, ClaimedDay = -1;
        public long Value;
        public PrizeStatus Status = PrizeStatus.Pending;
    }

    public static class Prizes
    {
        public const int ClaimDays = 5;
        public const string StateKey = "prizes";

        private static List<Prize> _list;
        private static int _version = int.MinValue;
        private static Prize _delivering;

        public static List<Prize> All
        {
            get
            {
                if (_list == null || _version != NJWallet.LoadVersion) { _list = Parse(NJWallet.GetState(StateKey)); _version = NJWallet.LoadVersion; }
                return _list;
            }
        }

        public static int PendingCount => All.Count(p => p.Status == PrizeStatus.Pending);
        public static bool IsDelivering(Prize p) => _delivering != null && _delivering.Id == p.Id;

        /// <summary>Dni gry na odbiór (0 = ostatni dzień); -1 przy nieznanym zegarze.</summary>
        public static int DaysLeft(Prize p) { int today = CarPool.Today; return p.WonDay < 0 || today < 0 ? -1 : p.WonDay + ClaimDays - today; }

        /// <summary>Nowa nagroda za auto (do zapisu razem ze spinem: wołający dokłada Serialize() do Commit).</summary>
        public static Prize NewCar(JackpotCar car)
        {
            var p = new Prize { Id = "car" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture), CarId = car.CarId, Version = car.Version, Name = car.Name, Value = car.Value, WonDay = CarPool.Today };
            All.Add(p);
            return p;
        }

        /// <summary>Przeterminowane nagrody dostają status Expired (zapis), nieznany dzień wygranej dostaje dzisiejszy. Wołane przy budowie strony.</summary>
        public static void RefreshExpiry()
        {
            int today = CarPool.Today;
            if (today < 0 || !NJWallet.Loaded) return;
            bool changed = false;
            foreach (var p in All.Where(p => p.Status == PrizeStatus.Pending))
            {
                if (p.WonDay < 0) { p.WonDay = today; changed = true; }
                else if (today > p.WonDay + ClaimDays && !IsDelivering(p)) { p.Status = PrizeStatus.Expired; changed = true; NitroJackpotPlugin.Log.Msg($"[NJ:PRIZE] {p.Id} {p.Name} expired (won day {p.WonDay}, today {today})"); }
            }
            if (changed) Save("prize expiry");
        }

        public static void Save(string tag) => NJWallet.Commit(tag, 0, 0, null, new[] { new KeyValuePair<string, string>(StateKey, Serialize()) });

        /// <summary>Komenda nj_win_car (test odbioru bez szczęścia na bębnach).</summary>
        public static bool CheatWin()
        {
            var car = CarPool.Current;
            if (car == null || !NJWallet.Loaded) return false;
            var p = NewCar(car);
            Save("CHEAT nj_win_car");
            NitroJackpotPlugin.Log.Msg($"[NJ:PRIZE] CHEAT prize {p.Id}: {p.Name} [{p.CarId} cfg {p.Version}]");
            return true;
        }

        // ── Odbiór: spawn i sprawdzenie ──────────────────────────────────────
        public static bool Claim(Prize p, Action<bool, string> done, out string msg)
        {
            msg = "";
            RefreshExpiry();
            if (p.Status != PrizeStatus.Pending) { msg = p.Status == PrizeStatus.Claimed ? "This car was already delivered." : "This prize has expired."; return false; }
            if (_delivering != null) { msg = "A car is being delivered right now. Wait a moment."; return false; }
            if (!NitroJackpotPlugin.InGarage) { msg = "Cars are delivered only to your garage."; return false; }
            _delivering = p;
            NitroJackpotPlugin.Log.Msg($"[NJ:PRIZE] claim {p.Id}: spawning {p.Name} [{p.CarId} cfg {p.Version}]");
            MelonCoroutines.Start(Spawn(p, done));
            return true;
        }

        private static IEnumerator Spawn(Prize p, Action<bool, string> done)
        {
            Il2CppCMS.Core.Car.CarLoader free = null;
            string fail = "";
            List<Il2CppCMS.Core.Car.CarLoader> candidates = null;
            try
            {
                var first = Il2CppCMS.Garage.CarLoaderPlaces.Get().GetPlaceForLoadCar();
                candidates = new List<Il2CppCMS.Core.Car.CarLoader>();
                if (first != null) candidates.Add(first);
                foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.Of<Il2CppCMS.Core.Car.CarLoader>(), true))
                {
                    var cl = o.TryCast<Il2CppCMS.Core.Car.CarLoader>();
                    if (cl != null && (first == null || cl.Pointer != first.Pointer) && string.IsNullOrWhiteSpace(cl.CarID) && cl.gameObject.GetComponent<Il2Cpp.CarDebug>() != null) candidates.Add(cl);
                }
            }
            catch (Exception ex) { fail = "parking lookup failed: " + ex.Message; }

            // Jak OXL: miejsce, które nie przyjmie auta w 3 s, pomijamy i próbujemy następnego pustego.
            if (candidates != null)
            {
                foreach (var place in candidates)
                {
                    Il2Cpp.CarDebug debug = null;
                    try { debug = place.gameObject.GetComponent<Il2Cpp.CarDebug>(); if (debug != null) debug.LoadCar(p.CarId, p.Version); }
                    catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:PRIZE] LoadCar on {place.gameObject.name} failed: {ex.Message}"); continue; }
                    if (debug == null) continue;
                    float wait = 3f;
                    while (string.IsNullOrWhiteSpace(place.CarID) && wait > 0f) { wait -= 0.1f; yield return new WaitForSeconds(0.1f); }
                    if (string.IsNullOrWhiteSpace(place.CarID)) { NitroJackpotPlugin.Log.Warning($"[NJ:PRIZE] {place.gameObject.name} did not take the car, trying the next place"); continue; }
                    float timeout = 10f;
                    while (!place.done && timeout > 0f) { timeout -= 0.1f; yield return new WaitForSeconds(0.1f); }
                    free = place;
                    break;
                }
                if (free == null && fail.Length == 0) fail = "no free parking place took the car";
            }

            if (free != null)
            {
                yield return new WaitForFixedUpdate();
                try { free.ChangePosition(Il2Cpp.CarPlace.Entrance1, true); free.GetIl2CppType().GetMethod("SetBonesDone")?.Invoke(free, null); }
                catch (Exception ex) { NitroJackpotPlugin.Log.Msg($"[NJ:PRIZE] anchor failed (car stays where loaded): {ex.Message}"); }
                yield return new WaitForEndOfFrame();
            }

            // Sprawdzenie (economy.md 5.3): na miejscu stoi auto o oczekiwanym ID i jest wczytane. Dopiero wtedy Claimed.
            bool ok = false;
            try { ok = free != null && string.Equals(free.CarID, p.CarId, StringComparison.OrdinalIgnoreCase) && free.IsCarLoaded(); }
            catch (Exception ex) { fail = "check failed: " + ex.Message; }
            if (free != null && !ok && fail.Length == 0) fail = $"car on the place is '{free.CarID}', expected '{p.CarId}'";

            _delivering = null;
            if (ok)
            {
                p.Status = PrizeStatus.Claimed;
                p.ClaimedDay = CarPool.Today;
                Save("prize claimed");
                NitroJackpotPlugin.Log.Msg($"[NJ:PRIZE] {p.Id} CLAIMED: {p.Name} [{p.CarId}] delivered to {free.gameObject.name}, verified in game");
                done?.Invoke(true, $"Your {p.Name} is waiting in front of your garage!");
            }
            else
            {
                NitroJackpotPlugin.Log.Warning($"[NJ:PRIZE] {p.Id} claim failed, stays Pending: {fail}");
                done?.Invoke(false, "Could not deliver the car: your parking lot may be full. Make room and try again.");
            }
        }

        // ── Zapis: nagrody rozdzielone ~, pola ^ (nazwy bez tych znaków) ──────
        public static string Serialize()
        {
            var ic = CultureInfo.InvariantCulture;
            return string.Join("~", All.Select(p => string.Join("^", "v1", p.Id, p.CarId, p.Version.ToString(ic), Clean(p.Name), p.Value.ToString(ic), p.WonDay.ToString(ic), p.Status.ToString(), p.ClaimedDay.ToString(ic))));
        }

        private static string Clean(string s) => (s ?? "").Replace("~", " ").Replace("^", " ").Replace("\n", " ");

        private static List<Prize> Parse(string s)
        {
            var list = new List<Prize>();
            if (string.IsNullOrEmpty(s)) return list;
            var ic = CultureInfo.InvariantCulture;
            foreach (var rec in s.Split('~'))
            {
                var f = rec.Split('^');
                if (f.Length < 9 || f[0] != "v1") continue;
                try { list.Add(new Prize { Id = f[1], CarId = f[2], Version = int.Parse(f[3], ic), Name = f[4], Value = long.Parse(f[5], ic), WonDay = int.Parse(f[6], ic), Status = Enum.TryParse(f[7], out PrizeStatus st) ? st : PrizeStatus.Pending, ClaimedDay = int.Parse(f[8], ic) }); }
                catch { NitroJackpotPlugin.Log.Warning($"[NJ:PRIZE] skipped a broken prize record"); }
            }
            return list;
        }
    }
}
