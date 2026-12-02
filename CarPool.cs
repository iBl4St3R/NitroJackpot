// CarPool.cs
// Auto tygodnia do jackpotu slotów (economy.md 4.2): 3 najdroższe auta gry z BlastCoreGameDataAPI (tylko wersje z StockEngineAvailable,
// inne psują zapis gry), po jednej wersji na auto. Co tydzień gry (7 dni z BlastCoreGameTime) jackpotem jest kolejne z nich.
// Miniatura auta z gry (ThumbnailsProvider, jak OXL), w złotej ramce na bębnie i na stronie nagród.

using System;
using System.Collections.Generic;
using System.Linq;
using BlastCoreOS;
using UnityEngine;

namespace NitroJackpot
{
    public sealed class JackpotCar
    {
        public string CarId = "", Name = "";
        public int Version;
        public long Value;
    }

    public static class CarPool
    {
        public const int PoolSize = 3;

        private static List<JackpotCar> _pool = new List<JackpotCar>();
        private static int _dataVersion = -1;
        private static readonly Dictionary<string, Sprite> _thumbs = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Dzień gry liczony od początku kalendarza gry (TimeManager.GetCurrentTime). -1, gdy zegar gry niedostępny.</summary>
        public static int Today => BlastCoreGameTime.TryGetDateTime(out var now) ? (int)(now.Ticks / TimeSpan.TicksPerDay) : -1;

        public static IReadOnlyList<JackpotCar> Pool { get { Ensure(); return _pool; } }

        /// <summary>Auto jackpotu w tym tygodniu gry; null, gdy dane gry jeszcze niegotowe.</summary>
        public static JackpotCar Current
        {
            get
            {
                Ensure();
                if (_pool.Count == 0) return null;
                int day = Math.Max(0, Today);
                return _pool[(day / 7) % _pool.Count];
            }
        }

        /// <summary>Ile dni gry do zmiany auta tygodnia (1..7).</summary>
        public static int DaysToRotation => 7 - Math.Max(0, Today) % 7;

        public static JackpotCar Next
        {
            get
            {
                Ensure();
                if (_pool.Count < 2) return null;
                int day = Math.Max(0, Today);
                return _pool[(day / 7 + 1) % _pool.Count];
            }
        }

        private static void Ensure()
        {
            try
            {
                if (!BlastCoreGameDataAPI.IsReady || _dataVersion == BlastCoreGameDataAPI.DataVersion) return;
                _dataVersion = BlastCoreGameDataAPI.DataVersion;
                _pool = BlastCoreGameDataAPI.GetCars()
                    .Select(c => (car: c, best: c.Versions.Where(v => v.StockEngineAvailable && v.Value > 0).OrderByDescending(v => v.Value).FirstOrDefault()))
                    .Where(x => x.best != null)
                    .OrderByDescending(x => x.best.Value)
                    .Take(PoolSize)
                    .Select(x => new JackpotCar { CarId = x.car.Id, Version = x.best.Index, Value = x.best.Value, Name = CarName(x.car, x.best) })
                    .ToList();
                NitroJackpotPlugin.Log.Msg($"[NJ:SLOTS] car pool (data v{_dataVersion}): " + string.Join(", ", _pool.Select(p => $"{p.Name} [{p.CarId} cfg {p.Version}] {p.Value} CR")));
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:SLOTS] car pool failed: {ex.Message}"); }
        }

        private static string CarName(BlastCoreGameCar car, BlastCoreGameCarVersion v)
        {
            string name = string.IsNullOrWhiteSpace(car.Name) ? car.Id : car.Name.Trim();
            if (!string.IsNullOrWhiteSpace(car.Brand) && !name.StartsWith(car.Brand.Trim(), StringComparison.OrdinalIgnoreCase)) name = car.Brand.Trim() + " " + name;
            // ASCII w UI (zasada 9): nazwy z gry czasem mają znaki spoza ASCII.
            var ascii = new string(name.Where(ch => ch >= 32 && ch < 127).ToArray()).Trim();
            return ascii.Length > 0 ? ascii : car.Id;
        }

        /// <summary>Miniatura auta z gry (jak OXL MarketCatalog.GetThumbnail); null, gdy gra jej nie ma (wtedy sym_car_generic).</summary>
        public static Sprite Thumbnail(string carId, int version)
        {
            string key = carId + "#" + version;
            if (_thumbs.TryGetValue(key, out var s) && s != null) return s;
            try
            {
                var tp = Il2CppCMS.Core.GameInventory.Instance?.ThumbnailsProvider;
                if (tp == null) return null;
                var sp = tp.GetCarThumb(carId, version);
                s = sp != null && sp != tp.GetNoImageCar() ? sp : null;
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:IMG] car thumbnail {key}: {ex.Message}"); s = null; }
            if (s != null) _thumbs[key] = s;
            return s;
        }
    }
}
