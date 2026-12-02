// Roulette.cs
// Ruletka europejska bez Unity (games.md 3): jedno zero, 37 pól w kolejności koła, zakłady proste (35:1), tuziny i kolumny (2:1), równe szanse (1:1).
// Szczęście (economy.md 3): numer, na którym gracz coś wygrywa, ma wagę 1 + bonus x min(1, wypłata / cała stawka). Realism = zwykłe losowanie 1 z 37.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NitroJackpot
{
    public enum RouletteBetKind { Straight, Red, Black, Even, Odd, Low, High, Dozen, Column }

    public sealed class RouletteBet
    {
        public RouletteBetKind Kind;
        public int Arg;      // numer (Straight) albo 0..2 (Dozen, Column)
        public long Amount;
    }

    public static class Roulette
    {
        /// <summary>Kolejność pól na kole europejskim, zgodnie z ruchem wskazówek zegara od zera.</summary>
        public static readonly int[] WheelOrder = { 0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26 };

        private static readonly HashSet<int> Reds = new HashSet<int> { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

        public static bool IsRed(int n) => Reds.Contains(n);
        public static bool IsBlack(int n) => n != 0 && !Reds.Contains(n);

        /// <summary>Indeks pola na kole (do kąta animacji).</summary>
        public static int WheelIndex(int n) => Array.IndexOf(WheelOrder, n);

        public static bool Wins(RouletteBet b, int n)
        {
            switch (b.Kind)
            {
                case RouletteBetKind.Straight: return n == b.Arg;
                case RouletteBetKind.Red: return IsRed(n);
                case RouletteBetKind.Black: return IsBlack(n);
                case RouletteBetKind.Even: return n != 0 && n % 2 == 0;
                case RouletteBetKind.Odd: return n % 2 == 1;
                case RouletteBetKind.Low: return n >= 1 && n <= 18;
                case RouletteBetKind.High: return n >= 19;
                case RouletteBetKind.Dozen: return n != 0 && (n - 1) / 12 == b.Arg;
                case RouletteBetKind.Column: return n != 0 && (n - 1) % 3 == b.Arg;
            }
            return false;
        }

        /// <summary>Wypłata 35:1, 2:1 albo 1:1 (do niej wraca stawka).</summary>
        public static long Odds(RouletteBetKind k) => k == RouletteBetKind.Straight ? 35 : k == RouletteBetKind.Dozen || k == RouletteBetKind.Column ? 2 : 1;

        /// <summary>Ile wraca przy numerze n (stawki wygranych zakładów razem z wygraną).</summary>
        public static long Payout(IEnumerable<RouletteBet> bets, int n) => bets.Where(b => Wins(b, n)).Sum(b => b.Amount * (Odds(b.Kind) + 1));

        /// <summary>Losowanie numeru. lucky = bonus zmienił wynik na lepiej płacący niż ten sam rzut bez bonusu.</summary>
        public static int Spin(IList<RouletteBet> bets, int bonusPercent, Random rng, out bool lucky)
        {
            lucky = false;
            long total = bets.Sum(b => b.Amount);
            var w = new double[37];
            var good = new bool[37];
            double fairTotal = 37, total2 = 0;
            for (int n = 0; n < 37; n++)
            {
                long pay = Payout(bets, n);
                good[n] = pay > 0;
                w[n] = 1.0 + (pay > 0 && total > 0 ? bonusPercent / 100.0 * Math.Min(1.0, (double)pay / total) : 0);
                total2 += w[n];
            }
            double u = rng.NextDouble();
            int fair = Math.Min(36, (int)(u * fairTotal));
            if (bonusPercent <= 0) return fair;
            double target = u * total2, acc = 0;
            int pick = 36;
            for (int n = 0; n < 37; n++) { acc += w[n]; if (target < acc) { pick = n; break; } }
            lucky = Payout(bets, pick) > Payout(bets, fair);
            return pick;
        }

        // ── Zapis zakładów: "rodzaj:arg:kwota" rozdzielone przecinkami ──
        public static string Serialize(IEnumerable<RouletteBet> bets) => string.Join(",", bets.Select(b => $"{(int)b.Kind}:{b.Arg.ToString(CultureInfo.InvariantCulture)}:{b.Amount.ToString(CultureInfo.InvariantCulture)}"));

        public static List<RouletteBet> Parse(string s)
        {
            var list = new List<RouletteBet>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (var t in s.Split(','))
            {
                var f = t.Split(':');
                if (f.Length == 3 && int.TryParse(f[0], out int k) && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int a) && long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long m) && k >= 0 && k <= 8 && m > 0)
                    list.Add(new RouletteBet { Kind = (RouletteBetKind)k, Arg = a, Amount = m });
            }
            return list;
        }
    }
}
