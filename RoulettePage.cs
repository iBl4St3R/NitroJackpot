// RoulettePage.cs
// Ruletka europejska na nitrojackpot.com/roulette (games.md 3). RouletteTable: zakłady, wynik (Roulette.Spin) i wypłata zapisane jednym zapisem
// przed animacją (zasada 4). Strona: koło rysowane w kodzie (tekstura 37 pól w kolejności europejskiej, numery jako obrócone etykiety),
// obrót koła style.rotate (R1) i kulka krążąca w przeciwną stronę, która wpada na wylosowany numer; stół 3x12 z zerem, tuzinami, kolumnami
// i zakładami zewnętrznymi; historia wyników. Całość mieści się w oknie przeglądarki (jak blackjack i sloty).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    /// <summary>Ostatni spin ruletki bieżącego zapisu gry (state.roul) i historia numerów (state.roul.hist).</summary>
    internal static class RouletteTable
    {
        public sealed class LastSpin
        {
            public int Id, Number;
            public long Staked, Paid;
            public bool Lucky;
            public List<RouletteBet> Bets = new List<RouletteBet>();
        }

        private static LastSpin _last;
        private static List<int> _hist = new List<int>();
        private static int _version = int.MinValue;

        private static void Ensure()
        {
            if (_version == NJWallet.LoadVersion) return;
            _version = NJWallet.LoadVersion;
            _last = Parse(NJWallet.GetState("roul"));
            _hist = NJWallet.GetState("roul.hist").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1).Where(n => n >= 0 && n <= 36).ToList();
        }

        public static LastSpin Last { get { Ensure(); return _last; } }
        public static IReadOnlyList<int> History { get { Ensure(); return _hist; } }

        public static bool Spin(List<RouletteBet> bets, out string msg)
        {
            msg = "";
            Ensure();
            if (!NJWallet.Loaded) { msg = "Your casino account is still loading."; return false; }
            long total = bets.Sum(b => b.Amount);
            if (total <= 0) { msg = "Place a bet first: pick a chip below and click the table."; return false; }
            if (total > NJWallet.Chips) { msg = $"Your bets ({NJUi.N(total)}) are more than your chips. Visit the Cashier."; return false; }
            int bonus = NJLuck.BonusPercent;
            int n = Roulette.Spin(bets, bonus, NJRandom.Rng, out bool lucky);
            long paid = Roulette.Payout(bets, n);
            var s = new LastSpin { Id = (_last?.Id ?? 0) + 1, Number = n, Staked = total, Paid = paid, Lucky = lucky, Bets = bets.Select(b => new RouletteBet { Kind = b.Kind, Arg = b.Arg, Amount = b.Amount }).ToList() };
            var hist = new List<int> { n };
            hist.AddRange(_hist.Take(13));
            var ic = CultureInfo.InvariantCulture;
            var state = new List<KeyValuePair<string, string>>
            {
                new("roul", string.Join("|", "v1", s.Id.ToString(ic), n.ToString(ic), total.ToString(ic), paid.ToString(ic), lucky ? "1" : "0", Roulette.Serialize(s.Bets))),
                new("roul.hist", string.Join(",", hist.Select(x => x.ToString(ic)))),
            };
            if (!NJWallet.Commit("roulette spin", total, paid, paid - total, state)) { msg = "Not enough chips."; _version = int.MinValue; return false; }
            _last = s; _hist = hist;
            NitroJackpotPlugin.Log.Msg($"[NJ:ROUL] spin {s.Id}: {n} ({(n == 0 ? "green" : Roulette.IsRed(n) ? "red" : "black")}), staked {total} on {bets.Count} bets, paid {paid}");
            if (lucky) NitroJackpotPlugin.Log.Msg($"[NJ:LUCK] roulette spin {s.Id}: number {n} pays more thanks to bonus {bonus}%");
            return true;
        }

        private static LastSpin Parse(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var f = v.Split('|');
                if (f.Length < 7 || f[0] != "v1") return null;
                return new LastSpin { Id = int.Parse(f[1], ic), Number = int.Parse(f[2], ic), Staked = long.Parse(f[3], ic), Paid = long.Parse(f[4], ic), Lucky = f[5] == "1", Bets = Roulette.Parse(f[6]) };
            }
            catch { return null; }
        }
    }

    internal static class RoulettePage
    {
        private static readonly long[] Denoms = { 5, 25, 100, 500, 1000, 10000 };
        private static readonly string[] DenomFiles = { "chip_5", "chip_25", "chip_100", "chip_500", "chip_1k", "chip_10k" };
        private static readonly Color PocketRed = NJUi.Hex("#C8102E"), PocketBlack = NJUi.Hex("#17121D"), PocketGreen = NJUi.Hex("#0F7A3A");

        // Zakłady składane przed spinem (jeszcze nie pobrane) i wybrany żeton, osobno dla każdego komputera.
        private static readonly Dictionary<UIPanel, List<RouletteBet>> _bets = new Dictionary<UIPanel, List<RouletteBet>>();
        private static readonly Dictionary<UIPanel, long> _chip = new Dictionary<UIPanel, long>();
        private static readonly Dictionary<UIPanel, int> _shown = new Dictionary<UIPanel, int>();
        private static readonly HashSet<UIPanel> _spunHere = new HashSet<UIPanel>();

        // Blokada spamowania (użytkownik 2026-12-01): kolejny SPIN dopiero, gdy kulka stanie.
        private static readonly Dictionary<UIPanel, float> _lockUntil = new Dictionary<UIPanel, float>();

        private const float ControlsH = 104f, SpinTime = 5.2f;
        private static Texture2D _wheelTex;

        public static float Build(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Action<string, bool> flash)
        {
            if (!NJWallet.Loaded)
            {
                var box = NJUi.Box(root, cx, y, cw, 120f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
                NJUi.Label(panel, box, "Loading your casino account...", 0f, 0f, cw, 120f, NJUi.Text, 20, true, TextAnchor.MiddleCenter);
                return y + 120f;
            }
            var last = RouletteTable.Last;
            if (!_bets.TryGetValue(panel, out var bets)) { bets = new List<RouletteBet>(); _bets[panel] = bets; }
            if (!_chip.TryGetValue(panel, out long chip)) chip = 25;

            bool fresh = last != null && (!_shown.TryGetValue(panel, out int seen) || seen != last.Id);
            if (last != null) _shown[panel] = last.Id;
            bool animate = fresh && _spunHere.Remove(panel);
            float delay = animate ? SpinTime : 0f;

            float avail = Math.Max(420f, ctx.Height - y - ControlsH - 22f);
            float area = avail;
            var felt = NJUi.Box(root, cx, y, cw, area, NJUi.FeltMid, 24f, NJUi.GoldDark, 2f);
            NJUi.Picture(felt, "table/felt_roulette.png", 0f, 0f, cw, area, ScaleMode.ScaleAndCrop);
            NJUi.Box(felt, 0f, 0f, cw, area, new Color(0.05f, 0.02f, 0.09f, 0.3f));

            // Koło po lewej.
            float D = Math.Min(area - 32f, cw * 0.42f);
            Wheel(panel, felt, 16f, (area - D) / 2f, D, last, animate);

            // Po prawej: wynik i historia nad stołem, stół na dole.
            float tx = D + 40f, tw = cw - tx - 20f;
            float cellW = tw / 14f, cellH = Math.Min(cellW * 1.15f, (area - 150f) / 5f);
            float tableH = cellH * 5f, ty = area - tableH - 20f;
            ResultBanner(panel, felt, tx, 20f, tw, ty - 34f, last, delay);
            BetTable(panel, ctx, felt, tx, ty, cellW, cellH, bets, chip, last, delay);
            y += area + 10f;

            y = Controls(panel, ctx, root, cx, cw, y, bets, chip, last, flash);
            NJUi.Label(panel, root, "European roulette with a single zero. Straight number pays 35 to 1, dozens and columns 2 to 1, red, black, even, odd, 1-18 and 19-36 pay 1 to 1. Pick a chip, click the table to bet, then SPIN.", cx, y + 10f, cw, 44f, NJUi.TextDim, 14, false, TextAnchor.UpperCenter, true);
            return y + 60f;
        }

        // ── Koło ────────────────────────────────────────────────────────────
        // style.rotate w tej wersji UI Toolkitu niedostępny (R1, log 2026-12-01): numery są wpalone w teksturę promieniście, a obrót koła
        // to podmiana klatek (Frames tekstur obróconych o kolejne kąty, liczonych w tle po otwarciu strony, TickFrames). Kulka krąży przeciwnie.
        private const int Frames = 48, FrameSize = 320;
        private static readonly List<Texture2D> _frames = new List<Texture2D>();
        private static bool _framesWanted;

        /// <summary>Z OnUpdate: jedna klatka obrotu koła na klatkę gry, dopóki nie ma wszystkich (strona ruletki była otwarta).</summary>
        public static void TickFrames()
        {
            if (!_framesWanted || _frames.Count >= Frames) return;
            try { _frames.Add(Render(FrameSize, _frames.Count * 360f / Frames)); }
            catch (Exception ex) { _framesWanted = false; NitroJackpotPlugin.Log.Warning($"[NJ:ROUL] wheel frames failed, wheel stays still: {ex.Message}"); }
            if (_frames.Count == Frames) NitroJackpotPlugin.Log.Msg($"[NJ:ROUL] wheel spin frames ready ({Frames} x {FrameSize} px)");
        }
        private const float RNumOuter = 0.78f, RNumInner = 0.62f, RPocketInner = 0.47f, RBallRest = 0.545f, RBallTrack = 0.86f;

        private static void Wheel(UIPanel panel, object parent, float x, float y, float D, RouletteTable.LastSpin last, bool animate)
        {
            float R = D / 2f;
            var holder = NJUi.Box(parent, x, y, D, D, NJUi.Clear);
            S.Overflow(UIRuntime.GetStyle(holder), "Visible");
            NJUi.Box(holder, D * 0.02f, D * 0.04f, D, D, new Color(0f, 0f, 0f, 0.35f), R);

            _framesWanted = true;
            var face = NJUi.Box(holder, 0f, 0f, D, D, NJUi.Clear, R);
            UIRuntime.SetBackgroundImage(face, WheelTexture());
            if (NJUi.Picture(holder, "roulette/wheel_turret.png", R - D * 0.2f, R - D * 0.2f, D * 0.4f, D * 0.4f, ScaleMode.ScaleToFit) == null)
                NJUi.Box(holder, R - D * 0.08f, R - D * 0.08f, D * 0.16f, D * 0.16f, NJUi.Gold, D * 0.08f);

            // Obręcz dopasowana tak, żeby jej drewno zaczynało się tuż za pierścieniem numerów (wewnętrzny otwór obrazka ok. 0.74 promienia).
            float rimD = D * (RNumOuter + 0.02f) / 0.74f;
            if (NJUi.Picture(holder, "roulette/wheel_rim.png", R - rimD / 2f, R - rimD / 2f, rimD, rimD, ScaleMode.StretchToFill) == null)
                NJUi.Box(holder, 0f, 0f, D, D, NJUi.Clear, R, NJUi.GoldDark, D * 0.035f);
            NJUi.MaskPicture(holder, "roulette/wheel_shine.png", D * 0.12f, D * 0.12f, D * 0.76f, D * 0.76f, new Color(1f, 1f, 1f, 0.3f));

            // Kulka: w spoczynku w polu ostatniego numeru; po spinie krąży po torze i zwalnia.
            float ball = Math.Max(10f, D * 0.045f);
            var ballVe = NJUi.Box(holder, 0f, 0f, ball, ball, NJUi.Clear, ball / 2f);
            if (NJUi.Picture(ballVe, "roulette/ball.png", 0f, 0f, ball, ball, ScaleMode.ScaleToFit) == null) S.BgColor(UIRuntime.GetStyle(ballVe), Color.white);
            var bs = UIRuntime.GetStyle(ballVe);
            void PlaceBall(float deg, float r) { float rr = deg * Mathf.Deg2Rad; S.Left(bs, R + r * Mathf.Sin(rr) - ball / 2f); S.Top(bs, R - r * Mathf.Cos(rr) - ball / 2f); }

            float step = 360f / 37f;
            float target = last != null ? Roulette.WheelIndex(last.Number) * step : 0f;
            if (last == null) { S.Opacity(bs, 0f); return; }
            if (!animate) { PlaceBall(target, R * RBallRest); return; }

            // Koło: 2 obroty zgodnie z ruchem wskazówek, staje na 0 (pełna tekstura). Kulka: 6 obrotów przeciwnie, w ostatnich 35% spada z toru do pola.
            const float wheelTurns = 2f * 360f, ballTurns = 6f * 360f;
            bool spinWheel = _frames.Count >= Frames;
            int shownFrame = -1;
            NJAnim.Add(ballVe, SpinTime, t =>
            {
                float we = 1f - (float)Math.Pow(1f - t, 3);
                float rot = -wheelTurns * (1f - we);
                if (spinWheel)
                {
                    float norm = ((rot % 360f) + 360f) % 360f;
                    int k = t >= 1f ? -1 : (int)Math.Round(norm / (360f / Frames)) % Frames;
                    if (k != shownFrame) { shownFrame = k; UIRuntime.SetBackgroundImage(face, k < 0 ? WheelTexture() : _frames[k]); }
                }
                else rot = 0f;
                float be = 1f - (float)Math.Pow(1f - t, 2.6);
                float drop = Mathf.Clamp01((t - 0.62f) / 0.33f);
                PlaceBall(target + rot + ballTurns * (1f - be), R * Mathf.Lerp(RBallTrack, RBallRest, drop * drop));
            });
        }

        // Cyfry 5x7 do wpalenia w teksturę (font UI nie da się obrócić).
        private static readonly string[] Digits =
        {
            "01110100011001110101110011000101110", "00100011000010000100001000010001110", "01110100010000100010001000100011111", "11111000100010000010000011000101110",
            "00010001100101010010111110001000010", "11111100001111000001000011000101110", "00110010001000011110100011000101110", "11111000010001000100010000100001000",
            "01110100011000101110100011000101110", "01110100011000101111000010001001100",
        };

        private static Texture2D WheelTexture() => _wheelTex ??= Render(768, 0f);

        // Tarcza N px obrócona o rotDeg zgodnie z ruchem wskazówek: pierścień numerów (kolor pola, biały numer "głową" do obręczy),
        // pod nim kieszenie z przegródkami, ciemna misa.
        private static Texture2D Render(int N, float rotDeg)
        {
            float G = N / 256f;   // piksele tekstury na piksel cyfry
            var px = new Color[N * N];
            float c = N / 2f, step = 360f / 37f;
            Color gold = NJUi.Gold, bowl = NJUi.Hex("#2A1438"), cone = NJUi.Hex("#3B1F52");
            float textR = (RNumOuter + RNumInner) / 2f * c;
            for (int yy = 0; yy < N; yy++)
                for (int xx = 0; xx < N; xx++)
                {
                    float dx = xx + 0.5f - c, dy = yy + 0.5f - c, rp = Mathf.Sqrt(dx * dx + dy * dy), r = rp / c;
                    Color col;
                    if (r > RNumOuter + 0.02f) col = new Color(0f, 0f, 0f, 0f);
                    else if (r > RNumOuter) col = gold;
                    else if (r > RPocketInner)
                    {
                        float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg - rotDeg;   // zgodnie z ruchem wskazówek od góry (y tekstury rośnie w górę)
                        ang = ((ang % 360f) + 360f) % 360f;
                        float pos = (ang + step / 2f) / step;
                        int idx = (int)pos % 37;
                        float frac = pos - Mathf.Floor(pos);
                        int n = Roulette.WheelOrder[idx];
                        Color pocket = n == 0 ? PocketGreen : Roulette.IsRed(n) ? PocketRed : PocketBlack;
                        bool sep = frac < 0.035f || frac > 0.965f || Mathf.Abs(r - RNumInner) < 0.006f || r < RPocketInner + 0.006f;
                        if (sep) col = gold;
                        else if (r >= RNumInner)
                        {
                            col = pocket;
                            // Numer: oś x wzdłuż okręgu, oś y na zewnątrz; cyfry stoją "głową" do obręczy.
                            float rel = (ang - idx * step) * Mathf.Deg2Rad;
                            if (rel > Mathf.PI) rel -= 2f * Mathf.PI;
                            float u = rp * Mathf.Sin(rel), v = rp * Mathf.Cos(rel) - textR;
                            string s = n.ToString(CultureInfo.InvariantCulture);
                            float tw = (s.Length * 6 - 1) * G, th = 7 * G;
                            int gx = (int)Mathf.Floor((u + tw / 2f) / G), gy = (int)Mathf.Floor((th / 2f - v) / G);
                            if (gx >= 0 && gy >= 0 && gy < 7 && gx < s.Length * 6 - 1 && gx % 6 < 5 && Digits[s[gx / 6] - '0'][gy * 5 + gx % 6] == '1') col = Color.white;
                        }
                        else col = Color.Lerp(pocket, pocket * 0.55f, (RNumInner - r) / (RNumInner - RPocketInner));
                    }
                    else if (r > 0.3f) col = Color.Lerp(bowl, cone, (RPocketInner - r) / (RPocketInner - 0.3f));
                    else col = Color.Lerp(cone, NJUi.GoldDark, Mathf.Clamp01((0.3f - r) / 0.3f) * 0.4f);
                    px[yy * N + xx] = col;
                }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return t;
        }
        // ── Wynik i historia nad stołem ────────────────────────────────────
        private static void ResultBanner(UIPanel panel, object parent, float x, float y, float w, float h, RouletteTable.LastSpin last, float delay)
        {
            var box = NJUi.Box(parent, x, y, w, h, NJUi.Clear);
            if (last == null) { NJUi.Label(panel, box, "PLACE YOUR BETS", 0f, 0f, w, h, NJUi.Gold, 34, true, TextAnchor.MiddleCenter, false, true); return; }

            // Historia: kółka ostatnich numerów (najnowszy z lewej), pokazana po animacji.
            var hist = RouletteTable.History;
            float hs = Math.Min(34f, w / 15f);
            var histBox = NJUi.Box(box, 0f, 0f, w, hs + 8f, NJUi.Clear);
            NJUi.Label(panel, histBox, "LAST", 0f, 0f, 50f, hs, NJUi.TextDim, 12, true);
            for (int i = 0; i < hist.Count && 56f + (i + 1) * (hs + 6f) < w; i++)
            {
                int n = hist[i];
                var dot = NJUi.Box(histBox, 56f + i * (hs + 6f), 0f, hs, hs, n == 0 ? PocketGreen : Roulette.IsRed(n) ? PocketRed : PocketBlack, hs / 2f, i == 0 ? NJUi.Gold : new Color(1f, 1f, 1f, 0.3f), i == 0 ? 2f : 1f);
                NJUi.Label(panel, dot, n.ToString(CultureInfo.InvariantCulture), 0f, 0f, hs, hs, Color.white, 13, true, TextAnchor.MiddleCenter);
            }

            var res = NJUi.Box(box, 0f, hs + 14f, w, h - hs - 14f, NJUi.Clear);
            int num = last.Number;
            float bigS = Math.Min(h - hs - 20f, 90f);
            var big = NJUi.Box(res, 0f, (h - hs - 14f - bigS) / 2f, bigS, bigS, num == 0 ? PocketGreen : Roulette.IsRed(num) ? PocketRed : PocketBlack, bigS / 2f, NJUi.Gold, 3f);
            NJUi.Label(panel, big, num.ToString(CultureInfo.InvariantCulture), 0f, 0f, bigS, bigS, Color.white, (int)(bigS * 0.45f), true, TextAnchor.MiddleCenter, false, true);
            long net = last.Paid - last.Staked;
            string text = last.Paid > 0 ? (net > 0 ? $"YOU WIN {NJUi.N(last.Paid)} CHIPS{NJUi.Cr(last.Paid)}" : net == 0 ? "YOUR CHIPS ARE BACK" : $"BACK {NJUi.N(last.Paid)} OF {NJUi.N(last.Staked)}") : $"NO WIN THIS TIME{(NJSettings.ShowCr ? "  -" + NJUi.N(last.Staked) + NJUi.CrSigned(-last.Staked) : "")}";
            NJUi.Label(panel, res, text, bigS + 20f, 0f, w - bigS - 20f, h - hs - 14f, last.Paid > 0 ? NJUi.Gold : NJUi.Text, 26, true, TextAnchor.MiddleLeft, true, true);
            if (last.Lucky)
            {
                var lucky = NJUi.Picture(res, "win/win_lucky.png", w - 170f, -4f, 160f, 50f, ScaleMode.ScaleToFit);
                if (lucky == null) { lucky = NJUi.Box(res, w - 120f, 0f, 120f, 30f, NJUi.Clear); NJUi.Label(panel, lucky, "LUCKY!", 0f, 0f, 120f, 30f, NJUi.Gold, 20, true, TextAnchor.MiddleRight, false, true); }
            }
            FadeIn(histBox, delay);
            FadeIn(res, delay);
        }

        // ── Stół zakładów ──────────────────────────────────────────────────
        private static void BetTable(UIPanel panel, BlastCoreWebPageContext ctx, object parent, float x, float y, float cw, float ch, List<RouletteBet> bets, long chip, RouletteTable.LastSpin last, float delay)
        {
            var table = NJUi.Box(parent, x, y, cw * 14f, ch * 5f, NJUi.Clear);
            S.Overflow(UIRuntime.GetStyle(table), "Visible");
            int win = last?.Number ?? -1;
            Color line = new Color(1f, 1f, 1f, 0.55f);

            void Cell(float cx2, float cy, float w, float h, string text, Color bg, RouletteBetKind kind, int arg, bool hot)
            {
                var c = NJUi.Box(table, cx2, cy, w, h, bg, 3f, line, 1f);
                NJUi.Label(panel, c, text, 0f, 0f, w, h, Color.white, text.Length > 3 ? 13 : 16, true, TextAnchor.MiddleCenter, false, true);
                NJUi.Clickable(panel, ctx, c, bg, Color.Lerp(bg, Color.white, 0.25f), () => { AddBet(panel, kind, arg, chip); ctx.Refresh?.Invoke(); });
                long amount = bets.Where(b => b.Kind == kind && b.Arg == arg).Sum(b => b.Amount);
                if (amount > 0) ChipMark(panel, table, cx2 + w / 2f, cy + h / 2f, Math.Min(w, h) * 0.62f, amount);
                if (hot)
                {
                    var glow = NJUi.Box(table, cx2 - 2f, cy - 2f, w + 4f, h + 4f, new Color(0.95f, 0.76f, 0.31f, 0.22f), 4f, NJUi.Gold, 3f);
                    // Pulsuje dopiero, gdy kulka stanie (delay), wcześniej niewidoczne.
                    var gs = UIRuntime.GetStyle(glow);
                    if (delay > 0f) S.Opacity(gs, 0f);
                    NJAnim.Add(glow, 1.2f, t => S.Opacity(gs, 0.75f + 0.25f * (float)Math.Cos(t * Math.PI * 2)), true, delay);
                }
            }

            // Zero na wysokość 3 rzędów, numery 3x12 (górny rząd 3, 6 ... 36), kolumny 2:1 po prawej.
            Cell(0f, 0f, cw, ch * 3f, "0", PocketGreen, RouletteBetKind.Straight, 0, win == 0);
            for (int col = 1; col <= 12; col++)
                for (int row = 0; row < 3; row++)
                {
                    int n = 3 * col - row;
                    Cell(col * cw, row * ch, cw, ch, n.ToString(CultureInfo.InvariantCulture), Roulette.IsRed(n) ? PocketRed : PocketBlack, RouletteBetKind.Straight, n, win == n);
                }
            for (int row = 0; row < 3; row++) Cell(13f * cw, row * ch, cw, ch, "2:1", NJUi.Hex("#2E1749"), RouletteBetKind.Column, 2 - row, win > 0 && (win - 1) % 3 == 2 - row);
            string[] dz = { "1st 12", "2nd 12", "3rd 12" };
            for (int d = 0; d < 3; d++) Cell((1 + 4 * d) * cw, 3f * ch, 4f * cw, ch, dz[d], NJUi.Hex("#2E1749"), RouletteBetKind.Dozen, d, win > 0 && (win - 1) / 12 == d);
            var outside = new (string t, RouletteBetKind k, Color bg)[] { ("1-18", RouletteBetKind.Low, NJUi.Hex("#2E1749")), ("EVEN", RouletteBetKind.Even, NJUi.Hex("#2E1749")), ("RED", RouletteBetKind.Red, PocketRed), ("BLACK", RouletteBetKind.Black, PocketBlack), ("ODD", RouletteBetKind.Odd, NJUi.Hex("#2E1749")), ("19-36", RouletteBetKind.High, NJUi.Hex("#2E1749")) };
            for (int i = 0; i < outside.Length; i++)
            {
                var o = outside[i];
                bool hot = win >= 0 && Roulette.Wins(new RouletteBet { Kind = o.k }, win);
                Cell((1 + 2 * i) * cw, 4f * ch, 2f * cw, ch, o.t, o.bg, o.k, 0, hot);
            }
        }

        private static void ChipMark(UIPanel panel, object parent, float mx, float my, float size, long amount)
        {
            int k = Array.FindLastIndex(Denoms, d => d <= amount);
            var c = NJUi.Box(parent, mx - size / 2f, my - size / 2f, size, size, NJUi.Clear, size / 2f);
            if (NJUi.Picture(c, $"chips/{DenomFiles[Math.Max(0, k)]}.png", 0f, 0f, size, size, ScaleMode.ScaleToFit) == null) S.BgColor(UIRuntime.GetStyle(c), NJUi.Gold);
            var lbl = NJUi.Label(panel, c, amount >= 10000 ? (amount / 1000) + "K" : NJUi.N(amount), -10f, 0f, size + 20f, size, Color.white, Math.Max(9, (int)(size * 0.32f)), true, TextAnchor.MiddleCenter, false, true);
            var ls = UIRuntime.GetStyle(UIRuntime.WrapVE(lbl.GetRawPtr()));
            S.TextOutlineWidth(ls, 0.25f);
            S.TextOutlineColor(ls, new Color(0f, 0f, 0f, 0.9f));
        }

        private static void AddBet(UIPanel panel, RouletteBetKind kind, int arg, long chip)
        {
            var bets = _bets[panel];
            if (bets.Sum(b => b.Amount) + chip > NJWallet.Chips) return;
            var b = bets.FirstOrDefault(x => x.Kind == kind && x.Arg == arg);
            if (b != null) b.Amount += chip; else bets.Add(new RouletteBet { Kind = kind, Arg = arg, Amount = chip });
            _undo.TryGetValue(panel, out var u);
            if (u == null) { u = new Stack<(RouletteBetKind, int, long)>(); _undo[panel] = u; }
            u.Push((kind, arg, chip));
        }

        private static readonly Dictionary<UIPanel, Stack<(RouletteBetKind kind, int arg, long chip)>> _undo = new Dictionary<UIPanel, Stack<(RouletteBetKind, int, long)>>();

        // ── Pasek: saldo, wybór żetonu, suma zakładów, UNDO, CLEAR, REBET, SPIN ──
        private static float Controls(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, List<RouletteBet> bets, long chip, RouletteTable.LastSpin last, Action<string, bool> flash)
        {
            const float H = ControlsH, by = (H - 56f) / 2f;
            var box = NJUi.Box(root, cx, y, cw, H, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Picture(box, "icons/icon_chips.png", 20f, H / 2f - 30f, 22f, 22f, ScaleMode.ScaleToFit, NJUi.Gold);
            NJUi.Label(panel, box, "YOUR CHIPS", 48f, H / 2f - 32f, 140f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, box, NJUi.N(NJWallet.Chips), 20f, H / 2f - 6f, 170f, 36f, NJUi.Text, 24, true, TextAnchor.MiddleLeft, false, true);
            NJUi.Label(panel, box, NJUi.CrLine(NJWallet.Chips), 20f, H / 2f + 28f, 170f, 18f, NJUi.TextDim, 12);
            NJUi.Box(box, 196f, 16f, 1f, H - 32f, NJUi.PanelLine);

            float c = 56f, gap = 8f, left = 212f;
            for (int i = 0; i < Denoms.Length; i++)
            {
                long v = Denoms[i];
                bool sel = v == chip;
                var ve = NJUi.Box(box, left + i * (c + gap), (H - c) / 2f, c, c, NJUi.Clear, c / 2f, sel ? NJUi.Gold : NJUi.Clear, sel ? 3f : 0f);
                if (NJUi.Picture(ve, $"chips/{DenomFiles[i]}.png", 0f, 0f, c, c, ScaleMode.ScaleToFit) == null) S.BgColor(UIRuntime.GetStyle(ve), NJUi.Purple);
                var lbl = NJUi.Label(panel, ve, v >= 1000 ? (v / 1000) + "K" : v.ToString(CultureInfo.InvariantCulture), 0f, 0f, c, c, Color.white, 17, true, TextAnchor.MiddleCenter, false, true);
                var ls = UIRuntime.GetStyle(UIRuntime.WrapVE(lbl.GetRawPtr()));
                S.TextOutlineWidth(ls, 0.25f);
                S.TextOutlineColor(ls, new Color(0f, 0f, 0f, 0.9f));
                if (!sel) S.Opacity(UIRuntime.GetStyle(ve), 0.7f);
                NJUi.Clickable(panel, ctx, ve, NJUi.Clear, new Color(1f, 1f, 1f, 0.15f), () => { _chip[panel] = v; ctx.Refresh?.Invoke(); });
            }
            float tx = left + Denoms.Length * (c + gap) + 8f;
            long total = bets.Sum(b => b.Amount);
            NJUi.Label(panel, box, "TOTAL BET", tx, H / 2f - 32f, 130f, 24f, NJUi.TextDim, 13, true);
            NJUi.Label(panel, box, NJUi.N(total), tx, H / 2f - 8f, 130f, 40f, NJUi.Gold, 26, true, TextAnchor.MiddleLeft, false, true);

            float bw = 96f, spinW = 150f, right = cw - 20f;
            bool locked = _lockUntil.TryGetValue(panel, out float until) && Time.realtimeSinceStartup < until;
            NJUi.Button(panel, ctx, box, locked ? "SPINNING" : "SPIN", right - spinW, by - 4f, spinW, 64f, NJUi.ButtonKind.Gold, locked ? 18 : 24, () =>
            {
                if (_lockUntil.TryGetValue(panel, out float u) && Time.realtimeSinceStartup < u) return;
                if (RouletteTable.Spin(bets, out string m)) { _spunHere.Add(panel); _lockUntil[panel] = Time.realtimeSinceStartup + SpinTime + 0.4f; ctx.Refresh?.Invoke(); }
                else flash(m, false);
            }, total <= 0 || total > NJWallet.Chips || locked);
            if (locked) NJAnim.Add(box, until - Time.realtimeSinceStartup, t => { if (t >= 1f) ctx.Refresh?.Invoke(); });
            bool canRebet = last != null && last.Bets.Count > 0 && last.Staked <= NJWallet.Chips;
            NJUi.Button(panel, ctx, box, "REBET", right - spinW - 10f - bw, by, bw, 56f, NJUi.ButtonKind.Purple, 15, () => { _bets[panel] = last.Bets.Select(b => new RouletteBet { Kind = b.Kind, Arg = b.Arg, Amount = b.Amount }).ToList(); _undo.Remove(panel); ctx.Refresh?.Invoke(); }, !canRebet);
            NJUi.Button(panel, ctx, box, "CLEAR", right - spinW - 2 * (10f + bw), by, bw, 56f, NJUi.ButtonKind.Dark, 15, () => { bets.Clear(); _undo.Remove(panel); ctx.Refresh?.Invoke(); }, total <= 0);
            bool canUndo = _undo.TryGetValue(panel, out var u) && u.Count > 0;
            NJUi.Button(panel, ctx, box, "UNDO", right - spinW - 3 * (10f + bw), by, bw, 56f, NJUi.ButtonKind.Dark, 15, () =>
            {
                var (k, a, ch) = _undo[panel].Pop();
                var b = bets.FirstOrDefault(x => x.Kind == k && x.Arg == a);
                if (b != null) { b.Amount -= ch; if (b.Amount <= 0) bets.Remove(b); }
                ctx.Refresh?.Invoke();
            }, !canUndo);
            return y + H;
        }

        private static void FadeIn(object ve, float delay)
        {
            if (ve == null || delay <= 0f) return;
            var s = UIRuntime.GetStyle(ve);
            S.Opacity(s, 0f);
            NJAnim.Add(ve, 0.4f, t => S.Opacity(s, t), false, delay);
        }
    }
}
