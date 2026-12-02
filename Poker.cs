// Poker.cs
// Texas Hold'em No Limit 6-max z botami bez Unity (games.md 4): blindy, licytacja z minimalnym podbiciem, side poty przy all-in, rake 5%
// (najwyżej 3 big blindy, tylko gdy był flop), showdown z najlepszą piątką. Boty z osobowością decydują z szansy na wygraną (Monte Carlo
// przeciw losowym rękom) i stylu. Szczęście (economy.md 3) dotyczy tylko kart gracza (miejsce 0): jego kart i kart wspólnych, które poprawiają jego układ.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NitroJackpot
{
    public enum PokerStreet { HandOver, Preflop, Flop, Turn, River }

    public sealed class PokerSeat
    {
        public int Style = -1;          // -1 = gracz, inaczej indeks PokerBots.Styles
        public string Name = "", Avatar = "";   // imię i awatar bota (ścieżka w Resources/Images, np. "avatars/female/52352.png")
        public long Stack, Bet, Committed;
        public bool Folded, AllIn, Acted;
        public int[] Hole = { -1, -1 };
        public string Last = "";        // ostatni ruch dla UI ("CALL", "RAISE 40")
        public double Equity = -1;      // szansa przy all-in (pokazywana), -1 = brak
        public bool CanAct => !Folded && !AllIn && Stack > 0;
    }

    public sealed class PokerTableInfo { public string Name; public long SB, BB; }

    public static class PokerBots
    {
        public static readonly PokerTableInfo[] Tables =
        {
            new PokerTableInfo { Name = "Garage Game", SB = 1, BB = 2 },
            new PokerTableInfo { Name = "Pit Lane", SB = 10, BB = 20 },
            new PokerTableInfo { Name = "Paddock", SB = 100, BB = 200 },
            new PokerTableInfo { Name = "High Roller", SB = 1000, BB = 2000 },
            new PokerTableInfo { Name = "Nitro Room", SB = 10000, BB = 20000 },
        };

        /// <summary>Styl bota: próg spasowania i podbicia (siła względna), skłonność do blefu, luz przy sprawdzaniu, wielkość zakładu, szum.</summary>
        public sealed class Style { public string Kind; public double Fold, Raise, Bluff, Loose, Size, Noise; }

        public static readonly Style[] Styles =
        {
            new Style { Kind = "Rock", Fold = 1.15, Raise = 1.75, Bluff = 0.02, Loose = 0.0, Size = 0.6, Noise = 0.08 },
            new Style { Kind = "Maniac", Fold = 0.7, Raise = 1.15, Bluff = 0.25, Loose = 0.08, Size = 1.0, Noise = 0.2 },
            new Style { Kind = "Calling Station", Fold = 0.55, Raise = 2.1, Bluff = 0.02, Loose = 0.3, Size = 0.5, Noise = 0.12 },
            new Style { Kind = "Shark", Fold = 1.0, Raise = 1.4, Bluff = 0.1, Loose = 0.03, Size = 0.75, Noise = 0.06 },
            new Style { Kind = "Rookie", Fold = 0.8, Raise = 1.5, Bluff = 0.08, Loose = 0.12, Size = 1.3, Noise = 0.35 },
            new Style { Kind = "Grinder", Fold = 1.0, Raise = 1.45, Bluff = 0.05, Loose = 0.03, Size = 0.65, Noise = 0.08 },
            new Style { Kind = "Shark", Fold = 1.0, Raise = 1.35, Bluff = 0.12, Loose = 0.04, Size = 0.8, Noise = 0.06 },
        };

        // Imiona i awatary botów (użytkownik 2026-12-01: folder Resources/Images/avatars/male i female). Awatary podaje warstwa gry (PokerTable).
        public static readonly string[] MaleNames = { "Walt", "Ricky", "Mike", "Tommy", "Sal", "Frank", "Eddie", "Marco", "Jack", "Leon", "Victor", "Gus", "Hank", "Dino", "Rudy", "Ray", "Carl", "Nico", "Otto", "Bruno", "Lenny", "Max", "Vince", "Sam" };
        public static readonly string[] FemaleNames = { "Vera", "Kate", "Lola", "Nina", "Rosa", "Mia", "Tina", "Gina", "Dana", "Ivy", "Lucy", "Mona", "Rita", "Sara", "Zoe", "Ella", "Jade", "Kim", "Lena", "Tess" };
        public static string[] MaleAvatars = new string[0], FemaleAvatars = new string[0];

        /// <summary>Nowy bot: płeć losowo (proporcjonalnie do liczby awatarów), imię i awatar nieużyte przy tym stole.</summary>
        public static PokerSeat NewBot(int style, long stack, IEnumerable<PokerSeat> table, Random rng)
        {
            var seats = table.Where(s => s != null).ToList();
            int m = Math.Max(1, MaleAvatars.Length), f = FemaleAvatars.Length > 0 ? FemaleAvatars.Length : (MaleAvatars.Length > 0 ? 0 : 1);
            bool female = rng.Next(m + f) >= m;
            var names = (female ? FemaleNames : MaleNames).Where(n => seats.All(s => s.Name != n)).ToList();
            var avatars = (female ? FemaleAvatars : MaleAvatars).Where(a => seats.All(s => s.Avatar != a)).ToList();
            return new PokerSeat
            {
                Style = style, Stack = stack,
                Name = names.Count > 0 ? names[rng.Next(names.Count)] : (female ? "Anna" : "John"),
                Avatar = avatars.Count > 0 ? avatars[rng.Next(avatars.Count)] : "",
            };
        }
    }

    public sealed class Poker
    {
        public const int Seats = 6, Player = 0;
        public const long BuyInMinBB = 40, BuyInMaxBB = 200, BotBuyInBB = 100;

        public int Table, HandNo, Button, ToAct = -1, LuckyDraws;
        public long CurrentBet, MinRaise, Rake, PlayerStartStack, LastRaiseTo;
        public PokerStreet Street = PokerStreet.HandOver;
        public bool RunOut, Showdown, Counted;
        public PokerSeat[] S = new PokerSeat[Seats];
        public List<int> Deck = new List<int>(), Board = new List<int>(), WinCards = new List<int>();
        public string Result = "";
        // Wynik do napisu na stole (strona dopisuje CR): zwycięzca, kwota, układ ("" bez showdownu). WinSeat -1 = brak.
        public int WinSeat = -1;
        public long WinAmount;
        public string WinHand = "";

        public int BonusPercent;
        public Action<string> Log;
        public Random Rng = NJRandom.Rng;

        public PokerTableInfo Info => PokerBots.Tables[Math.Max(0, Math.Min(PokerBots.Tables.Length - 1, Table))];
        public long BB => Info.BB;
        public long Pot => S.Sum(s => s.Committed);
        public bool InHand => Street != PokerStreet.HandOver;
        public string NameOf(int i) => S[i].Style < 0 ? "You" : S[i].Name;

        public static Poker NewTable(int table, long buyIn, Random rng)
        {
            var g = new Poker { Table = table, Rng = rng };
            g.S[Player] = new PokerSeat { Stack = buyIn };
            var styles = Enumerable.Range(0, PokerBots.Styles.Length).OrderBy(_ => rng.Next()).ToList();
            // Wyżej więcej rekinów (games.md 4.4): na trzech najwyższych stolikach jeden Shark zawsze siedzi.
            if (table >= 2 && !styles.Take(5).Any(s => PokerBots.Styles[s].Kind == "Shark")) { styles.Remove(3); styles.Insert(0, 3); }
            for (int i = 1; i < Seats; i++) g.S[i] = PokerBots.NewBot(styles[i - 1], g.BB * BotBuyInBB, g.S, rng);
            g.Button = rng.Next(Seats);
            return g;
        }

        // ── Rozdanie ─────────────────────────────────────────────────────
        /// <summary>Nowe rozdanie. False = gracz nie ma żetonów na stole (musi dokupić albo wstać).</summary>
        public bool StartHand()
        {
            if (S[Player].Stack <= 0) return false;
            // Boty bez żetonów wstają, siada nowy bot (inny styl niż przy stole).
            for (int i = 1; i < Seats; i++)
                if (S[i].Stack < BB)
                {
                    var free = Enumerable.Range(0, PokerBots.Styles.Length).Where(st => S.All(x => x.Style != st)).ToList();
                    int style = free.Count > 0 ? free[Rng.Next(free.Count)] : S[i].Style;
                    S[i] = null;
                    S[i] = PokerBots.NewBot(style, BB * BotBuyInBB, S, Rng);
                    Log?.Invoke($"[NJ:POKER] {NameOf(i)} sits down with {S[i].Stack}");
                }
            HandNo++;
            foreach (var s in S) { s.Bet = s.Committed = 0; s.Folded = s.AllIn = s.Acted = false; s.Hole = new[] { -1, -1 }; s.Last = ""; s.Equity = -1; }
            Board.Clear(); WinCards.Clear(); Result = ""; WinSeat = -1; WinAmount = 0; WinHand = ""; Rake = 0; RunOut = Showdown = Counted = false; LuckyDraws = 0;
            PlayerStartStack = S[Player].Stack;
            Deck = Enumerable.Range(0, 52).ToList();
            NJRandom.Shuffle(Deck, Rng);
            Button = (Button + 1) % Seats;
            int sb = Next(Button), bb = Next(sb);
            Post(sb, Info.SB, "SMALL BLIND"); Post(bb, BB, "BIG BLIND");
            CurrentBet = BB; MinRaise = BB; LastRaiseTo = BB;
            for (int r = 0; r < 2; r++)
                for (int k = 0, i = sb; k < Seats; k++, i = Next(i))
                {
                    int first = r == 0 ? -1 : S[i].Hole[0];
                    S[i].Hole[r] = i == Player ? Draw(c => PokerEval.Val(c) >= 10 || (first >= 0 && PokerEval.Val(c) == PokerEval.Val(first)), "player hole") : Draw(null, "");
                }
            Street = PokerStreet.Preflop;
            ToAct = Next(bb);
            SkipToActor();
            Log?.Invoke($"[NJ:POKER] hand {HandNo} at {Info.Name}: button {NameOf(Button)}, you hold {Card(S[Player].Hole[0])} {Card(S[Player].Hole[1])}, stacks {string.Join(" ", S.Select(s => s.Stack))}");
            return true;
        }

        private int Next(int i) => (i + 1) % Seats;

        private void Post(int i, long amount, string what)
        {
            long a = Math.Min(amount, S[i].Stack);
            Pay(i, a);
            S[i].Last = what;
        }

        private void Pay(int i, long a)
        {
            var s = S[i];
            s.Stack -= a; s.Bet += a; s.Committed += a;
            if (s.Stack == 0) s.AllIn = true;
        }

        public long ToCall(int i) => Math.Max(0, Math.Min(CurrentBet - S[i].Bet, S[i].Stack));
        public long MinRaiseTo(int i) => Math.Min(S[i].Stack + S[i].Bet, CurrentBet + MinRaise);
        public long MaxRaiseTo(int i) => S[i].Stack + S[i].Bet;

        // ── Ruchy (gracz i boty) ─────────────────────────────────────────
        public bool Fold(int i)
        {
            if (i != ToAct || !InHand || RunOut) return false;
            S[i].Folded = true; S[i].Acted = true; S[i].Last = "FOLD";
            AfterAction();
            return true;
        }

        public bool CheckCall(int i)
        {
            if (i != ToAct || !InHand || RunOut) return false;
            long c = ToCall(i);
            Pay(i, c);
            S[i].Acted = true;
            S[i].Last = c == 0 ? "CHECK" : S[i].AllIn ? "ALL IN" : "CALL " + Fmt(c);
            AfterAction();
            return true;
        }

        /// <summary>Podbicie do kwoty "to" (cały zakład na tej ulicy). Poniżej minimum = minimum, powyżej stosu = all-in.</summary>
        public bool RaiseTo(int i, long to)
        {
            if (i != ToAct || !InHand || RunOut) return false;
            var s = S[i];
            to = Math.Max(MinRaiseTo(i), Math.Min(MaxRaiseTo(i), to));
            if (to <= CurrentBet) return CheckCall(i);
            long add = to - s.Bet;
            if (to - CurrentBet >= MinRaise) MinRaise = to - CurrentBet;   // pełne podbicie otwiera licytację dla wszystkich
            bool wasBet = CurrentBet == 0;
            CurrentBet = to; LastRaiseTo = to;
            Pay(i, add);
            foreach (var o in S) if (o != s && o.CanAct) o.Acted = false;
            s.Acted = true;
            s.Last = s.AllIn ? "ALL IN" : (wasBet ? "BET " : "RAISE ") + Fmt(to);
            AfterAction();
            return true;
        }

        private void AfterAction()
        {
            if (S.Count(s => !s.Folded) == 1) { Award(); return; }
            var able = S.Where(s => s.CanAct).ToList();
            bool done = able.All(s => s.Bet == CurrentBet && (s.Acted || able.Count == 1));
            if (done) { NextStreet(); return; }
            ToAct = Next(ToAct);
            SkipToActor();
        }

        private void SkipToActor()
        {
            for (int k = 0; k < Seats && !S[ToAct].CanAct; k++) ToAct = Next(ToAct);
        }

        private void NextStreet()
        {
            foreach (var s in S) { s.Bet = 0; s.Acted = false; if (s.CanAct && s.Last != "FOLD") s.Last = ""; }
            CurrentBet = 0; MinRaise = BB;
            int able = S.Count(s => s.CanAct);
            if (Street == PokerStreet.River) { ShowdownNow(); return; }
            DealStreet();
            if (able <= 1)
            {
                // Nikt już nie licytuje: karty na stół i dobieranie ulica po ulicy z szansą w % (wrażenie jak w TV, games.md 4.5).
                RunOut = true; ToAct = -1;
                UpdateEquity();
                return;
            }
            ToAct = Next(Button);
            SkipToActor();
        }

        private void DealStreet()
        {
            int n = Street == PokerStreet.Preflop ? 3 : 1;
            for (int k = 0; k < n; k++) Board.Add(DrawBoard());
            Street = Street == PokerStreet.Preflop ? PokerStreet.Flop : Street == PokerStreet.Flop ? PokerStreet.Turn : PokerStreet.River;
            Log?.Invoke($"[NJ:POKER] {Street}: {string.Join(" ", Board.Select(Card))}, pot {Pot}");
        }

        /// <summary>Krok dobierania przy all-in (wołany co ok. 1.5 s przez stół): kolejna ulica albo showdown.</summary>
        public void AdvanceRunOut()
        {
            if (!RunOut) return;
            if (Street == PokerStreet.River) { ShowdownNow(); return; }
            DealStreet();
            UpdateEquity();
        }

        public void UpdateEquity()
        {
            var live = Enumerable.Range(0, Seats).Where(i => !S[i].Folded).ToList();
            var eq = PokerEval.Equity(live.Select(i => S[i].Hole).ToList(), Board, 1500, Rng);
            for (int k = 0; k < live.Count; k++) S[live[k]].Equity = eq[k];
        }

        // Rake 5% puli, najwyżej 3 big blindy, tylko gdy był flop (games.md 4.3).
        private long TakeRake(long pot) => Board.Count >= 3 ? Math.Min(pot * 5 / 100, 3 * BB) : 0;

        private void Award()
        {
            int w = Array.FindIndex(S, s => !s.Folded);
            long pot = Pot;
            Rake = TakeRake(pot);
            S[w].Stack += pot - Rake;
            Result = $"{NameOf(w)} {(w == Player ? "win" : "wins")} {Fmt(pot - Rake)}";
            WinSeat = w; WinAmount = pot - Rake; WinHand = "";
            EndHand();
        }

        private void ShowdownNow()
        {
            Showdown = true; RunOut = false; ToAct = -1;
            foreach (var s in S) s.Equity = -1;
            var live = Enumerable.Range(0, Seats).Where(i => !S[i].Folded).ToList();
            var score = new Dictionary<int, int>();
            var best = new Dictionary<int, int[]>();
            foreach (int i in live) { score[i] = PokerEval.Best(new List<int>(Board) { S[i].Hole[0], S[i].Hole[1] }, out var b); best[i] = b; }

            // Side poty: poziomy wkładów; w każdym grają ci, którzy wnieśli przynajmniej tyle (i nie spasowali).
            long total = Pot;
            Rake = TakeRake(total);
            long rakeLeft = Rake;
            var levels = S.Select(s => s.Committed).Where(c => c > 0).Distinct().OrderBy(c => c).ToList();
            long prev = 0;
            var won = new long[Seats];
            int mainWinner = -1;
            foreach (var lv in levels)
            {
                long size = S.Sum(s => Math.Min(s.Committed, lv) - Math.Min(s.Committed, prev));
                var elig = live.Where(i => S[i].Committed >= lv).ToList();
                prev = lv;
                if (size <= 0) continue;
                long take = Math.Min(rakeLeft, size); size -= take; rakeLeft -= take;
                if (elig.Count == 0) { var back = Enumerable.Range(0, Seats).First(i => S[i].Committed >= lv); won[back] += size; continue; }
                int top = elig.Max(i => score[i]);
                var winners = elig.Where(i => score[i] == top).OrderBy(i => (i - Button + Seats - 1) % Seats).ToList();
                if (mainWinner < 0) mainWinner = winners[0];
                long share = size / winners.Count, rest = size - share * winners.Count;
                foreach (var w in winners) won[w] += share;
                won[winners[0]] += rest;
            }
            for (int i = 0; i < Seats; i++) S[i].Stack += won[i];
            int champ = Enumerable.Range(0, Seats).OrderByDescending(i => won[i]).First();
            WinCards = best[live.Contains(champ) ? champ : mainWinner].ToList();
            int hs = score[live.Contains(champ) ? champ : mainWinner];
            Result = $"{NameOf(champ)} {(champ == Player ? "win" : "wins")} {Fmt(won[champ])} with {PokerEval.Describe(hs)}";
            WinSeat = champ; WinAmount = won[champ]; WinHand = PokerEval.Describe(hs);
            Log?.Invoke($"[NJ:POKER] showdown: " + string.Join(", ", live.Select(i => $"{NameOf(i)} {Card(S[i].Hole[0])}{Card(S[i].Hole[1])} {PokerEval.Describe(score[i])} +{won[i]}")) + $", rake {Rake}");
            EndHand();
        }

        private void EndHand()
        {
            Street = PokerStreet.HandOver;
            ToAct = -1; RunOut = false;
            foreach (var s in S) s.Bet = 0;
            Log?.Invoke($"[NJ:POKER] hand {HandNo} over: {Result}; rake {Rake}; your stack {S[Player].Stack} (start {PlayerStartStack})");
        }

        // ── Boty ─────────────────────────────────────────────────────────
        /// <summary>Ruch bota na swojej kolejce: siła względna = szansa x (rywale + 1), styl, szum, szanse z puli.</summary>
        public void BotAct()
        {
            int i = ToAct;
            if (i <= 0 || !InHand || RunOut) return;
            var st = PokerBots.Styles[S[i].Style];
            int opp = S.Count(s => !s.Folded) - 1;
            double eq = PokerEval.EquityVsRandom(S[i].Hole, Board, Math.Max(1, opp), 160, Rng);
            double rs = eq * (opp + 1) + (Rng.NextDouble() * 2 - 1) * st.Noise;
            long toCall = ToCall(i), pot = Pot;
            double odds = toCall == 0 ? 0 : (double)toCall / (pot + toCall);
            bool bluff = Rng.NextDouble() < st.Bluff;
            long size = Math.Max(BB, (long)(st.Size * (pot + toCall) * (0.8 + Rng.NextDouble() * 0.5)));
            // Po flopie, gdy nikt nie postawił, bot betuje już z niezłą ręką (inaczej rozdania kończyły się czekaniem do showdownu, symulacja 2026-12-01).
            bool open = toCall == 0 && Street != PokerStreet.Preflop && (rs > st.Raise * 0.8 || Rng.NextDouble() < st.Bluff * 1.5);
            if (rs > st.Raise || open || (bluff && Street != PokerStreet.River))
            {
                // Przy bardzo silnej ręce i małym stosie czasem all-in.
                long to = CurrentBet + size;
                if (rs > st.Raise * 1.6 && S[i].Stack < 3 * (pot + toCall)) to = MaxRaiseTo(i);
                if (LastRaiseTo >= CurrentBet && CurrentBet > 8 * BB && rs < st.Raise * 1.3 && !bluff) { CheckCall(i); return; }   // nie nakręcamy bez końca
                RaiseTo(i, to);
                return;
            }
            if (toCall == 0) { CheckCall(i); return; }
            // Przed flopem słabe ręce pasują nawet za tanio (inaczej prawie każde rozdanie kończyło się showdownem, symulacja 2026-12-01).
            bool pre = Street == PokerStreet.Preflop;
            bool cheap = toCall <= BB && rs >= st.Fold * (pre ? 0.95 : 0.7);
            if (eq + st.Loose >= odds * 1.05 && rs >= st.Fold * (pre ? 1.0 : 0.8) || cheap) CheckCall(i);
            else Fold(i);
        }

        // ── Karty i szczęście ───────────────────────────────────────────
        private int Draw(Func<int, bool> good, string what)
        {
            int k = NJRandom.PickWeighted(Deck.Count, good == null ? null : (Func<int, bool>)(j => good(Deck[j])), good == null ? 0 : BonusPercent, Rng, out bool lucky);
            int c = Deck[k];
            Deck.RemoveAt(k);
            if (lucky) { LuckyDraws++; Log?.Invoke($"[NJ:LUCK] poker {what}: {Card(c)} (bonus {BonusPercent}%)"); }
            return c;
        }

        // Karta wspólna jest dobra, gdy podnosi kategorię układu gracza (który jeszcze gra).
        private int DrawBoard()
        {
            if (S[Player].Folded || S[Player].Hole[0] < 0) return Draw(null, "");
            var mine = new List<int>(Board) { S[Player].Hole[0], S[Player].Hole[1] };
            int now = mine.Count >= 5 ? PokerEval.Category(PokerEval.Best(mine)) : PairCategory(mine);
            return Draw(c =>
            {
                var with = new List<int>(mine) { c };
                int cat = with.Count >= 5 ? PokerEval.Category(PokerEval.Best(with)) : PairCategory(with);
                return cat > now;
            }, "board");
        }

        // Kategoria przy mniej niż 5 kartach: 0 nic, 1 para, 2 dwie pary, 3 trójka, 7 kareta (wystarczy do porównania "poprawiło się").
        private static int PairCategory(List<int> cards)
        {
            var g = cards.GroupBy(PokerEval.Val).Select(x => x.Count()).OrderByDescending(x => x).ToList();
            if (g[0] >= 4) return 7;
            if (g[0] == 3) return 3;
            if (g[0] == 2 && g.Count > 1 && g[1] == 2) return 2;
            return g[0] == 2 ? 1 : 0;
        }

        private static string Clean(string s) => (s ?? "").Replace(":", " ").Replace("/", "\\").Replace("|", " ");

        private static string Fmt(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

        public static string Card(int c) => c < 0 ? "??" : "  23456789TJQKA"[PokerEval.Val(c)].ToString() + "SHDC"[PokerEval.Suit(c)];

        // ── Zapis (jedna linia, InvariantCulture) ─────────────────────────
        public string Serialize()
        {
            var ic = CultureInfo.InvariantCulture;
            string L(long v) => v.ToString(ic);
            string Cs(IEnumerable<int> c) => string.Join(",", c.Select(x => x.ToString(ic)));
            var sb = new StringBuilder("v1");
            foreach (var v in new[] { Table, HandNo, Button, ToAct, LuckyDraws, (int)Street, RunOut ? 1 : 0, Showdown ? 1 : 0, Counted ? 1 : 0 }) sb.Append('|').Append(v.ToString(ic));
            sb.Append('|').Append(L(CurrentBet)).Append('|').Append(L(MinRaise)).Append('|').Append(L(Rake)).Append('|').Append(L(PlayerStartStack)).Append('|').Append(L(LastRaiseTo));
            sb.Append('|').Append(Cs(Deck)).Append('|').Append(Cs(Board)).Append('|').Append(Cs(WinCards)).Append('|').Append((Result ?? "").Replace("|", " "));
            sb.Append('|').Append(string.Join("/", S.Select(s => string.Join(":", s.Style.ToString(ic), L(s.Stack), L(s.Bet), L(s.Committed), s.Folded ? "1" : "0", s.AllIn ? "1" : "0", s.Acted ? "1" : "0", Cs(s.Hole), (s.Last ?? "").Replace(":", " ").Replace("/", " "), s.Equity.ToString("0.####", ic), Clean(s.Name), Clean(s.Avatar)))));
            sb.Append('|').Append(WinSeat.ToString(ic)).Append('|').Append(L(WinAmount)).Append('|').Append(Clean(WinHand));
            return sb.ToString();
        }

        public static Poker Deserialize(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var f = v.Split('|');
                if (f.Length < 20 || f[0] != "v1") return null;
                List<int> Cs(string s) => s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x, ic)).ToList();
                var g = new Poker
                {
                    Table = int.Parse(f[1], ic), HandNo = int.Parse(f[2], ic), Button = int.Parse(f[3], ic), ToAct = int.Parse(f[4], ic), LuckyDraws = int.Parse(f[5], ic),
                    Street = (PokerStreet)int.Parse(f[6], ic), RunOut = f[7] == "1", Showdown = f[8] == "1", Counted = f[9] == "1",
                    CurrentBet = long.Parse(f[10], ic), MinRaise = long.Parse(f[11], ic), Rake = long.Parse(f[12], ic), PlayerStartStack = long.Parse(f[13], ic), LastRaiseTo = long.Parse(f[14], ic),
                    Deck = Cs(f[15]), Board = Cs(f[16]), WinCards = Cs(f[17]), Result = f[18],
                };
                var seats = f[19].Split('/');
                if (seats.Length != Seats) return null;
                for (int i = 0; i < Seats; i++)
                {
                    var p = seats[i].Split(':');
                    var hole = Cs(p[7]);
                    g.S[i] = new PokerSeat { Style = int.Parse(p[0], ic), Stack = long.Parse(p[1], ic), Bet = long.Parse(p[2], ic), Committed = long.Parse(p[3], ic), Folded = p[4] == "1", AllIn = p[5] == "1", Acted = p[6] == "1", Hole = hole.Count == 2 ? hole.ToArray() : new[] { -1, -1 }, Last = p[8], Equity = double.Parse(p[9], ic), Name = p.Length > 10 ? p[10] : "", Avatar = p.Length > 11 ? p[11] : "" };
                }
                // Pola 20-22 (wynik do napisu) od 2026-12-01; starszy zapis ich nie ma.
                if (f.Length > 22) { g.WinSeat = int.Parse(f[20], ic); g.WinAmount = long.Parse(f[21], ic); g.WinHand = f[22]; }
                // Stół zapisany przed imionami botów (2026-12-01): bot dostaje imię zastępcze.
                for (int i = 1; i < Seats; i++) if (string.IsNullOrEmpty(g.S[i].Name)) g.S[i].Name = "Player " + i;
                return g;
            }
            catch { return null; }
        }
    }
}
