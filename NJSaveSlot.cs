using System;
using System.Collections.Generic;
using System.IO;

namespace NitroJackpot
{
    /// <summary>
    /// Folder kasyna w kopii roboczej zapisu gry BlastCoreOS (DataRoot/NitroJackpot/, kontrakt modules.md, wzór OXLSaveSlot).
    /// Zapis gry kopiuje go do Saved, wyjście bez zapisu porzuca razem z bankiem: żetony nie rozjadą się z pieniędzmi.
    /// Dopóki slot nieznany, kasyno nie czyta i nie pisze (inaczej trafiłoby do poprzedniego zapisu).
    /// </summary>
    public static class NJSaveSlot
    {
        public static bool Ready { get; private set; }
        public static int Slot { get; private set; } = -1;
        private static string _dir;

        public static void Reset() { Ready = false; Slot = -1; }

        /// <summary>Co klatkę w garażu, póki slot nieznany. True raz, gdy BlastCoreOS przygotował kopię roboczą zapisu: wtedy wczytać dane.</summary>
        public static bool TryActivate()
        {
            if (Ready) return false;
            try
            {
                if (!BlastCoreOS.BlastCoreProfileStorage.IsReady) return false;
                _dir = Path.Combine(BlastCoreOS.BlastCoreProfileStorage.DataRoot, "NitroJackpot");
                Directory.CreateDirectory(_dir);
                Slot = BlastCoreOS.BlastCoreProfileStorage.Slot;
                Ready = true;
                NitroJackpotPlugin.Log.Msg($"[NJ:SAVE] casino data of game save slot {Slot}: {_dir}");
                return true;
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:SAVE] save slot folder failed: {ex.Message}"); return false; }
        }

        /// <summary>Plik "klucz=wartość" (linia na wpis). Brak pliku albo slotu = pusty słownik; złe linie pomijane.</summary>
        public static Dictionary<string, string> ReadKeyValues(string file)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!Ready) return d;
            string path = Path.Combine(_dir, file);
            try
            {
                if (!File.Exists(path)) return d;
                foreach (var line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0 || line.StartsWith("#")) continue;
                    d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:SAVE] read {file} failed: {ex.Message}"); }
            return d;
        }

        /// <summary>Zapis przez plik tymczasowy i podmianę: przerwany zapis nie zostawia połowy pliku. False = nie zapisano (log).</summary>
        public static bool WriteKeyValues(string file, IEnumerable<KeyValuePair<string, string>> values)
        {
            if (!Ready) return false;
            string path = Path.Combine(_dir, file), tmp = path + ".tmp";
            try
            {
                var lines = new List<string>();
                foreach (var kv in values) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(tmp, lines);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                return true;
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Error($"[NJ:SAVE] write {file} failed: {ex.Message}"); return false; }
        }
    }
}
