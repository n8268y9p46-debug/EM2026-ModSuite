using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace EM.ClubAndTourneySuite
{
    /// <summary>
    /// Overrides flag sprites for Hong Kong SAR (regional flag), Macau SAR (regional flag),
    /// and Taiwan / Chinese Taipei (Olympic flag) across GameManager._flags, CountriesDatabase,
    /// ImageLoaderType.FLAG, SquadPlayerRow/SquadStaffRow, TrophyRoomWindow, TournamentOverview,
    /// TournamentsRow, PopupStartDebugMatch, PopupMatchDetails, and ScheduleNextMatchMiniWindow.
    /// Also resolves tournament host flags by city when Country is "China" and City is HK/Macau/Taiwan.
    /// </summary>
    public static class RegionalFlagOverrideModule
    {
        public const string KeyHongKong = "Hong Kong";
        public const string KeyMacau = "Macau";
        public const string KeyTaiwan = "Taiwan";

        private static ManualLogSource _log;
        private static readonly Dictionary<string, Texture2D> _textures = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Sprite> _namedSprites = new(StringComparer.OrdinalIgnoreCase);
        private static IntPtr _patchedFlagsListPtr;
        private static int _patchedFlagsCount;
        private static int _patchedCountriesDbInstanceId;
        private static float _dbCheckTimer;

        private static readonly HashSet<string> HongKongCountryAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            "Hong Kong", "Hong Kong SAR", "Hong Kong, China", "Hong Kong SAR, China",
            "HK", "HKG", "香港", "中国香港", "香港特别行政区"
        };

        private static readonly HashSet<string> MacauCountryAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            "Macau", "Macao", "Macau SAR", "Macao SAR", "Macau, China", "Macao, China",
            "MO", "MAC", "澳门", "澳門", "中国澳门", "澳门特别行政区"
        };

        private static readonly HashSet<string> TaiwanCountryAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            "Taiwan", "Chinese Taipei", "Taipei", "Taiwan, Province of China", "Taiwan (Province of China)",
            "TW", "TPE", "台湾", "台灣", "中国台湾", "中华台北", "中華臺北", "台北", "臺北"
        };

        private static readonly string[] HongKongCityTokens =
        {
            "Hong Kong", "Kowloon", "Chek Lap Kok", "香港", "九龙", "九龍"
        };

        private static readonly string[] MacauCityTokens =
        {
            "Macau", "Macao", "Cotai", "Taipa", "澳门", "澳門", "路氹", "氹仔"
        };

        private static readonly string[] TaiwanCityTokens =
        {
            "Taipei", "New Taipei", "Kaohsiung", "Taichung", "Tainan", "Taoyuan", "Hsinchu", "Taiwan",
            "台北", "臺北", "新北", "高雄", "台中", "臺中", "台南", "臺南", "桃园", "桃園", "新竹", "台湾", "台灣"
        };

        private static string LocalLowFlagsDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "CustomAssets", "Flags");

        private static string ConfigFlagsDir => Path.Combine(SuiteConfig.ModSuiteDir, "flags");

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            LoadFlagTextures();

            PatchSafe(harmony, typeof(ImageLoader), nameof(ImageLoader.Init),
                new[] { typeof(string), typeof(ImageLoaderType), typeof(bool) },
                postfix: nameof(OnImageLoaderInitPostfix));

            PatchSafe(harmony, typeof(TrophyRoomWindow), nameof(TrophyRoomWindow.Show),
                new[] { typeof(int), typeof(bool) },
                postfix: nameof(OnTrophyRoomShowPostfix));

            PatchSafe(harmony, typeof(TournamentOverview), nameof(TournamentOverview.SetupMainInfo),
                null,
                postfix: nameof(OnTournamentOverviewSetupPostfix));

            PatchSafe(harmony, typeof(TournamentsRow), nameof(TournamentsRow.Init),
                new[] { typeof(DataTournament), typeof(Color) },
                postfix: nameof(OnTournamentsRowInitPostfix));

            PatchSafe(harmony, typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init),
                null,
                postfix: nameof(OnPopupStartDebugMatchInitPostfix));

            PatchSafe(harmony, typeof(PopupMatchDetails), nameof(PopupMatchDetails.Init),
                new[] { typeof(string) },
                postfix: nameof(OnPopupMatchDetailsInitPostfix));

            PatchSafe(harmony, typeof(ScheduleNextMatchMiniWindow), nameof(ScheduleNextMatchMiniWindow.Renew),
                null,
                postfix: nameof(OnScheduleNextMatchRenewPostfix));

            PatchSafe(harmony, typeof(SquadPlayerRow), nameof(SquadPlayerRow.Init),
                new[] { typeof(DataPlayer) },
                postfix: nameof(OnSquadPlayerRowInitPostfix));

            PatchSafe(harmony, typeof(SquadStaffRow), nameof(SquadStaffRow.Init),
                new[] { typeof(DataStaff) },
                postfix: nameof(OnSquadStaffRowInitPostfix));

            EnsureVanillaDatabasesPatched();
            _log?.LogInfo($"[RegionalFlags] Ready (loaded {_textures.Count}/3 flag textures: HK/MO SAR + Chinese Taipei Olympic).");
        }

        public static void Tick(float dt)
        {
            _dbCheckTimer -= dt;
            if (_dbCheckTimer > 0f) return;
            _dbCheckTimer = 1.0f;
            EnsureVanillaDatabasesPatched();
        }

        public static void Reload()
        {
            _patchedFlagsListPtr = IntPtr.Zero;
            _patchedFlagsCount = 0;
            _patchedCountriesDbInstanceId = 0;
            LoadFlagTextures();
            EnsureVanillaDatabasesPatched();
        }

        private static void PatchSafe(Harmony harmony, Type targetType, string methodName, Type[] paramTypes, string prefix = null, string postfix = null)
        {
            try
            {
                var method = paramTypes != null
                    ? AccessTools.Method(targetType, methodName, paramTypes)
                    : AccessTools.Method(targetType, methodName);
                if (method == null)
                {
                    _log?.LogWarning($"[RegionalFlags] Target method not found: {targetType.Name}.{methodName}");
                    return;
                }
                harmony.Patch(
                    method,
                    prefix: prefix != null ? new HarmonyMethod(typeof(RegionalFlagOverrideModule), prefix) : null,
                    postfix: postfix != null ? new HarmonyMethod(typeof(RegionalFlagOverrideModule), postfix) : null);
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[RegionalFlags] Hook failed on {targetType.Name}.{methodName}: {ex.Message}");
            }
        }

        private static void LoadFlagTextures()
        {
            EnsureTextureLoaded(KeyHongKong, "Hong Kong.png");
            EnsureTextureLoaded(KeyMacau, "Macau.png");
            EnsureTextureLoaded(KeyTaiwan, "Taiwan.png");
        }

        private static void EnsureTextureLoaded(string canonicalKey, string fileName)
        {
            if (_textures.TryGetValue(canonicalKey, out var existing) && existing != null)
                return;

            string path = FindFlagFile(fileName);
            if (string.IsNullOrEmpty(path))
            {
                _log?.LogWarning($"[RegionalFlags] Flag PNG not found for '{canonicalKey}' ({fileName}).");
                return;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                // Keep texture readable (markNonReadable: false) so ShirtController kit baking can read it too.
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return;
                }
                tex.name = canonicalKey;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _textures[canonicalKey] = tex;
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[RegionalFlags] Failed loading '{path}': {ex.Message}");
            }
        }

        private static string FindFlagFile(string fileName)
        {
            try
            {
                string p1 = Path.Combine(LocalLowFlagsDir, fileName);
                if (File.Exists(p1)) return p1;
                string p2 = Path.Combine(ConfigFlagsDir, fileName);
                if (File.Exists(p2)) return p2;
            }
            catch { }
            return null;
        }

        public static bool TryGetFlagSprite(string canonicalKey, out Sprite sprite, string spriteNameOverride = null)
        {
            sprite = null;
            if (string.IsNullOrEmpty(canonicalKey)) return false;

            string nameKey = string.IsNullOrEmpty(spriteNameOverride) ? canonicalKey : spriteNameOverride;
            if (_namedSprites.TryGetValue(nameKey, out var cached) && cached != null)
            {
                sprite = cached;
                return true;
            }

            if (!_textures.TryGetValue(canonicalKey, out var tex) || tex == null)
            {
                LoadFlagTextures();
                if (!_textures.TryGetValue(canonicalKey, out tex) || tex == null)
                    return false;
            }

            try
            {
                var sp = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
                sp.name = nameKey;
                sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _namedSprites[nameKey] = sp;
                sprite = sp;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryResolveCountryFlagKey(string rawCountry, out string canonicalKey)
        {
            canonicalKey = null;
            if (string.IsNullOrWhiteSpace(rawCountry)) return false;
            string s = rawCountry.Trim();
            if (HongKongCountryAliases.Contains(s)) { canonicalKey = KeyHongKong; return true; }
            if (MacauCountryAliases.Contains(s)) { canonicalKey = KeyMacau; return true; }
            if (TaiwanCountryAliases.Contains(s)) { canonicalKey = KeyTaiwan; return true; }
            return false;
        }

        public static bool TryResolveCityFlagKey(string rawCity, out string canonicalKey)
        {
            canonicalKey = null;
            if (string.IsNullOrWhiteSpace(rawCity)) return false;
            string s = rawCity.Trim();
            for (int i = 0; i < HongKongCityTokens.Length; i++)
                if (s.IndexOf(HongKongCityTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                { canonicalKey = KeyHongKong; return true; }
            for (int i = 0; i < MacauCityTokens.Length; i++)
                if (s.IndexOf(MacauCityTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                { canonicalKey = KeyMacau; return true; }
            for (int i = 0; i < TaiwanCityTokens.Length; i++)
                if (s.IndexOf(TaiwanCityTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                { canonicalKey = KeyTaiwan; return true; }
            return false;
        }

        public static bool TryResolveTournamentFlagKey(string country, string city, out string canonicalKey)
        {
            // City takes precedence so SAR/Taiwan host cities under Country="China" still show their regional/Olympic flag.
            if (TryResolveCityFlagKey(city, out canonicalKey)) return true;
            if (TryResolveCountryFlagKey(country, out canonicalKey)) return true;
            return false;
        }

        private static void EnsureVanillaDatabasesPatched()
        {
            if (_textures.Count == 0)
                LoadFlagTextures();
            if (_textures.Count == 0)
                return;

            bool anyPatched = false;

            // 1. Patch static GameManager._flags so GetFlagByCountry returns HK/MO SAR & Chinese Taipei Olympic flags.
            try
            {
                var flags = GameManager._flags;
                if (flags != null && flags.Count > 0)
                {
                    if (flags.Pointer != _patchedFlagsListPtr || flags.Count != _patchedFlagsCount)
                    {
                        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < flags.Count; i++)
                        {
                            var obj = flags.get_Item(i);
                            if (obj == null) continue;
                            string n = obj.name ?? "";
                            if (!string.IsNullOrEmpty(n)) seenNames.Add(n);
                            if (TryResolveCountryFlagKey(n, out string canonical) &&
                                TryGetFlagSprite(canonical, out var sp, n))
                            {
                                flags.set_Item(i, sp);
                            }
                        }

                        var requiredAliases = new (string alias, string canonical)[]
                        {
                            ("Hong Kong", KeyHongKong),
                            ("Macau", KeyMacau),
                            ("Macao", KeyMacau),
                            ("Taiwan", KeyTaiwan),
                            ("Chinese Taipei", KeyTaiwan)
                        };
                        for (int i = 0; i < requiredAliases.Length; i++)
                        {
                            var (alias, canonical) = requiredAliases[i];
                            if (!seenNames.Contains(alias) && TryGetFlagSprite(canonical, out var sp, alias))
                                flags.Add(sp);
                        }

                        _patchedFlagsListPtr = flags.Pointer;
                        _patchedFlagsCount = flags.Count;
                        anyPatched = true;
                        _log?.LogInfo($"[RegionalFlags] Patched GameManager._flags (total={flags.Count}).");
                    }
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[RegionalFlags] GameManager._flags patch error: {ex.Message}");
            }

            // 2. Patch CountriesDatabase.Instance.Countries for CountrySelector, org views, and member views.
            try
            {
                var db = CountriesDatabase.Instance;
                if (db != null && db.Countries != null)
                {
                    int id = db.GetInstanceID();
                    if (id != _patchedCountriesDbInstanceId)
                    {
                        int updated = 0;
                        int added = 0;
                        bool hasHk = false, hasMo = false, hasTw = false;
                        for (int i = 0; i < db.Countries.Count; i++)
                        {
                            var cd = db.Countries.get_Item(i);
                            if (cd == null || string.IsNullOrEmpty(cd.Name)) continue;
                            if (TryResolveCountryFlagKey(cd.Name, out string canonical))
                            {
                                if (canonical == KeyHongKong) hasHk = true;
                                else if (canonical == KeyMacau) hasMo = true;
                                else if (canonical == KeyTaiwan) hasTw = true;

                                if (TryGetFlagSprite(canonical, out var sp, cd.Name))
                                {
                                    cd.Flag = sp;
                                    updated++;
                                }
                            }
                        }

                        // Remove HK/Macau/Taiwan from _blacklist if vanilla hid them from CountrySelector.
                        try
                        {
                            var bl = db._blacklist;
                            if (bl != null && bl.Count > 0)
                            {
                                for (int i = bl.Count - 1; i >= 0; i--)
                                {
                                    string bn = bl.get_Item(i);
                                    if (TryResolveCountryFlagKey(bn, out _))
                                        bl.RemoveAt(i);
                                }
                            }
                        }
                        catch { }

                        // Inject missing Macau / Taiwan (or Hong Kong) entries so Scouting/Org CountrySelector lists all three.
                        var missing = new (bool present, string name, string canonical)[]
                        {
                            (hasHk, KeyHongKong, KeyHongKong),
                            (hasMo, KeyMacau, KeyMacau),
                            (hasTw, KeyTaiwan, KeyTaiwan)
                        };
                        for (int i = 0; i < missing.Length; i++)
                        {
                            var (present, name, canonical) = missing[i];
                            if (present) continue;
                            if (TryGetFlagSprite(canonical, out var sp, name))
                            {
                                var entry = new CountryData { Name = name, Flag = sp };
                                db.Countries.Add(entry);
                                added++;
                            }
                        }

                        _patchedCountriesDbInstanceId = id;
                        anyPatched = true;
                        _log?.LogInfo($"[RegionalFlags] Patched CountriesDatabase (updated={updated}, added={added}, total={db.Countries.Count}).");
                    }
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[RegionalFlags] CountriesDatabase patch error: {ex.Message}");
            }

            if (anyPatched)
                PurgeStaleFlagSpritesFromImageLoader();
        }

        private static void PurgeStaleFlagSpritesFromImageLoader()
        {
            try
            {
                var dict = ImageLoader.RecordedSprites;
                if (dict == null) return;
                var toRemove = new List<string>();
                foreach (var kv in dict)
                {
                    string k = kv.Key ?? "";
                    if (k.IndexOf("FLAG", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        (k.IndexOf("Hong Kong", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         k.IndexOf("Macau", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         k.IndexOf("Macao", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         k.IndexOf("Taiwan", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         k.IndexOf("Taipei", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        toRemove.Add(k);
                    }
                }
                for (int i = 0; i < toRemove.Count; i++)
                    dict.Remove(toRemove[i]);
            }
            catch { }
        }

        private static void ApplyToImageLoader(ImageLoader loader, string canonicalKey)
        {
            if (loader == null || string.IsNullOrEmpty(canonicalKey)) return;
            if (!TryGetFlagSprite(canonicalKey, out var sp)) return;
            try
            {
                loader.ApplySprite(sp);
                loader.loadedDefault = false;
                if (loader._logo != null)
                {
                    loader._logo.color = Color.white;
                    loader._logo.preserveAspect = true;
                }
            }
            catch { }
        }

        // =====================================================================
        // HARMONY POSTFIXES
        // =====================================================================
        private static void OnImageLoaderInitPostfix(ImageLoader __instance, string id, ImageLoaderType type)
        {
            if (__instance == null || type != ImageLoaderType.FLAG || string.IsNullOrEmpty(id)) return;
            if (TryResolveCountryFlagKey(id, out string canonical))
                ApplyToImageLoader(__instance, canonical);
        }

        private static void OnTrophyRoomShowPostfix(TrophyRoomWindow __instance, int index)
        {
            if (__instance == null || __instance._order == null || __instance._details == null) return;
            try
            {
                if (index < 0 || index >= __instance._order.Count) return;
                var entry = __instance._order.get_Item(index);
                if (entry == null) return;
                if (!TryResolveTournamentFlagKey(entry.Country, entry.City, out string canonical)) return;
                if (!TryGetFlagSprite(canonical, out var sp)) return;

                var imgs = __instance._details.GetComponentsInChildren<Image>(true);
                if (imgs == null) return;
                for (int i = 0; i < imgs.Length; i++)
                {
                    var img = imgs[i];
                    if (img == null) continue;
                    string spName = img.sprite != null ? (img.sprite.name ?? "") : "";
                    bool matchesByName = !string.IsNullOrEmpty(spName) &&
                        (string.Equals(spName, entry.Country, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(spName, "China", StringComparison.OrdinalIgnoreCase) ||
                         TryResolveCountryFlagKey(spName, out _));
                    if (!matchesByName)
                    {
                        var rt = img.rectTransform;
                        bool matchesBySize = rt != null &&
                            Math.Abs(rt.rect.width - TrophyRoomWindow.FlagWidth) < 3f &&
                            Math.Abs(rt.rect.height - TrophyRoomWindow.FlagHeight) < 3f;
                        if (!matchesBySize) continue;
                    }
                    img.sprite = sp;
                    img.color = Color.white;
                    img.preserveAspect = true;
                    break;
                }
            }
            catch { }
        }

        private static void OnTournamentOverviewSetupPostfix(TournamentOverview __instance)
        {
            if (__instance == null || __instance._flag == null) return;
            try
            {
                var t = __instance._tournament;
                string country = t?.Country;
                string city = t?.City;
                if (string.IsNullOrEmpty(city) && __instance._place != null)
                    city = __instance._place.text;
                if (TryResolveTournamentFlagKey(country, city, out string canonical))
                    ApplyToImageLoader(__instance._flag, canonical);
            }
            catch { }
        }

        private static void OnTournamentsRowInitPostfix(TournamentsRow __instance, DataTournament tournament)
        {
            if (__instance == null || __instance._flag == null || tournament == null) return;
            try
            {
                if (TryResolveTournamentFlagKey(tournament.Country, tournament.City, out string canonical))
                    ApplyToImageLoader(__instance._flag, canonical);
            }
            catch { }
        }

        private static void OnPopupStartDebugMatchInitPostfix(PopupStartDebugMatch __instance)
        {
            if (__instance == null || __instance._placeFlag == null || __instance._currentMatch == null) return;
            try
            {
                var tour = DataTournaments.Get(__instance._currentMatch.TournamentId);
                string country = tour?.Country;
                string city = tour?.City;
                if (string.IsNullOrEmpty(city) && __instance._placeText != null)
                    city = __instance._placeText.text;
                if (TryResolveTournamentFlagKey(country, city, out string canonical))
                    ApplyToImageLoader(__instance._placeFlag, canonical);
            }
            catch { }
        }

        private static void OnPopupMatchDetailsInitPostfix(PopupMatchDetails __instance, string matchId)
        {
            if (__instance == null || __instance._placeFlag == null || string.IsNullOrEmpty(matchId)) return;
            try
            {
                var m = MatchStorage.Get(matchId);
                var tour = m != null ? DataTournaments.Get(m.TournamentId) : null;
                string country = tour?.Country;
                string city = tour?.City;
                if (string.IsNullOrEmpty(city) && __instance._placeText != null)
                    city = __instance._placeText.text;
                if (TryResolveTournamentFlagKey(country, city, out string canonical))
                    ApplyToImageLoader(__instance._placeFlag, canonical);
            }
            catch { }
        }

        private static void OnScheduleNextMatchRenewPostfix(ScheduleNextMatchMiniWindow __instance)
        {
            if (__instance == null || __instance._flag == null) return;
            try
            {
                var m = GlobalValues.CurrentMatch;
                var tour = m != null ? DataTournaments.Get(m.TournamentId) : null;
                string country = tour?.Country;
                string city = tour?.City;
                if (__instance._place != null && !string.IsNullOrEmpty(__instance._place.text) &&
                    TryResolveCityFlagKey(__instance._place.text, out string byPlace))
                {
                    ApplyToImageLoader(__instance._flag, byPlace);
                    return;
                }
                if (TryResolveTournamentFlagKey(country, city, out string canonical))
                    ApplyToImageLoader(__instance._flag, canonical);
            }
            catch { }
        }

        private static void OnSquadPlayerRowInitPostfix(SquadPlayerRow __instance, DataPlayer player)
        {
            if (__instance == null || __instance._flag == null || player == null) return;
            ApplyToFlagsComponent(__instance._flag, player.Country);
        }

        private static void OnSquadStaffRowInitPostfix(SquadStaffRow __instance, DataStaff player)
        {
            if (__instance == null || __instance._flag == null || player == null) return;
            ApplyToFlagsComponent(__instance._flag, player.Country);
        }

        private const string DedicatedFlagChildName = "HullRegionalFlagImg";

        private static void ApplyToFlagsComponent(Flags flagsComp, string country)
        {
            if (flagsComp == null) return;
            try
            {
                var existingCustom = flagsComp.transform.Find(DedicatedFlagChildName);
                if (!TryResolveCountryFlagKey(country, out string canonical) || !TryGetFlagSprite(canonical, out var sp))
                {
                    if (existingCustom != null && existingCustom.gameObject.activeSelf)
                        existingCustom.gameObject.SetActive(false);
                    return;
                }

                // Apply directly if Flags itself owns the Image component.
                var selfImg = flagsComp.GetComponent<Image>();
                if (selfImg != null && selfImg.gameObject.activeInHierarchy)
                {
                    selfImg.sprite = sp;
                    selfImg.color = Color.white;
                    selfImg.preserveAspect = true;
                    return;
                }

                // Hide any active vanilla child flag images without mutating their pooled sprites,
                // and display our dedicated child Image so pooled rows (especially Macau!) never corrupt child[0].
                var imgs = flagsComp.GetComponentsInChildren<Image>(true);
                RectTransform templateRt = null;
                if (imgs != null)
                {
                    for (int i = 0; i < imgs.Length; i++)
                    {
                        var childImg = imgs[i];
                        if (childImg == null || childImg.gameObject == flagsComp.gameObject) continue;
                        if (string.Equals(childImg.gameObject.name, DedicatedFlagChildName, StringComparison.Ordinal)) continue;
                        if (templateRt == null) templateRt = childImg.rectTransform;
                        if (childImg.gameObject.activeSelf)
                            childImg.gameObject.SetActive(false);
                    }
                }

                Image customImg;
                if (existingCustom != null)
                {
                    customImg = existingCustom.GetComponent<Image>() ?? existingCustom.gameObject.AddComponent<Image>();
                }
                else
                {
                    var go = new GameObject(DedicatedFlagChildName);
                    var rt = go.AddComponent<RectTransform>();
                    rt.SetParent(flagsComp.transform, false);
                    if (templateRt != null)
                    {
                        rt.anchorMin = templateRt.anchorMin;
                        rt.anchorMax = templateRt.anchorMax;
                        rt.pivot = templateRt.pivot;
                        rt.anchoredPosition = templateRt.anchoredPosition;
                        rt.sizeDelta = templateRt.sizeDelta;
                        rt.localScale = Vector3.one;
                    }
                    else
                    {
                        rt.anchorMin = Vector2.zero;
                        rt.anchorMax = Vector2.one;
                        rt.offsetMin = Vector2.zero;
                        rt.offsetMax = Vector2.zero;
                        rt.localScale = Vector3.one;
                    }
                    customImg = go.AddComponent<Image>();
                    customImg.raycastTarget = false;
                }

                customImg.sprite = sp;
                customImg.color = Color.white;
                customImg.preserveAspect = true;
                if (!customImg.gameObject.activeSelf)
                    customImg.gameObject.SetActive(true);
            }
            catch { }
        }
    }
}
