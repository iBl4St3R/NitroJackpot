// NJSite.cs
// Strona nitrojackpot.com w przeglądarce BlastCoreOS (site.md). Jedna rejestracja z HandlesSubpaths, routing po ctx.Path:
// lobby (z sekcją "How it works"), cashier (żetony za konto Redline), settings (trudność kasyna = szczęście), oraz strony gier (na razie "opens soon", gry od E2).
// Strona jest bezstanowa poza krótkimi komunikatami po akcji (osobno dla każdego komputera, jak OXL).

using System;
using System.Collections.Generic;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    public static class NJSite
    {
        public const string Host = "nitrojackpot.com";

        private const float MaxContentW = 1200f, BarH = 84f, Gap = 20f, LogoW = 360f;

        private static bool _registered;

        // Komunikat po akcji (kupno, sprzedaż, zmiana szczęścia), pokazany raz po odświeżeniu.
        private static readonly Dictionary<UIPanel, (string text, bool ok)> _flash = new Dictionary<UIPanel, (string, bool)>();

        // Ostatnio pokazane saldo żetonów na danym komputerze: po zmianie licznik "dolicza" do nowej wartości (site.md 4.1).
        private static readonly Dictionary<UIPanel, long> _shownChips = new Dictionary<UIPanel, long>();

        // Gry już otwarte (reszta ma znaczek "Coming soon" i stronę "opens soon").
        private static readonly HashSet<string> Open = new HashSet<string> { "blackjack", "slots", "roulette", "poker" };

        // Która podstrona jest otwarta na danym komputerze (stół pokera tyka boty i odświeża tylko te, które go pokazują).
        private static readonly Dictionary<UIPanel, string> _current = new Dictionary<UIPanel, string>();
        public static string CurrentPage(UIPanel panel) => _current.TryGetValue(panel, out var p) ? p : "";

        private static readonly (string path, string name)[] Nav = { ("", "Lobby"), ("blackjack", "Blackjack"), ("slots", "Slots"), ("roulette", "Roulette"), ("poker", "Poker") };

        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            bool ok = BlastCoreWebAPI.RegisterPage(new BlastCoreWebPage
            {
                Url = Host,
                DisplayName = "NitroJackpot Casino",
                Description = "Online casino for car people. Blackjack, slots with a car jackpot, roulette and poker. Chips from your Redline account.",
                Keywords = new[] { "casino", "blackjack", "slots", "roulette", "poker", "jackpot", "chips", "gamble", "win", "car" },
                HandlesSubpaths = true,
                ShowInDirectory = true,
                Icon = NJUi.Image("brand/site_icon.png"),
                Build = ctx => { try { Build(ctx); } catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ] build '{ctx?.Url}' failed: {ex}"); throw; } },
            });
            NitroJackpotPlugin.Log.Msg(ok ? $"[NJ] registered {Host}" : $"[NJ] {Host} was already registered");
        }

        // ── Router ───────────────────────────────────────────────────────────────
        private static void Build(BlastCoreWebPageContext ctx)
        {
            var panel = ctx.Panel;
            object root = ctx.ContentContainer;
            float W = ctx.Width;
            var bg = NJUi.Box(root, 0f, 0f, W, Math.Max(ctx.Height, 2000f), NJUi.PageBg);
            string first = (ctx.Path ?? "").Trim('/').Split('/')[0].ToLowerInvariant();
            _current[panel] = first;

            float cw = Math.Min(MaxContentW, W - 2 * Gap);
            float cx = (W - cw) / 2f;
            TopBar(panel, ctx, root, W, cx, cw, first);
            float y = BarH + Gap;

            if (_flash.TryGetValue(panel, out var f))
            {
                _flash.Remove(panel);
                NJUi.Box(root, cx, y, cw, 50f, f.ok ? new Color(0.29f, 0.87f, 0.5f, 0.14f) : new Color(0.88f, 0.13f, 0.23f, 0.18f), 10f, f.ok ? NJUi.Win : NJUi.Red, 1f);
                NJUi.Label(panel, root, f.text, cx + 18f, y, cw - 36f, 50f, f.ok ? NJUi.Win : NJUi.Text, 16, true);
                y += 50f + Gap;
            }

            switch (first)
            {
                case "cashier": ctx.SetTitle?.Invoke("NitroJackpot - Cashier"); y = CashierPage(panel, ctx, root, cx, cw, y); break;
                case "settings": ctx.SetTitle?.Invoke("NitroJackpot - Settings"); y = SettingsPage(panel, ctx, root, cx, cw, y); break;
                case "blackjack": ctx.SetTitle?.Invoke("NitroJackpot - Blackjack"); y = BlackjackPage.Build(panel, ctx, root, cx, cw, y, (t, ok) => Flash(panel, ctx, t, ok)); break;
                case "slots": ctx.SetTitle?.Invoke("NitroJackpot - Nitro Reels"); y = SlotsPage.Build(panel, ctx, root, cx, cw, y, (t, ok) => Flash(panel, ctx, t, ok)); break;
                case "prizes": ctx.SetTitle?.Invoke("NitroJackpot - Prizes"); y = PrizesPage.Build(panel, ctx, root, cx, cw, y, (t, ok) => Flash(panel, ctx, t, ok)); break;
                case "roulette": ctx.SetTitle?.Invoke("NitroJackpot - Roulette"); y = RoulettePage.Build(panel, ctx, root, cx, cw, y, (t, ok) => Flash(panel, ctx, t, ok)); break;
                case "poker": ctx.SetTitle?.Invoke("NitroJackpot - Poker"); y = PokerPage.Build(panel, ctx, root, cx, cw, y, (t, ok) => Flash(panel, ctx, t, ok)); break;
                default: ctx.SetTitle?.Invoke("NitroJackpot Casino"); y = LobbyPage(panel, ctx, root, W, cx, cw, y); break;
            }

            y = Footer(panel, root, W, cx, cw, y + 40f);
            S.Height(UIRuntime.GetStyle(bg), Math.Max(ctx.Height, y));
            ctx.SetContentHeight?.Invoke(y);
        }

        private static string Title(string game) => game switch { "blackjack" => "Blackjack", "slots" => "Nitro Reels", "roulette" => "Roulette", "poker" => "Poker", _ => game };

        private static void Flash(UIPanel panel, BlastCoreWebPageContext ctx, string text, bool ok) { _flash[panel] = (text, ok); ctx.Refresh?.Invoke(); }

        // ── Pasek górny: logo, menu, saldo, kasa ────────────────────────────────
        private static void TopBar(UIPanel panel, BlastCoreWebPageContext ctx, object root, float W, float cx, float cw, string current)
        {
            var bar = NJUi.Box(root, 0f, 0f, W, BarH, NJUi.Panel);
            NJUi.Picture(bar, "ui/topbar_bg.png", 0f, 0f, W, BarH, ScaleMode.ScaleAndCrop);
            NJUi.Box(root, 0f, BarH - 2f, W, 2f, NJUi.GoldDark);

            // Logo: znak (biała maska barwiona na złoto) z pulsującym blaskiem pod spodem + napis; brak grafik = napis tekstem.
            var logo = NJUi.Box(root, cx, 6f, LogoW, 72f, NJUi.Clear);
            bool mark = NJUi.Picture(logo, "brand/logo_mark.png", 0f, 6f, 60f, 60f, ScaleMode.ScaleToFit, NJUi.Gold) != null;
            float wx = mark ? 68f : 0f;
            if (NJUi.Picture(logo, "brand/logo_wordmark.png", wx, 4f, LogoW - wx, 64f, ScaleMode.ScaleToFit) == null) NJUi.Label(panel, logo, "NITROJACKPOT", wx, 0f, LogoW - wx, 72f, NJUi.Gold, 30, true, TextAnchor.MiddleLeft, false, true);
            NJUi.Clickable(panel, ctx, logo, NJUi.Clear, new Color(1f, 1f, 1f, 0.05f), () => ctx.Navigate(Host));

            // Prawa strona: saldo żetonów (zawsze na wierzchu, site.md 4.1) i przycisk kasy.
            float rw = 486f, rx = cx + cw - rw;
            var pill = NJUi.Box(root, rx, 20f, 280f, 44f, new Color(0f, 0f, 0f, 0.45f), 22f, NJUi.GoldDark, 1f);
            NJUi.Picture(pill, "icons/icon_chips.png", 12f, 9f, 26f, 26f, ScaleMode.ScaleToFit, NJUi.Gold);
            string chipsText = NJWallet.Loaded ? NJUi.N(NJWallet.Chips) + " chips" : "Loading...";
            NJUi.Label(panel, pill, chipsText, 46f, 0f, 150f, 44f, NJUi.Text, 17, true);
            NJUi.Label(panel, pill, NJWallet.Loaded ? NJUi.CrLine(NJWallet.Chips) : "", 150f, 0f, 118f, 44f, NJUi.TextDim, 13, false, TextAnchor.MiddleRight);
            NJUi.Button(panel, ctx, root, "CASHIER", rx + 292f, 20f, 138f, 44f, NJUi.ButtonKind.Gold, 16, () => ctx.Navigate(Host + "/cashier"));

            // Ustawienia jako mała zębatka za kasą (użytkownik 2026-12-01: panel konfiguracji, nie pozycja menu).
            bool onSettings = current == "settings";
            var gear = NJUi.Box(root, rx + 442f, 20f, 44f, 44f, onSettings ? NJUi.Hex("#2E1749") : new Color(0f, 0f, 0f, 0.45f), 22f, onSettings ? NJUi.Gold : NJUi.GoldDark, 1f);
            if (NJUi.Picture(gear, "icons/icon_settings.png", 10f, 10f, 24f, 24f, ScaleMode.ScaleToFit, NJUi.Gold) == null) NJUi.Label(panel, gear, "SET", 0f, 0f, 44f, 44f, NJUi.Gold, 11, true, TextAnchor.MiddleCenter);
            NJUi.Clickable(panel, ctx, gear, onSettings ? NJUi.Hex("#2E1749") : new Color(0f, 0f, 0f, 0.45f), NJUi.Hex("#3A1D5C"), () => ctx.Navigate(Host + "/settings"));

            // Menu między logo a saldem.
            // Szerokość pozycji wg długości nazwy: przy równych polach pogrubiony "Blackjack" łamał się (zrzut 2026-12-01).
            // Nagroda do odbioru: złoty przycisk z pucharem i liczbą przed saldem (economy.md 5.1).
            int prizes = NJWallet.Loaded ? Prizes.PendingCount : 0;
            float navEnd = rx;
            if (prizes > 0)
            {
                navEnd = rx - 128f;
                var pb = NJUi.Box(root, navEnd, 20f, 116f, 44f, NJUi.Hex("#3A1D5C"), 22f, NJUi.Gold, 2f);
                NJUi.Picture(pb, "icons/icon_trophy.png", 12f, 10f, 24f, 24f, ScaleMode.ScaleToFit, NJUi.Gold);
                NJUi.Label(panel, pb, prizes == 1 ? "PRIZE" : $"{prizes} PRIZES", 40f, 0f, 70f, 44f, NJUi.Gold, 13, true, TextAnchor.MiddleLeft);
                NJAnim.Pulse(pb, 1.6f, 0.75f, 1f);
                NJUi.Clickable(panel, ctx, pb, NJUi.Hex("#3A1D5C"), NJUi.Hex("#4A2770"), () => ctx.Navigate(Host + "/prizes"));
            }
            float nx = cx + LogoW + 16f, nw = navEnd - 16f - nx;
            int letters = 0;
            foreach (var n in Nav) letters += n.name.Length + 4;
            float perLetter = nw / letters;
            if (perLetter < 7f) return;
            int size = perLetter < 10f ? 14 : 16;
            float ix = nx;
            for (int i = 0; i < Nav.Length; i++)
            {
                var (path, name) = Nav[i];
                bool on = current == path || (path == "" && current == "lobby");
                float iw = (name.Length + 4) * perLetter;
                var item = NJUi.Box(root, ix, 20f, iw - 4f, 44f, NJUi.Clear, 8f);
                ix += iw;
                NJUi.Label(panel, item, name, 0f, 0f, iw - 4f, 44f, on ? NJUi.Gold : NJUi.Text, size, on, TextAnchor.MiddleCenter);
                if (on) NJUi.Box(item, 12f, 40f, iw - 28f, 3f, NJUi.Gold, 2f);
                string target = path.Length == 0 ? Host : Host + "/" + path;
                NJUi.Clickable(panel, ctx, item, NJUi.Clear, new Color(1f, 1f, 1f, 0.07f), () => ctx.Navigate(target));
            }
        }

        // ── Lobby ────────────────────────────────────────────────────────────────
        private static float LobbyPage(UIPanel panel, BlastCoreWebPageContext ctx, object root, float W, float cx, float cw, float y)
        {
            // Baner: tło kasyna, auto, latające żetony, hasło. Złoty blask za autem pulsuje.
            float hh = Math.Min(400f, cw * 0.36f);
            var hero = NJUi.Box(root, cx, y, cw, hh, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Picture(hero, "lobby/hero_bg.png", 0f, 0f, cw, hh, ScaleMode.ScaleAndCrop);
            NJUi.Box(hero, 0f, 0f, cw * 0.55f, hh, new Color(0.08f, 0.04f, 0.12f, 0.55f));
            var carGlow = NJUi.Picture(hero, "fx/fx_glow_radial.png", cw * 0.48f, hh * 0.05f, cw * 0.5f, hh * 0.95f, ScaleMode.StretchToFill, new Color(0.95f, 0.76f, 0.31f, 1f));
            NJAnim.Pulse(carGlow, 3.2f, 0.15f, 0.45f);
            NJUi.Picture(hero, "lobby/hero_car.png", cw * 0.46f, hh * 0.22f, cw * 0.52f, hh * 0.74f, ScaleMode.ScaleToFit);

            float tx = 40f, tw = cw * 0.5f - 40f;
            if (NJUi.Picture(hero, "brand/logo_wordmark.png", tx - 10f, hh * 0.04f, tw + 10f, hh * 0.3f, ScaleMode.ScaleToFit) == null) NJUi.Label(panel, hero, "NITROJACKPOT", tx, hh * 0.06f, tw, hh * 0.26f, NJUi.Gold, 52, true, TextAnchor.MiddleLeft, false, true);
            NJUi.Label(panel, hero, "Win big. Drive bigger.", tx, hh * 0.36f, tw, 44f, NJUi.Text, 30, true, TextAnchor.MiddleLeft, false, true);
            var weekCar = CarPool.Current;
            NJUi.Label(panel, hero, weekCar != null ? $"This week's jackpot on Nitro Reels: {weekCar.Name}. Buy chips with your Redline account and take a seat." : "Buy chips with your Redline account, take a seat and chase the car of the week.", tx, hh * 0.36f + 48f, tw, 52f, NJUi.TextDim, 16, false, TextAnchor.UpperLeft, true, true);
            float by = hh - 84f;
            NJUi.Button(panel, ctx, hero, "BUY CHIPS", tx, by, 200f, 50f, NJUi.ButtonKind.Gold, 18, () => ctx.Navigate(Host + "/cashier"));
            float howY = 0f;
            NJUi.Button(panel, ctx, hero, "HOW IT WORKS", tx + 216f, by, 200f, 50f, NJUi.ButtonKind.Dark, 16, () => ctx.SetScroll?.Invoke(howY - Gap));
            y += hh + 36f;

            // Kafle gier: tło + obiekt + nazwa. Gry otwierają się od E2 (blackjack pierwszy), na razie znaczek "Coming soon".
            NJUi.Label(panel, root, "GAMES", cx, y, cw, 32f, NJUi.Gold, 20, true);
            y += 44f;
            int cols = cw >= 900f ? 4 : 2;
            float tileW = (cw - (cols - 1) * Gap) / cols, tileH = tileW * 9f / 16f + 54f;
            string[] games = { "blackjack", "slots", "roulette", "poker" };
            for (int i = 0; i < games.Length; i++)
            {
                string g = games[i];
                float gx = cx + (i % cols) * (tileW + Gap), gy = y + (i / cols) * (tileH + Gap);
                var tile = NJUi.Box(root, gx, gy, tileW, tileH, NJUi.Panel, 14f, NJUi.PanelLine, 1f);
                float artH = tileW * 9f / 16f;
                NJUi.Picture(tile, $"lobby/tile_{g}_bg.png", 0f, 0f, tileW, artH, ScaleMode.ScaleAndCrop);
                NJUi.Picture(tile, $"lobby/tile_{g}_fg.png", tileW * 0.1f, artH * 0.06f, tileW * 0.8f, artH * 0.9f, ScaleMode.ScaleToFit);
                NJUi.Label(panel, tile, Title(g).ToUpperInvariant(), 16f, artH, tileW - 32f, 54f, NJUi.Text, 18, true);
                if (!Open.Contains(g))
                {
                    var badge = NJUi.Box(tile, tileW - 128f, 12f, 116f, 28f, NJUi.Clear, 14f);
                    if (NJUi.Picture(badge, "ui/badge_frame.png", 0f, 0f, 116f, 28f, ScaleMode.StretchToFill) == null) S.BgColor(UIRuntime.GetStyle(badge), NJUi.Red);
                    NJUi.Label(panel, badge, "COMING SOON", 0f, 0f, 116f, 28f, NJUi.Text, 11, true, TextAnchor.MiddleCenter, false, true);
                }
                else NJUi.Label(panel, tile, "PLAY", tileW - 96f, artH, 80f, 54f, NJUi.Gold, 16, true, TextAnchor.MiddleRight);
                NJUi.Clickable(panel, ctx, tile, NJUi.Panel, NJUi.Hex("#2E1749"), () => ctx.Navigate(Host + "/" + g));
            }
            y += ((games.Length + cols - 1) / cols) * (tileH + Gap) + 16f;

            // Konto gracza w skrócie, potem zasady (dawna zakładka Help; użytkownik 2026-12-01: bez osobnej zakładki, przycisk HOW IT WORKS przewija tutaj).
            y = AccountStrip(panel, ctx, root, cx, cw, y);
            howY = y + 36f;
            return HowItWorks(panel, root, cx, cw, howY);
        }

        private static float AccountStrip(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y)
        {
            var box = NJUi.Box(root, cx, y, cw, 84f, NJUi.Panel, 14f, NJUi.PanelLine, 1f);
            if (!NJWallet.Loaded) { NJUi.Label(panel, box, "Loading your casino account...", 24f, 0f, cw - 48f, 84f, NJUi.TextDim, 17); return y + 84f; }
            NJUi.Picture(box, "chips/chip_stack_big.png", 16f, 8f, 80f, 68f, ScaleMode.ScaleToFit);
            NJUi.Label(panel, box, $"You have {NJUi.N(NJWallet.Chips)} chips", 108f, 12f, cw * 0.5f, 32f, NJUi.Text, 20, true);
            if (NJSettings.ShowCr) NJUi.Label(panel, box, $"Worth {NJUi.N(NJWallet.Chips * NJWallet.ChipValue)} CR", 108f, 44f, cw * 0.6f, 28f, NJUi.TextDim, 15);
            NJUi.Button(panel, ctx, box, "CASHIER", cw - 196f, 18f, 172f, 48f, NJUi.ButtonKind.Gold, 16, () => ctx.Navigate(Host + "/cashier"));
            return y + 84f;
        }

        // ── Kasa: żetony za konto Redline (economy.md 1) ──────────────────────────
        private static float CashierPage(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y)
        {
            NJUi.Label(panel, root, "CASHIER", cx, y, cw, 40f, NJUi.Gold, 28, true);
            NJUi.Label(panel, root, "1 chip = 100 CR. No fees. Chips are paid from and back to your Redline Bank account.", cx, y + 40f, cw, 28f, NJUi.TextDim, 16);
            y += 84f;
            if (!NJWallet.Loaded || !BlastCoreBankAPI.IsReady) return Loading(panel, root, cx, cw, y);

            // Saldo: duża liczba żetonów; po kupnie albo sprzedaży licznik dolicza od poprzedniej wartości.
            float lw = Math.Min(400f, cw * 0.36f), rx = cx + lw + Gap, rw = cw - lw - Gap;
            var bal = NJUi.Box(root, cx, y, lw, 452f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Picture(bal, "fx/fx_glow_radial.png", lw / 2f - 120f, 0f, 240f, 200f, ScaleMode.StretchToFill, new Color(0.95f, 0.76f, 0.31f, 0.35f));
            NJUi.Picture(bal, "chips/chip_stack_big.png", lw / 2f - 90f, 18f, 180f, 150f, ScaleMode.ScaleToFit);
            NJUi.Label(panel, bal, "YOUR CHIPS", 0f, 178f, lw, 26f, NJUi.TextDim, 14, true, TextAnchor.MiddleCenter);
            var chipsLbl = NJUi.Label(panel, bal, NJUi.N(NJWallet.Chips), 0f, 204f, lw, 56f, NJUi.Gold, 44, true, TextAnchor.MiddleCenter, false, true);
            NJUi.Label(panel, bal, $"= {NJUi.N(NJWallet.Chips * NJWallet.ChipValue)} CR", 0f, 262f, lw, 26f, NJUi.Text, 16, false, TextAnchor.MiddleCenter);
            if (_shownChips.TryGetValue(panel, out long shown) && shown != NJWallet.Chips) NJAnim.Count(chipsLbl, shown, NJWallet.Chips, 0.9f, NJUi.N);
            _shownChips[panel] = NJWallet.Chips;

            NJUi.Box(bal, 24f, 310f, lw - 48f, 1f, NJUi.PanelLine);
            long avail = BlastCoreBankAPI.GetAvailable();
            NJUi.Label(panel, bal, "REDLINE ACCOUNT", 24f, 324f, lw - 48f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, bal, BlastCoreBankAPI.IsOverdrawn() ? "Overdrawn" : $"{NJUi.N(avail)} CR available", 24f, 348f, lw - 48f, 30f, BlastCoreBankAPI.IsOverdrawn() ? NJUi.Red : NJUi.Text, 18, true);
            NJUi.Button(panel, ctx, bal, "OPEN REDLINE BANK", 24f, 390f, lw - 48f, 44f, NJUi.ButtonKind.Dark, 14, () => ctx.Navigate(BlastCoreBankAPI.BankUrl));

            // Kupno i sprzedaż: szybkie kwoty wpisują liczbę do pola, przycisk albo Enter wykonuje.
            long maxBuy = Math.Min(avail / NJWallet.ChipValue, NJWallet.MaxChips);
            float y1 = TradeCard(panel, ctx, root, rx, y, rw, "BUY CHIPS", "How many chips do you want?", maxBuy, "Max", NJUi.ButtonKind.Gold, "BUY", n => { bool ok = NJWallet.Buy(n, out string msg); return (ok, msg); });
            TradeCard(panel, ctx, root, rx, y1 + Gap, rw, "CASH OUT", "How many chips do you want to sell?", NJWallet.Chips, "All", NJUi.ButtonKind.Red, "SELL", n => { bool ok = NJWallet.Sell(n, out string msg); return (ok, msg); });
            return y + 452f;
        }

        private static float TradeCard(UIPanel panel, BlastCoreWebPageContext ctx, object root, float x, float y, float w, string title, string hint, long max, string maxLabel, NJUi.ButtonKind kind, string action, Func<long, (bool ok, string msg)> run)
        {
            const float h = 216f;
            var card = NJUi.Box(root, x, y, w, h, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Label(panel, card, title, 24f, 16f, w - 48f, 30f, NJUi.Gold, 20, true);
            NJUi.Label(panel, card, hint, 24f, 46f, w - 48f, 24f, NJUi.TextDim, 14);

            object field = null;
            long[] quick = { 10, 100, 1000, 10000 };
            float qw = Math.Min(110f, (w - 48f - 4 * 10f) / 5f);
            for (int i = 0; i <= quick.Length; i++)
            {
                long v = i < quick.Length ? quick[i] : max;
                string label = i < quick.Length ? NJUi.N(v) : maxLabel;
                NJUi.Button(panel, ctx, card, label, 24f + i * (qw + 10f), 80f, qw, 40f, NJUi.ButtonKind.Purple, 15, () => UIRuntime.TextFieldType.GetProperty("value")?.SetValue(field, v.ToString(System.Globalization.CultureInfo.InvariantCulture)), i == quick.Length && max <= 0);
            }

            float fw = Math.Min(320f, w - 48f - 170f);
            field = NJUi.TextField(card, 24f, 140f, fw, 52f, "");
            void Go()
            {
                long n = NJUi.ParseChips(NJUi.FieldValue(field));
                var (ok, msg) = run(n);
                Flash(panel, ctx, msg, ok);
            }
            NJUi.OnEnter(field, Go);
            NJUi.Label(panel, card, "chips", 24f + fw + 10f, 140f, 60f, 52f, NJUi.TextDim, 15);
            NJUi.Button(panel, ctx, card, action, w - 24f - 150f, 140f, 150f, 52f, kind, 20, Go);
            return y + h;
        }

        // ── Ustawienia: trudność kasyna (economy.md 3) i statystyki ───────────────
        // Użytkownik 2026-12-01: to panel konfiguracji, ustawiany raz (jak trudność gry), a nie element rozgrywki.
        private static float SettingsPage(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y)
        {
            NJUi.Label(panel, root, "SETTINGS", cx, y, cw, 40f, NJUi.Gold, 28, true);
            NJUi.Label(panel, root, "CASINO ODDS", cx, y + 52f, cw, 30f, NJUi.Text, 20, true);
            y += 52f;
            const string about = "Choose how hard the casino is for this save. Realism plays like a real casino. The other two add a bonus to every draw: outcomes that are good for you become more likely by that percent. Cards still come from a real shoe.";
            int lines = NJUi.Lines(about, cw, 16);
            NJUi.Label(panel, root, about, cx, y + 36f, cw, lines * 22f + 8f, NJUi.TextDim, 16, false, TextAnchor.UpperLeft, true);
            y += 52f + lines * 22f;
            if (!NJWallet.Loaded) return Loading(panel, root, cx, cw, y);

            var levels = new[] { NJLuck.Level.Realism, NJLuck.Level.Lucky, NJLuck.Level.VeryLucky };
            string[] desc =
            {
                "Real casino odds. Fair draws with no help at all. In the long run the house wins.",
                "Good outcomes are 15% more likely. Over time you roughly break even.",
                "Good outcomes are 40% more likely. The casino is on your side.",
            };
            float cardW = (cw - 2 * Gap) / 3f, cardH = 230f;
            for (int i = 0; i < levels.Length; i++)
            {
                var l = levels[i];
                bool on = NJLuck.Current == l;
                var card = NJUi.Box(root, cx + i * (cardW + Gap), y, cardW, cardH, on ? NJUi.Hex("#2E1749") : NJUi.Panel, 16f, on ? NJUi.Gold : NJUi.PanelLine, on ? 2f : 1f);
                var icon = NJUi.Picture(card, "icons/icon_luck.png", 24f, 24f, 48f, 48f, ScaleMode.ScaleToFit, on ? NJUi.Gold : NJUi.TextDim);
                if (on && i > 0) NJAnim.Pulse(icon, 1.8f, 0.6f, 1f);
                NJUi.Label(panel, card, $"+{NJLuck.BonusPercentOf(l)}%", cardW - 140f, 24f, 116f, 48f, on ? NJUi.Gold : NJUi.Text, 32, true, TextAnchor.MiddleRight);
                NJUi.Label(panel, card, NJLuck.Title(l), 24f, 88f, cardW - 48f, 32f, NJUi.Text, 20, true);
                NJUi.Label(panel, card, desc[i], 24f, 124f, cardW - 48f, 60f, NJUi.TextDim, 14, false, TextAnchor.UpperLeft, true);
                if (on) NJUi.Label(panel, card, "SELECTED", 24f, cardH - 44f, cardW - 48f, 28f, NJUi.Gold, 14, true);
                else NJUi.Button(panel, ctx, card, "CHOOSE", 24f, cardH - 58f, 150f, 42f, NJUi.ButtonKind.Purple, 15, () =>
                {
                    bool ok = NJLuck.Set(l);
                    Flash(panel, ctx, ok ? $"Casino odds set to {NJLuck.Title(l)} (+{NJLuck.BonusPercentOf(l)}%)." : "Your casino account is still loading.", ok);
                });
            }
            y += cardH + 40f;

            // Wyświetlanie (użytkownik 2026-12-01): CR obok żetonów (domyślnie tak), style botów w pokerze (domyślnie ukryte).
            NJUi.Label(panel, root, "DISPLAY", cx, y, cw, 30f, NJUi.Text, 20, true);
            y += 40f;
            var toggles = new (string title, string desc, bool on, Func<bool, bool> set)[]
            {
                ("Show CR value", "Next to chip amounts, show what they are worth in CR, for example 482 (48,200 CR).", NJSettings.ShowCr, NJSettings.SetShowCr),
                ("Show poker player styles", "Show the playing style of every poker regular (Rock, Maniac, Shark...). Off: you have to read them yourself.", NJSettings.ShowArchetypes, NJSettings.SetShowArchetypes),
            };
            foreach (var tg in toggles)
            {
                var row = NJUi.Box(root, cx, y, cw, 76f, NJUi.Panel, 14f, tg.on ? NJUi.GoldDark : NJUi.PanelLine, 1f);
                NJUi.Label(panel, row, tg.title, 24f, 10f, cw - 220f, 28f, NJUi.Text, 18, true);
                NJUi.Label(panel, row, tg.desc, 24f, 38f, cw - 220f, 28f, NJUi.TextDim, 14);
                var t = tg;
                NJUi.Button(panel, ctx, row, t.on ? "ON" : "OFF", cw - 150f, 16f, 126f, 44f, t.on ? NJUi.ButtonKind.Gold : NJUi.ButtonKind.Dark, 17, () =>
                {
                    bool ok = t.set(!t.on);
                    Flash(panel, ctx, ok ? $"{t.title}: {(!t.on ? "on" : "off")}." : "Your casino account is still loading.", ok);
                });
                y += 76f + 10f;
            }
            y += 30f;

            // Statystyki (site.md 4.5): na razie kasa; wyniki gier dojdą z grami.
            NJUi.Label(panel, root, "YOUR STATS", cx, y, cw, 32f, NJUi.Gold, 20, true);
            y += 40f;
            long net = NJWallet.TotalSold + NJWallet.Chips - NJWallet.TotalBought;
            var stats = new (string name, string value, Color color)[]
            {
                ("Chips bought", NJUi.N(NJWallet.TotalBought), NJUi.Text),
                ("Chips cashed out", NJUi.N(NJWallet.TotalSold), NJUi.Text),
                ("Chips now", NJUi.N(NJWallet.Chips), NJUi.Text),
                ("Games played", NJUi.N(NJWallet.Rounds), NJUi.Text),
                ("Chips wagered", NJUi.N(NJWallet.Wagered), NJUi.Text),
                ("Biggest win", NJWallet.BiggestWin > 0 ? "+" + NJUi.N(NJWallet.BiggestWin) + " chips" : "none yet", NJWallet.BiggestWin > 0 ? NJUi.Gold : NJUi.Text),
                ("Net result", (net > 0 ? "+" : "") + NJUi.N(net) + " chips (" + (net > 0 ? "+" : "") + NJUi.N(net * NJWallet.ChipValue) + " CR)", net > 0 ? NJUi.Win : net < 0 ? NJUi.Red : NJUi.Text),
            };
            var box = NJUi.Box(root, cx, y, cw, stats.Length * 48f + 16f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            for (int i = 0; i < stats.Length; i++)
            {
                NJUi.Label(panel, box, stats[i].name, 24f, 8f + i * 48f, cw * 0.5f, 48f, NJUi.TextDim, 16);
                NJUi.Label(panel, box, stats[i].value, cw * 0.4f, 8f + i * 48f, cw * 0.6f - 24f, 48f, stats[i].color, 17, true, TextAnchor.MiddleRight);
                if (i > 0) NJUi.Box(box, 24f, 8f + i * 48f, cw - 48f, 1f, NJUi.PanelLine);
            }
            return y + stats.Length * 48f + 16f;
        }

        // ── Pomoc ────────────────────────────────────────────────────────────────
        private static float HowItWorks(UIPanel panel, object root, float cx, float cw, float y)
        {
            NJUi.Label(panel, root, "HOW IT WORKS", cx, y, cw, 32f, NJUi.Gold, 20, true);
            y += 44f;
            var sections = new (string title, string text)[]
            {
                ("Chips", "Every game is played with chips. 1 chip = 100 CR. Buy chips at the Cashier with money from your Redline Bank account and cash them out the same way, with no fees and no limits."),
                ("Casino odds", "Set once in Settings (the gear next to Cashier). Realism plays like a real casino. Luck is on my side (+15%) and I'm a lucky one (+40%) make outcomes that are good for you more likely in every game."),
                ("Saving", "Your chips, settings and prizes are saved together with your game. Load an older save and the casino goes back with it, together with your bank account."),
                ("Games", "Blackjack opens first, then Nitro Reels slots with a car of the week as the jackpot, roulette and Texas Hold'em poker against bots."),
            };
            foreach (var (title, text) in sections)
            {
                int lines = NJUi.Lines(text, cw - 48f, 16);
                float h = 64f + lines * 22f;
                var box = NJUi.Box(root, cx, y, cw, h, NJUi.Panel, 14f, NJUi.PanelLine, 1f);
                NJUi.Label(panel, box, title.ToUpperInvariant(), 24f, 14f, cw - 48f, 28f, NJUi.Gold, 18, true);
                NJUi.Label(panel, box, text, 24f, 44f, cw - 48f, lines * 22f + 8f, NJUi.Text, 16, false, TextAnchor.UpperLeft, true);
                y += h + 14f;
            }
            return y;
        }

        private static float Loading(UIPanel panel, object root, float cx, float cw, float y)
        {
            var box = NJUi.Box(root, cx, y, cw, 120f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Label(panel, box, "Loading your casino account...", 0f, 20f, cw, 40f, NJUi.Text, 20, true, TextAnchor.MiddleCenter);
            NJUi.Label(panel, box, "It is ready a moment after your garage loads. Press Refresh if this stays.", 0f, 60f, cw, 30f, NJUi.TextDim, 15, false, TextAnchor.MiddleCenter);
            return y + 120f;
        }

        // ── Stopka: przestroga (użytkownik 2026-12-01) ───────────────────────────
        private const string Warning = "This is only a game. This mod does not encourage gambling in any way. Remember that real life is harder: real casinos use techniques that make sure you lose in the end.";

        private static float Footer(UIPanel panel, object root, float W, float cx, float cw, float y)
        {
            NJUi.Box(root, 0f, y, W, 1f, NJUi.PanelLine);
            float tw = Math.Min(cw, 820f);
            int lines = NJUi.Lines(Warning, tw, 14);
            NJUi.Label(panel, root, Warning, cx + (cw - tw) / 2f, y + 18f, tw, lines * 20f + 8f, NJUi.TextDim, 14, false, TextAnchor.UpperCenter, true);
            return y + 40f + lines * 20f;
        }
    }
}
