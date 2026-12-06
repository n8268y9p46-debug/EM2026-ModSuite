using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EM.ClubAndTourneySuite
{
    internal static class LoadingCreditsModule
    {
        private const string ResourcePrefix = "EM.ClubAndTourneySuite.LoadingCredits.";
        private const string Header = "Related mod by: ";
        private static readonly Color Amber = new(1f, 0.79f, 0.31f);
        private static readonly Color Ivory = new(1f, 0.98f, 0.94f);
        private static readonly (string Resource, string Label, Rect Crop)[] AiBrands =
        {
            ("gemini", "Gemini", new Rect(0, 0, 512, 512)),
            ("deepseek", "DeepSeek", new Rect(181, 153, 150, 116)),
            ("xing", "Xing", new Rect(0, 80, 97, 96)),
            ("gpt", "GPT", new Rect(194, 148, 124, 123)),
            ("claude", "Claude", new Rect(182, 128, 148, 144)),
        };
        private static readonly Dictionary<string, Texture2D> Textures = new();
        private static ManualLogSource _log;
        private static IntroView _introView;
        private static GameObject _introCanvas;
        private static CanvasGroup _page1Group;
        private static CanvasGroup _page2Group;
        private static float _elapsed;
        private static float _switchAt = 2.8f;
        private static bool _switchedLogged;
        private const float FadeSeconds = 0.35f;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            var open = new HarmonyMethod(typeof(LoadingCreditsModule), nameof(Show));
            var close = new HarmonyMethod(typeof(LoadingCreditsModule), nameof(Close));
            try
            {
                // Hook IntroView.Start and IntroView.OnDestroy; Tick() polls _menuLoaded instead of hooking GoToMainMenu (SHARED_RVA/EARLY_BRANCH).
                harmony.Patch(AccessTools.Method(typeof(IntroView), nameof(IntroView.Start)), postfix: open);
                harmony.Patch(AccessTools.Method(typeof(IntroView), nameof(IntroView.OnDestroy)), prefix: close);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[LoadingCredits] Could not patch the startup intro: {ex.Message}");
            }
        }

        public static void Tick(float deltaTime)
        {
            if (_introCanvas == null) return;
            if (_introView == null || _introView._menuLoaded)
            {
                Close();
                return;
            }
            if (_page1Group == null || _page2Group == null) return;
            _elapsed += Mathf.Clamp(deltaTime, 0f, 0.2f);
            if (_elapsed < _switchAt) return;

            if (!_switchedLogged)
            {
                _switchedLogged = true;
                _log?.LogInfo("[LoadingCredits] Switching to page 2 (Disclaimer & Producer).");
            }

            float t = Mathf.Clamp01((_elapsed - _switchAt) / FadeSeconds);
            _page1Group.alpha = 1f - t;
            _page2Group.alpha = t;
        }

        private static void Show(IntroView __instance)
        {
            if (_introCanvas != null || __instance == null || __instance._menuLoaded) return;
            _introView = __instance;
            try
            {
                using var stream = typeof(LoadingCreditsModule).Assembly.GetManifestResourceStream(ResourcePrefix + "credits.txt");
                using var reader = new StreamReader(stream);
                string credits = reader.ReadToEnd().Trim();
                int noteStart = credits.LastIndexOf(" (", StringComparison.Ordinal);
                if (!credits.StartsWith(Header, StringComparison.Ordinal) || noteStart < Header.Length || !credits.EndsWith(")", StringComparison.Ordinal))
                    throw new InvalidDataException("Loading credits have an invalid format.");
                var names = credits.Substring(Header.Length, noteStart - Header.Length).Split("; ");
                if (names.Length != 11) throw new InvalidDataException("Loading credits must contain eleven entries.");
                string note = credits.Substring(noteStart + 2, credits.Length - noteStart - 3);

                _introCanvas = new GameObject("EM.ModSuite.StartupCredits");
                var canvas = _introCanvas.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 900;
                var scaler = _introCanvas.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

                var backdrop = Fill(canvas.transform, "Opaque backdrop").gameObject.AddComponent<RawImage>();
                backdrop.color = new Color(0.03f, 0.035f, 0.044f, 1f);
                backdrop.raycastTarget = false;

                var art = LoadTexture("backdrop");
                if (art != null)
                {
                    var image = Fill(canvas.transform, "Arena backdrop").gameObject.AddComponent<RawImage>();
                    image.texture = art;
                    image.raycastTarget = false;
                    float screenRatio = Screen.width / (float)Mathf.Max(1, Screen.height);
                    float textureRatio = art.width / (float)art.height;
                    float uvWidth = Mathf.Min(1f, screenRatio / textureRatio);
                    float uvHeight = Mathf.Min(1f, textureRatio / screenRatio);
                    image.uvRect = new Rect((1f - uvWidth) * 0.5f, (1f - uvHeight) * 0.5f, uvWidth, uvHeight);
                }

                var layout = CreateRect(canvas.transform, "Credits layout");
                layout.anchorMin = layout.anchorMax = layout.pivot = new Vector2(0.5f, 0.5f);
                layout.anchoredPosition = Vector2.zero;
                layout.sizeDelta = new Vector2(1160f, 760f);
                _page1Group = layout.gameObject.AddComponent<CanvasGroup>();
                _page1Group.alpha = 1f;
                _page1Group.blocksRaycasts = false;
                _page1Group.interactable = false;

                Label(layout, "Related mod by", 0, 14, 1160, 40, 26, Amber, FontStyles.Bold);
                Logo(layout, "hullcity", 504, 70, 152, 152, new Rect(168, 136, 922, 940));
                Label(layout, names[0], 0, 239, 1160, 70, 54, Ivory, FontStyles.Bold);

                var rule = Place(layout, "Gold rule", 245, 326, 670, 2).gameObject.AddComponent<RawImage>();
                rule.color = new Color(Amber.r, Amber.g, Amber.b, 0.68f);
                rule.raycastTarget = false;

                for (int i = 0; i < AiBrands.Length; i++)
                {
                    var brand = AiBrands[i];
                    float left = 80 + i * 200;
                    Logo(layout, brand.Resource, left + 65, 365, 70, 65, brand.Crop);
                    Label(layout, brand.Label, left, 441, 200, 32, 24, Ivory, FontStyles.Bold);
                }

                for (int i = 1; i < names.Length; i++)
                {
                    int index = i - 1;
                    Label(layout, names[i], 90 + index % 2 * 500, 510 + index / 2 * 37, 480, 33, 27, Ivory, FontStyles.Normal);
                }
                Label(layout, note, 0, 700, 1160, 43, 23, Ivory, FontStyles.Italic);

                // Page 2: Disclaimer, Producer & Communication overlay (shown for the second half of the intro)
                var disclaimerTex = LoadTexture("disclaimer_overlay");
                if (disclaimerTex != null)
                {
                    var page2 = CreateRect(canvas.transform, "Disclaimer layout");
                    page2.anchorMin = page2.anchorMax = page2.pivot = new Vector2(0.5f, 0.5f);
                    page2.anchoredPosition = Vector2.zero;
                    page2.sizeDelta = new Vector2(1920f, 1080f);
                    var page2Img = page2.gameObject.AddComponent<RawImage>();
                    page2Img.texture = disclaimerTex;
                    page2Img.raycastTarget = false;
                    _page2Group = page2.gameObject.AddComponent<CanvasGroup>();
                    _page2Group.alpha = 0f;
                    _page2Group.blocksRaycasts = false;
                    _page2Group.interactable = false;
                }

                _elapsed = 0f;
                float halfDuration = 2.8f;
                try
                {
                    var vp = typeof(IntroView).GetProperty("_videoPlayer")?.GetValue(__instance);
                    var clip = vp?.GetType().GetProperty("clip")?.GetValue(vp);
                    if (clip != null && clip.GetType().GetProperty("length")?.GetValue(clip) is double len && len > 1.0)
                        halfDuration = Mathf.Clamp((float)(len * 0.5), 1.5f, 6.0f);
                }
                catch { }
                _switchAt = halfDuration;
                _switchedLogged = false;
                _log?.LogInfo($"[LoadingCredits] Showing the full-screen startup credits page (2-page 50/50 split at t={_switchAt:F2}s).");
            }
            catch (Exception ex)
            {
                Close();
                _log?.LogWarning($"[LoadingCredits] Could not show startup credits: {ex.Message}");
            }
        }

        private static void Close()
        {
            _introView = null;
            if (_introCanvas == null) return;
            _introCanvas.SetActive(false);
            UnityEngine.Object.Destroy(_introCanvas);
            _introCanvas = null;
            _page1Group = null;
            _page2Group = null;
            _elapsed = 0f;
            _switchedLogged = false;
            foreach (var texture in Textures.Values)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            Textures.Clear();
            _log?.LogInfo("[LoadingCredits] Startup credits page closed.");
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static RectTransform Fill(Transform parent, string name)
        {
            var rect = CreateRect(parent, name);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static RectTransform Place(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = CreateRect(parent, name);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static void Label(Transform parent, string value, float x, float y, float width, float height,
            float size, Color color, FontStyles style)
        {
            var rect = Place(parent, value, x, y, width, height);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = value;
            text.fontStyle = style;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * 0.72f;
            text.fontSizeMax = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
        }

        private static Texture2D LoadTexture(string key)
        {
            if (Textures.TryGetValue(key, out var cached)) return cached;

            using var stream = typeof(LoadingCreditsModule).Assembly.GetManifestResourceStream(ResourcePrefix + key + ".png");
            Texture2D texture = null;
            if (stream != null)
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(texture, buffer.ToArray(), true))
                {
                    UnityEngine.Object.Destroy(texture);
                    texture = null;
                }
            }
            Textures[key] = texture;
            if (texture == null) _log?.LogWarning($"[LoadingCredits] Image unavailable: {key}.");
            return texture;
        }

        private static void Logo(Transform parent, string key, float x, float y, float width, float height, Rect region)
        {
            var texture = LoadTexture(key);
            if (texture == null) return;

            float fit = Mathf.Min(width / region.width, height / region.height);
            float drawWidth = region.width * fit;
            float drawHeight = region.height * fit;
            var image = Place(parent, key + " logo", x + (width - drawWidth) * 0.5f, y + (height - drawHeight) * 0.5f,
                drawWidth, drawHeight).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.uvRect = new Rect(region.x / texture.width, 1f - region.yMax / texture.height,
                region.width / texture.width, region.height / texture.height);
            image.raycastTarget = false;
        }
    }
}
