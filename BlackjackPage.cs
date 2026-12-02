// BlackjackPage.cs
// Stół blackjacka na nitrojackpot.com/blackjack (games.md 1). BlackjackTable łączy logikę (Blackjack) z żetonami (NJWallet):
// każdy ruch najpierw sprawdza żetony, potem zmienia stół, potem zapisuje zakład, wynik i stan stołu jednym zapisem (zasada 4).
// Strona tylko pokazuje zapisany stan; nowe karty "przyjeżdżają" z buta animacją (NJAnim), wynik pojawia się po animacji.
// Rozdanie w toku przeżywa zamknięcie przeglądarki i wyjście z gry z zapisem: po powrocie gracz gra dalej od tego samego miejsca.

using System;
using System.Collections.Generic;
using System.Linq;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    /// <summary>Stół blackjacka bieżącego zapisu gry: stan z wallet.txt (klucze state.bj, state.bj.shoe), ruchy gracza z kontrolą żetonów.</summary>
    internal static class BlackjackTable
    {
        private static Blackjack _game;
        private static int _version = int.MinValue;

        public static Blackjack Game
        {
            get
            {
                if (_game == null || _version != NJWallet.LoadVersion)
                {
                    _game = Blackjack.Deserialize(NJWallet.GetState("bj"), NJWallet.GetState("bj.shoe"));
                    _version = NJWallet.LoadVersion;
                }
                _game.BonusPercent = NJLuck.BonusPercent;
                _game.Log = m => NitroJackpotPlugin.Log.Msg(m);
                return _game;
            }
        }

        public static bool InRound => Game.Phase == BjPhase.Insurance || Game.Phase == BjPhase.Player;

        public static bool Deal(long bet, out string msg)
        {
            msg = "";
            if (!NJWallet.Loaded) { msg = "Your casino account is still loading."; return false; }
            if (InRound) { msg = "Finish this hand first."; return false; }
            if (bet <= 0) { msg = "Place a bet first: click the chips below."; return false; }
            if (bet > NJWallet.Chips) { msg = $"Not enough chips for a bet of {NJUi.N(bet)}. Visit the Cashier."; return false; }
            Game.NewRound(bet);
            return Persist("bj deal", bet);
        }

        public static void Hit() { if (Game.CanHit) { Game.Hit(); Persist("bj hit", 0); } }
        public static void Stand() { if (Game.Current != null) { Game.Stand(); Persist("bj stand", 0); } }

        public static bool Double(out string msg) => Extra(Game.CanDouble, "bj double", () => Game.Double(), out msg);
        public static bool Split(out string msg) => Extra(Game.CanSplit, "bj split", () => Game.Split(), out msg);

        public static bool Insurance(bool take, out string msg)
        {
            msg = "";
            var g = Game;
            if (g.Phase != BjPhase.Insurance) return false;
            long need = take ? g.Hands[0].Bet / 2 : 0;
            if (need > NJWallet.Chips) { msg = "Not enough chips for insurance."; return false; }
            g.DecideInsurance(take);
            return Persist("bj insurance", g.Insurance);
        }

        // Double i split kosztują drugą stawkę ręki: sprawdzone przed ruchem, pobrane razem z zapisem stołu.
        private static bool Extra(bool allowed, string tag, Action move, out string msg)
        {
            msg = "";
            var h = Game.Current;
            if (!allowed || h == null) return false;
            if (h.Bet > NJWallet.Chips) { msg = $"You need {NJUi.N(h.Bet)} more chips for that."; return false; }
            long bet = h.Bet;
            move();
            return Persist(tag, bet);
        }

        // Jeden zapis: pobrana stawka, wypłata (gdy rozdanie właśnie się skończyło) i stan stołu. Błąd = stół z pliku (nic nie zginęło).
        private static bool Persist(string tag, long staked)
        {
            var g = Game;
            long paid = 0; long? net = null;
            if (g.Phase == BjPhase.Done && !g.Settled) { g.Settled = true; paid = g.TotalPayout; net = paid - g.TotalBet; }
            var state = new List<KeyValuePair<string, string>> { new("bj", g.Serialize()), new("bj.shoe", g.SerializeShoe()) };
            if (NJWallet.Commit(tag, staked, paid, net, state)) return true;
            NitroJackpotPlugin.Log.Warning($"[NJ:BJ] {tag}: wallet refused (staked {staked}, chips {NJWallet.Chips}), table reloaded from file");
            _game = null;
            return false;
        }
    }

    internal static class BlackjackPage
    {
        // Bez żetonu 1 (użytkownik 2026-12-01: "kto normalny gra na jedynkach"); najmniejsza stawka to 5.
        private static readonly long[] Denoms = { 5, 25, 100, 500, 1000, 10000 };
        private static readonly string[] DenomFiles = { "chip_5", "chip_25", "chip_100", "chip_500", "chip_1k", "chip_10k" };

        // Stawka składana z żetonów przed rozdaniem (jeszcze nie pobrana), osobno dla każdego komputera.
        private static readonly Dictionary<UIPanel, long> _pending = new Dictionary<UIPanel, long>();

        // Co ten komputer już pokazał: runda, liczba kart dealera, odkryta karta, liczby kart rąk. Nowe karty animujemy.
        private static readonly Dictionary<UIPanel, (int round, int dealer, bool hole, int[] hands)> _shown = new Dictionary<UIPanel, (int, int, bool, int[])>();

        // Stół i panel przycisków mieszczą się razem w oknie przeglądarki (użytkownik 2026-12-01: HIT/STAND były pod krawędzią).
        private const float ControlsH = 104f, MinTableH = 420f, MaxTableH = 600f;

        public static float Build(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Action<string, bool> flash)
        {
            if (!NJWallet.Loaded)
            {
                var box = NJUi.Box(root, cx, y, cw, 120f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
                NJUi.Label(panel, box, "Loading your casino account...", 0f, 0f, cw, 120f, NJUi.Text, 20, true, TextAnchor.MiddleCenter);
                return y + 120f;
            }
            var g = BlackjackTable.Game;
            float th = Math.Max(MinTableH, Math.Min(MaxTableH, ctx.Height - y - ControlsH - 22f));
            var table = NJUi.Box(root, cx, y, cw, th, NJUi.FeltMid, 24f, NJUi.GoldDark, 2f);
            NJUi.Picture(table, "table/felt_blackjack.png", 0f, 0f, cw, th, ScaleMode.ScaleAndCrop);
            NJUi.Box(table, 0f, 0f, cw, th, new Color(0.05f, 0.02f, 0.09f, 0.25f));
            NJUi.Picture(table, "table/discard_tray.png", 20f, 12f, 120f, 88f, ScaleMode.ScaleToFit);
            float shoeX = cw - 150f, shoeY = 12f;
            NJUi.Picture(table, "table/card_shoe.png", shoeX, shoeY, 132f, 104f, ScaleMode.ScaleToFit);

            _shown.TryGetValue(panel, out var seen);
            bool sameRound = seen.hands != null && seen.round == g.Round;
            var deal = new List<(object ve, float x, float y)>();   // nowe karty w kolejności rozdania (element i miejsce docelowe)
            float endDelay = 0f;

            if (g.Phase == BjPhase.Idle) NJUi.Label(panel, table, "PLACE YOUR BET", 0f, th / 2f - 30f, cw, 60f, NJUi.Gold, 40, true, TextAnchor.MiddleCenter, false, true);
            else
            {
                // Karty: duże przy 1-2 rękach, mniejsze przy 3-4 (games.md 1, miejsce na stole).
                // Wysokość karty z miejsca: dealer (od 44 px) + odstęp na napisy + ręka + suma i stawka pod ręką.
                bool small = g.Hands.Count > 2;
                float h = Math.Min((small ? 84f : 104f) * 1.4f, (th - 170f) / 2f), w = h / 1.4f;
                float dealerY = 44f, handTop = th - 64f - h, midY = (dealerY + h + handTop) / 2f;

                // Dealer.
                bool hidden = !g.HoleRevealed;
                string dTotal = hidden ? Blackjack.Value(g.Dealer[0]) == 1 ? "1 / 11" : Blackjack.Value(g.Dealer[0]).ToString() : TotalText(g.Dealer);
                NJUi.Label(panel, table, $"DEALER  {dTotal}", 0f, 10f, cw, 30f, NJUi.Text, 18, true, TextAnchor.MiddleCenter, false, true);
                float dStep = w * 0.62f, dW = w + (g.Dealer.Count - 1) * dStep, dx = (cw - dW) / 2f;
                var dealerVes = new List<(object ve, float x, float y)>();
                for (int i = 0; i < g.Dealer.Count; i++) dealerVes.Add((NJCards.Card(panel, table, g.Dealer[i], dx + i * dStep, dealerY, w, h, hidden && i == 1), dx + i * dStep, dealerY));

                // Ręce gracza.
                int k = g.Hands.Count;
                float slot = (cw - 80f) / k;
                var handVes = new List<List<(object ve, float x, float y)>>();
                for (int j = 0; j < k; j++)
                {
                    var hand = g.Hands[j];
                    bool active = g.Phase == BjPhase.Player && j == g.Active;
                    float step = w * (hand.Cards.Count > 4 ? 0.24f : 0.32f);
                    float hw = w + (hand.Cards.Count - 1) * step, hx = 40f + j * slot + (slot - hw) / 2f;
                    if (active) NJUi.Box(table, hx - 10f, handTop - 10f, hw + 20f, h + 20f, new Color(0.95f, 0.76f, 0.31f, 0.12f), 12f, NJUi.Gold, 2f);
                    var ves = new List<(object ve, float x, float y)>();
                    for (int i = 0; i < hand.Cards.Count; i++)
                    {
                        float px = hx + i * step, py = handTop - i * (small ? 6f : 8f);
                        var ve = NJCards.Card(panel, table, hand.Cards[i], px, py, w, h, false);
                        if (g.Phase == BjPhase.Player && !active) S.Opacity(UIRuntime.GetStyle(ve), 0.55f);
                        ves.Add((ve, px, py));
                    }
                    handVes.Add(ves);
                    string bet = "BET " + NJUi.N(hand.Bet) + (hand.Doubled ? "  (x2)" : "");
                    NJUi.Label(panel, table, TotalText(hand.Cards), 40f + j * slot, handTop + h + 6f, slot, 28f, active ? NJUi.Gold : NJUi.Text, 20, true, TextAnchor.MiddleCenter, false, true);
                    NJUi.Label(panel, table, bet, 40f + j * slot, handTop + h + 32f, slot, 24f, NJUi.TextDim, 14, true, TextAnchor.MiddleCenter, false, true);
                }

                // Kolejność animacji: nowa runda jak przy stole (gracz, dealer, gracz, dealer), potem nowe karty rąk, potem dealer.
                int seenDealer = sameRound ? seen.dealer : 0;
                if (!sameRound)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        if (handVes.Count > 0 && i < handVes[0].Count) deal.Add(handVes[0][i]);
                        if (i < dealerVes.Count) deal.Add(dealerVes[i]);
                    }
                    for (int j = 0; j < handVes.Count; j++) for (int i = j == 0 ? 2 : 0; i < handVes[j].Count; i++) deal.Add(handVes[j][i]);
                    for (int i = 2; i < dealerVes.Count; i++) deal.Add(dealerVes[i]);
                    seenDealer = dealerVes.Count;
                }
                else
                {
                    for (int j = 0; j < handVes.Count; j++)
                    {
                        int from = j < seen.hands.Length ? Math.Min(seen.hands[j], handVes[j].Count) : 0;
                        for (int i = from; i < handVes[j].Count; i++) deal.Add(handVes[j][i]);
                    }
                }
                float delay = 0f;
                foreach (var d in deal) { SlideFromShoe(d.ve, shoeX + 40f, shoeY + 30f, d.x, d.y, delay); delay += 0.22f; }
                // Odkrycie karty dealera i dobieranie dealera po ruchu gracza.
                if (sameRound && g.HoleRevealed && !seen.hole && dealerVes.Count > 1) { Flip(dealerVes[1].ve, delay); delay += 0.35f; }
                if (sameRound) for (int i = Math.Max(2, seenDealer); i < dealerVes.Count; i++) { SlideFromShoe(dealerVes[i].ve, shoeX + 40f, shoeY + 30f, dealerVes[i].x, dealerVes[i].y, delay); delay += 0.45f; }
                endDelay = delay;

                _shown[panel] = (g.Round, g.Dealer.Count, g.HoleRevealed, g.Hands.Select(x => x.Cards.Count).ToArray());

                if (g.Phase == BjPhase.Done) Results(panel, table, g, cw, th, slot, handTop, midY, endDelay);
                else if (g.Phase == BjPhase.Insurance) NJUi.Label(panel, table, "Dealer shows an Ace. Insurance?", 0f, midY - 20f, cw, 40f, NJUi.Gold, 24, true, TextAnchor.MiddleCenter, false, true);
                else if (g.Hands.Count > 1) NJUi.Label(panel, table, $"HAND {g.Active + 1} OF {g.Hands.Count}", 0f, midY - 17f, cw, 34f, NJUi.Gold, 20, true, TextAnchor.MiddleCenter, false, true);
            }
            if (g.Phase == BjPhase.Idle) _shown.Remove(panel);
            y += th + 10f;

            y = Controls(panel, ctx, root, cx, cw, y, g, flash);
            NJUi.Label(panel, root, "Blackjack pays 3 to 2. Dealer stands on all 17s. Double on any two cards, also after a split. Split pairs up to 4 hands; split aces get one card each. Insurance pays 2 to 1.", cx, y + 10f, cw, 44f, NJUi.TextDim, 14, false, TextAnchor.UpperCenter, true);
            return y + 60f;
        }

        private static string TotalText(IList<int> cards)
        {
            int t = Blackjack.Total(cards, out bool soft);
            if (cards.Count == 2 && t == 21) return "BLACKJACK";
            if (t > 21) return t + "  BUST";
            return soft && t != 21 ? $"{t - 10} / {t}" : t.ToString();
        }

        // Wynik: napis przy każdej ręce i podsumowanie na środku, po animacji kart.
        private static void Results(UIPanel panel, object table, Blackjack g, float cw, float th, float slot, float handTop, float midY, float delay)
        {
            for (int j = 0; j < g.Hands.Count; j++)
            {
                var hand = g.Hands[j];
                long net = hand.Payout - hand.Bet;
                (string text, Color col) = hand.Result switch
                {
                    "BLACKJACK" => ($"BLACKJACK  +{NJUi.N(net)}{NJUi.CrSigned(net)}", NJUi.Gold),
                    "WIN" => ($"WIN  +{NJUi.N(net)}{NJUi.CrSigned(net)}", NJUi.Win),
                    "PUSH" => ("PUSH", NJUi.Text),
                    "BUST" => ($"BUST  -{NJUi.N(hand.Bet)}{NJUi.CrSigned(-hand.Bet)}", NJUi.Red),
                    _ => ($"LOSE  -{NJUi.N(hand.Bet)}{NJUi.CrSigned(-hand.Bet)}", NJUi.Red),
                };
                float bw = Math.Min(slot - 8f, NJSettings.ShowCr ? 300f : 200f);
                var badge = NJUi.Box(table, 40f + j * slot + slot / 2f - bw / 2f, handTop - 46f, bw, 36f, new Color(0f, 0f, 0f, 0.7f), 18f, col, 2f);
                NJUi.Label(panel, badge, text, 0f, 0f, bw, 36f, col, bw < 240f && NJSettings.ShowCr ? 12 : 15, true, TextAnchor.MiddleCenter);
                FadeIn(badge, delay);
            }
            long total = g.TotalPayout - g.TotalBet;
            bool natural = g.Hands.Any(x => x.Result == "BLACKJACK");
            object centre;
            if (natural && NJUi.Image("win/win_blackjack.png") != null) centre = NJUi.Picture(table, "win/win_blackjack.png", cw / 2f - 230f, midY - 60f, 460f, 100f, ScaleMode.ScaleToFit);
            else
            {
                string text = total > 0 ? $"YOU WIN {NJUi.N(total)} CHIPS{NJUi.Cr(total)}" : total == 0 ? "PUSH" : $"DEALER WINS{(NJSettings.ShowCr ? "  " + NJUi.N(-total) + " CHIPS" + NJUi.CrSigned(total) : "")}";
                centre = NJUi.Box(table, 0f, midY - 40f, cw, 56f, NJUi.Clear);
                NJUi.Label(panel, centre, text, 0f, 0f, cw, 56f, total > 0 ? NJUi.Gold : total == 0 ? NJUi.Text : NJUi.Red, 36, true, TextAnchor.MiddleCenter, false, true);
            }
            FadeIn(centre, delay);
            if (g.InsurancePayout > 0)
            {
                var ins = NJUi.Box(table, 0f, midY + 14f, cw, 26f, NJUi.Clear);
                NJUi.Label(panel, ins, $"Insurance pays {NJUi.N(g.InsurancePayout)}{NJUi.Cr(g.InsurancePayout)}", 0f, 0f, cw, 26f, NJUi.Win, 16, true, TextAnchor.MiddleCenter, false, true);
                FadeIn(ins, delay);
            }
            // Szczęście zmieniło przynajmniej jedną kartę na lepszą (economy.md 3): mały złoty znaczek.
            if (g.LuckyDraws > 0)
            {
                var lucky = NJUi.Picture(table, "win/win_lucky.png", 20f, th - 80f, 200f, 64f, ScaleMode.ScaleToFit);
                if (lucky == null) { lucky = NJUi.Box(table, 20f, th - 60f, 120f, 40f, NJUi.Clear); NJUi.Label(panel, lucky, "LUCKY!", 0f, 0f, 120f, 40f, NJUi.Gold, 22, true, TextAnchor.MiddleLeft, false, true); }
                FadeIn(lucky, delay);
            }
        }

        // ── Panel pod stołem: stawka albo ruchy ─────────────────────────────
        private static float Controls(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Blackjack g, Action<string, bool> flash)
        {
            const float H = ControlsH, by = (H - 56f) / 2f;
            var box = NJUi.Box(root, cx, y, cw, H, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            // Saldo żetonów zawsze przy przyciskach, bo pasek górny bywa poza ekranem (użytkownik 2026-12-01).
            NJUi.Picture(box, "icons/icon_chips.png", 20f, H / 2f - 30f, 22f, 22f, ScaleMode.ScaleToFit, NJUi.Gold);
            NJUi.Label(panel, box, "YOUR CHIPS", 48f, H / 2f - 32f, 140f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, box, NJUi.N(NJWallet.Chips), 20f, H / 2f - 6f, 170f, 36f, NJUi.Text, 24, true, TextAnchor.MiddleLeft, false, true);
            NJUi.Label(panel, box, NJUi.CrLine(NJWallet.Chips), 20f, H / 2f + 28f, 170f, 18f, NJUi.TextDim, 12);
            NJUi.Box(box, 196f, 16f, 1f, H - 32f, NJUi.PanelLine);
            float left = 212f;
            if (g.Phase == BjPhase.Insurance)
            {
                long ins = g.Hands[0].Bet / 2;
                NJUi.Label(panel, box, $"Insurance costs {NJUi.N(ins)} chips and pays 2 to 1 if the dealer has Blackjack.", left, 0f, cw - left - 500f, H, NJUi.Text, 16, false, TextAnchor.MiddleLeft, true);
                NJUi.Button(panel, ctx, box, $"INSURANCE ({NJUi.N(ins)})", cw - 480f, by + 2f, 240f, 52f, NJUi.ButtonKind.Gold, 17, () => Act(ctx, flash, () => (BlackjackTable.Insurance(true, out var m), m)), !g.CanInsure || ins > NJWallet.Chips);
                NJUi.Button(panel, ctx, box, "NO THANKS", cw - 224f, by + 2f, 200f, 52f, NJUi.ButtonKind.Dark, 17, () => Act(ctx, flash, () => (BlackjackTable.Insurance(false, out var m), m)));
                return y + H;
            }
            if (g.Phase == BjPhase.Player)
            {
                var h = g.Current;
                bool afford = h != null && h.Bet <= NJWallet.Chips;
                float bw = Math.Min(200f, (cw - left - 24f - 3 * 16f) / 4f), bx = left + (cw - left - (4 * bw + 3 * 16f)) / 2f;
                NJUi.Button(panel, ctx, box, "HIT", bx, by, bw, 56f, NJUi.ButtonKind.Gold, 20, () => { BlackjackTable.Hit(); ctx.Refresh?.Invoke(); }, !g.CanHit);
                NJUi.Button(panel, ctx, box, "STAND", bx + (bw + 16f), by, bw, 56f, NJUi.ButtonKind.Red, 20, () => { BlackjackTable.Stand(); ctx.Refresh?.Invoke(); });
                NJUi.Button(panel, ctx, box, "DOUBLE", bx + 2 * (bw + 16f), by, bw, 56f, NJUi.ButtonKind.Purple, 20, () => Act(ctx, flash, () => (BlackjackTable.Double(out var m), m)), !g.CanDouble || !afford);
                NJUi.Button(panel, ctx, box, "SPLIT", bx + 3 * (bw + 16f), by, bw, 56f, NJUi.ButtonKind.Purple, 20, () => Act(ctx, flash, () => (BlackjackTable.Split(out var m), m)), !g.CanSplit || !afford);
                return y + H;
            }

            // Stawka: klik w żeton dodaje, CLEAR zeruje, REBET = poprzednia stawka, DEAL rozdaje.
            if (!_pending.TryGetValue(panel, out long bet)) bet = Math.Min(g.LastBet, NJWallet.Chips);
            float chip = 62f, gap = 8f;
            for (int i = 0; i < Denoms.Length; i++)
            {
                long v = Denoms[i];
                bool can = bet + v <= NJWallet.Chips;
                var c = NJUi.Box(box, left + i * (chip + gap), (H - chip) / 2f, chip, chip, NJUi.Clear, chip / 2f);
                if (NJUi.Picture(c, $"chips/{DenomFiles[i]}.png", 0f, 0f, chip, chip, ScaleMode.ScaleToFit) == null) S.BgColor(UIRuntime.GetStyle(c), NJUi.Purple);
                // Biały napis z cieniem i obrysem: czytelny na każdym kolorze żetonu (użytkownik 2026-12-01).
                var lbl = NJUi.Label(panel, c, v >= 1000 ? (v / 1000) + "K" : v.ToString(), 0f, 0f, chip, chip, Color.white, 19, true, TextAnchor.MiddleCenter, false, true);
                var ls = UIRuntime.GetStyle(UIRuntime.WrapVE(lbl.GetRawPtr()));
                S.TextOutlineWidth(ls, 0.25f);
                S.TextOutlineColor(ls, new Color(0f, 0f, 0f, 0.9f));
                if (!can) S.Opacity(UIRuntime.GetStyle(c), 0.35f);
                else NJUi.Clickable(panel, ctx, c, NJUi.Clear, new Color(1f, 1f, 1f, 0.18f), () => { _pending[panel] = bet + v; ctx.Refresh?.Invoke(); });
            }
            float rx = left + Denoms.Length * (chip + gap) + 10f;
            NJUi.Label(panel, box, "BET", rx, H / 2f - 32f, 160f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, box, NJUi.N(bet), rx, H / 2f - 8f, 130f, 40f, NJUi.Gold, 30, true, TextAnchor.MiddleLeft, false, true);
            float bw2 = 110f, dealW = 150f, right = cw - 24f;
            NJUi.Button(panel, ctx, box, "DEAL", right - dealW, by, dealW, 56f, NJUi.ButtonKind.Gold, 22, () =>
            {
                bool ok = BlackjackTable.Deal(bet, out string m);
                if (ok) _pending[panel] = bet;
                if (!ok) flash(m, false); else ctx.Refresh?.Invoke();
            }, bet <= 0);
            NJUi.Button(panel, ctx, box, "REBET", right - dealW - 12f - bw2, by, bw2, 56f, NJUi.ButtonKind.Purple, 17, () => { _pending[panel] = Math.Min(g.LastBet, NJWallet.Chips); ctx.Refresh?.Invoke(); }, g.LastBet <= 0);
            NJUi.Button(panel, ctx, box, "CLEAR", right - dealW - 2 * (12f + bw2), by, bw2, 56f, NJUi.ButtonKind.Dark, 17, () => { _pending[panel] = 0; ctx.Refresh?.Invoke(); }, bet <= 0);
            return y + H;
        }

        private static void Act(BlastCoreWebPageContext ctx, Action<string, bool> flash, Func<(bool ok, string msg)> move)
        {
            var (ok, msg) = move();
            if (!ok && !string.IsNullOrEmpty(msg)) flash(msg, false); else ctx.Refresh?.Invoke();
        }

        // ── Animacje: karta z buta na miejsce, odwrócenie karty dealera, pojawienie się wyniku ──
        private static void SlideFromShoe(object ve, float fromX, float fromY, float toX, float toY, float delay)
        {
            var s = UIRuntime.GetStyle(ve);
            S.Opacity(s, 0f);
            NJAnim.Add(ve, 0.32f, t =>
            {
                float e = 1f - (1f - t) * (1f - t);
                S.Left(s, fromX + (toX - fromX) * e);
                S.Top(s, fromY + (toY - fromY) * e);
                S.Opacity(s, Math.Min(1f, t * 3f));
            }, false, delay);
        }

        private static void Flip(object ve, float delay)
        {
            var s = UIRuntime.GetStyle(ve);
            S.Scale(s, 0.01f, 1f);
            NJAnim.Add(ve, 0.3f, t => S.Scale(s, Math.Max(0.01f, t), 1f), false, delay);
        }

        private static void FadeIn(object ve, float delay)
        {
            if (ve == null) return;
            var s = UIRuntime.GetStyle(ve);
            S.Opacity(s, 0f);
            NJAnim.Add(ve, 0.35f, t => S.Opacity(s, t), false, delay);
        }

    }
}
