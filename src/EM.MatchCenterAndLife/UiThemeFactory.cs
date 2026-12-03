using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Deep purple-indigo palette, procedural rounded sprites, TMP font lookup, and UGUI builders.
    /// </summary>
    internal static class UiTheme
    {
        public static readonly Color BgBackdrop = new(0.055f, 0.050f, 0.110f, 0.88f);
        public static readonly Color BgCanvas = new(0.086f, 0.082f, 0.175f, 0.985f);
        public static readonly Color BgPanel = new(0.125f, 0.120f, 0.235f, 0.98f);
        public static readonly Color BgCard = new(0.165f, 0.158f, 0.305f, 0.96f);
        public static readonly Color BgCardAlt = new(0.145f, 0.138f, 0.270f, 0.96f);
        public static readonly Color BgInset = new(0.098f, 0.094f, 0.195f, 0.98f);
        public static readonly Color BorderSubtle = new(0.285f, 0.275f, 0.490f, 0.55f);

        public static readonly Color AccentIndigo = new(0.375f, 0.360f, 0.840f, 1f);
        public static readonly Color AccentCrimson = new(0.845f, 0.265f, 0.385f, 1f);
        public static readonly Color AccentCyan = new(0.220f, 0.720f, 0.880f, 1f);
        public static readonly Color WinGreen = new(0.160f, 0.785f, 0.480f, 1f);
        public static readonly Color WinPill = new(0.130f, 0.655f, 0.400f, 0.95f);
        public static readonly Color MidPill = new(0.320f, 0.365f, 0.520f, 0.95f);
        public static readonly Color LossRed = new(0.900f, 0.320f, 0.400f, 1f);
        public static readonly Color LossPill = new(0.790f, 0.245f, 0.335f, 0.95f);
        public static readonly Color Gold = new(0.960f, 0.735f, 0.210f, 1f);

        public static readonly Color TextPrimary = new(0.945f, 0.950f, 0.985f, 1f);
        public static readonly Color TextSecondary = new(0.680f, 0.675f, 0.825f, 1f);
        public static readonly Color TextMuted = new(0.490f, 0.485f, 0.640f, 1f);

        private static TMP_FontAsset _cachedFont;
        private static Sprite _roundedBoxSprite;
        private static Sprite _roundedPillSprite;
        private static Sprite _mapOverlaySprite;
        private static readonly Dictionary<string, Sprite> _customSpriteCache = new(StringComparer.OrdinalIgnoreCase);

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
            _roundedBoxSprite = BuildRoundedRectSprite(32, 32, 8);
            return _roundedBoxSprite;
        }

        public static Sprite GetRoundedPillSprite()
        {
            if (_roundedPillSprite != null) return _roundedPillSprite;
            _roundedPillSprite = BuildRoundedRectSprite(32, 32, 14);
            return _roundedPillSprite;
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
                float edge = Math.Abs(t - 0.5f) * 2f; // 1 at edges, 0 at center
                byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt((0.68f + 0.24f * edge) * 255f), 0, 255);
                var c = new Color32(18, 17, 38, alpha);
                for (int y = 0; y < h; y++)
                    pixels[y * w + x] = c;
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            _mapOverlaySprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            return _mapOverlaySprite;
        }

        private static Sprite BuildRoundedRectSprite(int w, int h, int radius)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            float r = radius;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = 0f, dy = 0f;
                    if (x < r) dx = r - x - 0.5f;
                    else if (x >= w - r) dx = x - (w - r) + 0.5f;
                    if (y < r) dy = r - y - 0.5f;
                    else if (y >= h - r) dy = y - (h - r) + 0.5f;

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(r - dist + 0.5f);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            int b = radius;
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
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

        public static Image AddBorderOutline(GameObject go, Color color, float width = 1f)
        {
            var outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(width, -width);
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
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.14f, 1.14f, 1.22f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.92f, 1f);
            colors.disabledColor = new Color(0.6f, 0.6f, 0.65f, 0.55f);
            btn.colors = colors;
            if (onClick != null)
                btn.onClick.AddListener((UnityAction)onClick);

            var txt = CreateText("Label", img.transform, label, fontSize, textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            txt.rectTransform.offsetMin = new Vector2(8f, 0f);
            txt.rectTransform.offsetMax = new Vector2(-8f, 0f);
            return btn;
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

            // Check CustomAssets overrides for custom players or tournaments first.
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
                UnityEngine.Object.Destroy(parent.GetChild(i).gameObject);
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
