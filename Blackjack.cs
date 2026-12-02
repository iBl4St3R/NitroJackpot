// Blackjack.cs
// Logika blackjacka bez Unity i bez pieniędzy (games.md 1): but z 6 talii, dealer stoi na każdych 17, blackjack 3:2, double (też po splicie),
// split z ponownym splitem do 4 rąk (asy: po jednej karcie, bez ponownego splitu), insurance 2:1 przy asie dealera, podgląd blackjacka dealera.
// Szczęście (economy.md 3) zmienia tylko, która z pozostałych kart buta wyjdzie. Stawki pobiera i wypłaca BlackjackTable przez NJWallet.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NitroJackpot
{
    public enum BjPhase { Idle, Insurance, Player, Done }

    public sealed class BjHand
    {
        public List<int> Cards = new List<int>();
        public long Bet;
        public bool Doubled, SplitAces, Finished;
        public long Payout;
        public string Result = "";
    }

    public sealed class Blackjack
    {
        public const int Decks = 6, MaxHands = 4;
        private const int ReshuffleBelow = Decks * 52 / 4;   // karta odcięcia: nowy but po zużyciu ~75%

        public List<int> Shoe = new List<int>();
        public List<int> Dealer = new List<int>();
        public List<BjHand> Hands = new List<BjHand>();
        public BjPhase Phase = BjPhase.Idle;
        public int Active, Round, LuckyDraws;
        public long Insurance, InsurancePayout, LastBet;
        public bool InsuranceDecided, HoleRevealed, Settled;

        /// <summary>Bonus szczęścia w procentach (0 = Realism) i log zdarzeń szczęścia; ustawia BlackjackTable.</summary>
        public int BonusPercent;
        public Action<string> Log;
        public Random Rng = NJRandom.Rng;

        // ── Karty: 0..51, kolor = c / 13 (S, H, D, C), figura = c % 13 (A, 2..10, J, Q, K) ──
        public static int Suit(int c) => c / 13;
        public static int Rank(int c) => c % 13;
        public static int Value(int c) => Math.Min(10, Rank(c) + 1);
        public static bool IsTen(int c) => Value(c) == 10;
        public static bool IsAce(int c) => Rank(c) == 0;
        public static string Name(int c) => "A23456789TJQK"[Rank(c)].ToString() + "SHDC"[Suit(c)];

        /// <summary>Najlepsza suma ręki; soft = as liczony jako 11.</summary>
        public static int Total(IList<int> cards, out bool soft)
        {
            int sum = 0; bool ace = false;
            foreach (var c in cards) { sum += Value(c); if (IsAce(c)) ace = true; }
            soft = ace && sum + 10 <= 21;
            return soft ? sum + 10 : sum;
        }

        public static int Total(IList<int> cards) => Total(cards, out _);

        public bool IsNatural(BjHand h) => Hands.Count == 1 && h.Cards.Count == 2 && Total(h.Cards) == 21;
        public bool DealerNatural => Dealer.Count == 2 && Total(Dealer) == 21;
        public BjHand Current => Phase == BjPhase.Player && Active < Hands.Count ? Hands[Active] : null;
        public long TotalBet => Hands.Sum(h => h.Bet) + Insurance;
        public long TotalPayout => Hands.Sum(h => h.Payout) + InsurancePayout;

        // ── Ruchy gracza (stawki sprawdza i pobiera BlackjackTable przed wywołaniem) ──
        public void NewRound(long bet)
        {
            if (Shoe.Count < ReshuffleBelow) NewShoe();
            Round++;
            LastBet = bet;
            Dealer.Clear(); Hands.Clear();
            Insurance = InsurancePayout = 0;
            InsuranceDecided = HoleRevealed = Settled = false;
            LuckyDraws = 0;
            Active = 0;
            var h = new BjHand { Bet = bet };
            Hands.Add(h);
            // Kolejność jak przy stole: gracz, dealer (odkryta), gracz, dealer (zakryta). Pierwsze karty gracza: dobre = as i dziesiątki.
            h.Cards.Add(Draw(c => IsAce(c) || IsTen(c), "player first"));
            Dealer.Add(Draw(null, "dealer"));
            h.Cards.Add(Draw(c => IsAce(c) || IsTen(c), "player first"));
            Dealer.Add(Draw(null, "dealer"));
            Log?.Invoke($"[NJ:BJ] round {Round}: bet {bet}, player {Name(h.Cards[0])} {Name(h.Cards[1])}, dealer up {Name(Dealer[0])}, shoe {Shoe.Count}");

            if (IsAce(Dealer[0])) { Phase = BjPhase.Insurance; return; }
            AfterInsurance();
        }

        public bool CanInsure => Phase == BjPhase.Insurance && Hands[0].Bet / 2 > 0;

        public void DecideInsurance(bool take)
        {
            if (Phase != BjPhase.Insurance) return;
            InsuranceDecided = true;
            if (take && Hands[0].Bet / 2 > 0) Insurance = Hands[0].Bet / 2;
            AfterInsurance();
        }

        // Podgląd: dealer z asem albo dziesiątką sprawdza blackjacka od razu (karta zakryta zostaje zakryta, gdy go nie ma).
        private void AfterInsurance()
        {
            var h = Hands[0];
            bool peek = IsAce(Dealer[0]) || IsTen(Dealer[0]);
            if (peek && DealerNatural) { Phase = BjPhase.Player; FinishRound(); return; }
            if (Insurance > 0) Log?.Invoke($"[NJ:BJ] insurance {Insurance} lost (no dealer blackjack)");
            if (IsNatural(h)) { h.Finished = true; Phase = BjPhase.Player; FinishRound(); return; }
            Phase = BjPhase.Player;
            Active = 0;
        }

        public bool CanHit => Current != null && !Current.SplitAces;
        public bool CanDouble => Current != null && Current.Cards.Count == 2 && !Current.SplitAces;
        public bool CanSplit => Current != null && Current.Cards.Count == 2 && Hands.Count < MaxHands && Value(Current.Cards[0]) == Value(Current.Cards[1]) && !Current.SplitAces;

        public void Hit()
        {
            var h = Current;
            if (h == null || !CanHit) return;
            h.Cards.Add(DrawForPlayer(h, "player hit"));
            int t = Total(h.Cards);
            if (t >= 21) { h.Finished = true; NextHand(); }
        }

        public void Stand()
        {
            var h = Current;
            if (h == null) return;
            h.Finished = true;
            NextHand();
        }

        public void Double()
        {
            var h = Current;
            if (h == null || !CanDouble) return;
            h.Bet *= 2;
            h.Doubled = true;
            h.Cards.Add(DrawForPlayer(h, "player double"));
            h.Finished = true;
            NextHand();
        }

        /// <summary>Split: druga karta przechodzi do nowej ręki obok (ta sama stawka), obie ręce dostają po karcie. Asy: po jednej karcie i koniec.</summary>
        public void Split()
        {
            var h = Current;
            if (h == null || !CanSplit) return;
            bool aces = IsAce(h.Cards[0]);
            var n = new BjHand { Bet = h.Bet, SplitAces = aces };
            n.Cards.Add(h.Cards[1]);
            h.Cards.RemoveAt(1);
            h.SplitAces = aces;
            Hands.Insert(Active + 1, n);
            h.Cards.Add(DrawForPlayer(h, "player split"));
            n.Cards.Add(DrawForPlayer(n, "player split"));
            Log?.Invoke($"[NJ:BJ] split into {Hands.Count} hands{(aces ? " (aces, one card each)" : "")}");
            if (aces) { h.Finished = true; n.Finished = true; NextHand(); return; }
            if (Total(h.Cards) == 21) { h.Finished = true; NextHand(); }
        }

        private void NextHand()
        {
            while (Active < Hands.Count && Hands[Active].Finished) Active++;
            if (Active < Hands.Count)
            {
                var h = Hands[Active];
                if (Total(h.Cards) == 21 || h.SplitAces) { h.Finished = true; NextHand(); }
                return;
            }
            FinishRound();
        }

        // ── Dealer i rozliczenie ─────────────────────────────────────────────
        private void FinishRound()
        {
            HoleRevealed = true;
            bool anyLive = Hands.Any(h => Total(h.Cards) <= 21 && !IsNatural(h));
            if (anyLive && !DealerNatural)
            {
                int best = Hands.Where(h => Total(h.Cards) <= 21).Select(h => Total(h.Cards)).DefaultIfEmpty(0).Max();
                while (Total(Dealer) < 17)
                {
                    // Dobre dla gracza: karta, po której dealer przebija albo staje poniżej najlepszej ręki gracza.
                    Dealer.Add(Draw(c => { var tmp = new List<int>(Dealer) { c }; int t = Total(tmp); return t > 21 || (t >= 17 && t < best); }, "dealer draw"));
                }
            }
            int d = Total(Dealer);
            bool dBust = d > 21;
            foreach (var h in Hands)
            {
                int t = Total(h.Cards);
                if (t > 21) { h.Result = "BUST"; h.Payout = 0; }
                else if (IsNatural(h) && !DealerNatural) { h.Result = "BLACKJACK"; h.Payout = h.Bet + (h.Bet * 3 + 1) / 2; }
                else if (DealerNatural && !IsNatural(h)) { h.Result = "LOSE"; h.Payout = 0; }
                else if (IsNatural(h) && DealerNatural) { h.Result = "PUSH"; h.Payout = h.Bet; }
                else if (dBust || t > d) { h.Result = "WIN"; h.Payout = h.Bet * 2; }
                else if (t == d) { h.Result = "PUSH"; h.Payout = h.Bet; }
                else { h.Result = "LOSE"; h.Payout = 0; }
                h.Finished = true;
            }
            InsurancePayout = Insurance > 0 && DealerNatural ? Insurance * 3 : 0;
            Phase = BjPhase.Done;
            Log?.Invoke($"[NJ:BJ] round {Round} done: dealer {string.Join(" ", Dealer.Select(Name))} ({d}), hands {string.Join(", ", Hands.Select(h => $"{string.Join(" ", h.Cards.Select(Name))}={Total(h.Cards)} {h.Result} bet {h.Bet} pays {h.Payout}"))}, insurance pays {InsurancePayout}");
        }

        // ── But i losowanie ze szczęściem ────────────────────────────────────
        private void NewShoe()
        {
            Shoe.Clear();
            for (int d = 0; d < Decks; d++) for (int c = 0; c < 52; c++) Shoe.Add(c);
            NJRandom.Shuffle(Shoe, Rng);
            Log?.Invoke($"[NJ:BJ] new shoe of {Decks} decks (seed {NJRandom.Seed})");
        }

        // Karta gracza: dobra, gdy nie przebija ręki; przy sumie twardej 11 i mniej: dziesiątki i asy (economy.md 3).
        private int DrawForPlayer(BjHand h, string what)
        {
            bool low = Total(h.Cards) <= 11;
            return Draw(c => low ? IsTen(c) || IsAce(c) : Total(new List<int>(h.Cards) { c }) <= 21, what);
        }

        private int Draw(Func<int, bool> good, string what)
        {
            if (Shoe.Count == 0) NewShoe();
            int i = NJRandom.PickWeighted(Shoe.Count, good == null ? null : (Func<int, bool>)(k => good(Shoe[k])), good == null ? 0 : BonusPercent, Rng, out bool lucky);
            int c = Shoe[i];
            Shoe.RemoveAt(i);
            if (lucky) { LuckyDraws++; Log?.Invoke($"[NJ:LUCK] bj {what}: {Name(c)} (bonus {BonusPercent}%)"); }
            return c;
        }

        // ── Zapis (jedna linia, InvariantCulture; nieznane pola pomijane) ─────
        public string Serialize()
        {
            var ic = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("v1|").Append(Phase).Append('|').Append(Active.ToString(ic)).Append('|').Append(Round.ToString(ic)).Append('|')
              .Append(Insurance.ToString(ic)).Append('|').Append(InsurancePayout.ToString(ic)).Append('|').Append(InsuranceDecided ? 1 : 0).Append('|')
              .Append(HoleRevealed ? 1 : 0).Append('|').Append(Settled ? 1 : 0).Append('|').Append(LuckyDraws.ToString(ic)).Append('|').Append(LastBet.ToString(ic)).Append('|')
              .Append(Cards(Dealer)).Append('|');
            sb.Append(string.Join("/", Hands.Select(h => string.Join(":", h.Bet.ToString(ic), (h.Doubled ? 1 : 0).ToString(ic), (h.SplitAces ? 1 : 0).ToString(ic), (h.Finished ? 1 : 0).ToString(ic), h.Payout.ToString(ic), h.Result, Cards(h.Cards)))));
            return sb.ToString();
        }

        public string SerializeShoe() => Cards(Shoe);

        public static Blackjack Deserialize(string state, string shoe)
        {
            var g = new Blackjack();
            g.Shoe = ParseCards(shoe);
            if (string.IsNullOrEmpty(state)) return g;
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var p = state.Split('|');
                if (p.Length < 13 || p[0] != "v1") return g;
                g.Phase = Enum.TryParse(p[1], out BjPhase ph) ? ph : BjPhase.Idle;
                g.Active = int.Parse(p[2], ic); g.Round = int.Parse(p[3], ic);
                g.Insurance = long.Parse(p[4], ic); g.InsurancePayout = long.Parse(p[5], ic);
                g.InsuranceDecided = p[6] == "1"; g.HoleRevealed = p[7] == "1"; g.Settled = p[8] == "1";
                g.LuckyDraws = int.Parse(p[9], ic); g.LastBet = long.Parse(p[10], ic);
                g.Dealer = ParseCards(p[11]);
                foreach (var hs in p[12].Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = hs.Split(':');
                    if (f.Length < 7) continue;
                    g.Hands.Add(new BjHand { Bet = long.Parse(f[0], ic), Doubled = f[1] == "1", SplitAces = f[2] == "1", Finished = f[3] == "1", Payout = long.Parse(f[4], ic), Result = f[5], Cards = ParseCards(f[6]) });
                }
                if (g.Hands.Count == 0 && g.Phase != BjPhase.Idle) g.Phase = BjPhase.Idle;
            }
            catch { return new Blackjack { Shoe = ParseCards(shoe) }; }
            return g;
        }

        private static string Cards(IEnumerable<int> cards) => string.Join(",", cards.Select(c => c.ToString(CultureInfo.InvariantCulture)));

        private static List<int> ParseCards(string s)
        {
            var list = new List<int>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (var t in s.Split(','))
                if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) && c >= 0 && c < 52) list.Add(c);
            return list;
        }
    }
}
