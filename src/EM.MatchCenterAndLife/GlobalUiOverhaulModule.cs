using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.UI;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Transforms the global game visual style into the deep purple-indigo modern esports palette
    /// with ZERO page-switch stutter:
    /// 1. Hides 3dBg and edge shadows, sets camera clear color to #10124A, and mounts HullPageBackdrop
    ///    inside its own isolated static Canvas so it never triggers root-canvas re-batching.
    /// 2. Time-slices vanilla Image reskinning across frames (<= 1.2ms budget / frame, deferred 2 frames
    ///    after window switches) and filters by Image.color FIRST before any IL2CPP GetComponent calls.
    /// </summary>
    internal static class GlobalUiOverhaulModule
    {
        private const string BackdropObjName = "HullPageBackdrop";
        private const int MaxImagesPerFrame = 256;
        private const double MaxReskinMsPerFrame = 1.2;

        private static readonly string[] EdgeShadowNames = { "upShadow", "downShadow", "leftShadow", "rightShadow" };

        private static MainSceneBgContoller _msbc;
        private static GameObject _bg3dRoot;
        private static bool _ownsHiddenRoot;
        private static Camera _plainCamera;
        private static CameraClearFlags _previousClear;
        private static Color _previousColor;
        private static float _nextRootLookup;
        private static bool _themeActive;
        private static bool _inCareer;
        private static Windows _plainWindow;
        private static RawImage _pageBackdrop;
        private static Transform _mainWindowsTr;
        private static Transform _windowsTr;
        private static Transform _popupsTr;
        private static float _popupCheckTimer;
        private static float _backdropPollTimer;
        private static string _lastWindowName;
        private static bool _lastCustomScreenOpen;
        private static bool _backdropApplied;
        private static bool _msbcThemed;
        private static bool _logged3dBgToggle;
        private static int _styledCount;
        private static bool _loggedFirstReskin;

        // Deferred + time-sliced reskin queue (never blocks window switches!)
        private static int _deferFrames;
        private static Transform _pendingScanRoot;
        private static bool _pendingScanIsPopup;
        private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<Image> _activeBatch;
        private static Transform _activeBatchRoot;
        private static bool _activeBatchIsPopup;
        private static int _activeBatchIndex;

        private static int _activeBatchTargetSig;

        // Persistent session caches (never wiped on window switch!)
        private static readonly Dictionary<int, Color32> _styledImages = new();
        private static readonly HashSet<int> _protectedImages = new();
        private static readonly Dictionary<int, int> _scannedWindowChildCount = new();

        public static void Tick()
        {
            bool themed = MatchCenterConfig.EnableGlobalUiOverhaul.Value;
            if (!themed && !MatchCenterConfig.HideCareer3dBackground.Value && !_themeActive && !_ownsHiddenRoot)
                return;

            if (!NativeShellIntegration.IsInCareerScene())
            {
                if (_inCareer) ResetSessionHandles();
                return;
            }

            try
            {
                if (_themeActive != themed)
                    ResetSessionHandles();
                _inCareer = true;
                _themeActive = themed;
                if (themed) EnsureBackdropAndCamerasOnce();
                if (MatchCenterConfig.HideCareer3dBackground.Value && _bg3dRoot == null &&
                    Time.unscaledTime >= _nextRootLookup)
                {
                    RestoreBackground();
                    _nextRootLookup = Time.unscaledTime + 2f;
                    _bg3dRoot = GameObject.Find("3dBg");
                    if (_bg3dRoot != null) _backdropPollTimer = 0f;
                }

                if (!themed)
                {
                    var mw = MainWindows.Instance;
                    var current = mw._currentWindow;
                    _backdropPollTimer -= Time.unscaledDeltaTime;
                    if (_plainWindow == current && _backdropPollTimer > 0f) return;
                    _plainWindow = current;
                    _backdropPollTimer = 1.2f;
                    Sync3dBgAndBackdropVisibility(mw.CurrentWindowName ?? "", false);
                    return;
                }

                string curWin = "";
                try { curWin = MainWindows.Instance?.CurrentWindowName ?? ""; } catch { }
                bool customOpen = NativeShellIntegration.IsAnyCustomScreenOpen;

                bool windowChanged = !string.Equals(curWin, _lastWindowName, StringComparison.Ordinal);
                bool customChanged = customOpen != _lastCustomScreenOpen;

                if (windowChanged || customChanged)
                {
                    _lastWindowName = curWin;
                    _lastCustomScreenOpen = customOpen;
                    Sync3dBgAndBackdropVisibility(curWin, customOpen);
                    // Parked pages remain active in the hierarchy. Never finish a stale batch
                    // or mark it scanned when navigation has moved to a different page.
                    if (!_activeBatchIsPopup)
                    {
                        _activeBatch = null;
                        _activeBatchRoot = null;
                        _activeBatchIndex = 0;
                    }
                    _pendingScanRoot = null;
                    _deferFrames = !customOpen && MatchCenterConfig.EnableVanillaPageReskin.Value ? 2 : 0;
                }
                else
                {
                    // Gentle 1.2s fallback in case an in-window 3D jersey/trophy/globe activates without changing window name
                    _backdropPollTimer -= Time.unscaledDeltaTime;
                    if (_backdropPollTimer <= 0f)
                    {
                        _backdropPollTimer = 1.2f;
                        Sync3dBgAndBackdropVisibility(curWin, customOpen);
                    }
                }

                if (!MatchCenterConfig.EnableVanillaPageReskin.Value)
                    return;

                // 1. Continue any in-progress time-sliced batch (<= 1.2ms per frame)
                if (_activeBatch != null)
                {
                    PumpActiveReskinBatch();
                    return;
                }

                // 2. Execute deferred window reskin 2 frames after switch so the switch itself has 0ms mod overhead
                if (_deferFrames > 0)
                {
                    _deferFrames--;
                    if (_deferFrames == 0 && !customOpen)
                        QueueCurrentActiveWindowIfNeeded();
                    return;
                }

                if (_pendingScanRoot != null)
                {
                    var root = _pendingScanRoot;
                    bool isPop = _pendingScanIsPopup;
                    _pendingScanRoot = null;
                    BeginReskinBatch(root, isPop);
                    return;
                }

                // 3. Gently check active popups every 1.5s using O(1) childCount signature (zero GetComponentsInChildren polling)
                _popupCheckTimer -= Time.unscaledDeltaTime;
                if (_popupCheckTimer <= 0f)
                {
                    _popupCheckTimer = 1.5f;
                    QueueActivePopupIfNeeded();
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] GlobalUiOverhaul Tick error: {ex.Message}");
            }
        }

        /// <summary>
        /// Schedules a deferred incremental reskin only if the current window's child count grew.
        /// </summary>
        public static void RequestActiveWindowReskin()
        {
            if (!MatchCenterConfig.EnableGlobalUiOverhaul.Value) return;
            if (_deferFrames <= 0)
                _deferFrames = 2;
        }

        private static void ResetSessionHandles()
        {
            RestoreBackground();
            if (_pageBackdrop != null && _pageBackdrop.gameObject.activeSelf)
                _pageBackdrop.gameObject.SetActive(false);
            _inCareer = false;
            _plainWindow = null;
            _themeActive = false;
            _backdropApplied = false;
            _msbcThemed = false;
            _msbc = null;
            _bg3dRoot = null;
            _nextRootLookup = 0f;
            _logged3dBgToggle = false;
            _pageBackdrop = null;
            _mainWindowsTr = null;
            _windowsTr = null;
            _popupsTr = null;
            _lastWindowName = null;
            _lastCustomScreenOpen = false;
            _backdropPollTimer = 0f;
            _deferFrames = 0;
            _pendingScanRoot = null;
            _activeBatch = null;
            _activeBatchRoot = null;
            _activeBatchIndex = 0;
            _styledImages.Clear();
            _protectedImages.Clear();
            _scannedWindowChildCount.Clear();
            _styledCount = 0;
            _loggedFirstReskin = false;
        }

        private static void EnsureBackdropAndCamerasOnce()
        {
            // Fast path: once initialized, zero per-frame IL2CPP/Unity calls!
            if (_backdropApplied && _msbcThemed && _pageBackdrop != null)
                return;

            if (_msbc == null)
            {
                try { _msbc = MainWindows.Instance?._msbc; }
                catch { }
            }

            if (!_backdropApplied)
            {
                HideEdgeShadows();
                ApplyCameraBackgrounds();
                _backdropApplied = true;
            }

            if (!_msbcThemed && _msbc != null)
            {
                Theme3dSceneBackground();
                ApplyCameraBackgrounds();
                _msbcThemed = true;
            }

            if (_mainWindowsTr == null)
            {
                var mwGo = GameObject.Find("Canvas/MainWindows");
                if (mwGo != null)
                {
                    _mainWindowsTr = mwGo.transform;
                    _windowsTr = _mainWindowsTr.Find("Windows");
                }
                var popGo = GameObject.Find("Canvas/Popups");
                if (popGo != null)
                    _popupsTr = popGo.transform;
            }
            if (_mainWindowsTr == null) return;

            if (_pageBackdrop == null)
            {
                var existing = _mainWindowsTr.Find(BackdropObjName);
                if (existing != null)
                {
                    _pageBackdrop = existing.GetComponent<RawImage>();
                }
                else
                {
                    var go = UiTheme.CreateRect(BackdropObjName, _mainWindowsTr,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    go.transform.SetSiblingIndex(0);
                    // Isolate static 2D backdrop in its own sub-Canvas (no GraphicRaycaster) so hovering
                    // list/menu buttons on Squad/Inbox never re-batches the full-screen backdrop!
                    var subCanvas = go.AddComponent<Canvas>();
                    subCanvas.overrideSorting = false;
                    _pageBackdrop = go.AddComponent<RawImage>();
                    _pageBackdrop.color = Color.white;
                    _pageBackdrop.raycastTarget = false;
                }

                if (_pageBackdrop != null)
                {
                    var tex = UiTheme.GetPageBackdropTexture();
                    if (tex != null && _pageBackdrop.texture != tex)
                        _pageBackdrop.texture = tex;
                }
            }
        }

        private static void RestoreBackground()
        {
            if (_ownsHiddenRoot && _bg3dRoot != null && !_bg3dRoot.activeSelf)
                _bg3dRoot.SetActive(true);
            _ownsHiddenRoot = false;
            if (_plainCamera != null)
            {
                _plainCamera.clearFlags = _previousClear;
                _plainCamera.backgroundColor = _previousColor;
            }
            _plainCamera = null;
        }

        private static bool CanUsePlainBackground(MainWindows mw)
        {
            // Unknown pages keep the native stage when no theme is installed.
            var current = mw._currentWindow;
            if (current == null || !(current == mw._home || current == mw._inbox ||
                current == mw._squad || current == mw._staffsquad || current == mw._player ||
                current == mw._shop)) return false;
            var controller = mw._msbc;
            var cam = controller != null ? controller.mainCamera : Camera.main;
            if (cam == null || !cam.isActiveAndEnabled || cam.targetTexture != null ||
                cam.transform.IsChildOf(_bg3dRoot.transform)) return false;
            if (_plainCamera != cam)
            {
                RestoreBackground();
                _plainCamera = cam;
                _previousClear = cam.clearFlags;
                _previousColor = cam.backgroundColor;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = UiTheme.BgBase;
            }
            return true;
        }

        private static void Sync3dBgAndBackdropVisibility(string curWin, bool customOpen)
        {
            bool show2dBackdrop = customOpen || !ShouldReveal3dStage(curWin);
            bool hide = MatchCenterConfig.HideCareer3dBackground.Value && show2dBackdrop &&
                _bg3dRoot != null && (_ownsHiddenRoot || _bg3dRoot.activeSelf) &&
                ((_themeActive && _pageBackdrop != null) || CanUsePlainBackground(MainWindows.Instance));
            if (!hide)
                RestoreBackground();
            else if (_bg3dRoot.activeSelf)
            {
                _bg3dRoot.SetActive(false);
                _ownsHiddenRoot = true;
                if (!_logged3dBgToggle)
                {
                    _logged3dBgToggle = true;
                    MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] Suspended 3dBg on a 2D career page.");
                }
            }

            if (_pageBackdrop == null) return;
            if (_pageBackdrop.gameObject.activeSelf != show2dBackdrop)
            {
                if (show2dBackdrop && _pageBackdrop.transform.GetSiblingIndex() != 0)
                    _pageBackdrop.transform.SetSiblingIndex(0);
                _pageBackdrop.gameObject.SetActive(show2dBackdrop);
            }
        }

        private static bool ShouldReveal3dStage(string winName)
        {
            try
            {
                var mw = MainWindows.Instance;
                string objName = mw?._currentWindow != null ? (mw._currentWindow.gameObject.name ?? "") : "";

                // Strictly whitelist true 3D-stage windows (kit/trophy/basecamp/organization/tournament).
                // NEVER poll _msbc._shirtControllers[i].shirtGo.activeInHierarchy here: those objects stay
                // active inside 3dBg on 2D screens (home/squad/inbox), which previously prevented 3dBg from
                // EVER turning off and caused severe GPU overdraw + hover latency on Squad!
                if (Is3dStageName(winName) || Is3dStageName(objName))
                    return true;
            }
            catch { }

            return false;
        }

        private static bool Is3dStageName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("organization", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("kit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("trophy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("tournament", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("basecamp", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void Theme3dSceneBackground()
        {
            if (_msbc == null) return;
            try
            {
                Color bg = UiTheme.BgBase;
                var mat = _msbc._bgMat;
                if (mat != null)
                {
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", bg);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", bg);
                    try { mat.color = bg; } catch { }
                }

                if (_msbc._continueLight != null)
                    _msbc._continueLight.color = new Color(0.75f, 0.24f, 0.42f, 1f);
            }
            catch { }
        }

        private static void HideEdgeShadows()
        {
            try
            {
                int hidden = 0;
                for (int i = 0; i < EdgeShadowNames.Length; i++)
                {
                    var go = GameObject.Find(EdgeShadowNames[i]);
                    if (go != null && go.activeSelf)
                    {
                        go.SetActive(false);
                        hidden++;
                    }
                }
                if (hidden > 0)
                    MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] Global UI overhaul: hid {hidden} edge shadow(s) while preserving 3D jerseys and trophies.");
            }
            catch { }
        }

        private static void ApplyCameraBackgrounds()
        {
            try
            {
                // Only theme the primary non-RenderTexture scene camera so kit/trophy RT cameras stay untouched.
                Color bg = UiTheme.BgBase;
                Camera mainCam = _msbc?.mainCamera ?? Camera.main;
                if (mainCam != null && mainCam.targetTexture == null && mainCam.clearFlags != CameraClearFlags.Depth)
                {
                    mainCam.clearFlags = CameraClearFlags.SolidColor;
                    mainCam.backgroundColor = bg;
                }
            }
            catch { }
        }

        // =====================================================================
        // TIME-SLICED ZERO-STUTTER VANILLA WINDOW & POPUP RESKINNING
        // =====================================================================
        private static void QueueCurrentActiveWindowIfNeeded()
        {
            if (_windowsTr == null) return;
            Transform activeTarget = null;
            try
            {
                var cur = MainWindows.Instance?._currentWindow;
                if (cur != null && cur.gameObject.activeInHierarchy)
                    activeTarget = cur.transform;
            }
            catch { }

            if (activeTarget != null)
            {
                QueueWindowIfDirty(activeTarget, isPopup: false);
                return;
            }

            for (int i = 0; i < _windowsTr.childCount; i++)
            {
                var child = _windowsTr.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;
                string name = child.name ?? "";
                if (name.StartsWith("Hull", StringComparison.OrdinalIgnoreCase)) continue;
                if (QueueWindowIfDirty(child, isPopup: false))
                    break;
            }
        }

        private static void QueueActivePopupIfNeeded()
        {
            if (_popupsTr == null) return;
            for (int i = 0; i < _popupsTr.childCount; i++)
            {
                var child = _popupsTr.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;
                string name = child.name ?? "";
                if (name.StartsWith("Hull", StringComparison.OrdinalIgnoreCase)) continue;
                if (QueueWindowIfDirty(child, isPopup: true))
                    break;
            }
        }

        private static int ComputeWindowDirtySignature(Transform root)
        {
            // Pure O(1) structural signature (zero GetComponentsInChildren<Image> allocations!)
            int count = root.childCount;
            int sig = count * 397;
            int limit = Math.Min(count, 16);
            for (int i = 0; i < limit; i++)
            {
                var ch = root.GetChild(i);
                if (ch != null)
                    sig = (sig * 31) ^ (ch.childCount + (ch.gameObject.activeSelf ? 1024 : 0));
            }
            return sig;
        }

        private static bool QueueWindowIfDirty(Transform root, bool isPopup)
        {
            int rootId = root.gameObject.GetInstanceID();
            int sig = ComputeWindowDirtySignature(root);
            if (_scannedWindowChildCount.TryGetValue(rootId, out int prevSig) && prevSig == sig)
                return false;

            _pendingScanRoot = root;
            _pendingScanIsPopup = isPopup;
            return true;
        }

        private static void BeginReskinBatch(Transform root, bool isPopup)
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            try
            {
                var arr = root.GetComponentsInChildren<Image>(false);
                if (arr == null) return;
                if (arr.Length == 0)
                {
                    _scannedWindowChildCount[root.gameObject.GetInstanceID()] = ComputeWindowDirtySignature(root);
                    return;
                }

                // Keep the native array alive and resolve wrappers only inside the frame budget.
                _activeBatch = arr;
                _activeBatchRoot = root;
                _activeBatchIsPopup = isPopup;
                _activeBatchIndex = 0;
                _activeBatchTargetSig = ComputeWindowDirtySignature(root);
                // Leave this frame to Unity's hierarchy query.
            }
            catch
            {
                _activeBatch = null;
                _activeBatchRoot = null;
            }
        }

        private static void PumpActiveReskinBatch()
        {
            if (_activeBatch == null || _activeBatchRoot == null || !_activeBatchRoot.gameObject.activeInHierarchy)
            {
                _activeBatch = null;
                _activeBatchRoot = null;
                return;
            }

            long started = Stopwatch.GetTimestamp();
            int length = _activeBatch.Length;
            int processed = 0;
            int before = _styledCount;

            while (_activeBatchIndex < length &&
                   processed < MaxImagesPerFrame &&
                   (Stopwatch.GetTimestamp() - started) * 1000.0 < MaxReskinMsPerFrame * Stopwatch.Frequency)
            {
                var img = _activeBatch[_activeBatchIndex++];
                processed++;
                if (img == null || !img.enabled) continue;

                int id = img.GetInstanceID();
                if (_protectedImages.Contains(id)) continue;

                // FAST COLOR-FIRST PRE-FILTER (do NOT permanently protect <0.02 alpha images in case they are mid fade-in!)
                Color cur = img.color;
                if (cur.a < 0.02f)
                    continue;

                Color32 cur32 = cur;
                if (_styledImages.TryGetValue(id, out var prev32) && ColorsEqual(cur32, prev32))
                    continue;

                // Already deep indigo? Mark done immediately.
                if (cur.b > cur.r + 0.14f && cur.b > cur.g + 0.12f)
                {
                    _protectedImages.Add(id);
                    continue;
                }

                if (IsInsideHullHierarchy(img.transform, _activeBatchRoot))
                {
                    _protectedImages.Add(id);
                    continue;
                }

                if (IsProtectedArtwork(img, cur))
                {
                    _protectedImages.Add(id);
                    continue;
                }

                if (TryComputeTargetColor(img, cur, _activeBatchIsPopup, out Color target, out bool hideGradientOverlay))
                {
                    if (hideGradientOverlay)
                    {
                        img.color = new Color(cur.r, cur.g, cur.b, 0f);
                        _styledImages[id] = img.color;
                    }
                    else
                    {
                        img.color = target;
                        _styledImages[id] = target;
                    }
                    _styledCount++;
                }
                else
                {
                    _protectedImages.Add(id);
                }
            }

            if (_activeBatchIndex >= length)
            {
                if (_activeBatchRoot != null)
                    _scannedWindowChildCount[_activeBatchRoot.gameObject.GetInstanceID()] = _activeBatchTargetSig;
                if (!_loggedFirstReskin && _styledCount > before)
                {
                    _loggedFirstReskin = true;
                    MatchCenterPlugin.LogSource?.LogInfo($"[HullMatchCenter] Global UI reskin applied to {_styledCount} vanilla UI surface(s) (time-sliced).");
                }
                _activeBatch = null;
                _activeBatchRoot = null;
                _activeBatchIndex = 0;
            }
        }

        private static bool IsInsideHullHierarchy(Transform t, Transform stopAt)
        {
            var cur = t;
            int guard = 0;
            while (cur != null && cur != stopAt && guard++ < 12)
            {
                string n = cur.name ?? "";
                if (n.StartsWith("Hull", StringComparison.OrdinalIgnoreCase))
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool IsProtectedArtwork(Image img, Color c)
        {
            string spriteName = img.sprite != null ? (img.sprite.name ?? "") : "";
            bool isKnownChromeSprite = IsKnownChromeSpriteName(spriteName);

            // Fast reject near-white non-chrome sprites BEFORE calling expensive GetComponent<ImageLoader>()!
            if (!isKnownChromeSprite && img.sprite != null && c.r > 0.78f && c.g > 0.78f && c.b > 0.78f)
                return true;

            string objName = img.gameObject.name ?? "";
            string parentName = img.transform.parent != null ? (img.transform.parent.name ?? "") : "";

            if (!isKnownChromeSprite && (LooksLikeArtworkName(objName) || LooksLikeArtworkName(parentName)))
                return true;

            if (IsSemanticStatusIndicator(objName, parentName))
                return true;

            if (img.GetComponent<ImageLoader>() != null)
                return true;

            return false;
        }

        private static bool IsKnownChromeSpriteName(string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName)) return true;
            return spriteName.StartsWith("Window001", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Popup002", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("SPR_HUD_", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Btn01", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Background", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("UISprite", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("InputField", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Panel", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Square", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Rounded", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Box", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.StartsWith("Card", StringComparison.OrdinalIgnoreCase) ||
                   spriteName.IndexOf("Blur", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spriteName.IndexOf("Gradient", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spriteName.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spriteName.IndexOf("Frame", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LooksLikeArtworkName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Logo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Flag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Country", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Photo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Avatar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Portrait", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Face", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Trophy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Cup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Medal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Star", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("MapImg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("MapBg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("MapPreview", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Kit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Jersey", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Gear", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("SponsorImg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsSemanticStatusIndicator(string objName, string parentName)
        {
            string combined = objName + "|" + parentName;
            return combined.IndexOf("GreenBg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("YellowBg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("OrangeBg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("RedBg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Physical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Mental", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Morale", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Energy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Health", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Rating", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Progress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Alert", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Warning", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Checkmark", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Online", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combined.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryComputeTargetColor(Image img, Color cur, bool isPopup, out Color target, out bool hideGradient)
        {
            target = cur;
            hideGradient = false;

            string objName = img.gameObject.name ?? "";
            string spriteName = img.sprite != null ? (img.sprite.name ?? "") : "";

            if (spriteName.IndexOf("SPR_HUD_MilitaryCombat_Gradient_Outwards", StringComparison.OrdinalIgnoreCase) >= 0 ||
                spriteName.IndexOf("SPR_HUD_MilitaryCombat_Shadow_Octagon", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hideGradient = true;
                return true;
            }

            if (isPopup && (objName.Equals("invis", StringComparison.OrdinalIgnoreCase) ||
                            objName.Equals("blocker", StringComparison.OrdinalIgnoreCase) ||
                            objName.Equals("Bg", StringComparison.OrdinalIgnoreCase)) &&
                cur.r < 0.15f && cur.g < 0.15f && cur.b < 0.15f)
            {
                target = new Color(0.024f, 0.028f, 0.105f, Mathf.Clamp(cur.a, 0.58f, 0.80f));
                return true;
            }

            if (spriteName.IndexOf("Window001", StringComparison.OrdinalIgnoreCase) >= 0 ||
                spriteName.IndexOf("Popup002", StringComparison.OrdinalIgnoreCase) >= 0 ||
                objName.IndexOf("BlurBg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                objName.IndexOf("BGBlur", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (img.material != null && img.material.name != null &&
                    img.material.name.IndexOf("blur", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    img.material = null;
                }
                float alpha = isPopup ? 0.96f : Mathf.Clamp(cur.a, 0.86f, 0.96f);
                target = new Color(0.082f, 0.092f, 0.315f, alpha);
                return true;
            }

            bool isVanillaGreen = (cur.g > cur.r + 0.10f && cur.g > cur.b + 0.06f) ||
                                  spriteName.Equals("Btn01Green", StringComparison.OrdinalIgnoreCase);

            if (isVanillaGreen)
            {
                if (spriteName.StartsWith("Btn01", StringComparison.OrdinalIgnoreCase) ||
                    img.GetComponent<Button>() != null ||
                    (img.transform.parent != null && img.transform.parent.GetComponent<Button>() != null))
                {
                    Color accent = UiTheme.GetPrimaryAccent();
                    target = new Color(accent.r, accent.g, accent.b, Mathf.Clamp(cur.a, 0.88f, 1f));
                    return true;
                }

                if (objName.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Grad", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    target = new Color(0.24f, 0.28f, 0.72f, cur.a * 0.55f);
                    return true;
                }
            }

            float maxC = Mathf.Max(cur.r, Mathf.Max(cur.g, cur.b));
            float minC = Mathf.Min(cur.r, Mathf.Min(cur.g, cur.b));
            float sat = maxC > 0.001f ? (maxC - minC) / maxC : 0f;
            float lum = 0.299f * cur.r + 0.587f * cur.g + 0.114f * cur.b;

            bool isNeutralOrCoolGrey = sat <= 0.42f && maxC <= 0.55f;
            bool isChromeBtn = spriteName.StartsWith("Btn01", StringComparison.OrdinalIgnoreCase) && sat <= 0.55f;

            if (isNeutralOrCoolGrey || isChromeBtn)
            {
                if (lum < 0.07f)
                    target = new Color(0.042f, 0.048f, 0.195f, cur.a);
                else if (lum < 0.14f)
                    target = new Color(0.078f, 0.088f, 0.305f, cur.a);
                else if (lum < 0.22f)
                    target = new Color(0.106f, 0.118f, 0.372f, cur.a);
                else if (lum < 0.34f)
                    target = new Color(0.142f, 0.158f, 0.455f, cur.a);
                else
                    target = new Color(0.215f, 0.235f, 0.565f, cur.a);
                return true;
            }

            if (IsKnownChromeSpriteName(spriteName) && !string.IsNullOrEmpty(spriteName) &&
                sat <= 0.18f && maxC > 0.55f && LooksLikeSurfaceObjName(objName))
            {
                target = new Color(0.46f, 0.50f, 0.96f, cur.a);
                return true;
            }

            if (spriteName.IndexOf("Outline", StringComparison.OrdinalIgnoreCase) >= 0 ||
                objName.IndexOf("Border", StringComparison.OrdinalIgnoreCase) >= 0 ||
                objName.IndexOf("Line", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (sat <= 0.25f && cur.a <= 0.55f)
                {
                    target = new Color(0.663f, 0.675f, 0.867f, Mathf.Clamp(cur.a, 0.14f, 0.28f));
                    return true;
                }
            }

            return false;
        }

        private static bool LooksLikeSurfaceObjName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("bg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Back", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Panel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Card", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Holder", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Box", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Frame", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Row", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Input", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Drop", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ColorsEqual(Color32 a, Color32 b)
        {
            return Math.Abs(a.r - b.r) <= 2 &&
                   Math.Abs(a.g - b.g) <= 2 &&
                   Math.Abs(a.b - b.b) <= 2 &&
                   Math.Abs(a.a - b.a) <= 2;
        }
    }
}
