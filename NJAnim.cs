using System;
using System.Collections.Generic;
using CMS2026UITKFramework;

namespace NitroJackpot
{
    /// <summary>
    /// Animacje elementów strony (R2). Przeglądarka BlastCoreOS nie daje ticku stronom: Build buduje warstwę raz, a Refresh/nawigacja czyści ją
    /// (VisualElement.Clear) i buduje od nowa. Dlatego animacje tyka mod w OnUpdate, a animacja kończy się sama, gdy jej element wypadł z panelu
    /// (właściwość panel == null po Clear). Animacja tylko pokazuje stan, który jest już zapisany (zasada 4).
    /// </summary>
    internal static class NJAnim
    {
        private sealed class Item { public object Ve; public float T; public float Duration; public float Delay; public Action<float> Apply; public bool Loop; }

        private static readonly List<Item> _items = new List<Item>();
        private static System.Reflection.PropertyInfo _panelProp;

        /// <summary>Animacja elementu: apply(t) co klatkę, t od 0 do 1 w duration sekund (po delay sekund stoi na 0); loop = od nowa w kółko (t rośnie bez końca, apply sam robi cykl).</summary>
        public static void Add(object ve, float duration, Action<float> apply, bool loop = false, float delay = 0f)
        {
            if (ve == null || apply == null) return;
            _items.Add(new Item { Ve = ve, Duration = Math.Max(0.01f, duration), Apply = apply, Loop = loop, Delay = delay });
            try { apply(0f); } catch { }
        }

        public static void Clear() => _items.Clear();

        public static void Tick(float dt)
        {
            if (_items.Count == 0) return;
            _panelProp ??= UIRuntime.VisualElementType?.GetProperty("panel");
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var it = _items[i];
                bool alive;
                try { alive = _panelProp == null || _panelProp.GetValue(it.Ve) != null; } catch { alive = false; }
                if (!alive) { _items.RemoveAt(i); continue; }
                if (it.Delay > 0f) { it.Delay -= dt; continue; }
                it.T += dt;
                float t = it.Loop ? it.T / it.Duration : Math.Min(1f, it.T / it.Duration);
                try { it.Apply(t); }
                catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ] animation failed and stopped: {ex.Message}"); _items.RemoveAt(i); continue; }
                if (!it.Loop && t >= 1f) _items.RemoveAt(i);
            }
        }

        /// <summary>Licznik, który "rośnie" od from do to (saldo po kupnie, wygrana). Wolny start, miękkie hamowanie.</summary>
        public static void Count(UILabelHandle label, long from, long to, float duration, Func<long, string> format)
        {
            if (label == null || from == to) return;
            var ve = UIRuntime.WrapVE(label.GetRawPtr());
            Add(ve, duration, t =>
            {
                float e = 1f - (1f - t) * (1f - t) * (1f - t);
                label.SetText(format(from + (long)Math.Round((to - from) * (double)e)));
            });
        }

        /// <summary>Pulsowanie przezroczystości (blask, neon): od min do max i z powrotem co period sekund.</summary>
        public static void Pulse(object ve, float period, float min, float max)
        {
            if (ve == null) return;
            var style = UIRuntime.GetStyle(ve);
            Add(ve, period, t => S.Opacity(style, min + (max - min) * (0.5f - 0.5f * (float)Math.Cos(t * Math.PI * 2.0))), true);
        }
    }
}
