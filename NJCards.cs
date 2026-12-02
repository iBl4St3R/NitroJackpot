// NJCards.cs
// Karta jako kompozycja UI Toolkit (games.md 5): papier, wartość tekstem w rogach, kolor z maski suit_*.png barwionej na czerwono albo czarno,
// figury J/Q/K i as pik z obrazków. Font gry nie ma symboli kolorów, więc bez plików kolor to litera S/H/D/C. Ten sam komponent dla pokera.

using System;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    internal static class NJCards
    {
        public static readonly Color RedInk = NJUi.Hex("#E0213A");
        public static readonly Color BlackInk = NJUi.Hex("#1A1A22");
        private static readonly string[] Suits = { "spades", "hearts", "diamonds", "clubs" };
        private static readonly string[] Ranks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };

        /// <summary>Karta w (x, y) o rozmiarze w x h (proporcja ok. 5:7). faceDown = rewers. Zwraca element karty (do animacji).</summary>
        public static object Card(UIPanel panel, object parent, int card, float x, float y, float w, float h, bool faceDown)
        {
            float r = w * 0.08f;
            var root = NJUi.Box(parent, x, y, w, h, NJUi.Clear);
            S.Overflow(UIRuntime.GetStyle(root), "Visible");
            NJUi.Box(root, 3f, 5f, w, h, new Color(0f, 0f, 0f, 0.35f), r);

            if (faceDown)
            {
                var back = NJUi.Box(root, 0f, 0f, w, h, NJUi.Hex("#3B1260"), r, NJUi.Gold, 2f);
                if (NJUi.Picture(back, "cards/card_back.png", 0f, 0f, w, h, ScaleMode.StretchToFill, null, r) == null)
                    NJUi.Box(back, w * 0.12f, h * 0.09f, w * 0.76f, h * 0.82f, NJUi.Clear, r * 0.6f, NJUi.GoldDark, 2f);
                return root;
            }

            var face = NJUi.Box(root, 0f, 0f, w, h, NJUi.Hex("#FFF8EC"), r, new Color(0f, 0f, 0f, 0.25f), 1f);
            NJUi.Picture(face, "cards/card_face_paper.png", 0f, 0f, w, h, ScaleMode.StretchToFill, null, r);
            int suit = Blackjack.Suit(card), rank = Blackjack.Rank(card);
            Color ink = suit == 1 || suit == 2 ? RedInk : BlackInk;
            string rt = Ranks[rank];
            int fs = Math.Max(11, (int)(w * (rt.Length > 1 ? 0.2f : 0.23f)));

            // Rogi: wartość i mały kolor (lewy górny), wartość (prawy dolny).
            NJUi.Label(panel, face, rt, w * 0.06f, h * 0.02f, w * 0.34f, w * 0.26f, ink, fs, true, TextAnchor.MiddleLeft);
            Suit(panel, face, suit, w * 0.07f, h * 0.02f + w * 0.26f, w * 0.17f, ink);
            NJUi.Label(panel, face, rt, w * 0.6f, h - w * 0.3f, w * 0.34f, w * 0.26f, ink, fs, true, TextAnchor.MiddleRight);
            Suit(panel, face, suit, w * 0.76f, h - w * 0.3f - w * 0.19f, w * 0.17f, ink);

            // Środek: figury i as pik z obrazków, reszta duży znak koloru.
            string art = rank == 10 ? "cards/face_jack.png" : rank == 11 ? "cards/face_queen.png" : rank == 12 ? "cards/face_king.png" : rank == 0 && suit == 0 ? "cards/ace_spades_art.png" : null;
            if (art == null || NJUi.Picture(face, art, w * 0.2f, h * 0.17f, w * 0.6f, h * 0.66f, ScaleMode.ScaleToFit) == null)
            {
                float big = w * (rank == 0 ? 0.5f : 0.4f);
                Suit(panel, face, suit, (w - big) / 2f, (h - big) / 2f, big, ink);
                if (rank >= 10) NJUi.Label(panel, face, rt, 0f, (h - big) / 2f - w * 0.32f, w, w * 0.3f, ink, (int)(w * 0.24f), true, TextAnchor.MiddleCenter);
            }
            return root;
        }

        /// <summary>Znak koloru z maski (biały na przezroczystym) barwiony na ink; brak pliku = litera w kółku.</summary>
        private static void Suit(UIPanel panel, object parent, int suit, float x, float y, float size, Color ink)
        {
            if (NJUi.Picture(parent, $"cards/suit_{Suits[suit]}.png", x, y, size, size, ScaleMode.ScaleToFit, ink) != null) return;
            var c = NJUi.Box(parent, x, y, size, size, NJUi.Clear, size / 2f, ink, Math.Max(1f, size * 0.08f));
            NJUi.Label(panel, c, "SHDC"[suit].ToString(), 0f, 0f, size, size, ink, Math.Max(8, (int)(size * 0.6f)), true, TextAnchor.MiddleCenter);
        }
    }
}
