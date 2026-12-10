using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace EM.ClubAndTourneySuite
{
    public sealed class CustomSponsorDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Nick { get; set; }
        public string Country { get; set; }
        public string Tier { get; set; } // "S", "A", "B", "C", "D"
        public string Type { get; set; } // SponsorType enum name OR "Security" / "Telecom" (independent custom categories!)
        public string DescriptionZh { get; set; }
        public string DescriptionEn { get; set; }
    }

    /// <summary>
    /// Sponsor realism: real-world brand renaming, tier overrides, custom sponsor injection,
    /// independent custom categories (Security, Telecom, Hosting, HeavyMachinery, Charity, AI),
    /// 9-sponsor slot expansion, and Major-cycle quest rotation.
    /// </summary>
    public static class SponsorRealismModule
    {
        public const int MaxSponsorSlots = 9;
        public const int SecurityCategoryCode = 15;
        public const int TelecomCategoryCode = 16;
        public const int HostingCategoryCode = 17;
        public const int HeavyMachineryCategoryCode = 18;
        public const int CharityCategoryCode = 19;
        public const int AiCategoryCode = 20;
        public const int CharityMinMonthlyIncome = 50;
        public const int CharityMaxMonthlyIncome = 200;
        public const SponsorType SecuritySentinelType = (SponsorType)SecurityCategoryCode;
        public const SponsorType TelecomSentinelType = (SponsorType)TelecomCategoryCode;
        public const SponsorType HostingSentinelType = (SponsorType)HostingCategoryCode;
        public const SponsorType HeavyMachinerySentinelType = (SponsorType)HeavyMachineryCategoryCode;
        public const SponsorType CharitySentinelType = (SponsorType)CharityCategoryCode;
        public const SponsorType AiSentinelType = (SponsorType)AiCategoryCode;

        private static readonly Color SecurityBadgeColor = new(0.08f, 0.56f, 0.44f, 1f);
        private static readonly Color TelecomBadgeColor = new(0.04f, 0.48f, 0.78f, 1f);
        private static readonly Color HostingBadgeColor = new(0.40f, 0.30f, 0.84f, 1f);
        private static readonly Color HeavyMachineryBadgeColor = new(0.84f, 0.44f, 0.08f, 1f);
        private static readonly Color CharityBadgeColor = new(0.86f, 0.28f, 0.46f, 1f);
        private static readonly Color AiBadgeColor = new(0.18f, 0.42f, 0.92f, 1f);

        private static readonly HashSet<string> VanillaSecurityBrandNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Kaspersky", "Kaspersec",
            "Palo Alto Networks", "Palo-Alt Net",
            "Fortinet", "Fortnett",
            "CrowdStrike", "MobStrike"
        };

        private static ManualLogSource _log;
        private static Dictionary<string, string> _realNames = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _tierOverrides = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _realCountries = new(StringComparer.OrdinalIgnoreCase);
        private static List<CustomSponsorDef> _customSponsors = new();
        private static Dictionary<string, CustomSponsorDef> _customById = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _securitySponsorIds = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _telecomSponsorIds = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _hostingSponsorIds = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _heavyMachinerySponsorIds = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _charitySponsorIds = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _aiSponsorIds = new(StringComparer.OrdinalIgnoreCase);
        private static List<(Regex rx, string rep)> _descReplaceRules = new();
        private static readonly Dictionary<string, Texture2D> _shirtTexCache = new(StringComparer.OrdinalIgnoreCase);
        // Selected SponsorType per SponsorFilterValues pointer read from UI controls.
        private static readonly Dictionary<IntPtr, SponsorType?> _trackedFilterType = new();
        private static SponsorFiltersPanel _activeFiltersPanel;
        private static SponsorType? _lastSelectedFilterType;
        private static readonly List<(int index, string id)> _stashedTeamSponsorIds = new();
        private static DataTeam _stashedTeam;
        private static int _capBypassDepth;
        private static DataSponsor _activeContractSponsor;
        private static Il2CppSystem.Collections.Generic.List<RosterBuyoutSponsors.Entry> _lastBuyoutPlanEntries;
        private static bool _inBuyoutFillSponsors;
        private static readonly HashSet<string> _rotatedMajorIds = new(StringComparer.OrdinalIgnoreCase);

        public static int LastRenamedCount { get; private set; }
        public static int LastCountryFixedCount { get; private set; }
        public static int LastInjectedCount { get; private set; }
        public static int LastDescRewrittenCount { get; private set; }
        public static int CustomPoolCount => _customSponsors.Count;
        public static int SecuritySponsorCount => _securitySponsorIds.Count;
        public static int TelecomSponsorCount => _telecomSponsorIds.Count;
        public static int HostingSponsorCount => _hostingSponsorIds.Count;

        private static string RealNamesPath => Path.Combine(SuiteConfig.ModSuiteDir, "sponsors_realnames.json");
        private static string TierOverridesPath => Path.Combine(SuiteConfig.ModSuiteDir, "sponsors_tier_overrides.json");
        private static string RealCountriesPath => Path.Combine(SuiteConfig.ModSuiteDir, "sponsors_countries.json");
        private static string CustomSponsorsPath => Path.Combine(SuiteConfig.ModSuiteDir, "custom_sponsors.json");

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            InitializeCore(harmony, log);
            InitializeUi(harmony, log);
        }

        public static void InitializeCore(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            ReloadConfigs();

            try
            {
                PatchSafe(harmony, typeof(DataSponsors), nameof(DataSponsors.InitializeInternal),
                    postfix: nameof(OnSponsorsInitializedPostfix),
                    paramTypes: new[] { typeof(Il2CppSystem.Collections.Generic.IEnumerable<DataSponsor>) });

                // Independent category engine hooks + 3D jersey texture resolver
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.GetConflictingSponsor), prefix: nameof(OnGetConflictingSponsorPrefix));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.SameTypeSponsor), prefix: nameof(OnSameTypeSponsorPrefix));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.SponsorLetter), prefix: nameof(OnSponsorLetterPrefix));
                PatchSafe(harmony, typeof(ShirtController), nameof(ShirtController.ResolveSponsorTexture), prefix: nameof(OnResolveSponsorTexturePrefix));

                // Expand max active sponsors from 6 to MaxSponsorSlots (9) via prefix/finalizer stashing.
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.NextDay),
                    prefix: nameof(OnNextDayCapBypassPrefix), finalizer: nameof(OnSponsorActionCapBypassFinalizer));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.SendPassiveIncome),
                    prefix: nameof(OnSendPassiveIncomeFlushStashPrefix));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.SendOffer),
                    prefix: nameof(OnSponsorActionCapBypassPrefix), finalizer: nameof(OnSponsorActionCapBypassFinalizer));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.ContractSponsor),
                    prefix: nameof(OnContractSponsorCapBypassPrefix), finalizer: nameof(OnContractSponsorCapBypassFinalizer));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.CalculateIncome),
                    prefix: nameof(OnCalculateIncomePrefix));
                PatchSafe(harmony, typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.Start),
                    postfix: nameof(OnSponsorsEventEngineStartPostfix));
                PatchSafe(harmony, typeof(DataTournament), nameof(DataTournament.Finish),
                    postfix: nameof(OnTournamentFinishPostfix));
                PatchSafe(harmony, typeof(DataSponsor), nameof(DataSponsor.GenerateNewQuests),
                    prefix: nameof(OnDataSponsorGenerateNewQuestsPrefix));
                PatchSafe(harmony, typeof(DataSponsor), nameof(DataSponsor.InitializeQuest),
                    prefix: nameof(OnDataSponsorInitializeQuestPrefix));

                _log.LogInfo($"[SponsorRealism] Core hooks ready | RealNames={_realNames.Count}, CustomPool={_customSponsors.Count}, MaxSponsors={MaxSponsorSlots}.");
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[SponsorRealism] Core hook error: {ex.Message}");
            }
        }

        public static void InitializeUi(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            try
            {
                PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.OnEnable), prefix: nameof(OnChooseOfSponsorsEnablePrefix));
                PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.ChooseSponor), postfix: nameof(OnChooseSponsorPostfix));
                PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.RefilterKeepingSelection), prefix: nameof(OnChooseOfSponsorsFiltersChangedPrefix));
                PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.CheckSearch), prefix: nameof(OnChooseOfSponsorsCheckSearchPrefix));
                PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.ClickOffer),
                    prefix: nameof(OnClickOfferCapBypassPrefix), finalizer: nameof(OnSponsorActionCapBypassFinalizer));
                PatchSafe(harmony, typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.RenewStatus),
                    postfix: nameof(OnChooseOfSponsorsRenewStatusPostfix));
                PatchSafe(harmony, typeof(ChooseSponsorPrefab), nameof(ChooseSponsorPrefab.Init), postfix: nameof(OnChooseSponsorPrefabInitPostfix));
                PatchSafe(harmony, typeof(SponsorFiltersPanel), nameof(SponsorFiltersPanel.FillOptions), postfix: nameof(OnSponsorFiltersFillOptionsPostfix));
                // Sync filter selections via RefilterKeepingSelection, CheckSearch, and SponsorFilter.Matches
                // rather than hooking SponsorFiltersPanel.ReadControls (SHARED_RVA with <Init>b__34_0).
                PatchSafe(harmony, typeof(SponsorFiltersPanel), nameof(SponsorFiltersPanel.ResetAll), prefix: nameof(OnSponsorFiltersResetAllPrefix));
                PatchSafe(harmony, typeof(SponsorFilterValues), nameof(SponsorFilterValues.Clear), prefix: nameof(OnSponsorFilterValuesClearPrefix));
                PatchSafe(harmony, typeof(SponsorFilter), nameof(SponsorFilter.TypeName), prefix: nameof(OnSponsorFilterTypeNamePrefix));
                PatchSafe(harmony, typeof(SponsorFilter), nameof(SponsorFilter.Columns), prefix: nameof(OnSponsorFilterColumnsPrefix), finalizer: nameof(OnSponsorSingleTypeRestoreFinalizer));
                PatchSafe(harmony, typeof(SponsorFilter), nameof(SponsorFilter.Matches), prefix: nameof(OnSponsorFilterMatchesPrefix), finalizer: nameof(OnSponsorSingleTypeRestoreFinalizer));
                PatchSafe(harmony, typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.TypeColor), prefix: nameof(OnRosterBuyoutTypeColorPrefix));
                PatchSafe(harmony, typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.FillSponsors),
                    prefix: nameof(OnRosterBuyoutFillSponsorsPrefix),
                    postfix: nameof(OnRosterBuyoutFillSponsorsPostfix),
                    finalizer: nameof(OnRosterBuyoutFillSponsorsFinalizer));
                PatchSafe(harmony, typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.SameTypeReason),
                    prefix: nameof(OnRosterBuyoutSameTypeReasonPrefix),
                    finalizer: nameof(OnRosterBuyoutSameTypeReasonFinalizer));
                PatchSafe(harmony, typeof(RosterBuyoutSponsors), nameof(RosterBuyoutSponsors.Plan),
                    prefix: nameof(OnRosterBuyoutPlanPrefix),
                    postfix: nameof(OnRosterBuyoutPlanPostfix),
                    finalizer: nameof(OnRosterBuyoutPlanFinalizer));
                PatchSafe(harmony, typeof(RosterBuyoutSponsors), nameof(RosterBuyoutSponsors.StillFollowing),
                    prefix: nameof(OnRosterBuyoutStillFollowingPrefix),
                    finalizer: nameof(OnRosterBuyoutStillFollowingFinalizer));

                SponsorSlotsUi.Initialize(harmony);
                if (SuiteConfig.EnableKitSponsorSlotPatch.Value)
                    KitSponsorSlotsFix.Initialize(harmony, _log);
                KitEditorCenterSnapModule.Initialize(harmony, _log);

                _log.LogInfo($"[SponsorRealism] UI & KitEditor hooks ready (Independent Categories + SponsorSlots + KitCenterSnap).");
            }
            catch (Exception ex)
            {
                _log.LogWarning($"[SponsorRealism] UI hook error: {ex.Message}");
            }
        }

        private static void PatchSafe(Harmony harmony, Type t, string method, string prefix = null, string postfix = null, Type[] paramTypes = null, string finalizer = null)
        {
            try
            {
                var m = paramTypes != null
                    ? AccessTools.Method(t, method, paramTypes)
                    : AccessTools.Method(t, method);
                if (m == null) { _log?.LogWarning($"[SponsorRealism] Missing {t.Name}.{method}"); return; }
                harmony.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(SponsorRealismModule), prefix) : null,
                    postfix != null ? new HarmonyMethod(typeof(SponsorRealismModule), postfix) : null,
                    finalizer: finalizer != null ? new HarmonyMethod(typeof(SponsorRealismModule), finalizer) : null);
            }
            catch (Exception ex) { _log?.LogWarning($"[SponsorRealism] Patch {t.Name}.{method} failed: {ex.Message}"); }
        }

        public static bool IsSecurityCategoryString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            return t.Equals("Security", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Cybersecurity", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Antivirus", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTelecomCategoryString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            return t.Equals("Telecom", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Telco", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Carrier", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("MVNO", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsHostingCategoryString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            return t.Equals("Hosting", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("WebHosting", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Domain", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Registrar", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsHeavyMachineryCategoryString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            return t.Equals("HeavyMachinery", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Machinery", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Industrial", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsCharityCategoryString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            return t.Equals("Charity", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("NGO", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Nonprofit", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAiCategoryString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            var t = s.Trim();
            return t.Equals("AI", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("ArtificialIntelligence", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSecuritySponsor(DataSponsor s)
        {
            if (s == null) return false;
            if (!string.IsNullOrEmpty(s.Id) && _securitySponsorIds.Contains(s.Id)) return true;
            if (!string.IsNullOrEmpty(s.Name) && VanillaSecurityBrandNames.Contains(s.Name.Trim())) return true;
            return false;
        }

        public static bool IsTelecomSponsor(DataSponsor s)
        {
            if (s == null) return false;
            return !string.IsNullOrEmpty(s.Id) && _telecomSponsorIds.Contains(s.Id);
        }

        public static bool IsHostingSponsor(DataSponsor s)
        {
            if (s == null) return false;
            return !string.IsNullOrEmpty(s.Id) && _hostingSponsorIds.Contains(s.Id);
        }

        public static bool IsHeavyMachinerySponsor(DataSponsor s)
        {
            if (s == null) return false;
            return !string.IsNullOrEmpty(s.Id) && _heavyMachinerySponsorIds.Contains(s.Id);
        }

        public static bool IsCharitySponsor(DataSponsor s)
        {
            if (s == null) return false;
            return !string.IsNullOrEmpty(s.Id) && _charitySponsorIds.Contains(s.Id);
        }

        public static bool IsAiSponsor(DataSponsor s)
        {
            if (s == null) return false;
            return !string.IsNullOrEmpty(s.Id) && _aiSponsorIds.Contains(s.Id);
        }

        public static bool TryGetCustomSentinelType(DataSponsor s, out SponsorType sentinel)
        {
            sentinel = default;
            if (s == null) return false;
            if (IsSecuritySponsor(s)) { sentinel = SecuritySentinelType; return true; }
            if (IsTelecomSponsor(s)) { sentinel = TelecomSentinelType; return true; }
            if (IsHostingSponsor(s)) { sentinel = HostingSentinelType; return true; }
            if (IsHeavyMachinerySponsor(s)) { sentinel = HeavyMachinerySentinelType; return true; }
            if (IsCharitySponsor(s)) { sentinel = CharitySentinelType; return true; }
            if (IsAiSponsor(s)) { sentinel = AiSentinelType; return true; }
            return false;
        }

        public static int GetEffectiveCategory(DataSponsor s)
        {
            if (s == null) return -1;
            if (TryGetCustomSentinelType(s, out var sentinel)) return (int)sentinel;
            return (int)s.Type;
        }

        private static void SwapCustomSponsorTypesForIds(Il2CppSystem.Collections.Generic.List<string> ids, List<(DataSponsor sp, SponsorType orig)> swapped)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Count; i++)
            {
                var sp = DataSponsors.Get(ids.get_Item(i));
                if (sp != null && TryGetCustomSentinelType(sp, out var sentinel) && sp.Type != sentinel)
                {
                    swapped.Add((sp, sp.Type));
                    sp.Type = sentinel;
                }
            }
        }

        private static void SwapCustomSponsorTypesForReadOnlyIds(Il2CppSystem.Collections.Generic.IReadOnlyList<string> ids, List<(DataSponsor sp, SponsorType orig)> swapped)
        {
            if (ids == null) return;
            var list = ids.TryCast<Il2CppSystem.Collections.Generic.List<string>>();
            if (list != null)
            {
                SwapCustomSponsorTypesForIds(list, swapped);
                return;
            }
            var arr = ids.TryCast<Il2CppStringArray>();
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var sp = DataSponsors.Get(arr[i]);
                    if (sp != null && TryGetCustomSentinelType(sp, out var sentinel) && sp.Type != sentinel)
                    {
                        swapped.Add((sp, sp.Type));
                        sp.Type = sentinel;
                    }
                }
                return;
            }
            var col = ids.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>>();
            int count = col != null ? col.Count : 0;
            for (int i = 0; i < count; i++)
            {
                var sp = DataSponsors.Get(ids.get_Item(i));
                if (sp != null && TryGetCustomSentinelType(sp, out var sentinel) && sp.Type != sentinel)
                {
                    swapped.Add((sp, sp.Type));
                    sp.Type = sentinel;
                }
            }
        }

        private static void RestoreSwappedSponsorTypes(List<(DataSponsor sp, SponsorType orig)> swapped)
        {
            if (swapped == null) return;
            for (int i = swapped.Count - 1; i >= 0; i--)
            {
                var (sp, orig) = swapped[i];
                if (sp != null)
                {
                    try { sp.Type = orig; } catch { }
                }
            }
        }

        private static bool IsZhLocale() =>
            (LocalizationSettings.SelectedLocale?.Identifier.Code ?? "zh").StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private static string GetSecurityCategoryLabel() => IsZhLocale() ? "网络安全" : "Cybersecurity";
        private static string GetTelecomCategoryLabel() => IsZhLocale() ? "电信通信" : "Telecom";
        private static string GetHostingCategoryLabel() => IsZhLocale() ? "域名与主机" : "Web Hosting";
        private static string GetHeavyMachineryCategoryLabel() => IsZhLocale() ? "大型机械" : "Heavy Machinery";
        private static string GetCharityCategoryLabel() => IsZhLocale() ? "公益" : "Charity";
        private static string GetAiCategoryLabel() => IsZhLocale() ? "人工智能" : "AI";

        public static void ReloadConfigs()
        {
            Directory.CreateDirectory(SuiteConfig.ModSuiteDir);

            try
            {
                if (File.Exists(RealNamesPath))
                {
                    var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(RealNamesPath, Encoding.UTF8));
                    _realNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (raw != null)
                    {
                        foreach (var kv in raw)
                        {
                            if (kv.Key.StartsWith("_") || string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                                continue;
                            _realNames[kv.Key.Trim()] = kv.Value.Trim();
                        }
                    }

                    _descReplaceRules = _realNames
                        .OrderByDescending(kv => kv.Key.Length)
                        .Select(kv => (new Regex($@"(?<![A-Za-z0-9]){Regex.Escape(kv.Key)}(?![A-Za-z0-9])", RegexOptions.Compiled), kv.Value))
                        .ToList();
                }
            }
            catch (Exception ex) { _log?.LogWarning($"[SponsorRealism] Failed loading sponsors_realnames.json: {ex.Message}"); }

            try
            {
                if (File.Exists(TierOverridesPath))
                {
                    var rawT = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TierOverridesPath, Encoding.UTF8));
                    _tierOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (rawT != null)
                        foreach (var kv in rawT)
                            if (!kv.Key.StartsWith("_") && !string.IsNullOrWhiteSpace(kv.Value))
                                _tierOverrides[kv.Key.Trim()] = kv.Value.Trim();
                }
            }
            catch (Exception ex) { _log?.LogWarning($"[SponsorRealism] Failed loading sponsors_tier_overrides.json: {ex.Message}"); }

            try
            {
                if (File.Exists(RealCountriesPath))
                {
                    var rawC = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(RealCountriesPath, Encoding.UTF8));
                    _realCountries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (rawC != null)
                        foreach (var kv in rawC)
                            if (!kv.Key.StartsWith("_") && !string.IsNullOrWhiteSpace(kv.Value))
                                _realCountries[kv.Key.Trim()] = kv.Value.Trim();
                }
            }
            catch (Exception ex) { _log?.LogWarning($"[SponsorRealism] Failed loading sponsors_countries.json: {ex.Message}"); }

            try
            {
                _securitySponsorIds.Clear();
                _telecomSponsorIds.Clear();
                _hostingSponsorIds.Clear();
                _heavyMachinerySponsorIds.Clear();
                _charitySponsorIds.Clear();
                _aiSponsorIds.Clear();

                if (File.Exists(CustomSponsorsPath))
                {
                    _customSponsors = JsonSerializer.Deserialize<List<CustomSponsorDef>>(File.ReadAllText(CustomSponsorsPath, Encoding.UTF8)) ?? new();
                    _customById = new Dictionary<string, CustomSponsorDef>(StringComparer.OrdinalIgnoreCase);
                    foreach (var s in _customSponsors)
                    {
                        if (string.IsNullOrEmpty(s?.Id)) continue;
                        _customById[s.Id] = s;
                        if (IsSecurityCategoryString(s.Type))
                            _securitySponsorIds.Add(s.Id);
                        else if (IsTelecomCategoryString(s.Type))
                            _telecomSponsorIds.Add(s.Id);
                        else if (IsHostingCategoryString(s.Type))
                            _hostingSponsorIds.Add(s.Id);
                        else if (IsHeavyMachineryCategoryString(s.Type))
                            _heavyMachinerySponsorIds.Add(s.Id);
                        else if (IsCharityCategoryString(s.Type))
                            _charitySponsorIds.Add(s.Id);
                        else if (IsAiCategoryString(s.Type))
                            _aiSponsorIds.Add(s.Id);
                    }
                }
            }
            catch (Exception ex) { _log?.LogWarning($"[SponsorRealism] Failed loading custom_sponsors.json: {ex.Message}"); }
        }

        // =====================================================================
        // INDEPENDENT CATEGORY HOOKS (CYBERSECURITY #15 & TELECOM #16)
        // =====================================================================
        private static bool OnGetConflictingSponsorPrefix(SponsorsEventEngine __instance, DataSponsor candidate, ref DataSponsor __result)
        {
            if (candidate == null || __instance == null) return true;
            try
            {
                int candCat = GetEffectiveCategory(candidate);
                var all = Il2CppListUtil.ToManaged(DataSponsors.List);
                for (int i = 0; i < all.Count; i++)
                {
                    var s = all[i];
                    if (s == null || s.Id == candidate.Id) continue;
                    if (!__instance.IsMySponsor(s)) continue;
                    if (GetEffectiveCategory(s) == candCat)
                    {
                        __result = s;
                        return false;
                    }
                }
                __result = null;
                return false;
            }
            catch { return true; }
        }

        private static bool OnSameTypeSponsorPrefix(DataTeam team, SponsorType type, ref DataSponsor __result)
        {
            if (team == null) return true;
            try
            {
                var candidate = _activeContractSponsor;
                int targetCat = candidate != null ? GetEffectiveCategory(candidate) : (int)type;
                string skipId = candidate?.Id;

                var list = team.SponsorList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var sp = DataSponsors.Get(list.get_Item(i));
                        if (sp == null || (skipId != null && sp.Id == skipId)) continue;
                        if (GetEffectiveCategory(sp) == targetCat)
                        {
                            __result = sp;
                            return false;
                        }
                    }
                }
                if (_stashedTeam != null && _stashedTeamSponsorIds.Count > 0 &&
                    (ReferenceEquals(team, _stashedTeam) || (!string.IsNullOrEmpty(team.Id) && team.Id == _stashedTeam.Id)))
                {
                    for (int i = 0; i < _stashedTeamSponsorIds.Count; i++)
                    {
                        var sp = DataSponsors.Get(_stashedTeamSponsorIds[i].id);
                        if (sp == null || (skipId != null && sp.Id == skipId)) continue;
                        if (GetEffectiveCategory(sp) == targetCat)
                        {
                            __result = sp;
                            return false;
                        }
                    }
                }
                __result = null;
                return false;
            }
            catch { return true; }
        }

        private static void OnSponsorLetterPrefix(DataSponsor sponsor, ref string category)
        {
            try
            {
                if (IsSecuritySponsor(sponsor)) category = GetSecurityCategoryLabel();
                else if (IsTelecomSponsor(sponsor)) category = GetTelecomCategoryLabel();
                else if (IsHostingSponsor(sponsor)) category = GetHostingCategoryLabel();
                else if (IsHeavyMachinerySponsor(sponsor)) category = GetHeavyMachineryCategoryLabel();
                else if (IsCharitySponsor(sponsor)) category = GetCharityCategoryLabel();
                else if (IsAiSponsor(sponsor)) category = GetAiCategoryLabel();
            }
            catch { }
        }

        private static void OnChooseSponsorPrefabInitPostfix(ChooseSponsorPrefab __instance, DataSponsor sponsor)
        {
            if (__instance == null || sponsor == null) return;
            try
            {
                string label = null;
                Color badge = default;
                if (IsSecuritySponsor(sponsor)) { label = GetSecurityCategoryLabel(); badge = SecurityBadgeColor; }
                else if (IsTelecomSponsor(sponsor)) { label = GetTelecomCategoryLabel(); badge = TelecomBadgeColor; }
                else if (IsHostingSponsor(sponsor)) { label = GetHostingCategoryLabel(); badge = HostingBadgeColor; }
                else if (IsHeavyMachinerySponsor(sponsor)) { label = GetHeavyMachineryCategoryLabel(); badge = HeavyMachineryBadgeColor; }
                else if (IsCharitySponsor(sponsor)) { label = GetCharityCategoryLabel(); badge = CharityBadgeColor; }
                else if (IsAiSponsor(sponsor)) { label = GetAiCategoryLabel(); badge = AiBadgeColor; }
                if (label == null) return;

                if (__instance._typeTxts != null)
                {
                    for (int i = 0; i < __instance._typeTxts.Length; i++)
                    {
                        var t = __instance._typeTxts[i];
                        if (t != null) t.text = label;
                    }
                }
                if (__instance._typeBg != null)
                    __instance._typeBg.color = badge;
            }
            catch { }
        }

        private static void OnSponsorFiltersFillOptionsPostfix(SponsorFiltersPanel __instance)
        {
            if (__instance == null) return;
            _activeFiltersPanel = __instance;
            try
            {
                var opts = __instance._typeOptions;
                if (opts == null) return;
                bool hasSec = false, hasTel = false, hasHost = false, hasHeavy = false, hasChar = false, hasAi = false;
                for (int i = 0; i < opts.Length; i++)
                {
                    if (opts[i] == SecuritySentinelType) hasSec = true;
                    if (opts[i] == TelecomSentinelType) hasTel = true;
                    if (opts[i] == HostingSentinelType) hasHost = true;
                    if (opts[i] == HeavyMachinerySentinelType) hasHeavy = true;
                    if (opts[i] == CharitySentinelType) hasChar = true;
                    if (opts[i] == AiSentinelType) hasAi = true;
                }
                int addCount = (hasSec ? 0 : 1) + (hasTel ? 0 : 1) + (hasHost ? 0 : 1) + (hasHeavy ? 0 : 1) + (hasChar ? 0 : 1) + (hasAi ? 0 : 1);
                if (addCount == 0) return;

                var expanded = new Il2CppStructArray<SponsorType>(opts.Length + addCount);
                for (int i = 0; i < opts.Length; i++) expanded[i] = opts[i];
                int cursor = opts.Length;
                var dd = __instance._type?._roleDropdown;

                if (!hasSec)
                {
                    expanded[cursor++] = SecuritySentinelType;
                    dd?.options?.Add(new TMP_Dropdown.OptionData(GetSecurityCategoryLabel()));
                }
                if (!hasTel)
                {
                    expanded[cursor++] = TelecomSentinelType;
                    dd?.options?.Add(new TMP_Dropdown.OptionData(GetTelecomCategoryLabel()));
                }
                if (!hasHost)
                {
                    expanded[cursor++] = HostingSentinelType;
                    dd?.options?.Add(new TMP_Dropdown.OptionData(GetHostingCategoryLabel()));
                }
                if (!hasHeavy)
                {
                    expanded[cursor++] = HeavyMachinerySentinelType;
                    dd?.options?.Add(new TMP_Dropdown.OptionData(GetHeavyMachineryCategoryLabel()));
                }
                if (!hasChar)
                {
                    expanded[cursor++] = CharitySentinelType;
                    dd?.options?.Add(new TMP_Dropdown.OptionData(GetCharityCategoryLabel()));
                }
                if (!hasAi)
                {
                    expanded[cursor++] = AiSentinelType;
                    dd?.options?.Add(new TMP_Dropdown.OptionData(GetAiCategoryLabel()));
                }

                __instance._typeOptions = expanded;
                dd?.RefreshShownValue();
            }
            catch { }
        }

        private static void SyncTrackedFilterFromPanel(SponsorFiltersPanel panel)
        {
            if (panel == null) return;
            try
            {
                if (panel._filling) return;
                SponsorType? picked = null;
                var dd = panel._type?._roleDropdown;
                var opts = panel._typeOptions;
                if (dd != null && dd.value > 0)
                {
                    var optList = dd.options != null ? Il2CppListUtil.ToManaged(dd.options) : null;
                    string selectedText = (optList != null && dd.value < optList.Count)
                        ? (optList[dd.value]?.text ?? "").Trim()
                        : "";
                    if (selectedText.Equals(GetSecurityCategoryLabel(), StringComparison.OrdinalIgnoreCase))
                        picked = SecuritySentinelType;
                    else if (selectedText.Equals(GetTelecomCategoryLabel(), StringComparison.OrdinalIgnoreCase))
                        picked = TelecomSentinelType;
                    else if (selectedText.Equals(GetHostingCategoryLabel(), StringComparison.OrdinalIgnoreCase))
                        picked = HostingSentinelType;
                    else if (selectedText.Equals(GetHeavyMachineryCategoryLabel(), StringComparison.OrdinalIgnoreCase))
                        picked = HeavyMachinerySentinelType;
                    else if (selectedText.Equals(GetCharityCategoryLabel(), StringComparison.OrdinalIgnoreCase))
                        picked = CharitySentinelType;
                    else if (selectedText.Equals(GetAiCategoryLabel(), StringComparison.OrdinalIgnoreCase))
                        picked = AiSentinelType;
                    else if (opts != null && dd.value - 1 < opts.Length)
                        picked = opts[dd.value - 1];
                }
                _lastSelectedFilterType = picked;
                var vals = panel.Values;
                if (vals != null)
                    _trackedFilterType[vals.Pointer] = picked;
            }
            catch { }
        }

        private static void OnChooseOfSponsorsFiltersChangedPrefix(ChooseOfSponsors __instance)
        {
            if (__instance != null && __instance._filters != null)
            {
                _activeFiltersPanel = __instance._filters;
                SyncTrackedFilterFromPanel(__instance._filters);
            }
        }

        private static void OnChooseOfSponsorsCheckSearchPrefix(ChooseOfSponsors __instance)
        {
            if (__instance != null && __instance._filters != null)
            {
                _activeFiltersPanel = __instance._filters;
                SyncTrackedFilterFromPanel(__instance._filters);
            }
        }

        private static void OnSponsorFiltersResetAllPrefix(SponsorFiltersPanel __instance)
        {
            _lastSelectedFilterType = null;
            if (__instance?.Values != null)
                _trackedFilterType[__instance.Values.Pointer] = null;
        }

        private static void OnSponsorFilterValuesClearPrefix(SponsorFilterValues __instance)
        {
            _lastSelectedFilterType = null;
            if (__instance != null)
                _trackedFilterType[__instance.Pointer] = null;
        }

        private static bool OnSponsorFilterTypeNamePrefix(SponsorType type, ref string __result)
        {
            if (type == SecuritySentinelType) { __result = GetSecurityCategoryLabel(); return false; }
            if (type == TelecomSentinelType) { __result = GetTelecomCategoryLabel(); return false; }
            if (type == HostingSentinelType) { __result = GetHostingCategoryLabel(); return false; }
            if (type == HeavyMachinerySentinelType) { __result = GetHeavyMachineryCategoryLabel(); return false; }
            if (type == CharitySentinelType) { __result = GetCharityCategoryLabel(); return false; }
            if (type == AiSentinelType) { __result = GetAiCategoryLabel(); return false; }
            return true;
        }

        private static bool TryGetFilterType(SponsorFilterValues values, out SponsorType filterType)
        {
            filterType = default;
            if (values == null) return false;

            if (_activeFiltersPanel != null)
            {
                try
                {
                    if (_activeFiltersPanel.Values != null && _activeFiltersPanel.Values.Pointer == values.Pointer)
                        SyncTrackedFilterFromPanel(_activeFiltersPanel);
                }
                catch { }
            }

            if (_trackedFilterType.TryGetValue(values.Pointer, out var tracked))
            {
                if (!tracked.HasValue) return false;
                filterType = tracked.Value;
                return true;
            }

            if (_lastSelectedFilterType.HasValue)
            {
                filterType = _lastSelectedFilterType.Value;
                return true;
            }
            return false;
        }

        private static void OnSponsorFilterColumnsPrefix(DataSponsor sponsor, out SponsorType? __state)
        {
            __state = null;
            if (sponsor == null) return;
            try
            {
                if (TryGetCustomSentinelType(sponsor, out var sentinel) && sponsor.Type != sentinel)
                {
                    __state = sponsor.Type;
                    sponsor.Type = sentinel;
                }
            }
            catch { }
        }

        private static bool OnSponsorFilterMatchesPrefix(DataSponsor sponsor, SponsorFilterValues values, ref bool __result, out SponsorType? __state)
        {
            __state = null;
            if (sponsor == null || values == null) return true;

            try
            {
                bool isCustom = TryGetCustomSentinelType(sponsor, out var sentinel);
                if (TryGetFilterType(values, out var filterType))
                {
                    SponsorType effectiveType = isCustom ? sentinel : sponsor.Type;
                    if (effectiveType != filterType)
                    {
                        __result = false;
                        return false;
                    }
                }

                // Temporarily swap sponsor.Type to its custom sentinel so native filter and QuickSearch use custom category names.
                if (isCustom && sponsor.Type != sentinel)
                {
                    __state = sponsor.Type;
                    sponsor.Type = sentinel;
                }
            }
            catch { }
            return true;
        }

        private static Exception OnSponsorSingleTypeRestoreFinalizer(Exception __exception, DataSponsor sponsor, SponsorType? __state)
        {
            if (__state.HasValue && sponsor != null)
            {
                try { sponsor.Type = __state.Value; } catch { }
            }
            return __exception;
        }

        private static bool OnRosterBuyoutTypeColorPrefix(SponsorType type, ref Color __result)
        {
            if (type == SecuritySentinelType) { __result = SecurityBadgeColor; return false; }
            if (type == TelecomSentinelType) { __result = TelecomBadgeColor; return false; }
            if (type == HostingSentinelType) { __result = HostingBadgeColor; return false; }
            if (type == HeavyMachinerySentinelType) { __result = HeavyMachineryBadgeColor; return false; }
            if (type == CharitySentinelType) { __result = CharityBadgeColor; return false; }
            if (type == AiSentinelType) { __result = AiBadgeColor; return false; }
            return true;
        }

        private static void OnRosterBuyoutPlanPrefix(DataTeam seller, DataTeam buyer, out (List<(DataSponsor sp, SponsorType orig)> swapped, bool didBypass) __state)
        {
            List<(DataSponsor sp, SponsorType orig)> swapped = null;
            bool didBypass = false;
            try
            {
                if (buyer != null && DataTeam.IsOwnedByUser(buyer))
                {
                    EnterSponsorCapBypassForBuyout(buyer, seller);
                    didBypass = true;
                }

                swapped = new List<(DataSponsor sp, SponsorType orig)>();
                SwapCustomSponsorTypesForIds(seller?.SponsorList, swapped);
                SwapCustomSponsorTypesForIds(buyer?.SponsorList, swapped);
                for (int i = 0; i < _stashedTeamSponsorIds.Count; i++)
                {
                    var sp = DataSponsors.Get(_stashedTeamSponsorIds[i].id);
                    if (sp != null && TryGetCustomSentinelType(sp, out var sentinel) && sp.Type != sentinel)
                    {
                        swapped.Add((sp, sp.Type));
                        sp.Type = sentinel;
                    }
                }
            }
            catch { }
            __state = (swapped, didBypass);
        }

        private static void OnRosterBuyoutPlanPostfix(Il2CppSystem.Collections.Generic.List<RosterBuyoutSponsors.Entry> __result)
        {
            if (_inBuyoutFillSponsors)
                _lastBuyoutPlanEntries = __result;
        }

        private static Exception OnRosterBuyoutPlanFinalizer(Exception __exception, (List<(DataSponsor sp, SponsorType orig)> swapped, bool didBypass) __state)
        {
            RestoreSwappedSponsorTypes(__state.swapped);
            if (__state.didBypass)
                OnSponsorActionCapBypassFinalizer(null);
            return __exception;
        }

        private static void OnRosterBuyoutStillFollowingPrefix(
            Il2CppSystem.Collections.Generic.IReadOnlyList<string> followingIds,
            DataTeam seller,
            DataTeam buyer,
            out (List<(DataSponsor sp, SponsorType orig)> swapped, bool didBypass) __state)
        {
            List<(DataSponsor sp, SponsorType orig)> swapped = null;
            bool didBypass = false;
            try
            {
                if (buyer != null && DataTeam.IsOwnedByUser(buyer))
                {
                    EnterSponsorCapBypassForBuyout(buyer, seller);
                    didBypass = true;
                }

                swapped = new List<(DataSponsor sp, SponsorType orig)>();
                SwapCustomSponsorTypesForReadOnlyIds(followingIds, swapped);
                SwapCustomSponsorTypesForIds(seller?.SponsorList, swapped);
                SwapCustomSponsorTypesForIds(buyer?.SponsorList, swapped);
                for (int i = 0; i < _stashedTeamSponsorIds.Count; i++)
                {
                    var sp = DataSponsors.Get(_stashedTeamSponsorIds[i].id);
                    if (sp != null && TryGetCustomSentinelType(sp, out var sentinel) && sp.Type != sentinel)
                    {
                        swapped.Add((sp, sp.Type));
                        sp.Type = sentinel;
                    }
                }
            }
            catch { }
            __state = (swapped, didBypass);
        }

        private static Exception OnRosterBuyoutStillFollowingFinalizer(Exception __exception, (List<(DataSponsor sp, SponsorType orig)> swapped, bool didBypass) __state)
        {
            RestoreSwappedSponsorTypes(__state.swapped);
            if (__state.didBypass)
                OnSponsorActionCapBypassFinalizer(null);
            return __exception;
        }

        private static void OnRosterBuyoutFillSponsorsPrefix(DataTeam buyer, out List<(DataSponsor sp, SponsorType orig)> __state)
        {
            __state = null;
            _inBuyoutFillSponsors = true;
            _lastBuyoutPlanEntries = null;
            try
            {
                var swapped = new List<(DataSponsor sp, SponsorType orig)>();
                SwapCustomSponsorTypesForIds(RosterBuyoutWindow._seller?.SponsorList, swapped);
                SwapCustomSponsorTypesForIds(buyer?.SponsorList, swapped);
                if (swapped.Count > 0) __state = swapped;
            }
            catch { }
        }

        private static void OnRosterBuyoutFillSponsorsPostfix(DataTeam buyer)
        {
            try
            {
                var rows = RosterBuyoutWindow._sponsorRows;
                var entries = _lastBuyoutPlanEntries;
                if (rows == null || entries == null) return;

                bool isUserBuyer = buyer != null && DataTeam.IsOwnedByUser(buyer);
                int count = Math.Min(rows.Length, entries.Count);
                for (int i = 0; i < count; i++)
                {
                    var row = rows[i];
                    var entry = entries.get_Item(i);
                    if (row == null || entry == null) continue;

                    if (entry.Sponsor != null && IsCharitySponsor(entry.Sponsor) && row.Income != null)
                        row.Income.text = $"${CharityMinMonthlyIncome} - ${CharityMaxMonthlyIncome}";

                    if (isUserBuyer && entry.Verdict == RosterBuyoutSponsorVerdict.NoFreeSlot &&
                        row.Verdict != null && !string.IsNullOrEmpty(row.Verdict.text))
                    {
                        string vt = row.Verdict.text;
                        if (vt.Contains("/6"))
                            row.Verdict.text = vt.Replace("/6", $"/{MaxSponsorSlots}");
                    }
                }
            }
            catch { }
        }

        private static Exception OnRosterBuyoutFillSponsorsFinalizer(Exception __exception, List<(DataSponsor sp, SponsorType orig)> __state)
        {
            _inBuyoutFillSponsors = false;
            _lastBuyoutPlanEntries = null;
            RestoreSwappedSponsorTypes(__state);
            return __exception;
        }

        private static void OnRosterBuyoutSameTypeReasonPrefix(RosterBuyoutSponsors.Entry entry, out (DataSponsor sp, SponsorType orig)? __state)
        {
            __state = null;
            try
            {
                var sp = entry?.Sponsor;
                if (sp != null && TryGetCustomSentinelType(sp, out var sentinel) && sp.Type != sentinel)
                {
                    __state = (sp, sp.Type);
                    sp.Type = sentinel;
                }
            }
            catch { }
        }

        private static Exception OnRosterBuyoutSameTypeReasonFinalizer(Exception __exception, (DataSponsor sp, SponsorType orig)? __state)
        {
            if (__state.HasValue && __state.Value.sp != null)
            {
                try { __state.Value.sp.Type = __state.Value.orig; } catch { }
            }
            return __exception;
        }

        private static bool OnCalculateIncomePrefix(DataSponsor sponsor, ref int __result)
        {
            if (!IsCharitySponsor(sponsor)) return true;
            // Symbolic $50 - $200 monthly income for Charity partners
            __result = UnityEngine.Random.Range(CharityMinMonthlyIncome, CharityMaxMonthlyIncome + 1);
            return false;
        }

        // =====================================================================
        // CUSTOM SPONSOR QUEST BACKFILL & MAJOR-CYCLE QUEST ROTATION
        // (Charity sponsors are strictly excluded and always have 0 quests)
        // =====================================================================
        private static bool ClearCharityQuests(DataSponsor sp)
        {
            if (sp == null || !IsCharitySponsor(sp)) return false;
            try
            {
                int cnt = sp.SponsorQuests?.Count ?? 0;
                if (cnt == 0 && !sp._isQuestsInitialized) return false;
                try { sp.Dispose(); } catch { }
                try { sp.SponsorQuests?.Clear(); } catch { }
                try { sp._isQuestsInitialized = false; } catch { }
                return cnt > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool OnDataSponsorGenerateNewQuestsPrefix(DataSponsor __instance)
        {
            if (IsCharitySponsor(__instance))
            {
                ClearCharityQuests(__instance);
                return false;
            }
            return true;
        }

        private static bool OnDataSponsorInitializeQuestPrefix(DataSponsor __instance)
        {
            if (IsCharitySponsor(__instance))
            {
                ClearCharityQuests(__instance);
                return false;
            }
            return true;
        }

        private static void OnSponsorsEventEngineStartPostfix()
        {
            // Backfill quests for commercial custom sponsors & clear any stale quests on Charity sponsors
            BackfillMissingSponsorQuests();
            // Repair missing team sponsor list entries on sponsor engine start.
            SyncUserTeamSponsorListSafe();
        }

        private static void SyncUserTeamSponsorListSafe()
        {
            try
            {
                var team = FindUserTeamSafe();
                var teamSponsors = team?.SponsorList;
                if (teamSponsors == null) return;
                var all = Il2CppListUtil.ToManaged(DataSponsors.List);
                if (all == null) return;
                for (int i = 0; i < all.Count && teamSponsors.Count < MaxSponsorSlots; i++)
                {
                    var sp = all[i];
                    if (sp == null || sp.Status != SponsorStatus.ContractSigned || string.IsNullOrEmpty(sp.Id)) continue;
                    if (!teamSponsors.Contains(sp.Id)) teamSponsors.Add(sp.Id);
                }
            }
            catch { }
        }

        private static void OnTournamentFinishPostfix(DataTournament __instance)
        {
            if (__instance == null) return;
            try
            {
                if (__instance.Tier != TournamentType.Major) return;
                string key = !string.IsNullOrEmpty(__instance.Id)
                    ? __instance.Id
                    : $"{__instance.Name}_{__instance.DateEnd:yyyyMMdd}";
                if (!_rotatedMajorIds.Add(key)) return;

                RotateAllSponsorQuests($"Major 完赛 ({__instance.Name})");
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[SponsorQuests] OnTournamentFinish error: {ex.Message}");
            }
        }

        private static bool EnsureSponsorHasQuests(DataSponsor sp, bool forceRefresh, ref int autoClaimed)
        {
            if (sp == null) return false;
            if (IsCharitySponsor(sp))
            {
                ClearCharityQuests(sp);
                return false;
            }
            try
            {
                int existingCount = sp.SponsorQuests?.Count ?? 0;
                if (!forceRefresh && existingCount > 0)
                    return false;

                bool isSigned = sp.Status == SponsorStatus.ContractSigned;
                if (forceRefresh && existingCount > 0)
                {
                    // Auto-claim any completed-but-unclaimed quests on signed sponsors before rotating;
                    // if any completed reward fails to claim, keep existing quests intact so player rewards are never lost!
                    if (isSigned && sp.SponsorQuests != null)
                    {
                        var qList = Il2CppListUtil.ToManaged(sp.SponsorQuests);
                        for (int i = 0; i < qList.Count; i++)
                        {
                            var q = qList[i];
                            if (q != null && q.IsCompleted && !q.IsClaimed)
                            {
                                try { q.ClaimReward(); } catch { }
                                if (q.IsClaimed)
                                    autoClaimed++;
                                else
                                    return false;
                            }
                        }
                    }

                    try { sp.Dispose(); } catch { }
                    try { sp.SponsorQuests?.Clear(); } catch { }
                    try { sp._isQuestsInitialized = false; } catch { }
                }

                sp.GenerateNewQuests();
                int newCount = sp.SponsorQuests?.Count ?? 0;
                if (newCount > 0 && isSigned)
                {
                    try { sp._isQuestsInitialized = false; sp.InitializeQuest(); } catch { }
                }
                return newCount > 0;
            }
            catch
            {
                return false;
            }
        }

        public static int BackfillMissingSponsorQuests()
        {
            int filled = 0;
            int charityCleared = 0;
            int dummyClaimed = 0;
            try
            {
                var list = Il2CppListUtil.ToManaged(DataSponsors.List);
                if (list == null || list.Count == 0) return 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var sp = list[i];
                    if (sp == null) continue;
                    if (IsCharitySponsor(sp))
                    {
                        if (ClearCharityQuests(sp))
                            charityCleared++;
                        continue;
                    }
                    if (sp.SponsorQuests == null || sp.SponsorQuests.Count == 0)
                    {
                        if (EnsureSponsorHasQuests(sp, forceRefresh: false, ref dummyClaimed))
                            filled++;
                    }
                }
                if (filled > 0 || charityCleared > 0)
                {
                    _log?.LogInfo($"[SponsorQuests] Backfilled native quests for {filled} commercial sponsors; cleared quests on {charityCleared} charity sponsors.");
                    SafeSuiteBridge.RecordEvent("sponsor_quests_backfill", $"Filled={filled}, CharityCleared={charityCleared}");
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[SponsorQuests] Backfill error: {ex.Message}");
            }
            return filled;
        }

        public static int RotateAllSponsorQuests(string reason)
        {
            int rotated = 0;
            int autoClaimed = 0;
            try
            {
                var list = Il2CppListUtil.ToManaged(DataSponsors.List);
                if (list == null || list.Count == 0) return 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var sp = list[i];
                    if (sp == null) continue;
                    if (EnsureSponsorHasQuests(sp, forceRefresh: true, ref autoClaimed))
                        rotated++;
                }
                try { SponsorsEventEngine.OnChanged?.Invoke(); } catch { }
                _log?.LogInfo($"[SponsorQuests] {reason} -> Rotated quests for {rotated}/{list.Count} sponsors (autoClaimed={autoClaimed}).");
                SafeSuiteBridge.RecordEvent("sponsor_quests_rotated", $"Reason={reason}, Rotated={rotated}, AutoClaimed={autoClaimed}");
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[SponsorQuests] RotateAllSponsorQuests error: {ex.Message}");
            }
            return rotated;
        }

        private static DataTeam FindUserTeamSafe()
        {
            try
            {
                var teams = Il2CppListUtil.ToManaged(DataTeams.List);
                if (teams == null) return null;
                for (int i = 0; i < teams.Count; i++)
                {
                    var t = teams[i];
                    if (t != null && DataTeam.IsOwnedByUser(t))
                        return t;
                }
            }
            catch { }
            return null;
        }

        private const int VanillaMaxSponsorSlots = 6;

        private static void OnClickOfferCapBypassPrefix()
            => EnterSponsorCapBypass(null, includeAwaitingInThreshold: false);

        private static void OnNextDayCapBypassPrefix()
            => EnterSponsorCapBypass(null, includeAwaitingInThreshold: true);

        private static void OnSponsorActionCapBypassPrefix(DataSponsor sponsor)
            => EnterSponsorCapBypass(sponsor, includeAwaitingInThreshold: false);

        private static void OnContractSponsorCapBypassPrefix(DataSponsor sponsor, out DataSponsor __state)
        {
            __state = _activeContractSponsor;
            _activeContractSponsor = sponsor;
            EnterSponsorCapBypass(sponsor, includeAwaitingInThreshold: false);
        }

        private static Exception OnContractSponsorCapBypassFinalizer(Exception __exception, DataSponsor __state)
        {
            _activeContractSponsor = __state;
            return OnSponsorActionCapBypassFinalizer(__exception);
        }

        [HarmonyPriority(Priority.First)]
        private static void OnSendPassiveIncomeFlushStashPrefix()
            => RestoreStashedTeamSponsors();

        private static void EnterSponsorCapBypassForBuyout(DataTeam buyer, DataTeam seller)
        {
            _capBypassDepth++;
            if (_capBypassDepth > 1) return;

            _stashedTeamSponsorIds.Clear();
            _stashedTeam = null;

            try
            {
                if (buyer?.SponsorList == null) return;
                int teamCount = buyer.SponsorList.Count;
                if (teamCount >= MaxSponsorSlots) return;

                int hideCount = Math.Min(MaxSponsorSlots - VanillaMaxSponsorSlots, teamCount);
                if (hideCount <= 0) return;

                HashSet<string> sellerIds = null;
                HashSet<int> sellerCats = null;
                if (seller?.SponsorList != null && seller.SponsorList.Count > 0)
                {
                    sellerIds = new HashSet<string>(StringComparer.Ordinal);
                    sellerCats = new HashSet<int>();
                    for (int i = 0; i < seller.SponsorList.Count; i++)
                    {
                        string sellerSid = seller.SponsorList.get_Item(i);
                        if (string.IsNullOrEmpty(sellerSid)) continue;
                        sellerIds.Add(sellerSid);
                        var sellerSp = DataSponsors.Get(sellerSid);
                        if (sellerSp != null)
                            sellerCats.Add(GetEffectiveCategory(sellerSp));
                    }
                }

                var chosenIndices = new List<int>(hideCount);
                if (sellerIds != null)
                {
                    for (int i = teamCount - 1; i >= 0 && chosenIndices.Count < hideCount; i--)
                    {
                        string sid = buyer.SponsorList.get_Item(i);
                        if (sellerIds.Contains(sid)) continue;
                        var buyerSp = DataSponsors.Get(sid);
                        if (buyerSp != null && sellerCats != null && sellerCats.Contains(GetEffectiveCategory(buyerSp)))
                            continue;
                        chosenIndices.Add(i);
                    }
                }
                // Only stash non-conflicting sponsors so buyouts never bypass same-category exclusivity!
                if (sellerIds == null)
                {
                    for (int i = teamCount - 1; i >= 0 && chosenIndices.Count < hideCount; i--)
                    {
                        if (chosenIndices.Contains(i)) continue;
                        chosenIndices.Add(i);
                    }
                }

                if (chosenIndices.Count == 0) return;

                chosenIndices.Sort();
                _stashedTeam = buyer;
                for (int k = chosenIndices.Count - 1; k >= 0; k--)
                {
                    int idx = chosenIndices[k];
                    string sid = buyer.SponsorList.get_Item(idx);
                    _stashedTeamSponsorIds.Add((idx, sid));
                    buyer.SponsorList.RemoveAt(idx);
                }
            }
            catch { }
        }

        private static void EnterSponsorCapBypass(DataSponsor candidate, bool includeAwaitingInThreshold)
        {
            _capBypassDepth++;
            if (_capBypassDepth > 1) return;

            _stashedTeamSponsorIds.Clear();
            _stashedTeam = null;

            try
            {
                var myTeam = FindUserTeamSafe();
                if (myTeam?.SponsorList == null) return;

                int teamCount = myTeam.SponsorList.Count;
                if (teamCount >= MaxSponsorSlots) return;

                int awaiting = 0;
                HashSet<int> protectedCats = null;
                if (candidate != null)
                {
                    protectedCats = new HashSet<int> { GetEffectiveCategory(candidate) };
                }
                else if (includeAwaitingInThreshold)
                {
                    var allSponsors = Il2CppListUtil.ToManaged(DataSponsors.List);
                    if (allSponsors != null)
                    {
                        for (int i = 0; i < allSponsors.Count; i++)
                        {
                            var s = allSponsors[i];
                            if (s != null && s.Status == SponsorStatus.AwaitingResponse)
                            {
                                awaiting++;
                                (protectedCats ??= new HashSet<int>()).Add(GetEffectiveCategory(s));
                            }
                        }
                    }
                }

                if (teamCount < VanillaMaxSponsorSlots &&
                    (!includeAwaitingInThreshold || awaiting == 0 || teamCount + awaiting < VanillaMaxSponsorSlots))
                    return;

                // Stash up to (MaxSponsorSlots - 6) IDs from SponsorList so the native >= 6 check triggers at MaxSponsorSlots.
                int hideCount = Math.Min(MaxSponsorSlots - VanillaMaxSponsorSlots, teamCount);
                if (hideCount <= 0) return;

                var chosenIndices = new List<int>(hideCount);
                if (protectedCats != null && protectedCats.Count > 0)
                {
                    for (int i = teamCount - 1; i >= 0 && chosenIndices.Count < hideCount; i--)
                    {
                        string sid = myTeam.SponsorList.get_Item(i);
                        if (candidate != null && sid == candidate.Id) continue;
                        var sp = DataSponsors.Get(sid);
                        if (sp != null && protectedCats.Contains(GetEffectiveCategory(sp))) continue;
                        chosenIndices.Add(i);
                    }
                }
                for (int i = teamCount - 1; i >= 0 && chosenIndices.Count < hideCount; i--)
                {
                    if (chosenIndices.Contains(i)) continue;
                    string sid = myTeam.SponsorList.get_Item(i);
                    if (candidate != null && sid == candidate.Id) continue;
                    chosenIndices.Add(i);
                }

                if (chosenIndices.Count == 0) return;

                chosenIndices.Sort();
                _stashedTeam = myTeam;
                for (int k = chosenIndices.Count - 1; k >= 0; k--)
                {
                    int idx = chosenIndices[k];
                    string sid = myTeam.SponsorList.get_Item(idx);
                    _stashedTeamSponsorIds.Add((idx, sid));
                    myTeam.SponsorList.RemoveAt(idx);
                }
            }
            catch { }
        }

        private static void RestoreStashedTeamSponsors()
        {
            if (_stashedTeam == null || _stashedTeamSponsorIds.Count == 0) return;
            try
            {
                var list = _stashedTeam.SponsorList;
                if (list != null)
                {
                    for (int i = _stashedTeamSponsorIds.Count - 1; i >= 0; i--)
                    {
                        var (idx, sid) = _stashedTeamSponsorIds[i];
                        if (string.IsNullOrEmpty(sid) || list.Contains(sid)) continue;
                        if (idx >= 0 && idx <= list.Count)
                            list.Insert(idx, sid);
                        else
                            list.Add(sid);
                    }
                }
            }
            catch { }
            finally
            {
                _stashedTeamSponsorIds.Clear();
                _stashedTeam = null;
            }
        }

        private static Exception OnSponsorActionCapBypassFinalizer(Exception __exception)
        {
            if (_capBypassDepth > 0) _capBypassDepth--;
            if (_capBypassDepth > 0) return __exception;

            RestoreStashedTeamSponsors();
            return __exception;
        }

        private static void OnChooseOfSponsorsRenewStatusPostfix(ChooseOfSponsors __instance)
        {
            if (__instance == null) return;
            try
            {
                var sp = __instance._currentSponsor;
                if (sp == null || sp.Status != SponsorStatus.Available) return;

                var myTeam = FindUserTeamSafe();
                int signed = myTeam?.SponsorList != null ? myTeam.SponsorList.Count : 0;
                if (signed >= MaxSponsorSlots) return;

                if (__instance._statusText != null && !string.IsNullOrEmpty(__instance._statusText.text))
                {
                    string st = __instance._statusText.text;
                    if (st.Contains("最大") || st.Contains("maximum", StringComparison.OrdinalIgnoreCase))
                    {
                        __instance._statusText.text = "";
                        __instance._statusText.gameObject.SetActive(false);
                        __instance._offerBtn?.SetActive(true);
                    }
                }
            }
            catch { }
        }

        private static bool OnResolveSponsorTexturePrefix(string sponsorId, ref Texture __result)
        {
            if (string.IsNullOrEmpty(sponsorId)) return true;
            try
            {
                if (_shirtTexCache.TryGetValue(sponsorId, out var cached) && cached != null)
                {
                    __result = cached;
                    return false;
                }
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "NeuronaGames", "EsportsManager", "CustomAssets", "Sponsors");
                string pngPath = Path.Combine(dir, sponsorId + ".png");
                if (!File.Exists(pngPath)) return true;

                var bytes = File.ReadAllBytes(pngPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (ImageConversion.LoadImage(tex, bytes, false))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    tex.name = sponsorId + "_shirt";
                    _shirtTexCache[sponsorId] = tex;
                    __result = tex;
                    return false;
                }
                UnityEngine.Object.Destroy(tex);
            }
            catch { }
            return true;
        }

        // =====================================================================
        // REAL-NAME RENAMING & CUSTOM SPONSOR INJECTION
        // =====================================================================
        private static void OnSponsorsInitializedPostfix() => ApplyToLiveDatabase();
        private static void OnChooseOfSponsorsEnablePrefix() => ApplyToLiveDatabase();

        private static void OnChooseSponsorPostfix(ChooseOfSponsors __instance, DataSponsor sponsor)
        {
            if (__instance == null || sponsor == null) return;
            try
            {
                if (_customById.TryGetValue(sponsor.Id ?? "", out var def))
                {
                    if (__instance._detailsTxt != null)
                    {
                        bool isZh = IsZhLocale();
                        string bio = isZh ? (def.DescriptionZh ?? def.DescriptionEn) : (def.DescriptionEn ?? def.DescriptionZh);
                        if (!string.IsNullOrEmpty(bio))
                            __instance._detailsTxt.text = bio;
                    }
                    if (IsCharitySponsor(sponsor) && __instance._revenue != null)
                    {
                        __instance._revenue.text = $"${CharityMinMonthlyIncome} - ${CharityMaxMonthlyIncome}";
                    }
                }
                else if (SuiteConfig.EnableSponsorRealism.Value && __instance._detailsTxt != null && !string.IsNullOrEmpty(__instance._detailsTxt.text))
                {
                    string fixedBio = RewriteDescriptionText(__instance._detailsTxt.text);
                    if (!string.Equals(fixedBio, __instance._detailsTxt.text, StringComparison.Ordinal))
                        __instance._detailsTxt.text = fixedBio;
                }
            }
            catch { }
        }

        public static void ApplyToLiveDatabase()
        {
            if (!SuiteConfig.EnableSponsorRealism.Value) return;
            try
            {
                var list = Il2CppListUtil.ToManaged(DataSponsors.List);
                if (list == null || list.Count == 0) return;

                int renamed = 0;
                int countriesFixed = 0;
                var existingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s == null) continue;

                    string curName = (s.Name ?? "").Trim();
                    if (s.Id == "14" && (curName.Equals("Razer", StringComparison.OrdinalIgnoreCase) || curName.Equals("Rozer Edge", StringComparison.OrdinalIgnoreCase)))
                    {
                        s.Name = "Razer Blade";
                        s.Nick = "Razer Blade";
                        renamed++;
                    }
                    else if (_realNames.TryGetValue(curName, out var realName) && !string.Equals(curName, realName, StringComparison.Ordinal))
                    {
                        string oldNick = (s.Nick ?? "").Trim();
                        s.Name = realName;
                        if (string.IsNullOrEmpty(oldNick) || string.Equals(oldNick, curName, StringComparison.OrdinalIgnoreCase))
                            s.Nick = realName;
                        renamed++;
                    }

                    string finalName = (s.Name ?? "").Trim();
                    if (!string.IsNullOrEmpty(finalName))
                    {
                        if (VanillaSecurityBrandNames.Contains(finalName) && !string.IsNullOrEmpty(s.Id))
                            _securitySponsorIds.Add(s.Id);

                        // Fix obvious vanilla category mistakes (Discord & Discord Nitro belong in Media, not Onboarding/Education!)
                        if (finalName.Equals("Discord", StringComparison.OrdinalIgnoreCase) ||
                            finalName.Equals("Discord Nitro", StringComparison.OrdinalIgnoreCase))
                        {
                            s.Type = SponsorType.Media;
                        }

                        if (_tierOverrides.TryGetValue(finalName, out var wantTierStr))
                        {
                            var wantTier = ParseTier(wantTierStr);
                            if (s.Tier != wantTier) s.Tier = wantTier;
                        }

                        if (_realCountries.TryGetValue(finalName, out var realCountry) &&
                            !string.IsNullOrWhiteSpace(realCountry) &&
                            !string.Equals((s.Country ?? "").Trim(), realCountry, StringComparison.OrdinalIgnoreCase))
                        {
                            s.Country = realCountry;
                            countriesFixed++;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(s.Name)) existingNames.Add(s.Name.Trim());
                    if (!string.IsNullOrWhiteSpace(s.Nick)) existingNames.Add(s.Nick.Trim());
                }

                int injected = 0;
                if (SuiteConfig.EnableCustomSponsors.Value && _customSponsors.Count > 0)
                {
                    bool isZh = IsZhLocale();

                    foreach (var def in _customSponsors)
                    {
                        if (def == null || string.IsNullOrWhiteSpace(def.Id) || string.IsNullOrWhiteSpace(def.Name))
                            continue;

                        bool isSec = IsSecurityCategoryString(def.Type);
                        bool isTel = IsTelecomCategoryString(def.Type);
                        bool isHost = IsHostingCategoryString(def.Type);
                        bool isHeavy = IsHeavyMachineryCategoryString(def.Type);
                        bool isChar = IsCharityCategoryString(def.Type);
                        bool isAi = IsAiCategoryString(def.Type);
                        if (isSec) _securitySponsorIds.Add(def.Id);
                        if (isTel) _telecomSponsorIds.Add(def.Id);
                        if (isHost) _hostingSponsorIds.Add(def.Id);
                        if (isHeavy) _heavyMachinerySponsorIds.Add(def.Id);
                        if (isChar) _charitySponsorIds.Add(def.Id);
                        if (isAi) _aiSponsorIds.Add(def.Id);

                        var existingSp = DataSponsors.Get(def.Id);
                        if (existingSp != null)
                        {
                            // Sync tier & description updates on existing saves too!
                            var wantTier = ParseTier(def.Tier);
                            if (existingSp.Tier != wantTier) existingSp.Tier = wantTier;
                            string wantDesc = isZh ? (def.DescriptionZh ?? def.DescriptionEn ?? def.Name) : (def.DescriptionEn ?? def.DescriptionZh ?? def.Name);
                            if (!string.IsNullOrEmpty(wantDesc) && !string.Equals(existingSp.Description, wantDesc, StringComparison.Ordinal))
                                existingSp.Description = wantDesc;
                            if (isChar)
                            {
                                ClearCharityQuests(existingSp);
                            }
                            else if (existingSp.SponsorQuests == null || existingSp.SponsorQuests.Count == 0)
                            {
                                int dummy = 0;
                                EnsureSponsorHasQuests(existingSp, forceRefresh: false, ref dummy);
                            }
                            continue;
                        }
                        if (existingNames.Contains(def.Name.Trim())) continue;

                        try
                        {
                            var sp = new DataSponsor();
                            sp.Id = def.Id;
                            sp.Name = def.Name;
                            sp.Nick = string.IsNullOrWhiteSpace(def.Nick) ? def.Name : def.Nick;
                            sp.Country = string.IsNullOrWhiteSpace(def.Country) ? "United States" : def.Country;
                            sp.Tier = ParseTier(def.Tier);
                            sp.Type = (isSec || isTel || isHost || isHeavy || isChar || isAi) ? SponsorType.Infrastructure : ParseSponsorType(def.Type);
                            sp.Status = SponsorStatus.Available;
                            sp.Description = isZh ? (def.DescriptionZh ?? def.DescriptionEn ?? def.Name) : (def.DescriptionEn ?? def.DescriptionZh ?? def.Name);
                            if (!isChar)
                            {
                                // Only generate quest definitions while Available; vanilla initializes quest event listeners when signed!
                                try { sp.GenerateNewQuests(); } catch { }
                            }

                            DataSponsors.Add(sp);
                            existingNames.Add(def.Name.Trim());
                            injected++;
                        }
                        catch (Exception ex)
                        {
                            _log?.LogWarning($"[SponsorRealism] Failed injecting custom sponsor {def.Name}: {ex.Message}");
                        }
                    }
                }

                int descUpdated = RewriteSponsorDescriptionsTable();

                if (renamed > 0 || countriesFixed > 0 || injected > 0 || descUpdated > 0)
                {
                    LastRenamedCount += renamed;
                    LastCountryFixedCount += countriesFixed;
                    LastInjectedCount += injected;
                    LastDescRewrittenCount = Math.Max(LastDescRewrittenCount, descUpdated);
                    _log?.LogInfo($"[SponsorRealism] Applied: renamed={renamed}, countriesFixed={countriesFixed}, injected={injected}, Security={_securitySponsorIds.Count}, Telecom={_telecomSponsorIds.Count}, Hosting={_hostingSponsorIds.Count}, desc={descUpdated}.");
                    SafeSuiteBridge.RecordEvent("sponsor_realism", $"Renamed={renamed}, Countries={countriesFixed}, Injected={injected}, Security={_securitySponsorIds.Count}, Telecom={_telecomSponsorIds.Count}, Hosting={_hostingSponsorIds.Count}");
                }
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"[SponsorRealism] ApplyToLiveDatabase error: {ex.Message}");
            }
        }

        public static int RewriteSponsorDescriptionsTable()
        {
            if (_descReplaceRules.Count == 0) return 0;
            int updated = 0;
            try
            {
                var selected = LocalizationSettings.SelectedLocale;
                var db = LocalizationSettings.StringDatabase;
                if (selected == null || db == null) return 0;

                var tables = Il2CppListUtil.ToManaged(db.GetAllTables(selected).WaitForCompletion());
                for (int i = 0; i < tables.Count; i++)
                {
                    var tbl = tables[i];
                    if (tbl == null || tbl.SharedData == null || tbl.SharedData.Entries == null) continue;
                    if (!string.Equals(tbl.TableCollectionName, "Descriptions", StringComparison.OrdinalIgnoreCase)) continue;

                    var entries = Il2CppListUtil.ToManaged(tbl.SharedData.Entries);
                    for (int j = 0; j < entries.Count; j++)
                    {
                        var se = entries[j];
                        if (se == null || se.Key == null || !se.Key.StartsWith("sponsor/", StringComparison.OrdinalIgnoreCase))
                            continue;
                        var entry = tbl.GetEntry(se.Id);
                        if (entry == null || string.IsNullOrEmpty(entry.Value)) continue;

                        string next = RewriteDescriptionText(entry.Value);
                        if (!string.Equals(next, entry.Value, StringComparison.Ordinal))
                        {
                            entry.Value = next;
                            updated++;
                        }
                    }
                }
            }
            catch { }
            return updated;
        }

        private static string RewriteDescriptionText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string s = text;
            for (int i = 0; i < _descReplaceRules.Count; i++)
            {
                var (rx, rep) = _descReplaceRules[i];
                if (rx.IsMatch(s))
                    s = rx.Replace(s, rep);
            }
            return s;
        }

        private static Tier ParseTier(string s) => (s ?? "C").Trim().ToUpperInvariant() switch
        {
            "S" => Tier.S,
            "A" => Tier.A,
            "B" => Tier.B,
            "C" => Tier.C,
            _ => Tier.D
        };

        private static SponsorType ParseSponsorType(string s)
        {
            if (!string.IsNullOrWhiteSpace(s) && Enum.TryParse<SponsorType>(s.Trim(), true, out var parsed))
                return parsed;
            return SponsorType.Infrastructure;
        }
    }
}
