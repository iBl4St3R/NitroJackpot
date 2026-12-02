// PokerEval.cs
// Ocena rąk Texas Hold'em bez Unity (games.md 4.7): najlepsza piątka z 7 kart, wynik jako liczba (większa = lepsza), nazwa układu dla gracza
// ("Full House, Kings full of Sevens") i szansa na wygraną (equity): dokładnie, gdy zostały 0-2 karty wspólne, Monte Carlo przy preflopie.
// Karty jak w Blackjack: 0..51, kolor = c / 13, figura = c % 13 (0 = as). Wartość pokerowa: 2..14 (as = 14).

using System;
using System.Collections.Generic;
using System.Linq;

namespace NitroJackpot
{
    public static class PokerEval
    {
        public static int Val(int c) { int r = c % 13; return r == 0 ? 14 : r + 1; }
        public static int Suit(int c) => c / 13;

        private static readonly string[] Names = { "", "", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Jack", "Queen", "King", "Ace" };
        private static readonly string[] Plural = { "", "", "Twos", "Threes", "Fours", "Fives", "Sixes", "Sevens", "Eights", "Nines", "Tens", "Jacks", "Queens", "Kings", "Aces" };

        /// <summary>Wynik 5 kart: kategoria (0 wysoka karta .. 8 poker) w bitach 20+, potem 5 wartości po 4 bity (najważniejsza pierwsza).</summary>
        public static int Eval5(int c0, int c1, int c2, int c3, int c4)
        {
            var v = new[] { Val(c0), Val(c1), Val(c2), Val(c3), Val(c4) };
            bool flush = Suit(c0) == Suit(c1) && Suit(c1) == Suit(c2) && Suit(c2) == Suit(c3) && Suit(c3) == Suit(c4);
            // Sortowanie malejąco po (liczba wystąpień, wartość).
            var cnt = new int[15];
            for (int i = 0; i < 5; i++) cnt[v[i]]++;
            var order = new int[5];
            for (int i = 0; i < 5; i++) order[i] = v[i];
            Array.Sort(order, (a, b) => cnt[b] != cnt[a] ? cnt[b].CompareTo(cnt[a]) : b.CompareTo(a));
            bool distinct = cnt[order[0]] == 1;
            int high = order[0];
            bool straight = false;
            if (distinct)
            {
                if (order[0] - order[4] == 4) straight = true;
                else if (order[0] == 14 && order[1] == 5 && order[4] == 2) { straight = true; high = 5; }
            }
            int cat;
            if (straight && flush) cat = 8;
            else if (cnt[order[0]] == 4) cat = 7;
            else if (cnt[order[0]] == 3 && cnt[order[3]] == 2) cat = 6;
            else if (flush) cat = 5;
            else if (straight) cat = 4;
            else if (cnt[order[0]] == 3) cat = 3;
            else if (cnt[order[0]] == 2 && cnt[order[2]] == 2) cat = 2;
            else if (cnt[order[0]] == 2) cat = 1;
            else cat = 0;
            if (straight) return (cat << 20) | (high << 16);
            return (cat << 20) | (order[0] << 16) | (order[1] << 12) | (order[2] << 8) | (order[3] << 4) | order[4];
        }

        /// <summary>Najlepszy wynik z 5-7 kart i indeksy kart tej piątki (do podświetlenia na stole).</summary>
        public static int Best(IList<int> cards, out int[] best)
        {
            int n = cards.Count, top = -1;
            best = new int[5];
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                    for (int c = b + 1; c < n; c++)
                        for (int d = c + 1; d < n; d++)
                            for (int e = d + 1; e < n; e++)
                            {
                                int s = Eval5(cards[a], cards[b], cards[c], cards[d], cards[e]);
                                if (s > top) { top = s; best[0] = cards[a]; best[1] = cards[b]; best[2] = cards[c]; best[3] = cards[d]; best[4] = cards[e]; }
                            }
            return top;
        }

        public static int Best(IList<int> cards) => Best(cards, out _);

        public static int Category(int score) => score >> 20;

        /// <summary>Nazwa układu po angielsku, bez myślników (zasada tekstów dla gracza).</summary>
        public static string Describe(int score)
        {
            // Wartości w kolejności (liczba wystąpień, wartość): full = [t,t,t,p,p], dwie pary = [p,p,q,q,k].
            int cat = score >> 20, a = (score >> 16) & 15, b = cat == 6 ? (score >> 4) & 15 : (score >> 8) & 15;
            switch (cat)
            {
                case 8: return a == 14 ? "Royal Flush" : $"Straight Flush, {Names[a]} high";
                case 7: return $"Four of a Kind, {Plural[a]}";
                case 6: return $"Full House, {Plural[a]} full of {Plural[b]}";
                case 5: return $"Flush, {Names[a]} high";
                case 4: return $"Straight, {Names[a]} high";
                case 3: return $"Three of a Kind, {Plural[a]}";
                case 2: return $"Two Pair, {Plural[a]} and {Plural[b]}";
                case 1: return $"Pair of {Plural[a]}";
                default: return $"High Card, {Names[a]}";
            }
        }

        /// <summary>
        /// Szansa na wygraną (remis liczony częściowo) każdej znanej ręki przy danych kartach wspólnych. Brakujące karty: dokładnie przy 0-2,
        /// inaczej Monte Carlo (sims losowań).
        /// </summary>
        public static double[] Equity(IList<int[]> hands, IList<int> board, int sims, Random rng)
        {
            var used = new HashSet<int>(board);
            foreach (var h in hands) { used.Add(h[0]); used.Add(h[1]); }
            var deck = Enumerable.Range(0, 52).Where(c => !used.Contains(c)).ToList();
            int need = 5 - board.Count;
            var win = new double[hands.Count];
            int runs = 0;
            var full = new List<int>(board);
            void Score()
            {
                var s = new int[hands.Count];
                int best = -1;
                for (int i = 0; i < hands.Count; i++) { var seven = new List<int>(full) { hands[i][0], hands[i][1] }; s[i] = Best(seven); best = Math.Max(best, s[i]); }
                int ties = s.Count(x => x == best);
                for (int i = 0; i < hands.Count; i++) if (s[i] == best) win[i] += 1.0 / ties;
                runs++;
            }
            if (need == 0) Score();
            else if (need == 1) foreach (var c in deck) { full.Add(c); Score(); full.RemoveAt(full.Count - 1); }
            else if (need == 2)
            {
                for (int i = 0; i < deck.Count; i++)
                    for (int j = i + 1; j < deck.Count; j++) { full.Add(deck[i]); full.Add(deck[j]); Score(); full.RemoveRange(full.Count - 2, 2); }
            }
            else
            {
                for (int k = 0; k < sims; k++)
                {
                    for (int i = 0; i < need; i++) { int j = i + rng.Next(deck.Count - i); (deck[i], deck[j]) = (deck[j], deck[i]); full.Add(deck[i]); }
                    Score();
                    full.RemoveRange(full.Count - need, need);
                }
            }
            for (int i = 0; i < win.Length; i++) win[i] /= Math.Max(1, runs);
            return win;
        }

        /// <summary>Szansa ręki hole przeciwko opp losowym rękom (bot nie zna kart rywali), Monte Carlo.</summary>
        public static double EquityVsRandom(int[] hole, IList<int> board, int opp, int sims, Random rng)
        {
            var used = new HashSet<int>(board) { hole[0], hole[1] };
            var deck = Enumerable.Range(0, 52).Where(c => !used.Contains(c)).ToList();
            int need = 5 - board.Count;
            double win = 0;
            var full = new List<int>(7);
            for (int k = 0; k < sims; k++)
            {
                int draw = need + 2 * opp;
                for (int i = 0; i < draw; i++) { int j = i + rng.Next(deck.Count - i); (deck[i], deck[j]) = (deck[j], deck[i]); }
                full.Clear(); full.AddRange(board);
                for (int i = 0; i < need; i++) full.Add(deck[i]);
                full.Add(hole[0]); full.Add(hole[1]);
                int me = Best(full);
                full.RemoveRange(full.Count - 2, 2);
                int better = 0, same = 0;
                for (int o = 0; o < opp; o++)
                {
                    full.Add(deck[need + 2 * o]); full.Add(deck[need + 2 * o + 1]);
                    int s = Best(full);
                    full.RemoveRange(full.Count - 2, 2);
                    if (s > me) { better++; break; }
                    if (s == me) same++;
                }
                if (better == 0) win += 1.0 / (same + 1);
            }
            return win / Math.Max(1, sims);
        }
    }
}
