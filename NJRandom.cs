using System;

namespace NitroJackpot
{
    /// <summary>
    /// Wspólny generator losowań kasyna i wybór z wagami szczęścia (economy.md 3). Bez Unity, żeby logika gier dała się symulować offline.
    /// Przy bonusie 0 wagi są równe, więc wybór to zwykłe, uczciwe losowanie (CLAUDE.md zasada 7).
    /// </summary>
    public static class NJRandom
    {
        public static readonly int Seed = Environment.TickCount;
        public static readonly Random Rng = new Random(Seed);

        /// <summary>
        /// Wybiera indeks 0..n-1. Pozycje "dobre dla gracza" (good) mają wagę 1 + bonus%/100, pozostałe 1.
        /// To samo losowanie liczone też bez bonusu: lucky = bonus zmienił wynik ze złego na dobry (znaczek "Lucky!" i log).
        /// </summary>
        public static int PickWeighted(int n, Func<int, bool> good, int bonusPercent, Random rng, out bool lucky)
        {
            lucky = false;
            if (n <= 0) return -1;
            double u = rng.NextDouble();
            int fair = Math.Min(n - 1, (int)(u * n));
            if (bonusPercent <= 0 || good == null) return fair;

            double w = 1.0 + bonusPercent / 100.0, total = 0;
            var isGood = new bool[n];
            for (int i = 0; i < n; i++) { isGood[i] = good(i); total += isGood[i] ? w : 1.0; }
            double target = u * total, acc = 0;
            int pick = n - 1;
            for (int i = 0; i < n; i++)
            {
                acc += isGood[i] ? w : 1.0;
                if (target < acc) { pick = i; break; }
            }
            lucky = isGood[pick] && !isGood[fair];
            return pick;
        }

        /// <summary>
        /// Jak wyżej, ale pozycje mają własne prawdopodobieństwa (np. kombinacje bębnów). Dobre mają wagę x (1 + bonus%/100).
        /// lucky = bez bonusu ten sam rzut dałby wynik niedobry, z bonusem dobry.
        /// </summary>
        public static int PickWeighted(double[] weights, bool[] good, int bonusPercent, Random rng, out bool lucky)
        {
            lucky = false;
            int n = weights.Length;
            double mul = 1.0 + Math.Max(0, bonusPercent) / 100.0, fairTotal = 0, total = 0;
            for (int i = 0; i < n; i++) { fairTotal += weights[i]; total += weights[i] * (good[i] ? mul : 1.0); }
            double u = rng.NextDouble();
            int fair = Find(weights, good, 1.0, u * fairTotal), pick = bonusPercent > 0 ? Find(weights, good, mul, u * total) : fair;
            lucky = good[pick] && !good[fair];
            return pick;
        }

        private static int Find(double[] weights, bool[] good, double mul, double target)
        {
            double acc = 0;
            for (int i = 0; i < weights.Length; i++) { acc += weights[i] * (good[i] ? mul : 1.0); if (target < acc) return i; }
            return weights.Length - 1;
        }

        /// <summary>Tasowanie Fishera-Yatesa.</summary>
        public static void Shuffle<T>(System.Collections.Generic.IList<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
