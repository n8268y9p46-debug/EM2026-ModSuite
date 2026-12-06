using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Modern deep purple-indigo palette (base #10124A), dynamic accent colors,
    /// dithered radial-glow backdrop texture, SDF anti-aliased rounded sprites,
    /// half-pill button textures, chevrons, and UGUI builders.
    /// </summary>
    internal static class UiTheme
    {
        // Core Deep Royal Indigo palette (matching the sleek #10124A visual style)
        public static Color BgBase => ParseBaseColor();
        public static readonly Color BgBackdrop = new(0.038f, 0.043f, 0.140f, 0.90f);
        public static readonly Color BgCanvas = new(0.063f, 0.071f, 0.290f, 0.96f);        // #10124A
        public static readonly Color BgSidebar = new(0.045f, 0.052f, 0.215f, 0.95f);       // #0B0D37
        public static readonly Color BgPanel = new(0.086f, 0.096f, 0.325f, 0.93f);         // #161853
        public static readonly Color BgCard = new(0.114f, 0.126f, 0.392f, 0.92f);          // #1D2064
        public static readonly Color BgCardAlt = new(0.098f, 0.110f, 0.355f, 0.92f);       // #191C5B
        public static readonly Color BgInset = new(0.055f, 0.062f, 0.235f, 0.96f);         // #0E103C
        public static readonly Color BgHeaderBand = new(0.048f, 0.055f, 0.210f, 0.92f);    // #0C0E36
        public static readonly Color BorderSubtle = new(0.663f, 0.675f, 0.867f, 0.18f);    // #A9ACDD @ 18%
        public static readonly Color BorderStrong = new(0.663f, 0.675f, 0.867f, 0.32f);

        public static readonly Color AccentIndigo = new(0.410f, 0.435f, 0.890f, 1f);       // #696FE3
        public static readonly Color AccentCrimson = new(0.815f, 0.215f, 0.315f, 1f);      // #D03750
        public static readonly Color AccentCyan = new(0.240f, 0.740f, 0.900f, 1f);
        public static readonly Color WinGreen = new(0.185f, 0.815f, 0.485f, 1f);           // #2FD07C
        public static readonly Color WinPill = new(0.155f, 0.710f, 0.420f, 0.96f);
        public static readonly Color MidPill = new(0.360f, 0.395f, 0.580f, 0.95f);
        public static readonly Color LossRed = new(0.900f, 0.295f, 0.390f, 1f);
        public static readonly Color LossPill = new(0.825f, 0.245f, 0.345f, 0.96f);
        public static readonly Color Gold = new(0.965f, 0.735f, 0.235f, 1f);

        public static readonly Color TextPrimary = new(0.955f, 0.960f, 0.990f, 1f);        // #F4F5FC
        public static readonly Color TextSecondary = new(0.663f, 0.675f, 0.867f, 1f);      // #A9ACDD
        public static readonly Color TextMuted = new(0.480f, 0.495f, 0.695f, 1f);          // #7A7EB1

        private static TMP_FontAsset _cachedFont;
        private static Sprite _roundedBoxSprite;
        private static Sprite _roundedBorderSprite;
        private static Sprite _roundedPillSprite;
        private static Sprite _roundedPillBorderSprite;
        private static Sprite _mapOverlaySprite;
        private static Texture2D _pageBackdropTex;
        private static string _pageBackdropForHex;
        private static Texture2D _broadcastIconTex;
        private static Texture2D _sidebarGlowFadeTex;
        private static Texture2D _halfPillLeftTex;
        private static Texture2D _halfPillRightTex;
        private static Texture2D _chevronLeftTex;
        private static Texture2D _chevronRightTex;
        private static readonly Dictionary<string, Sprite> _customSpriteCache = new(StringComparer.OrdinalIgnoreCase);

        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string s = hex.Trim().TrimStart('#');
            if (s.Length == 6) s += "FF";
            if (s.Length != 8) return fallback;
            if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
                return fallback;
            return new Color(
                ((v >> 24) & 0xFF) / 255f,
                ((v >> 16) & 0xFF) / 255f,
                ((v >> 8) & 0xFF) / 255f,
                (v & 0xFF) / 255f);
        }

        private static Color ParseBaseColor()
        {
            string hex = MatchCenterConfig.UiThemeBaseHex?.Value ?? "10124A";
            return ParseHex(hex, new Color(16f / 255f, 18f / 255f, 74f / 255f, 1f));
        }

        /// <summary>
        /// Computes the primary UI accent color (Crimson default, Indigo, Custom, or Club-adaptive).
        /// </summary>
        public static Color GetPrimaryAccent()
        {
            string mode = MatchCenterConfig.UiThemeAccentMode?.Value ?? "Crimson";
            if (string.Equals(mode, "Indigo", StringComparison.OrdinalIgnoreCase))
                return AccentIndigo;
            if (string.Equals(mode, "Custom", StringComparison.OrdinalIgnoreCase))
                return ParseHex(MatchCenterConfig.UiThemeCustomAccentHex?.Value, AccentCrimson);

            if (string.Equals(mode, "AutoClub", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var team = GlobalValues.DataTeam;
                    if (team != null)
                    {
                        string hex = team.HexColor;
                        if (!string.IsNullOrWhiteSpace(hex))
                        {
                            Color c = ParseHex(hex, AccentCrimson);
                            Color.RGBToHSV(c, out float h, out float s, out float v);
                            if (s >= 0.25f)
                            {
                                // Ensure vivid readable saturation/brightness on deep indigo
                                s = Mathf.Clamp(s, 0.52f, 0.85f);
                                v = Mathf.Clamp(v, 0.68f, 0.88f);
                                Color vivid = Color.HSVToRGB(h, s, v);
                                vivid.a = 1f;
                                return vivid;
                            }
                        }
                    }
                }
                catch { }
            }

            return AccentCrimson;
        }

        public static Color GetPrimaryAccentHover()
        {
            Color c = GetPrimaryAccent();
            return Color.Lerp(c, Color.white, 0.14f);
        }

        public static Color GetPrimaryAccentDark()
        {
            Color c = GetPrimaryAccent();
            Color d = Color.Lerp(c, Color.black, 0.18f);
            d.a = 1f;
            return d;
        }

        public static Color GetPrimaryAccentSoft(float alpha)
        {
            Color c = GetPrimaryAccent();
            return new Color(c.r, c.g, c.b, alpha);
        }

        public static Color WithAlpha(Color c, float a) => new(c.r, c.g, c.b, a);

        /// <summary>
        /// Generates a silky 480x270 dithered deep purple-indigo diagonal gradient texture
        /// with two soft HSV-lifted ambient radial glows (matching the #10124A look with zero banding).
        /// </summary>
        public static Texture2D GetPageBackdropTexture()
        {
            string hex = MatchCenterConfig.UiThemeBaseHex?.Value ?? "10124A";
            if (_pageBackdropTex != null && string.Equals(_pageBackdropForHex, hex, StringComparison.OrdinalIgnoreCase))
                return _pageBackdropTex;

            const int w = 480;
            const int h = 270;
            Color baseCol = ParseBaseColor();
            Color midCol = Color.Lerp(baseCol, Color.black, 0.22f);
            Color deepCol = Color.Lerp(baseCol, Color.black, 0.36f);

            Color.RGBToHSV(baseCol, out float bh, out float bs, out float bv);
            Color glowTopRight = Color.HSVToRGB(bh, bs * 0.92f, Mathf.Min(1f, bv * 1.82f));
            Color glowBottomLeft = Color.HSVToRGB(bh, bs * 0.95f, Mathf.Min(1f, bv * 1.48f));

            const float angleRad = 2.7925268f; // 160 degrees
            float sinA = Mathf.Sin(angleRad);
            float cosA = Mathf.Cos(angleRad);
            float denom = Mathf.Abs(1920f * sinA) + Mathf.Abs(1080f * cosA);

            var px = new Color32[w * h];
            var rng = new System.Random(7);

            for (int y = 0; y < h; y++)
            {
                float ny = 1f - (y / (float)(h - 1));
                float sy = ny * 1080f;

                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1);
                    float sx = nx * 1920f;

                    float t = Mathf.Clamp01(0.5f + ((sx - 960f) * sinA - (sy - 540f) * cosA) / denom);
                    Color c;
                    if (t < 0.55f)
                        c = Color.Lerp(baseCol, midCol, t / 0.55f);
                    else
                        c = Color.Lerp(midCol, deepCol, (t - 0.55f) / 0.45f);

                    float r = c.r * 255f;
                    float g = c.g * 255f;
                    float b = c.b * 255f;

                    // Bottom-left soft indigo ambient glow
                    ApplyRadialGlow(ref r, ref g, ref b, glowBottomLeft, sx / 900f, (sy - 1134f) / 600f, 0.60f);
                    // Top-right stronger indigo-violet ambient glow
                    ApplyRadialGlow(ref r, ref g, ref b, glowTopRight, (sx - 1574.4f) / 1100f, (sy + 54f) / 650f, 0.65f);

                    float dither = ((float)rng.NextDouble() - 0.5f) * 2.2f;
                    px[y * w + x] = new Color32(
                        ClampByte(r + dither),
                        ClampByte(g + dither),
                        ClampByte(b + dither),
                        255);
                }
            }

            if (_pageBackdropTex != null)
                UnityEngine.Object.Destroy(_pageBackdropTex);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            _pageBackdropTex = tex;
            _pageBackdropForHex = hex;
            return _pageBackdropTex;
        }

        private static void ApplyRadialGlow(ref float r, ref float g, ref float b, Color glow, float dx, float dy, float clear)
        {
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d >= clear) return;
            float f = 1f - d / clear;
            f = f * f * (3f - 2f * f) * 0.48f;
            r += (glow.r * 255f - r) * f;
            g += (glow.g * 255f - g) * f;
            b += (glow.b * 255f - b) * f;
        }

        private static byte ClampByte(float v)
        {
            if (v <= 0f) return 0;
            if (v >= 255f) return 255;
            return (byte)Mathf.RoundToInt(v);
        }

        /// <summary>
        /// Horizontal left-to-right soft gradient for the active sidebar tab glow.
        /// </summary>
        public static Texture2D GetSidebarGlowFadeTexture()
        {
            if (_sidebarGlowFadeTex != null) return _sidebarGlowFadeTex;
            const int w = 64, h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                float a = Mathf.Pow(1f - t, 1.55f);
                byte ab = ClampByte(a * 255f);
                for (int y = 0; y < h; y++)
                    px[y * w + x] = new Color32(255, 255, 255, ab);
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _sidebarGlowFadeTex = tex;
            return _sidebarGlowFadeTex;
        }

        /// <summary>
        /// Anti-aliased half-pill textures for the top-right Continue / Skip split button.
        /// </summary>
        public static Texture2D GetHalfPillTexture(bool roundLeft)
        {
            if (roundLeft && _halfPillLeftTex != null) return _halfPillLeftTex;
            if (!roundLeft && _halfPillRightTex != null) return _halfPillRightTex;

            int w = roundLeft ? 256 : 88;
            int h = 96;
            float r = 24f;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float fx = x + 0.5f;
                    float fy = y + 0.5f;
                    float dx = 0f;
                    if (roundLeft && fx < r) dx = r - fx;
                    else if (!roundLeft && fx > w - r) dx = fx - (w - r);

                    float dy = 0f;
                    if (fy < r) dy = r - fy;
                    else if (fy > h - r) dy = fy - (h - r);

                    float alpha = 1f;
                    if (dx > 0f && dy > 0f)
                    {
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        alpha = Mathf.Clamp01(r - dist + 0.6f);
                    }

                    // Slight subtle top highlight gradient for tactile polish
                    float shade = Mathf.Lerp(0.93f, 1.0f, fy / h);
                    byte rgb = ClampByte(shade * 255f);
                    px[y * w + x] = new Color32(rgb, rgb, rgb, ClampByte(alpha * 255f));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            if (roundLeft) _halfPillLeftTex = tex;
            else _halfPillRightTex = tex;
            return tex;
        }

        /// <summary>
        /// Crisp anti-aliased chevron (< or >) texture for top-bar back/forward buttons.
        /// </summary>
        public static Texture2D GetChevronTexture(bool left)
        {
            if (left && _chevronLeftTex != null) return _chevronLeftTex;
            if (!left && _chevronRightTex != null) return _chevronRightTex;

            const int s = 48;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];

            float ax = left ? 29f : 19f, ay = 13f;
            float bx = left ? 18f : 30f, by = 24f;
            float cx = left ? 29f : 19f, cy = 35f;
            const float halfWidth = 2.2f;

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d1 = DistToSegment(x + 0.5f, y + 0.5f, ax, ay, bx, by);
                    float d2 = DistToSegment(x + 0.5f, y + 0.5f, bx, by, cx, cy);
                    float d = Mathf.Min(d1, d2);
                    float a = Mathf.Clamp01(halfWidth - d + 0.7f);
                    px[y * s + x] = new Color32(255, 255, 255, ClampByte(a * 255f));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            if (left) _chevronLeftTex = tex;
            else _chevronRightTex = tex;
            return tex;
        }

        private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            float t = lenSq > 0.0001f ? Mathf.Clamp01((wx * vx + wy * vy) / lenSq) : 0f;
            float dx = px - (ax + t * vx);
            float dy = py - (ay + t * vy);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        public static Texture2D GetBroadcastIconTexture()
        {
            if (_broadcastIconTex != null) return _broadcastIconTex;
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];
            var clear = new Color32(0, 0, 0, 0);
            var white = new Color32(255, 255, 255, 255);

            for (int i = 0; i < px.Length; i++) px[i] = clear;

            for (int y = 18; y <= 54; y++)
            {
                for (int x = 8; x <= 55; x++)
                {
                    bool border = x < 12 || x > 51 || y < 22 || y > 50;
                    bool cornerCut = (x <= 9 || x >= 54) && (y <= 19 || y >= 53);
                    if (border && !cornerCut)
                        px[y * s + x] = white;
                }
            }

            for (int y = 12; y <= 17; y++)
                for (int x = 28; x <= 35; x++)
                    px[y * s + x] = white;
            for (int y = 9; y <= 12; y++)
                for (int x = 20; x <= 43; x++)
                    px[y * s + x] = white;

            for (int y = 28; y <= 44; y++)
            {
                float distFromMid = Math.Abs(y - 36f);
                int maxX = (int)Math.Round(40f - distFromMid * 1.65f);
                for (int x = 26; x <= maxX; x++)
                    px[y * s + x] = white;
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _broadcastIconTex = tex;
            return _broadcastIconTex;
        }

        public static TMP_FontAsset GetFont()
        {
            if (_cachedFont != null) return _cachedFont;
            try
            {
                var texts = UnityEngine.Object.FindObjectsOfType<TMP_Text>();
                if (texts != null)
                {
                    for (int i = 0; i < texts.Length; i++)
                    {
                        var t = texts[i];
                        if (t != null && t.font != null && t.gameObject.activeInHierarchy)
                        {
                            _cachedFont = t.font;
                            return _cachedFont;
                        }
                    }
                    for (int i = 0; i < texts.Length; i++)
                    {
                        if (texts[i]?.font != null)
                        {
                            _cachedFont = texts[i].font;
                            return _cachedFont;
                        }
                    }
                }
            }
            catch { }
            try { _cachedFont = TMP_Settings.defaultFontAsset; } catch { }
            return _cachedFont;
        }

        public static Sprite GetRoundedBoxSprite()
        {
            if (_roundedBoxSprite != null) return _roundedBoxSprite;
            _roundedBoxSprite = BuildSdfRoundedSprite(64, 14f, borderOnly: false, borderThickness: 0f);
            return _roundedBoxSprite;
        }

        public static Sprite GetRoundedBorderSprite()
        {
            if (_roundedBorderSprite != null) return _roundedBorderSprite;
            _roundedBorderSprite = BuildSdfRoundedSprite(64, 14f, borderOnly: true, borderThickness: 1.5f);
            return _roundedBorderSprite;
        }

        public static Sprite GetRoundedPillSprite()
        {
            if (_roundedPillSprite != null) return _roundedPillSprite;
            _roundedPillSprite = BuildSdfRoundedSprite(48, 22f, borderOnly: false, borderThickness: 0f);
            return _roundedPillSprite;
        }

        public static Sprite GetRoundedPillBorderSprite()
        {
            if (_roundedPillBorderSprite != null) return _roundedPillBorderSprite;
            _roundedPillBorderSprite = BuildSdfRoundedSprite(48, 22f, borderOnly: true, borderThickness: 1.5f);
            return _roundedPillBorderSprite;
        }

        public static Sprite GetMapGradientOverlaySprite()
        {
            if (_mapOverlaySprite != null) return _mapOverlaySprite;
            const int w = 64, h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                float edge = Math.Abs(t - 0.5f) * 2f;
                byte alpha = ClampByte((0.64f + 0.28f * edge) * 255f);
                var c = new Color32(16, 18, 66, alpha);
                for (int y = 0; y < h; y++)
                    pixels[y * w + x] = c;
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _mapOverlaySprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            return _mapOverlaySprite;
        }

        private static Sprite BuildSdfRoundedSprite(int size, float radius, bool borderOnly, float borderThickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - radius - 1f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs((x + 0.5f) - half) - inner;
                    float qy = Mathf.Abs((y + 0.5f) - half) - inner;
                    float ox = Mathf.Max(qx, 0f);
                    float oy = Mathf.Max(qy, 0f);
                    float sdf = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                    float a;
                    if (!borderOnly)
                    {
                        a = Mathf.Clamp01(0.5f - sdf);
                    }
                    else
                    {
                        float outer = Mathf.Clamp01(0.5f - sdf);
                        float innerCut = Mathf.Clamp01(0.5f - (sdf + borderThickness));
                        a = Mathf.Clamp01(outer - innerCut);
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, ClampByte(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            float b = Mathf.Min(radius + 2f, half - 2f);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        public static GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return go;
        }

        public static Image CreatePanel(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, bool rounded = true, bool pill = false)
        {
            var go = CreateRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax);
            var img = go.AddComponent<Image>();
            img.color = color;
            if (rounded)
            {
                img.sprite = pill ? GetRoundedPillSprite() : GetRoundedBoxSprite();
                img.type = Image.Type.Sliced;
            }
            return img;
        }

        /// <summary>
        /// Adds a crisp anti-aliased 1px SDF rounded border ring child (cleaner than Unity Outline).
        /// </summary>
        public static Image AddBorderOutline(GameObject go, Color color, float width = 1f, bool pill = false)
        {
            if (go == null) return null;
            var existing = go.transform.Find("HullBorderRing");
            Image ringImg;
            if (existing != null)
            {
                ringImg = existing.GetComponent<Image>();
            }
            else
            {
                var ringGo = CreateRect("HullBorderRing", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                ringImg = ringGo.AddComponent<Image>();
                ringImg.raycastTarget = false;
            }
            if (ringImg != null)
            {
                ringImg.sprite = pill ? GetRoundedPillBorderSprite() : GetRoundedBorderSprite();
                ringImg.type = Image.Type.Sliced;
                ringImg.color = color;
            }
            return go.GetComponent<Image>();
        }

        public static TextMeshProUGUI CreateText(string name, Transform parent, string text, float fontSize, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, FontStyles style = FontStyles.Normal,
            bool wrap = false, Vector2? anchorMin = null, Vector2? anchorMax = null, Vector2? offsetMin = null, Vector2? offsetMax = null)
        {
            var go = CreateRect(name, parent,
                anchorMin ?? Vector2.zero,
                anchorMax ?? Vector2.one,
                offsetMin ?? Vector2.zero,
                offsetMax ?? Vector2.zero);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            var font = GetFont();
            if (font != null) tmp.font = font;
            tmp.text = text ?? "";
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.enableWordWrapping = wrap;
            tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button CreateButton(string name, Transform parent, string label, float fontSize, Color bgColor, Color textColor,
            Action onClick, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, bool pill = false)
        {
            var img = CreatePanel(name, parent, bgColor, anchorMin, anchorMax, offsetMin, offsetMax, rounded: true, pill: pill);
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.14f, 1.14f, 1.22f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.92f, 1f);
            colors.disabledColor = new Color(0.6f, 0.6f, 0.65f, 0.55f);
            btn.colors = colors;
            if (onClick != null)
                UiClickRouter.Bind(btn, onClick, name);

            var txt = CreateText("Label", img.transform, label, fontSize, textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            txt.rectTransform.offsetMin = new Vector2(8f, 0f);
            txt.rectTransform.offsetMax = new Vector2(-8f, 0f);
            return btn;
        }

        public static TMP_InputField CreateInputField(string name, Transform parent, string placeholder, string initialValue,
            float fontSize, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, bool isPassword = false)
        {
            // Keep the root inactive until TMP_InputField has textViewport/textComponent/placeholder/fontAsset wired
            // so the first OnEnable() creates the Input Caret, caches m_TextComponentRectTransform, and registers TMP callbacks.
            var go = new GameObject(name);
            go.SetActive(false);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            var bg = go.AddComponent<Image>();
            bg.color = BgInset;
            bg.sprite = GetRoundedBoxSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
            AddBorderOutline(go, BorderStrong);

            var areaGo = CreateRect("TextArea", go.transform, Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f));
            areaGo.AddComponent<RectMask2D>();

            var ph = CreateText("Placeholder", areaGo.transform, placeholder ?? "", fontSize, TextMuted,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false);
            ph.overflowMode = TextOverflowModes.Ellipsis;

            var text = CreateText("Text", areaGo.transform, "", fontSize, TextPrimary,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, false);
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;

            var input = go.AddComponent<TMP_InputField>();
            input.targetGraphic = bg;
            input.textViewport = areaGo.GetComponent<RectTransform>();
            input.textComponent = text;
            input.placeholder = ph;
            var font = GetFont();
            if (font != null)
                input.fontAsset = font;
            input.pointSize = fontSize;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.customCaretColor = true;
            input.caretColor = TextPrimary;
            input.caretWidth = 2;
            input.selectionColor = WithAlpha(AccentIndigo, 0.45f);
            var colors = input.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.22f, 1.24f, 1.38f, 1f);
            colors.pressedColor = new Color(1.30f, 1.32f, 1.48f, 1f);
            colors.selectedColor = new Color(1.38f, 1.42f, 1.66f, 1f);
            colors.disabledColor = new Color(0.65f, 0.65f, 0.72f, 0.55f);
            input.colors = colors;
            if (isPassword)
                input.contentType = TMP_InputField.ContentType.Password;
            input.text = initialValue ?? "";
            go.SetActive(true);
            return input;
        }

        public static bool IsAnyInputFieldFocused()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var sel = es.currentSelectedGameObject;
                if (sel == null) return false;
                var tmpInput = sel.GetComponent<TMP_InputField>();
                if (tmpInput != null && tmpInput.isFocused) return true;
                var legacyInput = sel.GetComponent<InputField>();
                if (legacyInput != null && legacyInput.isFocused) return true;
            }
            catch { }
            return false;
        }

        public static void BindButtonClick(Button btn, Action onClick, string debugTag = null)
        {
            UiClickRouter.Bind(btn, onClick, debugTag);
        }

        public static ScrollRect CreateVerticalScroll(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            out RectTransform contentRt, float spacing = 6f, int pad = 6)
        {
            var go = CreateRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax);
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.01f);
            go.AddComponent<RectMask2D>();

            var scroll = go.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 36f;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var contentGo = CreateRect("Content", go.transform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.pivot = new Vector2(0.5f, 1f);

            var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(pad, pad, pad, pad);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = go.GetComponent<RectTransform>();
            scroll.content = contentRt;
            return scroll;
        }

        public static LayoutElement SetRowHeight(GameObject go, float height)
        {
            if (go == null) return null;
            var rt = go.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(0f, height);
            }
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleHeight = 0f;
            return le;
        }

        public static void ForceRebuildLayout(RectTransform rt)
        {
            if (rt == null) return;
            try { LayoutRebuilder.ForceRebuildLayoutImmediate(rt); }
            catch { }
        }

        public static Image CreateGameImage(string name, Transform parent, string id, ImageLoaderType type,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, bool preserveAspect = true)
        {
            var go = CreateRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax);
            var img = go.AddComponent<Image>();
            img.preserveAspect = preserveAspect;
            img.raycastTarget = false;
            LoadIntoImage(go, img, id, type);
            return img;
        }

        public static void LoadIntoImage(GameObject go, Image img, string id, ImageLoaderType type)
        {
            if (img == null) return;
            if (string.IsNullOrWhiteSpace(id))
            {
                img.color = new Color(1, 1, 1, 0f);
                return;
            }
            img.color = Color.white;

            if (type == ImageLoaderType.PLAYER && TryLoadCustomPng("Players", id, out var customPlayer))
            {
                img.sprite = customPlayer;
                return;
            }
            if (type == ImageLoaderType.TOURNAMENT && TryLoadCustomPng("Tournaments", id, out var customTourney))
            {
                img.sprite = customTourney;
                return;
            }

            try
            {
                var loader = go.GetComponent<ImageLoader>() ?? go.AddComponent<ImageLoader>();
                loader._logo = img;
                loader.Init(id, type, true);
            }
            catch
            {
                img.color = new Color(1, 1, 1, 0.15f);
            }
        }

        private static bool TryLoadCustomPng(string subFolder, string id, out Sprite sprite)
        {
            sprite = null;
            if (string.IsNullOrWhiteSpace(id)) return false;
            string cacheKey = $"{subFolder}/{id}";
            if (_customSpriteCache.TryGetValue(cacheKey, out var cached) && cached != null)
            {
                sprite = cached;
                return true;
            }
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "CustomAssets", subFolder);
                string file = Path.Combine(dir, id + ".png");
                if (!File.Exists(file)) return false;

                var bytes = File.ReadAllBytes(file);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (ImageConversion.LoadImage(tex, bytes, false))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                    _customSpriteCache[cacheKey] = sprite;
                    return true;
                }
                UnityEngine.Object.Destroy(tex);
            }
            catch { }
            return false;
        }

        public static Color RatingPillColor(float rating)
        {
            if (rating >= 1.10f) return WinPill;
            if (rating >= 0.95f) return MidPill;
            return LossPill;
        }

        public static string FormatMapName(MapType map) => map switch
        {
            MapType.Dust => "Dust2",
            _ => map.ToString()
        };

        public static string FormatMatchStage(TypeMatch type) => type switch
        {
            TypeMatch.GROUP => "小组赛",
            TypeMatch.QUARTER => "四分之一决赛",
            TypeMatch.SEMI_FINAL => "半决赛",
            TypeMatch.FINAL => "总决赛",
            TypeMatch.QUALIFICATION => "预选赛",
            TypeMatch.TRAINING => "训练赛",
            TypeMatch.UB_QUARTER => "胜者组八强",
            TypeMatch.UB_SEMI_FINAL => "胜者组半决赛",
            TypeMatch.UB_FINAL => "胜者组决赛",
            TypeMatch.UB_GRAND_FINAL => "总决赛",
            TypeMatch.LB_ROUND_1 => "败者组第一轮",
            TypeMatch.LB_QUARTER => "败者组八强",
            TypeMatch.LB_SEMI_FINAL => "败者组半决赛",
            TypeMatch.LB_FINAL => "败者组决赛",
            _ => "正赛"
        };

        public static string FormatTierName(TournamentType tier) => tier switch
        {
            TournamentType.Major => "Major",
            TournamentType.T1 => "Tier 1",
            TournamentType.T2 => "Tier 2",
            TournamentType.T3 => "Tier 3",
            _ => "Tier 4"
        };

        public static Color TierBadgeColor(TournamentType tier) => tier switch
        {
            TournamentType.Major => new Color(0.86f, 0.24f, 0.34f, 1f),
            TournamentType.T1 => new Color(0.90f, 0.58f, 0.14f, 1f),
            TournamentType.T2 => new Color(0.36f, 0.44f, 0.88f, 1f),
            TournamentType.T3 => new Color(0.16f, 0.62f, 0.54f, 1f),
            _ => new Color(0.42f, 0.44f, 0.56f, 1f)
        };

        public static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var childGo = parent.GetChild(i)?.gameObject;
                if (childGo == null) continue;
                try
                {
                    var selectables = childGo.GetComponentsInChildren<Selectable>(true);
                    if (selectables != null)
                    {
                        for (int j = 0; j < selectables.Length; j++)
                        {
                            var sel = selectables[j];
                            if (sel != null)
                                UiClickRouter.UnbindPointer(sel.Pointer);
                        }
                    }
                }
                catch { }
                UnityEngine.Object.Destroy(childGo);
            }
        }

        public static List<T> ToList<T>(Il2CppSystem.Collections.Generic.List<T> src)
        {
            var res = new List<T>();
            if (src == null) return res;
            int n = src.Count;
            for (int i = 0; i < n; i++)
                res.Add(src.get_Item(i));
            return res;
        }
    }
}
