// NJUi.cs
// Klocki UI strony kasyna: pudełka, teksty, przyciski z grafiką (9-slice), obrazki z Resources/Images, pole tekstowe, kolory (site.md 3).
// Wszystko absolutnie pozycjonowane w kontenerze przeglądarki BlastCoreOS. Teksty tylko ASCII (zasada 9).
// Każda grafika ma zapas rysowany kodem: brak pliku = kolor albo nic, strona działa dalej.

using System;
using System.Collections.Generic;
using System.Globalization;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    internal static class NJUi
    {
        // ── Kolory (site.md 3) ───────────────────────────────────────────────────
        public static readonly Color PageBg = Hex("#140A1F");
        public static readonly Color Panel = Hex("#24123A");
        public static readonly Color PanelLine = Hex("#3A1D5C");
        public static readonly Color FeltMid = Hex("#3B1260");
        public static readonly Color Gold = Hex("#F2C14E");
        public static readonly Color GoldDark = Hex("#C9962B");
        public static readonly Color Red = Hex("#E0213A");
        public static readonly Color RedDark = Hex("#9E1028");
        public static readonly Color Purple = Hex("#5B21B6");
        public static readonly Color Graphite = Hex("#2A2233");
        public static readonly Color Text = Hex("#FFF4E0");
        public static readonly Color TextDim = Hex("#B8A9C9");
        public static readonly Color Win = Hex("#4ADE80");
        public static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
        public static readonly Color Shade = new Color(0f, 0f, 0f, 0.55f);

        public enum ButtonKind { Gold, Red, Purple, Dark }

        // ── Liczby ───────────────────────────────────────────────────────────────
        /// <summary>Liczba z separatorem tysięcy po angielsku: 600,000.</summary>
        public static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>Kwota w CR w nawiasie, gdy włączone "Show CR value" (użytkownik 2026-12-01, domyślnie tak): " (48,200 CR)", inaczej "".</summary>
        public static string Cr(long chips) => NJSettings.ShowCr ? $" ({N(chips * NJWallet.ChipValue)} CR)" : "";

        /// <summary>Jak Cr, ze znakiem: " (+500 CR)", " (-500 CR)".</summary>
        public static string CrSigned(long chips) => NJSettings.ShowCr ? $" ({(chips > 0 ? "+" : chips < 0 ? "-" : "")}{N(Math.Abs(chips) * NJWallet.ChipValue)} CR)" : "";

        /// <summary>Sama kwota w CR do drugiej linii pod liczbą żetonów ("15,600 CR"); "" przy wyłączonym CR.</summary>
        public static string CrLine(long chips) => NJSettings.ShowCr ? $"{N(chips * NJWallet.ChipValue)} CR" : "";

        /// <summary>Liczba żetonów z pola tekstowego: cyfry, przecinki i spacje ("6,000", "6 000"); "k" mnoży x1000. 0 = nie liczba.</summary>
        public static long ParseChips(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            string t = s.Trim().ToLowerInvariant().Replace(",", "").Replace(" ", "").Replace("_", "");
            long mul = 1;
            if (t.EndsWith("k")) { mul = 1000; t = t.Substring(0, t.Length - 1); }
            if (!long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out long n)) return 0;
            return n > long.MaxValue / mul ? 0 : n * mul;
        }

        // ── Czcionki (jak OXL: pogrubiony Rubik z gry, zwykły LiberationSans) ─────
        private static Font _bold, _plain;
        private static bool _fontResolved;

        private static void ApplyFont(object style, bool bold)
        {
            if (!_fontResolved)
            {
                _fontResolved = true;
                try { _bold = UIRuntime.FindFont("Rubik-VariableFont_wght"); } catch { _bold = null; }
                try { _plain = UIRuntime.FindFont("LiberationSans"); } catch { _plain = null; }
            }
            var f = bold ? _bold : (_plain ?? _bold);
            if (f != null) S.Font(style, f); else S.Font(style);
        }

        // ── Podstawowe klocki ────────────────────────────────────────────────────
        public static object Box(object parent, float x, float y, float w, float h, Color bg, float radius = 0f, Color? border = null, float borderWidth = 0f)
        {
            var ve = UIRuntime.NewVE();
            var s = UIRuntime.GetStyle(ve);
            S.Position(s, "Absolute");
            S.Left(s, x); S.Top(s, y); S.Width(s, w); S.Height(s, h);
            S.BgColor(s, bg);
            if (radius > 0f) S.BorderRadius(s, radius);
            if (border.HasValue && borderWidth > 0f) { S.BorderColor(s, border.Value); S.BorderWidth(s, borderWidth); }
            S.Overflow(s, "Hidden");
            UIRuntime.AddChild(parent, ve);
            return ve;
        }

        public static UILabelHandle Label(UIPanel panel, object parent, string text, float x, float y, float w, float h, Color color, int size, bool bold = false, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false, bool shadow = false)
        {
            var lbl = panel.AddLabelToContainer(parent, text ?? "", x, y, w, h, color);
            lbl.SetFontSize(size);
            var s = UIRuntime.GetStyle(UIRuntime.WrapVE(lbl.GetRawPtr()));
            ApplyFont(s, bold);
            S.FontBold(s, bold);
            S.TextAlign(s, align);
            if (wrap) S.WhiteSpaceNormal(s);
            if (shadow) S.TextShadow(s, new Color(0f, 0f, 0f, 0.85f), 0f, 2f, 4f);
            return lbl;
        }

        /// <summary>Przybliżona liczba linii zawijanego tekstu (do liczenia wysokości strony).</summary>
        public static int Lines(string text, float w, int size)
        {
            if (string.IsNullOrEmpty(text)) return 1;
            int perLine = Math.Max(10, (int)(w / (size * 0.52f)));
            int lines = 0;
            foreach (var para in text.Split('\n')) lines += Math.Max(1, (para.Length + perLine - 1) / perLine);
            return lines;
        }

        /// <summary>
        /// Przycisk w stylu kasyna: grafika ui/button_*.png rozciągana 9-slice (końce pigułki bez zniekształceń), na niej przezroczysty przycisk z napisem.
        /// Hover rozjaśnia całą pigułkę. Brak grafiki = pigułka w kolorze. disabled = przygaszony, bez kliknięcia.
        /// </summary>
        public static void Button(UIPanel panel, BlastCoreWebPageContext ctx, object parent, string text, float x, float y, float w, float h, ButtonKind kind, int size, Action onClick, bool disabled = false)
        {
            float r = h / 2f;
            string file = kind switch { ButtonKind.Gold => "ui/button_gold.png", ButtonKind.Red => "ui/button_red.png", ButtonKind.Purple => "ui/button_purple.png", _ => "ui/button_dark.png" };
            Color fallback = kind switch { ButtonKind.Gold => GoldDark, ButtonKind.Red => Red, ButtonKind.Purple => Purple, _ => Graphite };
            Color ink = kind == ButtonKind.Gold ? Hex("#2A1400") : Text;

            var tex = Image(file);
            var skin = Box(parent, x, y, w, h, tex == null ? fallback : Clear, r, tex == null ? Gold : (Color?)null, tex == null ? 1f : 0f);
            if (tex != null) { UIRuntime.SetBackgroundImage(skin, tex); Slice(skin, tex.height / 2, tex.height / 2, 0, 0, h / tex.height); }
            if (disabled) S.Opacity(UIRuntime.GetStyle(skin), 0.4f);

            Action click = disabled || onClick == null ? null : BlastCoreSoundLibrary.WithClick(ctx.AudioSource, onClick);
            var ptr = panel.AddButtonToContainer(parent, text ?? "", x, y, w, h, Clear, click);
            var s = UIRuntime.GetStyle(UIRuntime.WrapVE(ptr));
            ApplyFont(s, true);
            S.FontSize(s, size);
            S.FontBold(s, true);
            S.Color(s, disabled ? new Color(ink.r, ink.g, ink.b, 0.5f) : ink);
            S.BorderWidth(s, 0f);
            S.BorderRadius(s, r);
            if (kind != ButtonKind.Gold) S.TextShadow(s, new Color(0f, 0f, 0f, 0.6f), 0f, 1f, 2f);
            if (!disabled) panel.WireHover(ptr, Clear, new Color(1f, 1f, 1f, 0.14f), new Color(0f, 0f, 0f, 0.18f));
        }

        /// <summary>Całe pudełko (kafel gry, karta ustawienia) jako przycisk: hover zmienia tło.</summary>
        public static void Clickable(UIPanel panel, BlastCoreWebPageContext ctx, object ve, Color normal, Color hover, Action onClick)
        {
            var ptr = UIRuntime.GetPtr(ve);
            panel.WireClick(ptr, BlastCoreSoundLibrary.WithClick(ctx.AudioSource, onClick));
            panel.WireHover(ptr, normal, hover, hover);
        }

        // ── Grafiki z Resources/Images (assets.md C) ─────────────────────────────
        private static readonly Dictionary<string, Texture2D> _images = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Folder grafik moda w folderze gry.</summary>
        public static string ImagesDir => System.IO.Path.Combine(Application.dataPath, "..", "Mods", "NitroJackpot", "Resources", "Images");

        /// <summary>PNG z Images/&lt;ścieżka&gt; (np. "lobby/hero_bg.png"), raz na sesję gry; brak też zapamiętany i zalogowany raz.</summary>
        public static Texture2D Image(string relPath)
        {
            if (_images.TryGetValue(relPath, out var cached)) return cached;
            Texture2D tex = null;
            string path = System.IO.Path.Combine(ImagesDir, relPath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            try
            {
                if (!System.IO.File.Exists(path)) NitroJackpotPlugin.Log.Warning($"[NJ:IMG] missing {relPath} (page uses a drawn fallback)");
                else
                {
                    byte[] bytes = System.IO.File.ReadAllBytes(path);
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    var il2 = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(bytes.Length);
                    for (int i = 0; i < bytes.Length; i++) il2[i] = bytes[i];
                    if (ImageConversion.LoadImage(t, il2))
                    {
                        t.wrapMode = TextureWrapMode.Clamp;
                        t.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        tex = t;
                    }
                    else NitroJackpotPlugin.Log.Warning($"[NJ:IMG] could not decode {relPath}");
                }
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:IMG] {relPath}: {ex.Message}"); }
            _images[relPath] = tex;
            return tex;
        }

        /// <summary>Grafika w pudełku: ScaleAndCrop = wypełnia (tła), ScaleToFit = cała widoczna (obiekty), StretchToFill = rozciągnięta. tint barwi białe maski. Null, gdy brak pliku.</summary>
        public static object Picture(object parent, string relPath, float x, float y, float w, float h, ScaleMode mode, Color? tint = null, float radius = 0f)
        {
            var tex = Image(relPath);
            if (tex == null) return null;
            var ve = Box(parent, x, y, w, h, Clear, radius);
            UIRuntime.SetBackgroundImage(ve, tex);
            var s = UIRuntime.GetStyle(ve);
            S.BgScaleMode(s, mode);
            if (tint.HasValue) S.BgTint(s, tint.Value);
            return ve;
        }

        /// <summary>
        /// Maska z obrazka "biel na czerni" (assets.md A, np. cabinet_lights, payline_glow): jasność staje się przezroczystością, kolor biały,
        /// więc S.BgTint barwi ją dowolnie. Obrazek z prawdziwą przezroczystością zostaje bez zmian. Liczona raz, najwyżej maxSize px szerokości.
        /// </summary>
        public static Texture2D Mask(string relPath, int maxSize = 512)
        {
            string key = relPath + "#mask";
            if (_images.TryGetValue(key, out var cached)) return cached;
            var src = Image(relPath);
            Texture2D result = src;
            try
            {
                if (src != null && src.GetPixel(2, 2).a > 0.9f)
                {
                    int w = Math.Min(maxSize, src.width), h = Math.Max(1, src.height * w / src.width);
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    var px = new Color[w * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            var c = src.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h);
                            float lum = Math.Max(c.r, Math.Max(c.g, c.b));
                            px[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01((lum - 0.06f) / 0.94f));
                        }
                    t.SetPixels(px);
                    t.Apply();
                    t.wrapMode = TextureWrapMode.Clamp;
                    t.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    result = t;
                    NitroJackpotPlugin.Log.Msg($"[NJ:IMG] {relPath} {src.width}x{src.height} turned into a mask {w}x{h}");
                }
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ:IMG] mask {relPath}: {ex.Message}"); }
            _images[key] = result;
            return result;
        }

        /// <summary>Maska (Mask) w pudełku, rozciągnięta i zabarwiona; null, gdy brak pliku.</summary>
        public static object MaskPicture(object parent, string relPath, float x, float y, float w, float h, Color tint)
        {
            var tex = Mask(relPath);
            if (tex == null) return null;
            var ve = Box(parent, x, y, w, h, Clear);
            UIRuntime.SetBackgroundImage(ve, tex);
            var s = UIRuntime.GetStyle(ve);
            S.BgScaleMode(s, ScaleMode.StretchToFill);
            S.BgTint(s, tint);
            return ve;
        }

        /// <summary>Sprite z gry (miniatura auta) wpisany w pudełko z zachowaniem proporcji. False, gdy sprite null.</summary>
        public static bool Sprite(object parent, Sprite sprite, float x, float y, float w, float h)
        {
            if (sprite == null) return false;
            float sw = sprite.rect.width, sh = sprite.rect.height;
            float scale = Math.Min(w / Math.Max(1f, sw), h / Math.Max(1f, sh));
            float dw = sw * scale, dh = sh * scale;
            var ve = Box(parent, x + (w - dw) / 2f, y + (h - dh) / 2f, dw, dh, Clear);
            UIRuntime.SetBackgroundSprite(ve, sprite);
            return true;
        }

        private static bool _sliceWarned;

        /// <summary>9-slice tła (unitySlice*, Unity 2022.2+): krawędzie w pikselach tekstury, scale = ile pikseli UI na piksel tekstury. Błąd = obraz po prostu rozciągnięty.</summary>
        private static void Slice(object ve, int left, int right, int top, int bottom, float scale)
        {
            try
            {
                var style = UIRuntime.GetStyle(ve);
                var istyle = UIRuntime.UEAsm.GetType("UnityEngine.UIElements.IStyle");
                void SetInt(string name, int v) { var p = istyle.GetProperty(name); p.SetValue(style, p.PropertyType.GetConstructor(new[] { typeof(int) }).Invoke(new object[] { v })); }
                SetInt("unitySliceLeft", left);
                SetInt("unitySliceRight", right);
                SetInt("unitySliceTop", top);
                SetInt("unitySliceBottom", bottom);
                var ps = istyle.GetProperty("unitySliceScale");
                ps?.SetValue(style, ps.PropertyType.GetConstructor(new[] { typeof(float) }).Invoke(new object[] { scale }));
            }
            catch (Exception ex)
            {
                if (_sliceWarned) return;
                _sliceWarned = true;
                NitroJackpotPlugin.Log.Warning($"[NJ:IMG] 9-slice not available, buttons are stretched: {ex.Message}");
            }
        }

        // ── Pole tekstowe (R9: wzór BlastCoreOS, FixTextInput obowiązkowo) ────────
        public static object TextField(object parent, float x, float y, float w, float h, string initial)
        {
            var tf = Activator.CreateInstance(UIRuntime.TextFieldType);
            var s = UIRuntime.GetStyle(tf);
            S.Position(s, "Absolute");
            S.Left(s, x); S.Top(s, y); S.Width(s, w); S.Height(s, h);
            S.BgColor(s, PageBg);
            S.BorderRadius(s, 8f);
            S.BorderWidth(s, 1f);
            S.BorderColor(s, GoldDark);
            S.Color(s, Text);
            ApplyFont(s, true);
            S.FontSize(s, 18);
            UIRuntime.AddChild(parent, tf);
            BlastCoreTheme.FixTextInput(tf, 12f);
            UIRuntime.TextFieldType.GetProperty("value")?.SetValue(tf, initial ?? "");
            return tf;
        }

        public static string FieldValue(object tf) => ((string)(UIRuntime.TextFieldType.GetProperty("value")?.GetValue(tf) ?? "")).Trim();

        /// <summary>Enter w polu tekstowym (wzór BlastCoreAutoFreaksUI.WireEnter). Błąd tylko w logu: zostaje przycisk.</summary>
        public static void OnEnter(object tf, Action onEnter)
        {
            try
            {
                var trickle = UIRuntime.UEAsm.GetType("UnityEngine.UIElements.TrickleDown");
                var reg = System.Linq.Enumerable.First(UIRuntime.VisualElementType.GetMethods(), m => m.Name == "RegisterCallback" && m.IsGenericMethod && m.GetParameters().Length == 2).MakeGenericMethod(typeof(UnityEngine.UIElements.KeyDownEvent));
                Action<UnityEngine.UIElements.KeyDownEvent> h = evt => { if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) onEnter(); };
                reg.Invoke(tf, new object[] { Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.UIElements.EventCallback<UnityEngine.UIElements.KeyDownEvent>>(h), Enum.Parse(trickle, "TrickleDown") });
            }
            catch (Exception ex) { NitroJackpotPlugin.Log.Warning($"[NJ] OnEnter failed: {ex.Message}"); }
        }

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
