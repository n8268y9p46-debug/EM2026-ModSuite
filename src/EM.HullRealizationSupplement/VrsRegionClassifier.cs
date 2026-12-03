using System;
using System.Collections.Generic;

namespace EM.HullRealizationSupplement
{
    /// <summary>
    /// Official CS2 Valve Regional Standings (VRS) base regions in strict Major representation priority order:
    /// Europe (0) > Americas (1) > Asia (2).
    /// </summary>
    public enum VrsRegion
    {
        Europe = 0,
        Americas = 1,
        Asia = 2
    }

    public enum CountryPool
    {
        Europe = 0,           // Europe + CIS + Caucasus + Turkey + Cyprus + MENA (June 2025 Valve update)
        Americas = 1,         // North America + Central America + Caribbean + South America
        Asia = 2,             // East/SE/South/Central Asia + Oceania
        SubSaharanAfrica = 3, // Non-MENA Africa: floating downward-compatible into lowest-priority present region
        Unknown = 4           // "Non representative" / blank
    }

    public readonly struct RosterRegionResult
    {
        public VrsRegion Region { get; }
        public int EuropeCount { get; }
        public int AmericasCount { get; }
        public int AsiaCount { get; }
        public int SubSaharanCount { get; }
        public VrsRegion? SubSaharanAssignedTo { get; }
        public bool DecidedByTieBreaker { get; }
        public bool UsedClubFallback { get; }

        public RosterRegionResult(
            VrsRegion region,
            int europeCount,
            int americasCount,
            int asiaCount,
            int subSaharanCount,
            VrsRegion? subSaharanAssignedTo,
            bool decidedByTieBreaker,
            bool usedClubFallback)
        {
            Region = region;
            EuropeCount = europeCount;
            AmericasCount = americasCount;
            AsiaCount = asiaCount;
            SubSaharanCount = subSaharanCount;
            SubSaharanAssignedTo = subSaharanAssignedTo;
            DecidedByTieBreaker = decidedByTieBreaker;
            UsedClubFallback = usedClubFallback;
        }

        public string FormatBreakdownZh()
        {
            if (UsedClubFallback)
                return $"{VrsRegionClassifier.GetRegionShortZh(Region)}(俱乐部兜底)";

            var parts = new List<string>(4);
            if (EuropeCount > 0) parts.Add($"{EuropeCount}欧");
            if (AmericasCount > 0) parts.Add($"{AmericasCount}美");
            if (AsiaCount > 0) parts.Add($"{AsiaCount}亚");
            string core = parts.Count > 0 ? string.Join(" ", parts) : "无首发";
            if (SubSaharanCount > 0 && SubSaharanAssignedTo.HasValue)
                core += $" (含{SubSaharanCount}非→{VrsRegionClassifier.GetRegionShortZh(SubSaharanAssignedTo.Value)})";
            if (DecidedByTieBreaker)
                core += " [平票]";
            return core;
        }
    }

    /// <summary>
    /// Pure Valve CS2 VRS regional classification engine (2025/06 + 2026/10 Major Supplemental Rulebook):
    /// 1. Maps countries into EU (incl. CIS & MENA), Americas (NA+SA), Asia (Asia excl. MENA + Oceania),
    ///    and Sub-Saharan Africa (floating pool).
    /// 2. Sub-Saharan Africa players automatically join the lowest-priority VRS region already present on the roster
    ///    (priority order: EU > AM > AS; if all 5 are Sub-Saharan, defaults to AS).
    /// 3. Majority (>=3) wins; 2-2-1 ties break strictly by Major representation priority: EU > AM > AS.
    /// 4. Also validates the Major substitute constraint: replacing any single starter with the substitute must not
    ///    change the team's VRS region.
    /// </summary>
    public static class VrsRegionClassifier
    {
        private static readonly Dictionary<string, CountryPool> CountryMap = BuildCountryMap();

        public static string GetRegionNameZh(VrsRegion region) => region switch
        {
            VrsRegion.Europe => "欧洲区 (EU)",
            VrsRegion.Americas => "美洲区 (AM)",
            VrsRegion.Asia => "亚洲区 (AS)",
            _ => region.ToString()
        };

        public static string GetRegionShortZh(VrsRegion region) => region switch
        {
            VrsRegion.Europe => "欧",
            VrsRegion.Americas => "美",
            VrsRegion.Asia => "亚",
            _ => "?"
        };

        public static string GetRegionCode(VrsRegion region) => region switch
        {
            VrsRegion.Europe => "EU",
            VrsRegion.Americas => "AM",
            VrsRegion.Asia => "AS",
            _ => "AS"
        };

        public static CountryPool GetCountryPool(string rawCountry)
        {
            if (string.IsNullOrWhiteSpace(rawCountry))
                return CountryPool.Unknown;

            string canonical = NormalizeCountryName(rawCountry);
            if (CountryMap.TryGetValue(canonical, out var pool))
                return pool;

            return CountryPool.Unknown;
        }

        private static string NormalizeCountryName(string raw)
        {
            string trimmed = raw.Trim();
            try
            {
                string canonical = CountrySpellings.Canonical(trimmed);
                if (!string.IsNullOrWhiteSpace(canonical))
                    trimmed = canonical.Trim();
            }
            catch
            {
                // Fallback for non-Unity/IL2CPP callers.
            }
            return trimmed;
        }

        /// <summary>
        /// Classifies a lineup of starter nationalities strictly per Valve 2025/06 VRS rules.
        /// </summary>
        public static RosterRegionResult ClassifyCountries(IReadOnlyList<string> starterCountries, string fallbackClubCountry = null)
        {
            int eu = 0;
            int am = 0;
            int asia = 0;
            int subSaharan = 0;

            if (starterCountries != null)
            {
                for (int i = 0; i < starterCountries.Count; i++)
                {
                    switch (GetCountryPool(starterCountries[i]))
                    {
                        case CountryPool.Europe: eu++; break;
                        case CountryPool.Americas: am++; break;
                        case CountryPool.Asia: asia++; break;
                        case CountryPool.SubSaharanAfrica: subSaharan++; break;
                    }
                }
            }

            VrsRegion? subAssigned = null;
            if (subSaharan > 0)
            {
                // Downward-compatible floating rule: assign to the LOWEST priority region already present (EU > AM > AS).
                if (asia > 0)
                {
                    asia += subSaharan;
                    subAssigned = VrsRegion.Asia;
                }
                else if (am > 0)
                {
                    am += subSaharan;
                    subAssigned = VrsRegion.Americas;
                }
                else if (eu > 0)
                {
                    eu += subSaharan;
                    subAssigned = VrsRegion.Europe;
                }
                else
                {
                    // All known starters are Sub-Saharan African
                    asia += subSaharan;
                    subAssigned = VrsRegion.Asia;
                }
            }

            int max = Math.Max(eu, Math.Max(am, asia));
            if (max == 0)
            {
                VrsRegion fb = GetCountryPool(fallbackClubCountry) switch
                {
                    CountryPool.Europe => VrsRegion.Europe,
                    CountryPool.Americas => VrsRegion.Americas,
                    _ => VrsRegion.Asia
                };
                return new RosterRegionResult(fb, 0, 0, 0, 0, null, decidedByTieBreaker: false, usedClubFallback: true);
            }

            int tiedAtMax = (eu == max ? 1 : 0) + (am == max ? 1 : 0) + (asia == max ? 1 : 0);
            bool tieBreaker = tiedAtMax > 1;

            // Tie-breaker strictly prefers Major representation priority: EU > AM > AS
            VrsRegion winner = eu == max
                ? VrsRegion.Europe
                : (am == max ? VrsRegion.Americas : VrsRegion.Asia);

            return new RosterRegionResult(winner, eu, am, asia, subSaharan, subAssigned, tieBreaker, usedClubFallback: false);
        }

        /// <summary>
        /// Valve Major Supplemental Rulebook substitute constraint:
        /// A registered substitute is valid only if replacing ANY single starter on the 5-man core
        /// produces the exact same VRS regional assignment.
        /// </summary>
        public static bool IsSubstituteRegionSafe(IReadOnlyList<string> starterCountries, string substituteCountry, out VrsRegion? conflictingRegion)
        {
            conflictingRegion = null;
            if (starterCountries == null || starterCountries.Count == 0)
                return true;

            VrsRegion baseRegion = ClassifyCountries(starterCountries).Region;
            var buffer = new string[starterCountries.Count];
            for (int i = 0; i < starterCountries.Count; i++)
                buffer[i] = starterCountries[i];

            for (int i = 0; i < buffer.Length; i++)
            {
                string saved = buffer[i];
                buffer[i] = substituteCountry;
                VrsRegion next = ClassifyCountries(buffer).Region;
                buffer[i] = saved;
                if (next != baseRegion)
                {
                    conflictingRegion = next;
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Classifies a live DataTeam strictly from its 5 MainSquad starters (falling back to FullSquad then club country only if < 5 starters).
        /// </summary>
        public static RosterRegionResult ClassifyTeam(DataTeam team)
        {
            if (team == null)
                return new RosterRegionResult(VrsRegion.Europe, 0, 0, 0, 0, null, false, true);

            var countries = ExtractStarterCountries(team, out _);
            return ClassifyCountries(countries, team.Country);
        }

        public static List<string> ExtractStarterCountries(DataTeam team, out List<string> starterIds)
        {
            var countries = new List<string>(5);
            starterIds = new List<string>(5);
            if (team == null) return countries;

            try
            {
                var main = team.MainSquad;
                if (main != null)
                {
                    for (int i = 0; i < main.Count && starterIds.Count < 5; i++)
                    {
                        string pid = main.get_Item(i);
                        if (string.IsNullOrEmpty(pid) || starterIds.Contains(pid)) continue;
                        var p = DataPlayers.Get(pid);
                        if (p == null) continue;
                        starterIds.Add(pid);
                        countries.Add(p.Country ?? string.Empty);
                    }
                }

                if (starterIds.Count < 5 && team.FullSquad != null)
                {
                    var full = team.FullSquad;
                    for (int i = 0; i < full.Count && starterIds.Count < 5; i++)
                    {
                        string pid = full.get_Item(i);
                        if (string.IsNullOrEmpty(pid) || starterIds.Contains(pid)) continue;
                        var p = DataPlayers.Get(pid);
                        if (p == null) continue;
                        starterIds.Add(pid);
                        countries.Add(p.Country ?? string.Empty);
                    }
                }
            }
            catch
            {
                // Safe fallback if DataPlayers is not initialized yet
            }

            return countries;
        }

        private static Dictionary<string, CountryPool> BuildCountryMap()
        {
            var m = new Dictionary<string, CountryPool>(StringComparer.OrdinalIgnoreCase);

            void Add(CountryPool pool, params string[] names)
            {
                for (int i = 0; i < names.Length; i++)
                    m[names[i]] = pool;
            }

            // 1. Europe (Traditional Europe + CIS + Caucasus + Turkey + Cyprus + Greenland)
            Add(CountryPool.Europe,
                "Albania", "Andorra", "Armenia", "Austria", "Azerbaijan",
                "Belarus", "Belgium", "Bosnia and Herzegovina", "Bosnia", "Bulgaria",
                "Croatia", "Cyprus", "Czech Republic", "Czechia",
                "Denmark", "England", "Estonia", "Faroe Islands", "Finland", "France",
                "Georgia", "Germany", "Gibraltar", "Greece", "Greenland",
                "Hungary", "Iceland", "Ireland", "Isle of Man", "Italy",
                "Kosovo", "Latvia", "Liechtenstein", "Lithuania", "Luxembourg",
                "Macedonia", "Malta", "Moldova", "Monaco", "Montenegro",
                "Netherlands", "North Macedonia", "Northern Ireland", "Norway",
                "Poland", "Portugal", "Romania", "Russia", "Russian Federation",
                "San Marino", "Scotland", "Serbia", "Slovakia", "Slovenia", "Spain", "Sweden", "Switzerland",
                "Turkey", "Turkiye", "Türkiye", "UK", "Ukraine", "United Kingdom", "Vatican City", "Wales");

            // 2. MENA -> Mapped to Europe VRS since Valve's June 2025 VRS update
            Add(CountryPool.Europe,
                "Algeria", "Bahrain", "Egypt", "Iraq", "Israel", "Jordan",
                "Kuwait", "Lebanon", "Libya", "Morocco", "Oman", "Palestine",
                "Qatar", "Saudi Arabia", "Syria", "Tunisia",
                "UAE", "United Arab Emirates", "Yemen");

            // 3. Americas (North America + Central America + Caribbean + South America)
            Add(CountryPool.Americas,
                "Antigua and Barbuda", "Argentina", "Aruba", "Bahamas", "Barbados", "Belize", "Bermuda",
                "Bolivia", "Brazil", "Canada", "Cayman Islands", "Chile", "Colombia", "Costa Rica", "Cuba", "Curacao",
                "Dominica", "Dominican Republic", "Ecuador", "El Salvador", "Grenada", "Guatemala", "Guyana",
                "Haiti", "Honduras", "Jamaica", "Mexico", "Nicaragua", "Panama", "Paraguay", "Peru", "Puerto Rico",
                "Saint Kitts and Nevis", "Saint Lucia", "Saint Vincent and the Grenadines", "Suriname",
                "Trinidad and Tobago", "United States", "United States of America", "USA", "US", "Uruguay", "Venezuela");

            // 4. Asia (East, Southeast, South, Central Asia + Iran + Oceania)
            Add(CountryPool.Asia,
                "Afghanistan", "Australia", "Bangladesh", "Bhutan", "Brunei", "Cambodia",
                "China", "Chinese Taipei", "Fiji", "Guam", "Hong Kong", "India", "Indonesia", "Iran",
                "Japan", "Kazakhstan", "Korea", "Kyrgyzstan", "Laos", "Macau", "Malaysia", "Maldives",
                "Micronesia", "Micronesia Federated", "Federated States of Micronesia", "Mongolia", "Myanmar",
                "Nepal", "New Caledonia", "New Zealand", "North Korea", "Pakistan", "Papua New Guinea", "Philippines",
                "Samoa", "Singapore", "South Korea", "Republic of Korea", "Sri Lanka",
                "Taiwan", "Tajikistan", "Thailand", "Timor-Leste", "East Timor", "Tonga", "Turkmenistan",
                "Uzbekistan", "Vanuatu", "Vietnam");

            // 5. Sub-Saharan Africa (Non-MENA Africa -> Floating downward-compatible pool)
            Add(CountryPool.SubSaharanAfrica,
                "Angola", "Benin", "Botswana", "Burkina Faso", "Burundi",
                "Cameroon", "Cape Verde", "Cabo Verde", "Central African Republic", "Chad", "Comoros",
                "Congo", "DR Congo", "Democratic Republic of the Congo", "Republic of the Congo",
                "Cote d'Ivoire", "Côte d'Ivoire", "Djibouti", "Equatorial Guinea", "Eritrea", "Eswatini", "Ethiopia",
                "Gabon", "Gambia", "Ghana", "Guinea", "Guinea-Bissau", "Ivory Coast",
                "Kenya", "Lesotho", "Liberia", "Madagascar", "Malawi", "Mali", "Mauritania", "Mauritius", "Mozambique",
                "Namibia", "Niger", "Nigeria", "Rwanda", "Sao Tome and Principe", "Senegal", "Seychelles",
                "Sierra Leone", "Somalia", "South Africa", "South Sudan", "Sudan", "Swaziland",
                "Tanzania", "Togo", "Uganda", "Zambia", "Zimbabwe");

            return m;
        }
    }
}
