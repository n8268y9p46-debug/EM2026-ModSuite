using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using BepInEx.Logging;
using EM.ZhAndVrsPatch;
using HarmonyLib;
using UnityEngine;

namespace EM.ClubAndTourneySuite
{
    // =========================================================================
    // TROPHY CUSTOMIZATION MODULE (Tier 1 CupId + Material Tint + Tier 3 .OBJ Slot)
    // =========================================================================
    public sealed class TrophyStyleDef
    {
        public string ColorHex { get; set; } = "#E2E8F0";
        public float Metallic { get; set; } = 0.90f;
        public float Smoothness { get; set; } = 0.85f;
        public float Scale { get; set; } = 1.0f;
    }

    public sealed class TrophyOverrideDef
    {
        public string CupId { get; set; }
        public string Style { get; set; }
        public string ObjFile { get; set; }
    }

    public sealed class TrophyStylesConfig
    {
        public Dictionary<string, TrophyStyleDef> Styles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, TrophyOverrideDef> TournamentCupOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static class TrophyCustomizationModule
    {
        private static ManualLogSource _log;
        private static TrophyStylesConfig _cfg = new();
        private static readonly Dictionary<string, Mesh> _objMeshCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Texture2D> _objTexCache = new(StringComparer.OrdinalIgnoreCase);
        private static string ConfigPath => Path.Combine(SuiteConfig.ModSuiteDir, "trophy_styles.json");
        public static string CustomTrophiesDir => Path.Combine(SuiteConfig.ModSuiteDir, "custom_trophies");
        public static int CustomizedTrophiesCount { get; private set; }

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            Reload();
            try
            {
                var buildTrophy = AccessTools.Method(typeof(TrophyRoomStage), nameof(TrophyRoomStage.BuildTrophy));
                if (buildTrophy != null)
                {
                    harmony.Patch(buildTrophy,
                        prefix: new HarmonyMethod(typeof(TrophyCustomizationModule), nameof(OnBuildTrophyPrefix)),
                        postfix: new HarmonyMethod(typeof(TrophyCustomizationModule), nameof(OnBuildTrophyPostfix)));
                    _log.LogInfo($"[TrophyCustom] Hooked TrophyRoomStage.BuildTrophy (Styles={_cfg.Styles.Count}, Overrides={_cfg.TournamentCupOverrides.Count}).");
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[TrophyCustom] Hook failed: {ex.Message}");
            }
        }

        public static void Reload()
        {
            Directory.CreateDirectory(SuiteConfig.ModSuiteDir);
            Directory.CreateDirectory(CustomTrophiesDir);
            try
            {
                if (File.Exists(ConfigPath))
                    _cfg = JsonSerializer.Deserialize<TrophyStylesConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8)) ?? new();
            }
            catch (Exception ex) { _log?.LogWarning($"[TrophyCustom] Failed loading trophy_styles.json: {ex.Message}"); }
        }

        private static TrophyOverrideDef FindOverride(TrophyRoomEntry entry)
        {
            if (entry == null || _cfg?.TournamentCupOverrides == null) return null;
            if (!string.IsNullOrEmpty(entry.LogoKey) && _cfg.TournamentCupOverrides.TryGetValue(entry.LogoKey, out var byLogo))
                return byLogo;
            if (!string.IsNullOrEmpty(entry.TournamentName))
            {
                if (_cfg.TournamentCupOverrides.TryGetValue(entry.TournamentName, out var byName))
                    return byName;
                foreach (var kv in _cfg.TournamentCupOverrides)
                    if (entry.TournamentName.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                        return kv.Value;
            }
            return null;
        }

        private static void OnBuildTrophyPrefix(TrophyRoomEntry entry)
        {
            if (!SuiteConfig.EnableTrophyCustomization.Value || entry == null) return;
            try
            {
                var ov = FindOverride(entry);
                if (ov != null && !string.IsNullOrEmpty(ov.CupId))
                {
                    entry.CupId = ov.CupId;
                }
            }
            catch { }
        }

        private static void OnBuildTrophyPostfix(TrophyRoomStage __instance, TrophyRoomEntry entry, float height, ref Transform __result)
        {
            if (!SuiteConfig.EnableTrophyCustomization.Value || entry == null || __result == null) return;
            try
            {
                var ov = FindOverride(entry);

                // Tier 3 slot: check for custom external .obj 3D trophy model in custom_trophies/
                string objPath = ResolveCustomObjPath(entry, ov);
                if (!string.IsNullOrEmpty(objPath) && File.Exists(objPath))
                {
                    if (TryReplaceWithObjModel(__instance, __result, objPath, ov, height))
                    {
                        CustomizedTrophiesCount++;
                        return;
                    }
                }

                // Tier 1: runtime material tinting & metallic/smoothness/scale variant
                if (ov != null && !string.IsNullOrEmpty(ov.Style) && _cfg.Styles.TryGetValue(ov.Style, out var style))
                {
                    ApplyMaterialStyle(__result, style);
                    CustomizedTrophiesCount++;
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[TrophyCustom] Postfix error for {entry?.TournamentName}: {ex.Message}");
            }
        }

        private static string ResolveCustomObjPath(TrophyRoomEntry entry, TrophyOverrideDef ov)
        {
            if (!Directory.Exists(CustomTrophiesDir)) return null;
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(ov?.ObjFile)) candidates.Add(ov.ObjFile);
            if (!string.IsNullOrEmpty(entry.LogoKey)) candidates.Add(entry.LogoKey + ".obj");
            if (!string.IsNullOrEmpty(entry.TournamentName)) candidates.Add(entry.TournamentName + ".obj");
            foreach (var c in candidates)
            {
                string safe = c.Replace('/', '_').Replace('\\', '_');
                string full = Path.Combine(CustomTrophiesDir, safe);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        private static void ApplyMaterialStyle(Transform root, TrophyStyleDef style)
        {
            if (root == null || style == null) return;
            if (!ColorUtility.TryParseHtmlString(style.ColorHex, out var tint))
                tint = Color.white;

            if (Math.Abs(style.Scale - 1.0f) > 0.005f)
                root.localScale = root.localScale * Math.Clamp(style.Scale, 0.7f, 1.35f);

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var mats = r.materials;
                if (mats == null) continue;
                for (int j = 0; j < mats.Length; j++)
                {
                    var mat = mats[j];
                    if (mat == null) continue;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", style.Metallic);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", style.Smoothness);
                }
            }
        }

        private static bool TryReplaceWithObjModel(TrophyRoomStage stage, Transform holder, string objPath, TrophyOverrideDef ov, float targetHeight)
        {
            var mesh = LoadOrGetObjMesh(objPath);
            if (mesh == null) return false;

            // Hide vanilla trophy children
            for (int i = 0; i < holder.childCount; i++)
            {
                var ch = holder.GetChild(i);
                if (ch != null) ch.gameObject.SetActive(false);
            }

            var go = new GameObject("CustomObjTrophy");
            go.transform.SetParent(holder, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();

            Color tint = new Color(0.88f, 0.72f, 0.28f, 1f);
            float metallic = 0.92f, smoothness = 0.85f;
            if (ov != null && !string.IsNullOrEmpty(ov.Style) && _cfg.Styles.TryGetValue(ov.Style, out var style))
            {
                if (ColorUtility.TryParseHtmlString(style.ColorHex, out var c)) tint = c;
                metallic = style.Metallic;
                smoothness = style.Smoothness;
            }

            var mat = stage.MakeMaterial(tint, metallic, smoothness);
            string texPath = Path.ChangeExtension(objPath, ".png");
            if (File.Exists(texPath))
            {
                try
                {
                    if (!_objTexCache.TryGetValue(texPath, out var tex) || tex == null)
                    {
                        tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (ImageConversion.LoadImage(tex, File.ReadAllBytes(texPath)))
                            _objTexCache[texPath] = tex;
                        else
                        {
                            UnityEngine.Object.Destroy(tex);
                            tex = null;
                        }
                    }
                    if (tex != null) TrophyRoomStage.SetTexture(mat, tex);
                }
                catch { }
            }
            mr.sharedMaterial = mat;

            // Scale imported 3D model via native FitToHeight.
            TrophyRoomStage.FitToHeight(go.transform, targetHeight);
            _log?.LogInfo($"[TrophyCustom] Loaded custom 3D OBJ trophy: {Path.GetFileName(objPath)}");
            return true;
        }

        private static Mesh LoadOrGetObjMesh(string path)
        {
            if (_objMeshCache.TryGetValue(path, out var cached) && cached != null) return cached;
            try
            {
                var rawV = new List<Vector3>();
                var rawVt = new List<Vector2>();
                var outV = new List<Vector3>();
                var outVt = new List<Vector2>();
                var tris = new List<int>();

                foreach (var rawLine in File.ReadLines(path))
                {
                    var line = rawLine.Trim();
                    if (line.Length < 2 || line[0] == '#') continue;
                    var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p[0] == "v" && p.Length >= 4)
                    {
                        rawV.Add(new Vector3(
                            float.Parse(p[1], CultureInfo.InvariantCulture),
                            float.Parse(p[2], CultureInfo.InvariantCulture),
                            float.Parse(p[3], CultureInfo.InvariantCulture)));
                    }
                    else if (p[0] == "vt" && p.Length >= 3)
                    {
                        rawVt.Add(new Vector2(
                            float.Parse(p[1], CultureInfo.InvariantCulture),
                            float.Parse(p[2], CultureInfo.InvariantCulture)));
                    }
                    else if (p[0] == "f" && p.Length >= 4)
                    {
                        int firstIdx = outV.Count;
                        int polyCount = p.Length - 1;
                        for (int i = 1; i <= polyCount; i++)
                        {
                            var seg = p[i].Split('/');
                            int vi = int.Parse(seg[0], CultureInfo.InvariantCulture);
                            vi = vi < 0 ? rawV.Count + vi : vi - 1;
                            outV.Add(vi >= 0 && vi < rawV.Count ? rawV[vi] : Vector3.zero);

                            int ti = (seg.Length > 1 && !string.IsNullOrEmpty(seg[1])) ? int.Parse(seg[1], CultureInfo.InvariantCulture) : 0;
                            if (ti != 0)
                            {
                                ti = ti < 0 ? rawVt.Count + ti : ti - 1;
                                outVt.Add(ti >= 0 && ti < rawVt.Count ? rawVt[ti] : Vector2.zero);
                            }
                            else outVt.Add(Vector2.zero);
                        }
                        for (int i = 1; i < polyCount - 1; i++)
                        {
                            tris.Add(firstIdx);
                            tris.Add(firstIdx + i);
                            tris.Add(firstIdx + i + 1);
                        }
                    }
                }

                if (outV.Count == 0 || tris.Count == 0) return null;
                var mesh = new Mesh();
                mesh.name = Path.GetFileNameWithoutExtension(path);
                if (outV.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(outV.ToArray());
                mesh.SetUVs(0, outVt.ToArray());
                mesh.SetTriangles(tris.ToArray(), 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                _objMeshCache[path] = mesh;
                return mesh;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[TrophyCustom] Failed parsing OBJ {path}: {ex.Message}");
                return null;
            }
        }
    }

    // =========================================================================
    // GODPANEL F9 UNIFIED INTEGRATION + FULL CHINESE LOCALIZATION MODULE
    // =========================================================================
    public static class GodPanelBridgeModule
    {
        private static ManualLogSource _log;
        private static Harmony _harmony;
        private static Type _gpType;
        private static Type _gpPluginType;
        private static FieldInfo _fVisible;
        private static FieldInfo _fLiveVisible;
        private static FieldInfo _fMatchVisible;
        private static FieldInfo _fChineseLocalization;
        private static FieldInfo _fDebugModeConfig;
        private static MethodInfo _mSetGameUiBlocked;
        private static PropertyInfo _pInternalInputAccess;
        private static PropertyInfo _pOverlayInputBlocked;
        private static object _gpInstance;
        private static bool _liveDictInjected;
        private static Dictionary<string, string> _zhOverrides = new(StringComparer.OrdinalIgnoreCase);

        private static string ZhPath => Path.Combine(SuiteConfig.ModSuiteDir, "godpanel_zh.json");
        public static bool IsGodPanelPresent => _gpType != null;

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
            ReloadDictionary();
            TryConnect(quietIfMissing: false);
        }

        private static Type FindTypeNoScan(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;
            var direct = Type.GetType(typeName, throwOnError: false);
            if (direct != null) return direct;
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                var asm = assemblies[i];
                if (asm == null) continue;
                try
                {
                    var found = asm.GetType(typeName, throwOnError: false, ignoreCase: false);
                    if (found != null) return found;
                }
                catch { }
            }
            return null;
        }

        public static bool TryConnect(bool quietIfMissing = true)
        {
            if (_gpType != null)
            {
                TryResolveLiveInstanceAndInject();
                return true;
            }
            if (_harmony == null) return false;

            try
            {
                _gpType = FindTypeNoScan("ESM26.GodPanel.GodPanelBehaviour");
                if (_gpType == null)
                {
                    if (!quietIfMissing)
                        _log?.LogInfo("[GodPanelBridge] ESM26.GodPanel not yet loaded; will auto-retry after chainloader finishes.");
                    return false;
                }

                const BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                const BindingFlags sbf = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                _fVisible = _gpType.GetField("_visible", bf);
                _fLiveVisible = _gpType.GetField("_liveEditorVisible", bf);
                _fMatchVisible = _gpType.GetField("_matchInspectorVisible", bf);
                _fChineseLocalization = _gpType.GetField("_chineseLocalization", bf);
                _mSetGameUiBlocked = _gpType.GetMethod("SetGameUiBlocked", bf);
                _pInternalInputAccess = _gpType.GetProperty("InternalInputAccess", sbf);
                _pOverlayInputBlocked = _gpType.GetProperty("OverlayInputBlocked", sbf);
                _gpPluginType = FindTypeNoScan("ESM26.GodPanel.GodPanelPlugin");
                if (_gpPluginType != null)
                    _fDebugModeConfig = _gpPluginType.GetField("DebugModeConfig", sbf);

                // Hook GodPanel lifecycle + localization + visual button text
                PatchSafe(_harmony, "DrawInternal", prefix: nameof(OnGodPanelDrawPrefix));
                PatchSafe(_harmony, "LoadLocalizationFile", postfix: nameof(OnLoadLocalizationPostfix));
                PatchSafe(_harmony, "Translate", postfix: nameof(OnTranslatePostfix));
                PatchSafe(_harmony, "DrawButtonVisual", prefix: nameof(OnDrawButtonVisualPrefix));
                PatchSafe(_harmony, "DrawButtonStyled", prefix: nameof(OnDrawButtonStyledPrefix));

                TryResolveLiveInstanceAndInject();
                _log?.LogInfo($"[GodPanelBridge] Connected to ESM26.GodPanel (F9 unified switcher + {_zhOverrides.Count} ZH/VRS rules active).");
                return true;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[GodPanelBridge] Init error: {ex.Message}");
                return false;
            }
        }

        private static void TryResolveLiveInstanceAndInject()
        {
            try
            {
                if (_gpType == null) return;
                if (_gpInstance == null)
                {
                    var il2cppType = Il2CppInterop.Runtime.Il2CppType.From(_gpType, false);
                    if (il2cppType != null)
                    {
                        var found = UnityEngine.Object.FindObjectOfType(il2cppType);
                        if (found != null) _gpInstance = found;
                    }
                }
                if (_gpInstance != null && !_liveDictInjected && _fChineseLocalization != null)
                {
                    var dict = _fChineseLocalization.GetValue(_gpInstance) as Dictionary<string, string>;
                    if (dict != null)
                    {
                        InjectChineseOverridesInto(dict);
                        _liveDictInjected = true;
                        _log?.LogInfo($"[GodPanelBridge] Injected {_zhOverrides.Count} ZH/VRS entries into live GodPanel Chinese dictionary.");
                    }
                }
            }
            catch { }
        }

        private static void InjectChineseOverridesInto(Dictionary<string, string> table)
        {
            if (table == null) return;
            foreach (var kv in _zhOverrides)
                table[kv.Key] = kv.Value;
            var keys = table.Keys.ToList();
            foreach (var k in keys)
            {
                var v = table[k];
                if (!string.IsNullOrEmpty(v))
                    table[k] = TextTransformer.ApplyVrsRealism(v);
            }
        }

        public static void ReloadDictionary()
        {
            try
            {
                if (File.Exists(ZhPath))
                {
                    var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ZhPath, Encoding.UTF8));
                    _zhOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (raw != null)
                        foreach (var kv in raw)
                            if (!kv.Key.StartsWith("_")) _zhOverrides[kv.Key] = kv.Value;
                }
                _liveDictInjected = false;
                TryResolveLiveInstanceAndInject();
            }
            catch (Exception ex) { _log?.LogWarning($"[GodPanelBridge] Failed loading godpanel_zh.json: {ex.Message}"); }
        }

        private static void PatchSafe(Harmony harmony, string methodName, string prefix = null, string postfix = null)
        {
            try
            {
                var m = AccessTools.Method(_gpType, methodName);
                if (m == null) return;
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(GodPanelBridgeModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(GodPanelBridgeModule), postfix) : null);
            }
            catch (Exception ex) { _log?.LogWarning($"[GodPanelBridge] Patch {methodName} failed: {ex.Message}"); }
        }

        private static void OnGodPanelDrawPrefix(object __instance)
        {
            if (__instance != null)
            {
                _gpInstance = __instance;
                if (!_liveDictInjected) TryResolveLiveInstanceAndInject();
            }
        }

        private static void OnLoadLocalizationPostfix(string language, Dictionary<string, string> table)
        {
            if (table == null) return;
            try
            {
                if (string.Equals(language, "Chinese", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var kv in _zhOverrides)
                        table[kv.Key] = kv.Value;
                }
                // Apply VRS realism across all keys in GodPanel localization table
                var keys = table.Keys.ToList();
                foreach (var k in keys)
                {
                    var v = table[k];
                    if (!string.IsNullOrEmpty(v))
                        table[k] = TextTransformer.ApplyVrsRealism(v);
                }
            }
            catch { }
        }

        private static void OnTranslatePostfix(string english, ref string __result)
        {
            try
            {
                if (!string.IsNullOrEmpty(english) && _zhOverrides.TryGetValue(english.Trim(), out var exact))
                {
                    __result = exact;
                    return;
                }
                if (!string.IsNullOrEmpty(__result))
                {
                    if (_zhOverrides.TryGetValue(__result.Trim(), out var mapped))
                        __result = mapped;
                    __result = TextTransformer.ApplyVrsRealism(__result);
                }
            }
            catch { }
        }

        private static void OnDrawButtonVisualPrefix(ref string text)
        {
            text = TranslateGodPanelRawText(text);
        }

        private static void OnDrawButtonStyledPrefix(ref string text)
        {
            text = TranslateGodPanelRawText(text);
        }

        private static string TranslateGodPanelRawText(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            string t = s.Trim();
            if (_zhOverrides.TryGetValue(t, out var hit)) return hit;
            return TextTransformer.ApplyVrsRealism(s);
        }

        public static bool IsAnyGodPanelOpen()
        {
            if (_gpInstance == null) return false;
            try
            {
                bool v1 = _fVisible != null && (bool)_fVisible.GetValue(_gpInstance);
                bool v2 = _fLiveVisible != null && (bool)_fLiveVisible.GetValue(_gpInstance);
                bool v3 = _fMatchVisible != null && (bool)_fMatchVisible.GetValue(_gpInstance);
                return v1 || v2 || v3;
            }
            catch { return false; }
        }

        public static bool CheckKeyDownBypassingGodPanel(KeyCode key)
        {
            if (_pInternalInputAccess == null)
                return Input.GetKeyDown(key);

            bool prev = false;
            try
            {
                prev = (bool)_pInternalInputAccess.GetValue(null);
                _pInternalInputAccess.SetValue(null, true);
                return Input.GetKeyDown(key);
            }
            catch
            {
                return Input.GetKeyDown(key);
            }
            finally
            {
                try { _pInternalInputAccess.SetValue(null, prev); } catch { }
            }
        }

        public static bool CheckMouseUpBypassingGodPanel(int button)
        {
            if (_pInternalInputAccess == null)
                return Input.GetMouseButtonUp(button);

            bool prev = false;
            try
            {
                prev = (bool)_pInternalInputAccess.GetValue(null);
                _pInternalInputAccess.SetValue(null, true);
                return Input.GetMouseButtonUp(button);
            }
            catch
            {
                return Input.GetMouseButtonUp(button);
            }
            finally
            {
                try { _pInternalInputAccess.SetValue(null, prev); } catch { }
            }
        }

        public static void CloseAllGodPanels()
        {
            if (_gpInstance == null) return;
            try
            {
                _fVisible?.SetValue(_gpInstance, false);
                _fLiveVisible?.SetValue(_gpInstance, false);
                _fMatchVisible?.SetValue(_gpInstance, false);
                try { _mSetGameUiBlocked?.Invoke(_gpInstance, new object[] { false }); } catch { }
                try { _pOverlayInputBlocked?.SetValue(null, false); } catch { }
            }
            catch { }
        }

        public static bool OpenGodPanelWindow(string which)
        {
            if (_gpInstance == null) return false;
            try
            {
                CloseAllGodPanels();
                if (which == "match" && _fDebugModeConfig != null)
                {
                    // GodPanel auto-closes Match Inspector immediately when DebugModeConfig.Value is false.
                    try
                    {
                        var cfgEntry = _fDebugModeConfig.GetValue(null);
                        var valProp = cfgEntry?.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
                        if (valProp != null && valProp.CanWrite)
                            valProp.SetValue(cfgEntry, true);
                    }
                    catch { }
                }

                if (which == "main") _fVisible?.SetValue(_gpInstance, true);
                else if (which == "live") _fLiveVisible?.SetValue(_gpInstance, true);
                else if (which == "match") _fMatchVisible?.SetValue(_gpInstance, true);

                try { _mSetGameUiBlocked?.Invoke(_gpInstance, new object[] { true }); } catch { }
                return true;
            }
            catch { return false; }
        }
    }
}
