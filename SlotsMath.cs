// SlotsMath.cs
// Matematyka "Nitro Reels" (games.md 2, economy.md 3 i 4) bez Unity: 3 bębny, 1 linia (środkowa), 9 symboli z wagami (auto ma wagę 0, losowane osobno), nitro jako wild.
// Wynik spinu to wybór jednej z 1000 kombinacji linii (10 wartości SlotSym na bęben) z prawdziwymi prawdopodobieństwami. Wygrana to żetony albo darmowe spiny
// (tabela użytkownika 2026-12-01). Szczęście mnoży wagę tylko kombinacji płacących żetony: przy darmowych spinach bonus +40% dawałby
// średnio prawie 1 darmowy spin na spin (niekończące się serie, wyliczenie 2026-12-01). Auto (jackpot) losowane osobno.

using System;
using System.Linq;

namespace NitroJackpot
{
    // Wheel na końcu: ostatni spin zapisuje symbole jako liczby, wstawienie przed Nitro przestawiłoby symbole w starych zapisach.
    public enum SlotSym { Bolt, Plug, Piston, Tire, Wrench, Turbo, Engine, Nitro, Car, Wheel }

    public sealed class SpinResult
    {
        public SlotSym[] Line = new SlotSym[3], Above = new SlotSym[3], Below = new SlotSym[3];
        public long Chips;
        public int FreeSpins;
        public bool Car, Lucky;
    }

    public static class SlotsMath
    {
        /// <summary>Liczba wartości SlotSym (długość tablic niżej, indeks = (int)SlotSym).</summary>
        public const int Symbols = 10;
        private const int Combos = Symbols * Symbols * Symbols;

        /// <summary>
        /// Waga symbolu na bębnie (Bolt..Nitro, Car, Wheel). Car 0: auto losowane osobno. Wheel 1.5 (decyzja użytkownika 2026-12-02: sloty oddawały za dużo,
        /// zwrot z autem 75k Realism 110%, +15% 126%, +40% 153%). Nowy symbol rozrzedza bębny: teraz 89% / 102% / 123%, trafienie ok. 20.5% (było 22%).
        /// </summary>
        public static readonly double[] Weights = { 4.0, 4.0, 3.5, 3.0, 2.5, 2.0, 1.8, 1.6, 0.0, 1.5 };

        /// <summary>3 takie same na linii: żetony (Tire..Nitro, tabela użytkownika 2026-12-01) albo darmowe spiny (Bolt, Plug, Piston, Wheel).</summary>
        public static readonly long[] ThreeKind = { 0, 0, 0, 100, 200, 500, 800, 1000, 0, 0 };

        /// <summary>
        /// Darmowe spiny za 3 takie same (Bolt 3, Plug 4, Piston 5, Wheel 2) i za jedno nitro (1). Zmniejszone 2026-12-01 (użytkownik: za dużo darmowych spinów;
        /// wcześniej 10/15/20 = 0.77 darmowego spinu na spin, teraz ok. 0.29). "2 nitro" nie istnieje osobno: nitro to wild, więc 2 nitro + symbol = 3 takie same.
        /// </summary>
        public static readonly int[] ThreeKindFree = { 3, 4, 5, 0, 0, 0, 0, 0, 0, 2 };
        public const int OneNitroFree = 1;

        /// <summary>Szansa na auto w jednym spinie (także darmowym): 1 na 1000 x (1 + bonus) (użytkownik 2026-12-01: "mniej więcej 1000 spinów to auto").</summary>
        public const double CarChancePerSpin = 1.0 / 1000.0;

        private static readonly double[] _prob = new double[Combos];
        private static readonly long[] _chips = new long[Combos];
        private static readonly int[] _free = new int[Combos];

        static SlotsMath()
        {
            double total = 0; foreach (var w in Weights) total += w;
            for (int i = 0; i < Combos; i++)
            {
                int a = i / (Symbols * Symbols), b = i / Symbols % Symbols, c = i % Symbols;
                _prob[i] = Weights[a] / total * (Weights[b] / total) * (Weights[c] / total);
                _chips[i] = LinePrize((SlotSym)a, (SlotSym)b, (SlotSym)c, out _free[i]);
            }
        }

        /// <summary>
        /// Wygrana linii: 3 nitro = 1000 żetonów; nitro zastępuje każdy symbol, więc reszta linii taka sama = 3 takie same tego symbolu
        /// (żetony albo darmowe spiny); w przeciwnym razie 1 nitro = 1 darmowy spin.
        /// </summary>
        public static long LinePrize(SlotSym a, SlotSym b, SlotSym c, out int freeSpins)
        {
            var line = new[] { a, b, c };
            int nitro = line.Count(s => s == SlotSym.Nitro);
            var others = line.Where(s => s != SlotSym.Nitro).Distinct().ToList();
            freeSpins = 0;
            if (nitro == 3) return ThreeKind[(int)SlotSym.Nitro];
            if (others.Count == 1 && others[0] != SlotSym.Car) { freeSpins = ThreeKindFree[(int)others[0]]; return ThreeKind[(int)others[0]]; }
            freeSpins = nitro == 1 ? OneNitroFree : 0;
            return 0;
        }

        /// <summary>Za co jest wygrana, dla gracza: "3 x TIRE (NITRO wild)", "2 x NITRO", "3 x CAR".</summary>
        public static string Describe(SlotSym a, SlotSym b, SlotSym c)
        {
            var line = new[] { a, b, c };
            if (line.Contains(SlotSym.Car)) return "3 x CAR";
            int nitro = line.Count(s => s == SlotSym.Nitro);
            var others = line.Where(s => s != SlotSym.Nitro).Distinct().ToList();
            if (nitro == 3) return "3 x NITRO";
            if (others.Count == 1) return $"3 x {others[0].ToString().ToUpperInvariant()}" + (nitro > 0 ? " (NITRO wild)" : "");
            return nitro == 2 ? "2 x NITRO" : nitro == 1 ? "1 x NITRO" : "";
        }

        /// <summary>Średnia wygrana w żetonach i średnia liczba darmowych spinów na spin (symulacja offline, games.md 2).</summary>
        public static (double chips, double free) Average(int bonusPercent)
        {
            double w = 1 + bonusPercent / 100.0, norm = 0, ch = 0, fr = 0;
            for (int i = 0; i < Combos; i++) { double p = _prob[i] * (_chips[i] > 0 ? w : 1); norm += p; ch += p * _chips[i]; fr += p * _free[i]; }
            return (ch / norm, fr / norm);
        }

        /// <summary>Szansa na auto w jednym spinie przy danym bonusie szczęścia.</summary>
        public static double CarChance(int bonusPercent) => CarChancePerSpin * (1 + bonusPercent / 100.0);

        /// <summary>Jeden spin. carChance = 0, gdy nie ma auta tygodnia. Wynik wylosowany w całości przed animacją (zasada 4).</summary>
        public static SpinResult Spin(double carChance, double carChanceFair, int bonusPercent, Random rng)
        {
            var r = new SpinResult();
            if (carChance > 0)
            {
                double u = rng.NextDouble();
                if (u < carChance)
                {
                    r.Car = true;
                    r.Lucky = u >= carChanceFair;
                    r.Line[0] = r.Line[1] = r.Line[2] = SlotSym.Car;
                    FillRows(r, rng);
                    return r;
                }
            }
            var good = new bool[Combos];
            for (int i = 0; i < Combos; i++) good[i] = _chips[i] > 0;
            int pick = NJRandom.PickWeighted(_prob, good, bonusPercent, rng, out bool lucky);
            r.Line[0] = (SlotSym)(pick / (Symbols * Symbols)); r.Line[1] = (SlotSym)(pick / Symbols % Symbols); r.Line[2] = (SlotSym)(pick % Symbols);
            r.Chips = _chips[pick];
            r.FreeSpins = _free[pick];
            r.Lucky = lucky;
            FillRows(r, rng);
            return r;
        }

        /// <summary>Losowy symbol bębna wg wag (rzędy nad i pod linią, pasek bębna w animacji). Czasem auto, żeby było go widać.</summary>
        public static SlotSym RandomSymbol(Random rng, bool allowCar)
        {
            if (allowCar && rng.NextDouble() < 0.04) return SlotSym.Car;
            double total = 0; foreach (var w in Weights) total += w;
            double t = rng.NextDouble() * total;
            for (int i = 0; i < Symbols; i++) { t -= Weights[i]; if (t < 0) return (SlotSym)i; }
            return SlotSym.Bolt;
        }

        private static void FillRows(SpinResult r, Random rng)
        {
            for (int i = 0; i < 3; i++) { r.Above[i] = RandomSymbol(rng, true); r.Below[i] = RandomSymbol(rng, true); }
        }
    }
}
