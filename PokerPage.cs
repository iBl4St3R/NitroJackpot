// PokerPage.cs
// Poker na nitrojackpot.com/poker (games.md 4). PokerTable: stolik bieżącego zapisu gry (state.poker), buy-in z żetonów kasyna (Commit),
// wstanie od stołu oddaje stos. Boty grają w tempie człowieka: Tick z OnUpdate robi jeden ruch co 0.6-1.6 s, tylko gdy ktoś patrzy na stronę pokera,
// i odświeża te strony. Strona: lobby stolików albo owalny stół z 6 miejscami, kartami wspólnymi, pulą, szansą w % przy all-in i przyciskami ruchów.

using System;
using System.Collections.Generic;
using System.Linq;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    internal static class PokerTable
    {
        private static Poker _game;
        private static int _version = int.MinValue;
        private static float _nextAt;

        // Po rozdaniu stół czeka na CONTINUE (użytkownik 2026-12-01: czas, żeby przeczytać wynik). Pierwsze rozdanie po usiądnięciu rusza samo.
        private static bool _continue;

        public static void Continue() { _continue = true; _nextAt = 0f; }
        private static readonly Dictionary<UIPanel, BlastCoreWebPageContext> _viewers = new Dictionary<UIPanel, BlastCoreWebPageContext>();

        private static bool _avatarsLoaded;

        // Awatary botów z Resources/Images/avatars/male i female (użytkownik 2026-12-01), ścieżki z "\" (separator "/" zajęty w zapisie stołu).
        private static void LoadAvatars()
        {
            if (_avatarsLoaded) return;
            _avatarsLoaded = true;
            string[] List(string sub)
            {
                try
                {
                    string dir = System.IO.Path.Combine(NJUi.ImagesDir, "avatars", sub);
                    if (!System.IO.Directory.Exists(dir)) return new string[0];
                    return System.IO.Directory.GetFiles(dir, "*.png").Select(f => "avatars\\" + sub + "\\" + System.IO.Path.GetFileName(f)).ToArray();
                }
                catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:IMG] avatars/{sub}: {ex.Message}"); return new string[0]; }
            }
            PokerBots.MaleAvatars = List("male");
            PokerBots.FemaleAvatars = List("female");
            NitroJackpotPlugin.Log.Msg($"[NJ:POKER] bot avatars: {PokerBots.MaleAvatars.Length} male, {PokerBots.FemaleAvatars.Length} female");
        }

        public static Poker Game
        {
            get
            {
                LoadAvatars();
                if (_version != NJWallet.LoadVersion) { _game = Poker.Deserialize(NJWallet.GetState("poker")); _version = NJWallet.LoadVersion; }
                if (_game != null) { _game.BonusPercent = NJLuck.BonusPercent; _game.Log = m => NitroJackpotPlugin.Log.Msg(m); _game.Rng = NJRandom.Rng; }
                return _game;
            }
        }

        public static void Watch(UIPanel panel, BlastCoreWebPageContext ctx) => _viewers[panel] = ctx;

        public static bool SitDown(int table, long buyIn, out string msg)
        {
            msg = "";
            if (!NJWallet.Loaded) { msg = "Your casino account is still loading."; return false; }
            if (Game != null) { msg = "You are already sitting at a table."; return false; }
            if (buyIn > NJWallet.Chips) { msg = $"You need {NJUi.N(buyIn)} chips for this buy-in. Visit the Cashier."; return false; }
            var g = Poker.NewTable(table, buyIn, NJRandom.Rng);
            if (!NJWallet.Commit("poker buy-in", buyIn, 0, null, State(g))) { msg = "Not enough chips."; return false; }
            _game = g;
            _nextAt = Time.realtimeSinceStartup + 0.8f;
            NitroJackpotPlugin.Log.Msg($"[NJ:POKER] sat down at {g.Info.Name} with {buyIn} chips");
            return true;
        }

        /// <summary>Wstanie od stołu: stos wraca do portfela. W trakcie rozdania gracz pasuje i traci to, co już wniósł do puli.</summary>
        public static void Leave()
        {
            var g = Game;
            if (g == null) return;
            long back = g.S[Poker.Player].Stack;
            NJWallet.Commit("poker cash out", 0, back, null, new[] { new KeyValuePair<string, string>("poker", "") });
            NitroJackpotPlugin.Log.Msg($"[NJ:POKER] left {g.Info.Name}{(g.InHand && !g.S[0].Folded ? " during a hand (folded)" : "")}, {back} chips back to the wallet");
            _game = null;
        }

        /// <summary>Dokupienie do stołu między rozdaniami (najwyżej do maksymalnego buy-inu).</summary>
        public static bool TopUp(long amount, out string msg)
        {
            msg = "";
            var g = Game;
            if (g == null || g.InHand) { msg = "You can add chips between hands."; return false; }
            long room = g.BB * Poker.BuyInMaxBB - g.S[0].Stack;
            amount = Math.Min(amount, room);
            if (amount <= 0) { msg = "Your stack is already at the table maximum."; return false; }
            if (amount > NJWallet.Chips) { msg = "Not enough chips. Visit the Cashier."; return false; }
            g.S[0].Stack += amount;
            if (!NJWallet.Commit("poker top up", amount, 0, null, State(g))) { g.S[0].Stack -= amount; msg = "Not enough chips."; return false; }
            _nextAt = Time.realtimeSinceStartup + 0.6f;
            return true;
        }

        public static bool Act(string what, long raiseTo)
        {
            var g = Game;
            if (g == null || g.ToAct != Poker.Player) return false;
            bool ok = what == "fold" ? g.Fold(0) : what == "call" ? g.CheckCall(0) : g.RaiseTo(0, raiseTo);
            if (ok) { Persist(g); _nextAt = Time.realtimeSinceStartup + 0.7f; }
            return ok;
        }

        /// <summary>Z OnUpdate: ruch bota, krok dobierania przy all-in albo nowe rozdanie, gdy przyszła pora i ktoś patrzy na stół.</summary>
        public static void Tick()
        {
            if (_viewers.Count == 0 || !NJWallet.Loaded) return;
            var g = Game;
            if (g == null || Time.realtimeSinceStartup < _nextAt) return;
            if (!_viewers.Keys.Any(p => NJSite.CurrentPage(p) == "poker")) return;
            float wait;
            try
            {
                if (!g.InHand)
                {
                    if (g.S[0].Stack <= 0) return;   // gracz bez żetonów na stole: czeka na dokupienie albo wstanie
                    if (g.HandNo > 0 && !_continue) return;
                    _continue = false;
                    g.StartHand();
                    wait = g.ToAct == Poker.Player ? 0.2f : 1.0f;
                }
                else if (g.RunOut) { g.AdvanceRunOut(); wait = 1.6f; }
                else if (g.ToAct > 0) { var street = g.Street; g.BotAct(); wait = 0.6f + (float)NJRandom.Rng.NextDouble() * 1.0f + (g.Street != street ? 0.6f : 0f); }
                else return;   // kolej gracza
                if (!g.InHand) wait = 0.3f;   // wynik zostaje na stole do CONTINUE
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:POKER] tick failed: {ex}"); wait = 2f; }
            Persist(g);
            _nextAt = Time.realtimeSinceStartup + wait;
            foreach (var kv in _viewers.ToList()) if (NJSite.CurrentPage(kv.Key) == "poker") kv.Value.Refresh?.Invoke();
        }

        // Stan stołu w wallet.txt; koniec rozdania raz liczony do statystyk (wynik netto gracza w tym rozdaniu).
        private static void Persist(Poker g)
        {
            long? net = null;
            if (!g.InHand && !g.Counted && g.HandNo > 0) { g.Counted = true; net = g.S[0].Stack - g.PlayerStartStack; }
            NJWallet.Commit("poker", 0, 0, net, State(g));
        }

        private static KeyValuePair<string, string>[] State(Poker g) => new[] { new KeyValuePair<string, string>("poker", g.Serialize()) };
    }

    internal static class PokerPage
    {
        private const float ControlsH = 104f;
        private static readonly Dictionary<UIPanel, long> _raise = new Dictionary<UIPanel, long>();
        private static readonly Dictionary<UIPanel, (int hand, int board)> _shown = new Dictionary<UIPanel, (int, int)>();

        public static float Build(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Action<string, bool> flash)
        {
            if (!NJWallet.Loaded)
            {
                var box = NJUi.Box(root, cx, y, cw, 120f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
                NJUi.Label(panel, box, "Loading your casino account...", 0f, 0f, cw, 120f, NJUi.Text, 20, true, TextAnchor.MiddleCenter);
                return y + 120f;
            }
            PokerTable.Watch(panel, ctx);
            var g = PokerTable.Game;
            return g == null ? Lobby(panel, ctx, root, cx, cw, y, flash) : TableView(panel, ctx, root, cx, cw, y, g, flash);
        }

        // ── Lobby stolików ──────────────────────────────────────────────────
        private static float Lobby(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Action<string, bool> flash)
        {
            NJUi.Label(panel, root, "TEXAS HOLD'EM POKER", cx, y, cw, 40f, NJUi.Gold, 28, true);
            NJUi.Label(panel, root, "No Limit, six seats: you and five regulars with their own style. Pick a table and a buy-in. The house takes 5% of the pot (max 3 big blinds) only when there was a flop.", cx, y + 42f, cw, 46f, NJUi.TextDim, 15, false, TextAnchor.UpperLeft, true);
            y += 100f;
            const float rowH = 96f;
            for (int t = 0; t < PokerBots.Tables.Length; t++)
            {
                var info = PokerBots.Tables[t];
                var row = NJUi.Box(root, cx, y, cw, rowH, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
                NJUi.Picture(row, "table/felt_poker.png", 0f, 0f, 150f, rowH, ScaleMode.ScaleAndCrop);
                NJUi.Label(panel, row, info.Name.ToUpperInvariant(), 170f, 14f, 300f, 32f, NJUi.Text, 22, true);
                NJUi.Label(panel, row, $"Blinds {NJUi.N(info.SB)} / {NJUi.N(info.BB)}   Buy-in {NJUi.N(info.BB * Poker.BuyInMinBB)} to {NJUi.N(info.BB * Poker.BuyInMaxBB)} chips" + (NJSettings.ShowCr ? $" ({NJUi.N(info.BB * Poker.BuyInMinBB * NJWallet.ChipValue)} to {NJUi.N(info.BB * Poker.BuyInMaxBB * NJWallet.ChipValue)} CR)" : ""), 170f, 50f, cw - 170f - 560f, 28f, NJUi.TextDim, 15);
                long[] buys = { info.BB * Poker.BuyInMinBB, info.BB * 100, info.BB * Poker.BuyInMaxBB };
                for (int b = 0; b < 3; b++)
                {
                    long amount = buys[b];
                    int table = t;
                    float bx = cw - 24f - (3 - b) * 176f;
                    NJUi.Button(panel, ctx, row, $"SIT {NJUi.N(amount)}", bx, 22f, 164f, 52f, b == 1 ? NJUi.ButtonKind.Gold : NJUi.ButtonKind.Purple, 16, () =>
                    {
                        if (PokerTable.SitDown(table, amount, out string m)) ctx.Refresh?.Invoke(); else flash(m, false);
                    }, amount > NJWallet.Chips);
                }
                y += rowH + 12f;
            }
            return y;
        }

        // ── Stół ────────────────────────────────────────────────────────────
        private static float TableView(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Poker g, Action<string, bool> flash)
        {
            float area = Math.Max(520f, ctx.Height - y - ControlsH - 22f);
            var felt = NJUi.Box(root, cx, y, cw, area, NJUi.Hex("#1A0D2A"), 24f, NJUi.GoldDark, 2f);
            NJUi.Picture(felt, "table/felt_poker.png", 0f, 0f, cw, area, ScaleMode.ScaleAndCrop);
            NJUi.Box(felt, 0f, 0f, cw, area, new Color(0.05f, 0.02f, 0.09f, 0.25f));
            NJUi.Label(panel, felt, $"{g.Info.Name.ToUpperInvariant()}   BLINDS {NJUi.N(g.Info.SB)} / {NJUi.N(g.BB)}   HAND #{g.HandNo}", 20f, 12f, cw * 0.6f, 26f, NJUi.TextDim, 13, true);
            NJUi.Button(panel, ctx, felt, "LEAVE TABLE", cw - 170f, 10f, 150f, 38f, NJUi.ButtonKind.Dark, 13, () => { PokerTable.Leave(); ctx.Refresh?.Invoke(); });

            float ox = cw / 2f, oy = area * 0.5f, rx = cw * 0.38f, ry = area * 0.33f;
            _shown.TryGetValue(panel, out var seen);
            bool sameHand = seen.hand == g.HandNo;

            // Karty wspólne i pula na środku; nowe karty pojawiają się z animacją.
            float cwd = Math.Min(70f, cw * 0.06f), chg = cwd * 1.4f, gap = cwd * 0.16f;
            float bx = ox - (5 * cwd + 4 * gap) / 2f, by = oy - chg / 2f - 10f;
            for (int i = 0; i < 5; i++)
            {
                float x = bx + i * (cwd + gap);
                if (i >= g.Board.Count) { NJUi.Box(felt, x, by, cwd, chg, new Color(0f, 0f, 0f, 0.18f), cwd * 0.08f, new Color(1f, 1f, 1f, 0.15f), 1f); continue; }
                if (g.WinCards.Contains(g.Board[i])) NJUi.Box(felt, x - 4f, by - 4f, cwd + 8f, chg + 8f, new Color(0.95f, 0.76f, 0.31f, 0.3f), cwd * 0.1f, NJUi.Gold, 3f);
                var card = NJCards.Card(panel, felt, g.Board[i], x, by, cwd, chg, false);
                if (!sameHand || i >= seen.board) FadeIn(card, (i - (sameHand ? seen.board : 0)) * 0.18f);
            }
            _shown[panel] = (g.HandNo, g.Board.Count);
            long pot = g.Pot;
            if ((pot > 0 || g.Rake > 0) && (g.InHand || g.Result.Length == 0))
                NJUi.Label(panel, felt, $"POT {NJUi.N(pot)}" + (g.Rake > 0 ? $"   (rake {NJUi.N(g.Rake)})" : ""), ox - 200f, by + chg + 10f, 400f, 30f, NJUi.Gold, 20, true, TextAnchor.MiddleCenter, false, true);
            if (!g.InHand && g.Result.Length > 0)
            {
                var res = NJUi.Box(felt, ox - 320f, by + chg + 8f, 640f, 44f, new Color(0f, 0f, 0f, 0.75f), 22f, NJUi.Gold, 2f);
                string resText = g.WinSeat >= 0 ? $"{g.NameOf(g.WinSeat)} {(g.WinSeat == Poker.Player ? "win" : "wins")} {NJUi.N(g.WinAmount)}{NJUi.Cr(g.WinAmount)}" + (g.WinHand.Length > 0 ? $" with {g.WinHand}" : "") : g.Result;
                NJUi.Label(panel, res, resText, 0f, 0f, 640f, 44f, NJUi.Gold, 18, true, TextAnchor.MiddleCenter);
                FadeIn(res, 0.2f);
            }

            // Miejsca na elipsie: gracz na dole, dalej zgodnie z ruchem wskazówek.
            for (int i = 0; i < Poker.Seats; i++)
            {
                float ang = (90f + i * 60f) * Mathf.Deg2Rad;
                float sx = ox + rx * Mathf.Cos(ang), sy = oy + ry * Mathf.Sin(ang);
                // Górne boczne miejsca 50 px wyżej: ich FOLD pod tabliczką nachodził na FOLD dolnego sąsiada, a żetony zakładu z prawej na ostatnią kartę stołu (zrzut fold1.png).
                if (Mathf.Sin(ang) < -0.1f && Mathf.Abs(Mathf.Cos(ang)) > 0.1f) sy -= 50f;
                Seat(panel, felt, g, i, sx, sy, ox, oy, cwd);
            }

            if (g.LuckyDraws > 0 && !g.InHand)
            {
                var lucky = NJUi.Picture(felt, "win/win_lucky.png", 20f, area - 76f, 190f, 60f, ScaleMode.ScaleToFit);
                if (lucky == null) NJUi.Label(panel, felt, "LUCKY!", 20f, area - 56f, 120f, 40f, NJUi.Gold, 22, true, TextAnchor.MiddleLeft, false, true);
            }
            y += area + 10f;
            return Controls(panel, ctx, root, cx, cw, y, g, flash);
        }

        private static void Seat(UIPanel panel, object felt, Poker g, int i, float sx, float sy, float ox, float oy, float boardCard)
        {
            var s = g.S[i];
            bool me = i == Poker.Player, toAct = g.ToAct == i, reveal = me || (g.Showdown && !s.Folded) || (g.RunOut && !s.Folded);
            float av = me ? 84f : 72f;
            var box = NJUi.Box(felt, sx - 90f, sy - av / 2f - 10f, 180f, av + 70f, NJUi.Clear);
            S.Overflow(UIRuntime.GetStyle(box), "Visible");
            if (s.Folded) S.Opacity(UIRuntime.GetStyle(box), 0.45f);

            // Awatar w kółku i pierścień (złoty, gdy ten gracz ma ruch).
            string avatar = me || string.IsNullOrEmpty(s.Avatar) ? "poker/avatar_player.png" : s.Avatar;
            var pic = NJUi.Box(box, 90f - av / 2f, 10f, av, av, NJUi.Hex("#2E1749"), av / 2f, toAct ? NJUi.Gold : NJUi.GoldDark, toAct ? 3f : 2f);
            if (NJUi.Picture(pic, avatar, 0f, 0f, av, av, ScaleMode.ScaleAndCrop, null, av / 2f) == null && !me)
                NJUi.Label(panel, pic, s.Name.Length > 0 ? s.Name.Substring(0, 1) : "?", 0f, 0f, av, av, NJUi.Gold, (int)(av * 0.45f), true, TextAnchor.MiddleCenter);
            if (toAct) { var ring = NJUi.MaskPicture(box, "poker/seat_ring.png", 90f - av * 0.75f, 10f - av * 0.25f, av * 1.5f, av * 1.5f, NJUi.Gold); NJAnim.Pulse(ring, 1.1f, 0.3f, 1f); }

            string name = me ? "YOU" : s.Name.ToUpperInvariant();
            // Tabliczka: imię i stos w żetonach, bez CR nawet przy Show CR value (trzecia linia nachodziła na sąsiednie elementy, zrzuty pokeroverlap); CR gracz widzi w rogu na dole i w komunikacie wyniku. Styl bota tylko przy "Show poker player styles" (domyślnie ukryty).
            const float plateH = 44f;
            var plate = NJUi.Box(box, 20f, av + 12f, 140f, plateH, new Color(0f, 0f, 0f, 0.7f), 10f, toAct ? NJUi.Gold : NJUi.PanelLine, 1f);
            NJUi.Label(panel, plate, name, 0f, 2f, 140f, 20f, toAct ? NJUi.Gold : NJUi.Text, 13, true, TextAnchor.MiddleCenter);
            NJUi.Label(panel, plate, s.AllIn ? "ALL IN" : NJUi.N(s.Stack), 0f, 21f, 140f, 20f, s.AllIn ? NJUi.Red : NJUi.TextDim, 13, true, TextAnchor.MiddleCenter);
            float below = av + 12f + plateH + 2f;
            if (!me && NJSettings.ShowArchetypes) { NJUi.Label(panel, box, PokerBots.Styles[s.Style].Kind, 0f, below, 180f, 18f, NJUi.TextDim, 11, false, TextAnchor.MiddleCenter); below += 18f; }

            // Karty: gracz duże obok awatara; boty małe, zakryte do showdownu.
            if (g.InHand || g.Showdown)
            {
                if (!s.Folded || me)
                {
                    // Karty obok awatara (nad nim wychodziły poza sukno u górnego miejsca, zrzut uipoker.png): po prawej, a przy miejscach z prawej strony stołu po lewej.
                    float cw2 = me ? boardCard : boardCard * 0.62f, ch2 = cw2 * 1.4f, step = me ? cw2 * 0.72f : cw2 * 0.55f + 4f;
                    bool leftSide = !me && sx > ox + 1f;
                    float cxs = leftSide ? 90f - av / 2f - 8f - (cw2 + step) : 90f + av / 2f + (me ? 12f : 8f), cys = 10f + av / 2f - ch2 / 2f;
                    for (int k = 0; k < 2; k++)
                    {
                        int c = s.Hole[k];
                        if (c < 0) continue;
                        float kx = cxs + k * step;
                        if (g.WinCards.Contains(c)) NJUi.Box(box, kx - 3f, cys - 3f, cw2 + 6f, ch2 + 6f, NJUi.Gold, 6f);
                        NJCards.Card(panel, box, c, kx, cys, cw2, ch2, !reveal);
                    }
                }
            }
            // Ostatni ruch, szansa przy all-in, "myśli...": nad awatarem, a przy górnych miejscach pod tabliczką (inaczej poza suknem).
            bool top = sy < oy - 1f;
            float tagY = top ? below + 2f : -22f;
            if (s.Equity >= 0)
            {
                var eq = NJUi.Box(box, 50f, tagY - 4f, 80f, 26f, new Color(0f, 0f, 0f, 0.8f), 13f, NJUi.Gold, 1f);
                NJUi.Label(panel, eq, $"{s.Equity * 100:0}%", 0f, 0f, 80f, 26f, NJUi.Gold, 15, true, TextAnchor.MiddleCenter);
            }
            else if (toAct && !me)
            {
                var dots = NJUi.MaskPicture(box, "poker/thinking_dots.png", 60f, tagY + 4f, 60f, 18f, NJUi.Text);
                if (dots != null) NJAnim.Pulse(dots, 0.8f, 0.3f, 1f);
                else NJUi.Label(panel, box, "thinking...", 0f, tagY + 2f, 180f, 18f, NJUi.TextDim, 12, false, TextAnchor.MiddleCenter);
            }
            else if (s.Last.Length > 0)
            {
                var tag = NJUi.Box(box, 30f, tagY, 120f, 22f, s.Last == "FOLD" ? new Color(0.3f, 0.3f, 0.3f, 0.8f) : new Color(0.35f, 0.13f, 0.6f, 0.9f), 11f);
                NJUi.Label(panel, tag, s.Last, 0f, 0f, 120f, 22f, Color.white, 11, true, TextAnchor.MiddleCenter);
            }

            // Zakład na tej ulicy przed miejscem i przycisk dealera.
            if (s.Bet > 0)
            {
                // Miejsca na środku góry i dołu (bot u góry i gracz): zakład na lewo od awatara, bo w stronę środka trafiał na tabliczkę i napisy (zrzut zaslania.png).
                bool middle = Mathf.Abs(sx - ox) < 1f;
                float bx = middle ? sx - av / 2f - 90f : Mathf.Lerp(sx, ox, 0.42f), byy = middle ? sy + 4f : Mathf.Lerp(sy, oy, 0.42f);
                var bet = NJUi.Box(felt, bx - 50f, byy - 14f, 100f, 28f, new Color(0f, 0f, 0f, 0.55f), 14f);
                NJUi.Picture(bet, "chips/chip_100.png", 2f, 2f, 24f, 24f, ScaleMode.ScaleToFit);
                NJUi.Label(panel, bet, NJUi.N(s.Bet), 28f, 0f, 68f, 28f, NJUi.Gold, 13, true, TextAnchor.MiddleLeft);
            }
            if (g.Button == i)
            {
                bool mid = Mathf.Abs(sx - ox) < 1f;
                float dx = mid ? sx - av / 2f - 40f : Mathf.Lerp(sx, ox, 0.22f) + (sx > ox + 1f ? 40f : -40f), dy = mid ? sy - av / 2f + 4f : Mathf.Lerp(sy, oy, 0.22f);
                if (NJUi.Picture(felt, "poker/dealer_button.png", dx - 15f, dy - 15f, 30f, 30f, ScaleMode.ScaleToFit) == null)
                {
                    var d = NJUi.Box(felt, dx - 13f, dy - 13f, 26f, 26f, Color.white, 13f);
                    NJUi.Label(panel, d, "D", 0f, 0f, 26f, 26f, NJCards.BlackInk, 14, true, TextAnchor.MiddleCenter);
                }
            }
        }

        // ── Pasek ruchów ────────────────────────────────────────────────────
        private static float Controls(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Poker g, Action<string, bool> flash)
        {
            const float H = ControlsH, by = (H - 56f) / 2f;
            var box = NJUi.Box(root, cx, y, cw, H, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            var me = g.S[Poker.Player];
            NJUi.Label(panel, box, "YOUR STACK", 20f, H / 2f - 32f, 170f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, box, NJUi.N(me.Stack), 20f, H / 2f - 6f, 170f, 36f, NJUi.Text, 24, true, TextAnchor.MiddleLeft, false, true);
            NJUi.Label(panel, box, NJUi.CrLine(me.Stack), 20f, H / 2f + 28f, 170f, 18f, NJUi.TextDim, 12);
            NJUi.Box(box, 196f, 16f, 1f, H - 32f, NJUi.PanelLine);
            float left = 212f;

            if (!g.InHand && me.Stack <= 0)
            {
                long buy = g.BB * 100;
                NJUi.Label(panel, box, "You are out of chips at this table.", left, 0f, 360f, H, NJUi.Text, 16, true);
                NJUi.Button(panel, ctx, box, $"ADD {NJUi.N(buy)}", cw - 24f - 200f, by, 200f, 56f, NJUi.ButtonKind.Gold, 17, () => { if (PokerTable.TopUp(buy, out string m)) ctx.Refresh?.Invoke(); else flash(m, false); }, buy > NJWallet.Chips);
                return y + H;
            }
            if (!g.InHand && g.HandNo > 0)
            {
                NJUi.Label(panel, box, "Hand over. Take your time, then continue.", left, 0f, cw - left - 500f, H, NJUi.TextDim, 16, true);
                long room0 = g.BB * Poker.BuyInMaxBB - me.Stack;
                if (room0 > 0) NJUi.Button(panel, ctx, box, $"TOP UP {NJUi.N(Math.Min(room0, NJWallet.Chips))}", cw - 24f - 200f - 16f - 220f, by, 220f, 56f, NJUi.ButtonKind.Purple, 15, () => { if (PokerTable.TopUp(room0, out string m)) ctx.Refresh?.Invoke(); else flash(m, false); }, NJWallet.Chips <= 0);
                NJUi.Button(panel, ctx, box, "CONTINUE", cw - 24f - 200f, by - 4f, 200f, 64f, NJUi.ButtonKind.Gold, 22, () => { PokerTable.Continue(); ctx.Refresh?.Invoke(); });
                return y + H;
            }
            if (g.ToAct != Poker.Player)
            {
                string wait = !g.InHand ? "Shuffling..." : g.RunOut ? "All in! Dealing the board..." : g.S[Poker.Player].Folded ? "You folded. Watching the hand..." : $"Waiting for {g.NameOf(Math.Max(0, g.ToAct))}...";
                NJUi.Label(panel, box, wait, left, 0f, cw - left - 260f, H, NJUi.TextDim, 17, true);
                // Między rozdaniami: dokupienie do pełnego stosu.
                long room = g.BB * Poker.BuyInMaxBB - me.Stack;
                if (!g.InHand && room > 0) NJUi.Button(panel, ctx, box, $"TOP UP {NJUi.N(Math.Min(room, NJWallet.Chips))}", cw - 24f - 220f, by, 220f, 56f, NJUi.ButtonKind.Purple, 15, () => { if (PokerTable.TopUp(room, out string m)) ctx.Refresh?.Invoke(); else flash(m, false); }, NJWallet.Chips <= 0);
                return y + H;
            }

            long toCall = g.ToCall(0), min = g.MinRaiseTo(0), max = g.MaxRaiseTo(0), pot = g.Pot;
            if (!_raise.TryGetValue(panel, out long raise) || raise < min || raise > max) raise = min;
            float x = left;
            NJUi.Button(panel, ctx, box, "FOLD", x, by, 100f, 56f, NJUi.ButtonKind.Dark, 17, () => { PokerTable.Act("fold", 0); ctx.Refresh?.Invoke(); }, toCall == 0);
            x += 108f;
            NJUi.Button(panel, ctx, box, toCall == 0 ? "CHECK" : $"CALL {NJUi.N(toCall)}", x, by, 170f, 56f, NJUi.ButtonKind.Red, 17, () => { PokerTable.Act("call", 0); ctx.Refresh?.Invoke(); });
            x += 186f;
            if (max > g.CurrentBet && me.Stack > toCall)
            {
                // Wielkość podbicia: szybkie przyciski, kwota obok przycisku RAISE.
                var presets = new (string label, long to)[] { ("MIN", min), ("1/2 POT", g.CurrentBet + (pot + toCall) / 2), ("POT", g.CurrentBet + pot + toCall), ("ALL IN", max) };
                foreach (var pr in presets)
                {
                    long to = Math.Max(min, Math.Min(max, pr.to));
                    bool sel = to == raise;
                    NJUi.Button(panel, ctx, box, pr.label, x, by + 8f, 84f, 40f, sel ? NJUi.ButtonKind.Gold : NJUi.ButtonKind.Purple, 12, () => { _raise[panel] = to; ctx.Refresh?.Invoke(); });
                    x += 90f;
                }
                string verb = g.CurrentBet == 0 ? "BET" : "RAISE TO";
                NJUi.Button(panel, ctx, box, raise >= max ? "ALL IN " + NJUi.N(max) : $"{verb} {NJUi.N(raise)}", cw - 24f - 200f, by, 200f, 56f, NJUi.ButtonKind.Gold, 16, () => { PokerTable.Act("raise", raise); _raise.Remove(panel); ctx.Refresh?.Invoke(); });
            }
            // Podpowiedź siły ręki gracza (games.md 4.6).
            if (g.Board.Count >= 3)
            {
                var cards = new List<int>(g.Board) { me.Hole[0], me.Hole[1] };
                NJUi.Label(panel, root, "Your hand: " + PokerEval.Describe(PokerEval.Best(cards)), cx, y + H + 8f, cw, 24f, NJUi.TextDim, 14, true, TextAnchor.MiddleCenter);
            }
            return y + H + 30f;
        }

        private static void FadeIn(object ve, float delay)
        {
            if (ve == null) return;
            var s = UIRuntime.GetStyle(ve);
            S.Opacity(s, 0f);
            NJAnim.Add(ve, 0.35f, t => S.Opacity(s, t), false, Math.Max(0f, delay));
        }
    }
}
