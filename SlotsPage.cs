// SlotsPage.cs
// Jednoręki bandyta "Nitro Reels" na nitrojackpot.com/slots (games.md 2). SlotsTable: spin za stałe 50 żetonów, wynik (SlotsMath) i ewentualna
// nagroda-auto zapisane jednym zapisem przed animacją (zasada 4). Strona: powiększony automat (grafika przycięta do okna bębnów) + 3 bębny,
// które kręcą się do zapisanego wyniku, światła automatu (maska), pasek ze SPIN; pod nim auto tygodnia i tabela wypłat (użytkownik 2026-12-01).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    /// <summary>Ostatni spin bieżącego zapisu gry (state.slots) i darmowe spiny do wykorzystania (state.slots.free).</summary>
    internal static class SlotsTable
    {
        public sealed class LastSpin
        {
            public int Id, FreeWon;
            public long Bet, Chips;
            public bool Car, Lucky, WasFree;
            public string CarName = "", CarId = "";
            public int CarVersion;
            public SlotSym[] Line = new SlotSym[3], Above = new SlotSym[3], Below = new SlotSym[3];
        }

        private static LastSpin _last;
        private static int _version = int.MinValue;

        public static LastSpin Last
        {
            get
            {
                if (_version != NJWallet.LoadVersion) { _last = Parse(NJWallet.GetState("slots")); _version = NJWallet.LoadVersion; }
                return _last;
            }
        }

        /// <summary>Darmowe spiny czekające na wykorzystanie (wygrane, zapisane z grą).</summary>
        public static int FreeSpins => int.TryParse(NJWallet.GetState("slots.free"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Max(0, n) : 0;

        /// <summary>
        /// Stały koszt spinu: 10 żetonów (użytkownik 2026-12-01); darmowy spin nic nie kosztuje. Szansa na auto stała, 1 na 1000 spinów (SlotsMath).
        /// </summary>
        public const long SpinCost = 10;

        public static bool Spin(out string msg)
        {
            msg = "";
            if (!NJWallet.Loaded) { msg = "Your casino account is still loading."; return false; }
            int free = FreeSpins;
            bool useFree = free > 0;
            long bet = useFree ? 0 : SpinCost;
            if (bet > NJWallet.Chips) { msg = $"A spin costs {NJUi.N(bet)} chips. Visit the Cashier."; return false; }
            var car = CarPool.Current;
            int bonus = NJLuck.BonusPercent;
            double chance = car != null ? SlotsMath.CarChance(bonus) : 0, fair = car != null ? SlotsMath.CarChance(0) : 0;
            var r = SlotsMath.Spin(chance, fair, bonus, NJRandom.Rng);

            var s = new LastSpin { Id = (Last?.Id ?? 0) + 1, Bet = bet, Chips = r.Chips, FreeWon = r.FreeSpins, WasFree = useFree, Car = r.Car, Lucky = r.Lucky, Line = r.Line, Above = r.Above, Below = r.Below };
            int freeAfter = free - (useFree ? 1 : 0) + r.FreeSpins;
            var state = new List<KeyValuePair<string, string>> { new("slots.free", freeAfter.ToString(CultureInfo.InvariantCulture)) };
            if (r.Car && car != null)
            {
                var prize = Prizes.NewCar(car);
                s.CarName = car.Name; s.CarId = car.CarId; s.CarVersion = car.Version;
                state.Add(new(Prizes.StateKey, Prizes.Serialize()));
                NitroJackpotPlugin.Log.Msg($"[NJ:SLOTS] CAR JACKPOT {car.Name} [{car.CarId} cfg {car.Version}] value {car.Value} CR (chance 1 in {1 / chance:F0}), prize {prize.Id}");
            }
            state.Add(new("slots", Serialize(s)));
            if (!NJWallet.Commit(useFree ? "slots free spin" : "slots spin", bet, r.Chips, r.Chips - bet, state)) { msg = "Not enough chips."; _version = int.MinValue; return false; }
            _last = s;
            NitroJackpotPlugin.Log.Msg($"[NJ:SLOTS] spin {s.Id}{(useFree ? " (free)" : "")}: line {string.Join(" ", r.Line)}, chips {r.Chips}, free spins +{r.FreeSpins} (now {freeAfter}){(r.Car ? " CAR" : "")}");
            if (r.Lucky) NitroJackpotPlugin.Log.Msg($"[NJ:LUCK] slots spin {s.Id}: winning result thanks to bonus {bonus}%");
            return true;
        }

        private static string Serialize(LastSpin s)
        {
            var ic = CultureInfo.InvariantCulture;
            string Row(SlotSym[] r) => string.Join(",", r.Select(x => ((int)x).ToString(ic)));
            return string.Join("|", "v1", s.Id.ToString(ic), s.Bet.ToString(ic), s.Chips.ToString(ic), s.Car ? "1" : "0", s.Lucky ? "1" : "0", Row(s.Line), Row(s.Above), Row(s.Below), (s.CarName ?? "").Replace("|", " "), s.CarId ?? "", s.CarVersion.ToString(ic), s.FreeWon.ToString(ic), s.WasFree ? "1" : "0");
        }

        private static LastSpin Parse(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var f = v.Split('|');
                if (f.Length < 12 || f[0] != "v1") return null;
                SlotSym[] Row(string r) => r.Split(',').Select(x => (SlotSym)Math.Max(0, Math.Min(SlotsMath.Symbols - 1, int.Parse(x, ic)))).ToArray();
                // Pola 12-13 (darmowe spiny) od 2026-12-01; starszy zapis ich nie ma.
                return new LastSpin { Id = int.Parse(f[1], ic), Bet = long.Parse(f[2], ic), Chips = long.Parse(f[3], ic), Car = f[4] == "1", Lucky = f[5] == "1", Line = Row(f[6]), Above = Row(f[7]), Below = Row(f[8]), CarName = f[9], CarId = f[10], CarVersion = int.Parse(f[11], ic), FreeWon = f.Length > 12 ? int.Parse(f[12], ic) : 0, WasFree = f.Length > 13 && f[13] == "1" };
            }
            catch { return null; }
        }
    }
    internal static class SlotsPage
    {
        private static readonly string[] SymFiles = { "sym_bolt", "sym_spark_plug", "sym_piston", "sym_tire", "sym_wrench", "sym_turbo", "sym_engine", "sym_nitro", "sym_car_generic", "sym_wheel" };
        private static readonly string[] SymNames = { "BOLT", "PLUG", "PISTON", "TIRE", "WRENCH", "TURBO", "ENGINE", "NITRO", "CAR", "WHEEL" };

        private static readonly Dictionary<UIPanel, int> _shownSpin = new Dictionary<UIPanel, int>();

        // Panel, który właśnie kliknął SPIN: tylko on animuje bębny (inny komputer albo powrót na stronę pokazuje wynik od razu).
        private static readonly HashSet<UIPanel> _spunHere = new HashSet<UIPanel>();

        private const float ControlsH = 104f, Aspect = 1586f / 992f;
        // Okno bębnów w grafice slots/cabinet.png (ułamki szerokości i wysokości obrazka, zmierzone 2026-12-01).
        private const float WinX0 = 0.2175f, WinX1 = 0.785f, WinY0 = 0.267f, WinY1 = 0.673f;
        // Widoczny wycinek automatu: bez dolnej części z przyciskami, żeby bębny były większe (użytkownik 2026-12-01: "ledwo widać ikonki").
        private const float CropX0 = 0.10f, CropX1 = 0.95f, CropY0 = 0.16f, CropY1 = 0.80f;

        public static float Build(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Action<string, bool> flash)
        {
            if (!NJWallet.Loaded)
            {
                var box = NJUi.Box(root, cx, y, cw, 120f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
                NJUi.Label(panel, box, "Loading your casino account...", 0f, 0f, cw, 120f, NJUi.Text, 20, true, TextAnchor.MiddleCenter);
                return y + 120f;
            }
            var car = CarPool.Current;
            var last = SlotsTable.Last;

            // Automat razem z paskiem SPIN mieści się w oknie; grafika większa niż wycinek, wycinek przycina ją do okolic bębnów.
            float avail = Math.Max(340f, ctx.Height - y - ControlsH - 22f);
            float fullW = Math.Min(cw / (CropX1 - CropX0), avail / (CropY1 - CropY0) * Aspect), fullH = fullW / Aspect;
            float visW = fullW * (CropX1 - CropX0), visH = fullH * (CropY1 - CropY0);
            var view = NJUi.Box(root, cx + (cw - visW) / 2f, y, visW, visH, NJUi.Hex("#0B0610"), 18f, NJUi.PanelLine, 1f);
            var cab = NJUi.Box(view, -fullW * CropX0, -fullH * CropY0, fullW, fullH, NJUi.Clear);
            bool art = NJUi.Picture(cab, "slots/cabinet.png", 0f, 0f, fullW, fullH, ScaleMode.StretchToFill) != null;
            float wx = fullW * WinX0, wy = fullH * WinY0, ww = fullW * (WinX1 - WinX0), wh = fullH * (WinY1 - WinY0);
            if (!art) { NJUi.Box(cab, wx - 20f, wy - 20f, ww + 40f, wh + 40f, NJUi.Purple, 24f, NJUi.Gold, 3f); NJUi.Box(cab, wx, wy, ww, wh, NJUi.Hex("#0B0610"), 10f); }

            bool fresh = last != null && (!_shownSpin.TryGetValue(panel, out int seen) || seen != last.Id);
            if (last != null) _shownSpin[panel] = last.Id;
            bool justSpun = fresh && _spunHere.Remove(panel);
            float stopAt = 0f;

            // Bębny bez szkła i cienia (użytkownik 2026-12-01: cień wyglądał dziwnie). Pasek symboli zjeżdża w dół do zapisanego wyniku, bęben po bębnie.
            float pad = ww * 0.025f, reelW = (ww - 4 * pad) / 3f, cell = Math.Min(reelW, (wh - 2 * pad) / 3f), reelsTop = wy + (wh - 3 * cell) / 2f;
            var rng = new System.Random(last?.Id ?? 1);
            for (int i = 0; i < 3; i++)
            {
                float rx = wx + pad + i * (reelW + pad);
                var reel = NJUi.Box(cab, rx, reelsTop, reelW, 3 * cell, NJUi.Hex("#F4EDE0"), 8f);
                var final = last != null ? new[] { last.Above[i], last.Line[i], last.Below[i] } : new[] { SlotSym.Wrench, SlotSym.Nitro, SlotSym.Turbo };
                int n = justSpun ? 16 + i * 5 : 3;
                var strip = NJUi.Box(reel, 0f, 0f, reelW, n * cell, NJUi.Clear);
                S.Overflow(UIRuntime.GetStyle(strip), "Visible");
                for (int k = 0; k < n; k++) Symbol(panel, strip, k < 3 ? final[k] : SlotsMath.RandomSymbol(rng, true), (reelW - cell) / 2f, k * cell, cell, last, car);
                if (justSpun)
                {
                    var st = UIRuntime.GetStyle(strip);
                    float from = -(n - 3) * cell, dur = 0.9f + 0.45f * i;
                    S.Top(st, from);
                    NJAnim.Add(strip, dur, t => { float e = 1f - (float)Math.Pow(1f - t, 3); S.Top(st, from * (1f - e)); });
                    stopAt = Math.Max(stopAt, dur);
                }
            }

            // Linia wygrywająca i światła automatu; po wygranej świecą mocniej (po zatrzymaniu bębnów).
            bool win = last != null && (last.Chips > 0 || last.FreeWon > 0 || last.Car);
            var payline = NJUi.MaskPicture(cab, "slots/payline_glow.png", wx, reelsTop + cell * 0.75f, ww, cell * 1.5f, NJUi.Gold) ?? NJUi.Box(cab, wx, reelsTop + cell * 1.5f - 2f, ww, 4f, NJUi.Gold);
            S.Opacity(UIRuntime.GetStyle(payline), win ? 0f : 0.35f);
            if (win) NJAnim.Add(payline, 0.8f, t => S.Opacity(UIRuntime.GetStyle(payline), 0.55f + 0.45f * (float)Math.Sin(t * Math.PI * 2)), true, stopAt);
            var lights = NJUi.MaskPicture(cab, "slots/cabinet_lights.png", 0f, 0f, fullW, fullH, NJUi.Hex("#FFD27A"));
            NJAnim.Pulse(lights, win && justSpun ? 0.5f : 2.6f, 0.15f, win ? 0.85f : 0.55f);

            if (last != null && win) WinOverlay(panel, ctx, cab, last, wx, wy, ww, wh, justSpun ? stopAt : 0f);

            y += visH + 10f;
            y = Controls(panel, ctx, root, cx, cw, y, car, flash);
            return BottomInfo(panel, root, cx, cw, y + 20f, car);
        }

        private static void Symbol(UIPanel panel, object parent, SlotSym sym, float x, float y, float size, SlotsTable.LastSpin last, JackpotCar car)
        {
            float inset = size * 0.08f, s = size - 2 * inset;
            if (sym == SlotSym.Car)
            {
                string id = last != null && last.Car ? last.CarId : car?.CarId;
                int ver = last != null && last.Car ? last.CarVersion : car?.Version ?? 0;
                var thumb = id != null ? CarPool.Thumbnail(id, ver) : null;
                bool drawn = thumb != null && NJUi.Sprite(parent, thumb, x + inset + s * 0.14f, y + inset + s * 0.2f, s * 0.72f, s * 0.6f);
                if (!drawn && NJUi.Picture(parent, "slots/sym_car_generic.png", x + inset, y + inset, s, s, ScaleMode.ScaleToFit) == null) NJUi.Label(panel, parent, "CAR", x, y, size, size, NJUi.Red, (int)(size * 0.25f), true, TextAnchor.MiddleCenter);
                NJUi.Picture(parent, "slots/sym_car_frame.png", x + inset * 0.5f, y + inset * 0.5f, size - inset, size - inset, ScaleMode.StretchToFill);
                return;
            }
            int k = (int)sym;
            if (NJUi.Picture(parent, $"slots/{SymFiles[k]}.png", x + inset, y + inset, s, s, ScaleMode.ScaleToFit) == null)
                NJUi.Label(panel, parent, SymNames[k], x, y, size, size, NJCards.BlackInk, Math.Max(10, (int)(size * 0.16f)), true, TextAnchor.MiddleCenter);
        }

        // Napis wygranej na oknie bębnów, po zatrzymaniu bębnów.
        private static void WinOverlay(UIPanel panel, BlastCoreWebPageContext ctx, object cab, SlotsTable.LastSpin last, float wx, float wy, float ww, float wh, float delay)
        {
            var box = NJUi.Box(cab, wx, wy, ww, wh, NJUi.Clear);
            S.Overflow(UIRuntime.GetStyle(box), "Visible");
            long win = last.Chips;
            string img = last.Car ? "win/win_car.png" : win >= SlotsMath.ThreeKind[(int)SlotSym.Nitro] ? "win/win_jackpot.png" : win >= 500 ? "win/win_mega.png" : win >= 100 || last.FreeWon >= 10 ? "win/win_big.png" : null;
            if (img != null && NJUi.Image(img) != null)
            {
                NJUi.Box(box, 0f, wh * 0.18f, ww, wh * 0.64f, new Color(0.05f, 0.02f, 0.09f, 0.6f), 12f);
                NJUi.Picture(box, img, ww * 0.05f, wh * 0.14f, ww * 0.9f, wh * 0.5f, ScaleMode.ScaleToFit);
            }
            else NJUi.Box(box, 0f, wh * 0.36f, ww, wh * 0.3f, new Color(0.05f, 0.02f, 0.09f, 0.7f), 12f);
            string combo = SlotsMath.Describe(last.Line[0], last.Line[1], last.Line[2]);
            string prize = win > 0 ? $"WIN {NJUi.N(win)} CHIPS{NJUi.Cr(win)}" : last.FreeWon == 1 ? "1 FREE SPIN" : $"{last.FreeWon} FREE SPINS";
            string text = last.Car ? $"{last.CarName}! Claim it on the Prizes page." : $"{combo}:  {prize}";
            NJUi.Label(panel, box, text, 0f, img != null ? wh * 0.62f : wh * 0.36f, ww, img != null ? wh * 0.18f : wh * 0.3f, NJUi.Gold, last.Car ? 22 : 32, true, TextAnchor.MiddleCenter, true, true);
            if (last.Car) NJUi.Button(panel, ctx, box, "CLAIM YOUR CAR", ww / 2f - 120f, wh * 0.84f, 240f, 44f, NJUi.ButtonKind.Gold, 16, () => ctx.Navigate(NJSite.Host + "/prizes"));
            if (last.Lucky)
            {
                var lucky = NJUi.Picture(box, "win/win_lucky.png", ww - 210f, -10f, 200f, 62f, ScaleMode.ScaleToFit);
                if (lucky == null) { lucky = NJUi.Box(box, ww - 130f, 4f, 120f, 30f, NJUi.Clear); NJUi.Label(panel, lucky, "LUCKY!", 0f, 0f, 120f, 30f, NJUi.Gold, 20, true, TextAnchor.MiddleRight, false, true); }
            }
            var s = UIRuntime.GetStyle(box);
            if (delay <= 0f) return;
            S.Opacity(s, 0f);
            NJAnim.Add(box, 0.4f, t => { S.Opacity(s, t); S.Scale(s, 0.8f + 0.2f * t, 0.8f + 0.2f * t); }, false, delay);
        }

        // Pasek pod automatem: saldo, koszt spinu, uczciwe szanse (wygrana, auto) i SPIN.
        private static float Controls(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, JackpotCar car, Action<string, bool> flash)
        {
            const float H = ControlsH;
            var box = NJUi.Box(root, cx, y, cw, H, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            void Stat(float x, float w, string title, string value, Color col)
            {
                NJUi.Label(panel, box, title, x, H / 2f - 32f, w, 24f, NJUi.TextDim, 13, true);
                NJUi.Label(panel, box, value, x, H / 2f - 8f, w, 40f, col, 24, true, TextAnchor.MiddleLeft, false, true);
            }
            NJUi.Picture(box, "icons/icon_chips.png", 20f, H / 2f - 30f, 22f, 22f, ScaleMode.ScaleToFit, NJUi.Gold);
            NJUi.Label(panel, box, "YOUR CHIPS", 48f, H / 2f - 32f, 140f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, box, NJUi.N(NJWallet.Chips), 20f, H / 2f - 6f, 170f, 36f, NJUi.Text, 24, true, TextAnchor.MiddleLeft, false, true);
            NJUi.Label(panel, box, NJUi.CrLine(NJWallet.Chips), 20f, H / 2f + 28f, 170f, 18f, NJUi.TextDim, 12);
            NJUi.Box(box, 196f, 16f, 1f, H - 32f, NJUi.PanelLine);

            // Zamiast szans (użytkownik 2026-12-01): darmowe spiny. Darmowy spin idzie pierwszy i nic nie kosztuje. Bez blokady spamowania (zła decyzja, usunięta).
            long cost = SlotsTable.SpinCost;
            int free = SlotsTable.FreeSpins;
            float sx = 216f, sw = (cw - 24f - 220f - sx) / 2f;
            Stat(sx, sw, "SPIN COSTS", $"{NJUi.N(cost)} chips{NJUi.Cr(cost)}", NJUi.Text);
            var freeBox = NJUi.Box(box, sx + sw - 12f, 12f, sw, H - 24f, free > 0 ? new Color(0.95f, 0.76f, 0.31f, 0.12f) : NJUi.Clear, 12f, free > 0 ? NJUi.Gold : NJUi.Clear, free > 0 ? 1f : 0f);
            NJUi.Label(panel, freeBox, "FREE SPINS", 12f, 6f, sw - 24f, 24f, free > 0 ? NJUi.Gold : NJUi.TextDim, 13, true);
            NJUi.Label(panel, freeBox, NJUi.N(free), 12f, 30f, sw - 24f, 40f, free > 0 ? NJUi.Gold : NJUi.Text, 26, true, TextAnchor.MiddleLeft, false, true);
            if (free > 0) NJAnim.Pulse(freeBox, 1.4f, 0.75f, 1f);
            NJUi.Button(panel, ctx, box, free > 0 ? "FREE SPIN" : "SPIN", cw - 24f - 200f, (H - 64f) / 2f, 200f, 64f, NJUi.ButtonKind.Gold, free > 0 ? 22 : 26, () =>
            {
                if (SlotsTable.Spin(out string m)) { _spunHere.Add(panel); ctx.Refresh?.Invoke(); }
                else flash(m, false);
            }, free <= 0 && cost > NJWallet.Chips);
            return y + H;
        }

        // Pod paskiem: auto tygodnia (lewo) i tabela wypłat (prawo), zasady.
        private static float BottomInfo(UIPanel panel, object root, float cx, float cw, float y, JackpotCar car)
        {
            const float h = 300f;
            float lw = (cw - 20f) * 0.5f, rx = cx + lw + 20f, rw = cw - lw - 20f;
            var left = NJUi.Box(root, cx, y, lw, h, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Label(panel, left, "CAR OF THE WEEK", 20f, 14f, lw - 40f, 26f, NJUi.Gold, 17, true);
            if (car != null)
            {
                float iw = Math.Min(300f, lw * 0.55f);
                var frame = NJUi.Box(left, 20f, 50f, iw, h - 70f, NJUi.Hex("#1A0D2A"), 12f, NJUi.GoldDark, 1f);
                if (!NJUi.Sprite(frame, CarPool.Thumbnail(car.CarId, car.Version), 10f, 10f, iw - 20f, h - 90f)) NJUi.Picture(frame, "slots/sym_car_generic.png", 10f, 10f, iw - 20f, h - 90f, ScaleMode.ScaleToFit);
                float tx = 40f + iw, tw = lw - tx - 20f;
                NJUi.Label(panel, left, car.Name, tx, 52f, tw, 60f, NJUi.Text, 22, true, TextAnchor.UpperLeft, true);
                NJUi.Label(panel, left, $"Worth {NJUi.N(car.Value)} CR", tx, 118f, tw, 24f, NJUi.TextDim, 15);
                NJUi.Label(panel, left, $"Changes in {CarPool.DaysToRotation} day{(CarPool.DaysToRotation == 1 ? "" : "s")}", tx, 144f, tw, 24f, NJUi.TextDim, 15);
                NJUi.Label(panel, left, "Three cars on the line win it!", tx, 182f, tw, 30f, NJUi.Gold, 16, true);
                if (CarPool.Next != null) NJUi.Label(panel, left, $"Next week: {CarPool.Next.Name}", tx, 222f, tw, 44f, NJUi.TextDim, 13, false, TextAnchor.UpperLeft, true);
            }
            else NJUi.Label(panel, left, "Loading the car...", 20f, 50f, lw - 40f, h - 70f, NJUi.TextDim, 15, false, TextAnchor.MiddleCenter);

            var right = NJUi.Box(root, rx, y, rw, h, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Label(panel, right, "PAYS", 20f, 14f, rw - 40f, 26f, NJUi.Gold, 17, true);
            var rows = new List<(int sym, string text)>();
            // Od najcenniejszego: żetony (Nitro..Tire), potem darmowe spiny (Piston..Wheel); auto ma osobny panel z lewej.
            foreach (var sym in new[] { SlotSym.Nitro, SlotSym.Engine, SlotSym.Turbo, SlotSym.Wrench, SlotSym.Tire, SlotSym.Piston, SlotSym.Plug, SlotSym.Bolt, SlotSym.Wheel }) { int k = (int)sym; rows.Add((k,$"3 x {SymNames[k]}   " + (SlotsMath.ThreeKind[k] > 0 ? NJUi.N(SlotsMath.ThreeKind[k]) + NJUi.Cr(SlotsMath.ThreeKind[k]) : $"{SlotsMath.ThreeKindFree[k]} FREE SPINS"))); }
            rows.Add((7, $"Any 1 NITRO   {SlotsMath.OneNitroFree} FREE SPIN"));
            float colW = (rw - 40f) / 2f, rh = 24f;
            for (int i = 0; i < rows.Count; i++)
            {
                float rx2 = 20f + (i < 5 ? 0f : colW), ry = 50f + (i % 5) * (rh + 8f);
                NJUi.Picture(right, $"slots/{SymFiles[rows[i].sym]}.png", rx2, ry, rh, rh, ScaleMode.ScaleToFit);
                NJUi.Label(panel, right, rows[i].text, rx2 + 32f, ry, colW - 36f, rh, NJUi.Text, 14);
            }
            NJUi.Label(panel, right, "NITRO is wild: it replaces any symbol except the car.", 20f, h - 70f, rw - 40f, 50f, NJUi.TextDim, 13, false, TextAnchor.UpperLeft, true);
            y += h + 12f;
            NJUi.Label(panel, root, "Every spin is a fair random draw: symbols land with fixed odds, shown above. Your luck setting only raises the weight of winning results. Claim a won car within 5 game days.", cx, y, cw, 44f, NJUi.TextDim, 14, false, TextAnchor.UpperCenter, true);
            return y + 50f;
        }
    }
}