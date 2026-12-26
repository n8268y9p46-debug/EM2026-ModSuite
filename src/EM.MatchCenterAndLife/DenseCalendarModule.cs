using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace EM.MatchCenterAndLife
{
    /// <summary>
    /// Dense multi-tournament calendar engine:
    /// 1. Concurrent non-LAN online tournaments (calendar overlap + multi-event team entry).
    /// 2. Online double-match days (up to 2 rounds/day for online non-playoff stages).
    /// 3. VRS-bubble online Closed Qualifiers feeding into T1/T2 main events.
    /// 4. Pre-event withdrawals and VRS replacement invitations (both AI and user-initiated).
    /// </summary>
    internal static class DenseCalendarModule
    {
        private static DataTournament _fillingTournamentContext;
        private static bool _inDoubleMatchPass;
        private static readonly Dictionary<string, string> _afternoonTriggeredDay = new(StringComparer.OrdinalIgnoreCase);

        public static void ResetSessionState()
        {
            _fillingTournamentContext = null;
            _inDoubleMatchPass = false;
            _afternoonTriggeredDay.Clear();
        }

        public static void Initialize(Harmony harmony)
        {
            PatchSafe(harmony, typeof(TournamentYearScheduler), nameof(TournamentYearScheduler.HasTournamentOverlap),
                postfix: nameof(OnHasTournamentOverlapPostfix));

            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList),
                prefix: nameof(OnFillRegisteredListPrefix), prefixPriority: Priority.First,
                finalizer: nameof(OnFillRegisteredListFinalizer));

            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.GetAvailableTeams),
                postfix: nameof(OnGetAvailableTeamsPostfix), postfixPriority: Priority.High);

            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.TryRegisterPlayer),
                prefix: nameof(OnTryRegisterPlayerPrefix), prefixPriority: Priority.Low);

            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.RegisterPlayer),
                prefix: nameof(OnRegisterPlayerPrefix));

            PatchSafe(harmony, typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents),
                prefix: nameof(OnCheckEventsPrefix),
                postfix: nameof(OnCheckEventsPostfix));

            PatchSafe(harmony, typeof(CalendarController), nameof(CalendarController.OnMatchEnded),
                postfix: nameof(OnCalendarMatchEndedPostfix));

            PatchSafe(harmony, typeof(MatchesEngine), nameof(MatchesEngine.ProcessAIMatches),
                postfix: nameof(OnProcessAiMatchesPostfix));

            MatchCenterPlugin.LogSource?.LogInfo("[HullMatchCenter] DenseCalendarModule initialized (Concurrent Online + Double-Match Day + Closed Qualifiers + Withdrawals).");
        }

        private static void PatchSafe(Harmony harmony, Type t, string method,
            string prefix = null, int prefixPriority = Priority.Normal,
            string postfix = null, int postfixPriority = Priority.Normal,
            string finalizer = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                if (m == null)
                {
                    MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Missing method {t.Name}.{method}");
                    return;
                }
                HarmonyMethod pre = prefix != null ? new HarmonyMethod(typeof(DenseCalendarModule), prefix) { priority = prefixPriority } : null;
                HarmonyMethod post = postfix != null ? new HarmonyMethod(typeof(DenseCalendarModule), postfix) { priority = postfixPriority } : null;
                HarmonyMethod fin = finalizer != null ? new HarmonyMethod(typeof(DenseCalendarModule), finalizer) : null;
                harmony.Patch(m, pre, post, finalizer: fin);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Patch error {t.Name}.{method}: {ex.Message}");
            }
        }

        // =====================================================================
        // 1. CONCURRENT ONLINE TOURNAMENTS (CALENDAR & MULTI-ENTRY)
        // =====================================================================
        private static void OnHasTournamentOverlapPostfix(
            Il2CppSystem.DateTime start,
            Il2CppSystem.DateTime end,
            Il2CppSystem.Collections.Generic.IReadOnlyList<DataTournament> tournaments,
            ref bool __result)
        {
            if (!__result || !MatchCenterConfig.EnableConcurrentOnlineEvents.Value) return;
            if (tournaments == null) return;

            try
            {
                int maxConcurrent = Math.Clamp(MatchCenterConfig.MaxConcurrentOnlineTournaments.Value, 1, 4);
                if (maxConcurrent <= 1) return;

                var list = tournaments.TryCast<Il2CppSystem.Collections.Generic.List<DataTournament>>();
                if (list == null) return;

                DateTime s = ToManagedDate(start);
                DateTime e = ToManagedDate(end);
                int overlapCount = 0;

                for (int i = 0; i < list.Count; i++)
                {
                    var t = list.get_Item(i);
                    if (t == null || !t.HasSchedule) continue;

                    DateTime ts = ToManagedDate(t.DateStart).AddDays(-1);
                    DateTime te = ToManagedDate(t.DateEnd);
                    if (s <= te && e >= ts)
                    {
                        // Never override vanilla overlap protection when colliding with any LAN or Major/T1/T2 event!
                        if (t.IsLan || (t.Tier != TournamentType.T3 && t.Tier != TournamentType.T4))
                        {
                            __result = true;
                            return;
                        }
                        overlapCount++;
                    }
                }

                __result = overlapCount >= maxConcurrent;
            }
            catch { }
        }

        private static void OnFillRegisteredListPrefix(DataTournament tournament)
        {
            _fillingTournamentContext = tournament;
        }

        private static void OnFillRegisteredListFinalizer()
        {
            _fillingTournamentContext = null;
        }

        private static void OnGetAvailableTeamsPostfix(ref Il2CppSystem.Collections.Generic.List<DataTeam> __result)
        {
            if (!MatchCenterConfig.EnableConcurrentOnlineEvents.Value) return;
            var target = _fillingTournamentContext;
            if (target == null || target.IsLan || __result == null) return;

            try
            {
                var existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < __result.Count; i++)
                {
                    var item = __result.get_Item(i);
                    if (item != null && !string.IsNullOrEmpty(item.Id))
                        existingIds.Add(item.Id);
                }

                var allTeams = GetAllTeamsSafe();
                var active = ProLifeEngine.GetActiveTournamentsSafe();
                bool addedAny = false;

                for (int i = 0; i < allTeams.Count; i++)
                {
                    var team = allTeams[i];
                    if (team == null || string.IsNullOrEmpty(team.Id)) continue;
                    if (existingIds.Contains(team.Id)) continue;
                    if (!IsAiTeamEligibleForOnlineFill(team, target, active)) continue;

                    __result.Add(team);
                    existingIds.Add(team.Id);
                    addedAny = true;
                }

                if (addedAny)
                {
                    var ordered = new List<DataTeam>(__result.Count);
                    for (int i = 0; i < __result.Count; i++)
                        ordered.Add(__result.get_Item(i));
                    ordered.Sort((a, b) => (b?.ERS ?? 0).CompareTo(a?.ERS ?? 0));

                    __result.Clear();
                    for (int i = 0; i < ordered.Count; i++)
                        __result.Add(ordered[i]);
                }
            }
            catch { }
        }

        private static bool OnTryRegisterPlayerPrefix(
            TournamentEngine __instance,
            DataTournament tournament,
            DataTeam team,
            ref TournamentRegistration __result)
        {
            if (tournament == null || team == null) return true;
            try
            {
                if (DataTeam.IsOwnedByUser(team.Id) &&
                    LifeStateStore.Current.UserWithdrawnTourneyIds.Contains(tournament.Id))
                {
                    __result = TournamentRegistration.Refused;
                    return false;
                }

                if (!MatchCenterConfig.EnableConcurrentOnlineEvents.Value)
                    return true;

                // Enforce full vanilla eligibility, capacity, 5-player squad, and org-duplicate rules before bypassing!
                if (!IsBaseRegistrationEligible(tournament, team))
                    return true;

                if (!CanTeamEnterEvent(team.Id, tournament, out _))
                    return true;

                // Register cleanly without wiping non-conflicting concurrent registrations.
                tournament.AddParticipant(team.Id);
                try { DataEmails.DeactivateAllByAuthor(tournament.Id, EmailAuthorType.Tournament); } catch { }
                try { TournamentEngine.OnTournamentRegistred?.Invoke(tournament); } catch { }

                __result = TournamentRegistration.Registered;
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static bool IsBaseRegistrationEligible(DataTournament tournament, DataTeam team)
        {
            if (tournament == null || team == null || string.IsNullOrEmpty(team.Id)) return false;
            if (tournament.State != TournamentState.Registration) return false;
            if (IsTeamInTournament(tournament, team.Id)) return false;
            if (tournament.ParticipantCountTarget > 0 &&
                tournament.Participants != null &&
                tournament.Participants.Count >= tournament.ParticipantCountTarget)
                return false;
            if (!HasFiveFieldablePlayers(team)) return false;
            if (HasSameOrgParticipant(tournament, team)) return false;
            try
            {
                if (!TournamentEngine.CanParticipateInTournament(tournament, team))
                    return false;
            }
            catch { }
            return true;
        }

        private static bool HasSameOrgParticipant(DataTournament tournament, DataTeam candidate)
        {
            if (tournament?.Participants == null || candidate == null) return false;
            try
            {
                string myOrg = TournamentEngine.GetOrgRegistrationKey(candidate);
                if (string.IsNullOrEmpty(myOrg)) return false;
                foreach (var kv in tournament.Participants)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    var existing = SafeGetTeam(kv.Key);
                    if (existing == null) continue;
                    string org = TournamentEngine.GetOrgRegistrationKey(existing);
                    if (string.Equals(org, myOrg, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static bool OnRegisterPlayerPrefix(DataTournament tournament, DataTeam team)
        {
            if (!MatchCenterConfig.EnableConcurrentOnlineEvents.Value) return true;
            if (tournament == null || team == null) return true;

            try
            {
                if (!IsBaseRegistrationEligible(tournament, team))
                    return true;

                int maxOnline = Math.Clamp(MatchCenterConfig.MaxTeamConcurrentOnline.Value, 1, 3);
                var active = ProLifeEngine.GetActiveTournamentsSafe();
                var overlappingOnlineRegs = new List<DataTournament>();
                int overlappingInProgressOnline = 0;

                for (int i = 0; i < active.Count; i++)
                {
                    var other = active[i];
                    if (other == null || other.Id == tournament.Id) continue;
                    if (other.State == TournamentState.Finished) continue;
                    if (!IsTeamInTournament(other, team.Id)) continue;
                    if (!DatesOverlap(tournament, other)) continue;

                    // If already playing an InProgress tournament that conflicts (especially LAN), fall back to vanilla rejection.
                    if (other.State == TournamentState.InProgress)
                    {
                        if (tournament.IsLan || other.IsLan)
                            return true;
                        overlappingInProgressOnline++;
                        continue;
                    }

                    if (other.State != TournamentState.Registration) continue;

                    // Remove any overlapping LAN registration conflict; keep non-conflicting online registrations up to cap.
                    if (tournament.IsLan || other.IsLan)
                        other.RemoveParticipant(team.Id);
                    else
                        overlappingOnlineRegs.Add(other);
                }

                if (!tournament.IsLan && overlappingInProgressOnline >= maxOnline)
                    return true;

                // If registering for an online event would exceed the team's concurrent online cap, drop lowest-tier overflow.
                int allowedRegs = Math.Max(0, maxOnline - 1 - overlappingInProgressOnline);
                if (!tournament.IsLan && overlappingOnlineRegs.Count > allowedRegs)
                {
                    overlappingOnlineRegs.Sort((a, b) => GetTierPrestigeRank(b.Tier).CompareTo(GetTierPrestigeRank(a.Tier)));
                    int toDrop = overlappingOnlineRegs.Count - allowedRegs;
                    for (int i = 0; i < toDrop && i < overlappingOnlineRegs.Count; i++)
                        overlappingOnlineRegs[i].RemoveParticipant(team.Id);
                }

                tournament.AddParticipant(team.Id);
                try { DataEmails.DeactivateAllByAuthor(tournament.Id, EmailAuthorType.Tournament); } catch { }
                try { TournamentEngine.OnTournamentRegistred?.Invoke(tournament); } catch { }
                return false;
            }
            catch
            {
                return true;
            }
        }

        public static bool CanTeamEnterEvent(string teamId, DataTournament target, out string blockReason, List<DataTournament> active = null)
        {
            blockReason = "";
            if (string.IsNullOrEmpty(teamId) || target == null)
            {
                blockReason = "无效赛事";
                return false;
            }

            int maxOnline = Math.Clamp(MatchCenterConfig.MaxTeamConcurrentOnline.Value, 1, 3);
            active ??= ProLifeEngine.GetActiveTournamentsSafe();
            int overlappingOnline = 0;

            for (int i = 0; i < active.Count; i++)
            {
                var other = active[i];
                if (other == null || other.Id == target.Id) continue;
                if (other.State == TournamentState.Finished) continue;
                if (!IsTeamInTournament(other, teamId)) continue;
                if (!DatesOverlap(target, other)) continue;

                if (target.IsLan || other.IsLan)
                {
                    blockReason = $"与线下赛 {other.Name} 赛程冲突";
                    return false;
                }
                overlappingOnline++;
            }

            if (!target.IsLan && overlappingOnline >= maxOnline)
            {
                blockReason = $"同时间段线上赛已达上限 ({maxOnline} 项)";
                return false;
            }

            return true;
        }

        // =====================================================================
        // 2. DAILY CHECK: WITHDRAWALS, VRS REPLACEMENTS & CLOSED QUALIFIERS
        // =====================================================================
        private static void OnCheckEventsPrefix()
        {
            try
            {
                if (GlobalValues.DataTeam == null) return;
                var today = LifeStateStore.GetGameDate();
                // Backfill any unaccepted VRS replacement seats BEFORE vanilla CheckEvents transitions today's tournaments to InProgress!
                BackfillDueReplacementOffersBeforeStart(today);
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] OnCheckEventsPrefix error: {ex.Message}");
            }
        }

        private static void BackfillDueReplacementOffersBeforeStart(DateTime today)
        {
            var st = LifeStateStore.Current;
            if (st.PendingReplacementOffers == null || st.PendingReplacementOffers.Count == 0) return;

            string myId = GlobalValues.TeamId ?? "";
            bool changed = false;

            for (int i = st.PendingReplacementOffers.Count - 1; i >= 0; i--)
            {
                var offer = st.PendingReplacementOffers[i];
                if (offer == null)
                {
                    st.PendingReplacementOffers.RemoveAt(i);
                    changed = true;
                    continue;
                }

                var t = SafeGetTournament(offer.TournamentId);
                if (t == null)
                {
                    st.PendingReplacementOffers.RemoveAt(i);
                    changed = true;
                    continue;
                }

                if (t.State == TournamentState.Registration && (ToManagedDate(t.DateStart) - today).Days <= 0)
                {
                    st.PendingReplacementOffers.RemoveAt(i);
                    changed = true;

                    bool needSeat = t.ParticipantCountTarget <= 0 ||
                                    t.Participants == null ||
                                    t.Participants.Count < t.ParticipantCountTarget;
                    if (needSeat && !IsTeamInTournament(t, myId))
                    {
                        var fallbackAi = FindBestVrsReplacement(t, excludeTeamId: myId, allowUser: false);
                        if (fallbackAi != null)
                            t.AddParticipant(fallbackAi.Id);
                    }
                }
            }

            if (changed)
                LifeStateStore.Save();
        }

        private static void OnCheckEventsPostfix()
        {
            try
            {
                if (GlobalValues.DataTeam == null) return;
                var today = LifeStateStore.GetGameDate();

                PruneExpiredReplacementOffers(today);

                if (MatchCenterConfig.EnableWithdrawalAndReplacement.Value)
                    ProcessDailyWithdrawalsAndReplacements(today);

                if (MatchCenterConfig.EnableClosedQualifiers.Value)
                {
                    ProcessDailyClosedQualifiers(today);
                    AdvanceActiveClosedQualifiers(allowSameDayFinal: false);
                }
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] OnCheckEventsPostfix error: {ex.Message}");
            }
        }

        // =====================================================================
        // 3. ONLINE DOUBLE-MATCH DAYS & QUALIFIER PROGRESSION
        // =====================================================================
        private static void OnCalendarMatchEndedPostfix()
        {
            if (_inDoubleMatchPass) return;
            _inDoubleMatchPass = true;
            try
            {
                if (MatchCenterConfig.EnableClosedQualifiers.Value)
                    AdvanceActiveClosedQualifiers(allowSameDayFinal: MatchCenterConfig.EnableOnlineDoubleMatchDay.Value);

                if (MatchCenterConfig.EnableOnlineDoubleMatchDay.Value)
                    TryScheduleUserOnlineAfternoonRound();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] OnCalendarMatchEndedPostfix error: {ex.Message}");
            }
            finally
            {
                _inDoubleMatchPass = false;
            }
        }

        private static void OnProcessAiMatchesPostfix()
        {
            if (_inDoubleMatchPass) return;
            _inDoubleMatchPass = true;
            try
            {
                if (MatchCenterConfig.EnableClosedQualifiers.Value)
                    AdvanceActiveClosedQualifiers(allowSameDayFinal: false);

                if (MatchCenterConfig.EnableOnlineDoubleMatchDay.Value)
                    TryScheduleAiOnlyOnlineAfternoonRounds();
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] OnProcessAiMatchesPostfix error: {ex.Message}");
            }
            finally
            {
                _inDoubleMatchPass = false;
            }
        }

        private static void TryScheduleUserOnlineAfternoonRound()
        {
            var todayMatches = GlobalValues.TodayMatches;
            if (todayMatches == null || todayMatches.Count == 0) return;

            string myId = GlobalValues.TeamId;
            if (string.IsNullOrEmpty(myId)) return;

            // Count how many official matches the user team already has scheduled today.
            int userMatchCountToday = 0;
            DataMatch lastUserOnlineMatch = null;
            for (int i = 0; i < todayMatches.Count; i++)
            {
                var m = todayMatches.get_Item(i);
                if (m == null || m.Type == TypeMatch.TRAINING) continue;
                bool ours = string.Equals(m.Team1Id, myId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(m.Team2Id, myId, StringComparison.OrdinalIgnoreCase);
                if (ours)
                {
                    userMatchCountToday++;
                    if (m.IsMatchOver && !string.IsNullOrEmpty(m.TournamentId))
                        lastUserOnlineMatch = m;
                }
            }

            // Cap at 2 matches per day for the user team.
            if (userMatchCountToday >= 2 || lastUserOnlineMatch == null) return;

            var tourney = SafeGetTournament(lastUserOnlineMatch.TournamentId);
            if (!IsEligibleForAfternoonRound(tourney)) return;

            string todayIso = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd");
            if (_afternoonTriggeredDay.TryGetValue(tourney.Id, out string prevDay) && prevDay == todayIso)
                return;

            // Finish remaining AI-only morning matches of this online tournament so the stage can advance to the afternoon round.
            var engine = MatchesEngine.Instance;
            if (engine == null) return;
            for (int i = 0; i < todayMatches.Count; i++)
            {
                var m = todayMatches.get_Item(i);
                if (m == null || m.IsMatchOver || m.TournamentId != tourney.Id) continue;
                if (string.Equals(m.Team1Id, myId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Team2Id, myId, StringComparison.OrdinalIgnoreCase))
                    return; // Another unplayed user match in this tournament already exists today.

                SimulateSingleAiMatchSafe(engine, tourney, m);
            }

            var stage = tourney.CurrentStage;
            if (stage == null || stage.IsFinished()) return;

            _afternoonTriggeredDay[tourney.Id] = todayIso;
            tourney.ProcessCurrentStage();

            try { CalendarController.Instance?.UpdateBtnText(); } catch { }
        }

        private static void TryScheduleAiOnlyOnlineAfternoonRounds()
        {
            var todayMatches = GlobalValues.TodayMatches;
            var engine = MatchesEngine.Instance;
            if (todayMatches == null || engine == null) return;

            string myId = GlobalValues.TeamId ?? "";
            string todayIso = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd");

            var tourneyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < todayMatches.Count; i++)
            {
                var m = todayMatches.get_Item(i);
                if (m != null && !string.IsNullOrEmpty(m.TournamentId))
                    tourneyIds.Add(m.TournamentId);
            }

            foreach (var tid in tourneyIds)
            {
                var tourney = SafeGetTournament(tid);
                if (!IsEligibleForAfternoonRound(tourney)) continue;
                if (IsTeamInTournament(tourney, myId)) continue; // User tournaments are handled in OnMatchEnded.
                if (_afternoonTriggeredDay.TryGetValue(tid, out string prev) && prev == todayIso) continue;

                // Ensure all morning matches of this tournament are finished.
                bool anyUnfinished = false;
                for (int i = 0; i < todayMatches.Count; i++)
                {
                    var m = todayMatches.get_Item(i);
                    if (m != null && m.TournamentId == tid && !m.IsMatchOver)
                    {
                        anyUnfinished = true;
                        break;
                    }
                }
                if (anyUnfinished) continue;

                var stage = tourney.CurrentStage;
                if (stage == null || stage.IsFinished()) continue;

                _afternoonTriggeredDay[tid] = todayIso;
                int before = todayMatches.Count;
                tourney.ProcessCurrentStage();

                // Resolve the newly generated afternoon AI-only matches before BeforeNextDay clears TodayMatches.
                for (int i = before; i < todayMatches.Count; i++)
                {
                    var m = todayMatches.get_Item(i);
                    if (m != null && !m.IsMatchOver && m.TournamentId == tid)
                        SimulateSingleAiMatchSafe(engine, tourney, m);
                }
            }
        }

        private static bool IsEligibleForAfternoonRound(DataTournament tourney)
        {
            if (tourney == null) return false;
            if (tourney.IsLan) return false;
            if (tourney.State != TournamentState.InProgress) return false;
            var stage = tourney.CurrentStage;
            if (stage == null || stage.IsFinished()) return false;
            if (stage.StageType == StageType.Playoff) return false;
            return true;
        }

        private static void SimulateSingleAiMatchSafe(MatchesEngine engine, DataTournament tourney, DataMatch match)
        {
            if (engine == null || match == null || match.IsMatchOver) return;
            try
            {
                engine.ProccesAIMatch(match);
                if (!match.IsMatchOver) return;
                if (tourney != null && match.Type != TypeMatch.TRAINING)
                {
                    try { tourney.RecordResults(match); } catch { }
                    try { engine.RecordERSResults(match, false); } catch { }
                }
            }
            catch { }
        }

        // =====================================================================
        // 4. CLOSED QUALIFIERS (VRS BUBBLE -> MAIN EVENT)
        // =====================================================================
        private static void ProcessDailyClosedQualifiers(DateTime today)
        {
            var st = LifeStateStore.Current;
            var active = ProLifeEngine.GetActiveTournamentsSafe();
            string myId = GlobalValues.TeamId ?? "";

            for (int i = 0; i < active.Count; i++)
            {
                var t = active[i];
                if (t == null || string.IsNullOrEmpty(t.Id)) continue;
                if (t.State != TournamentState.Registration) continue;
                if (t.Tier != TournamentType.T1 && t.Tier != TournamentType.T2) continue;
                if (st.ProcessedQualifierTourneyIds.Contains(t.Id)) continue;

                int daysToStart = (ToManagedDate(t.DateStart) - today).Days;
                if (daysToStart < 3 || daysToStart > 5) continue;

                // Limit concurrent active closed qualifiers to avoid clutter.
                if (st.ActiveClosedQualifiers.Count(q => !q.Completed) >= 2)
                    break;

                var contenders = SelectClosedQualifierTeams(t, myId);
                if (contenders.Count < 4)
                {
                    st.ProcessedQualifierTourneyIds.Add(t.Id);
                    LifeStateStore.Save();
                    continue;
                }

                // Seed 1 vs 4, 2 vs 3 (BO3 online qualifier). Roll back atomically if either match fails to create.
                var m1 = CreateQualifierMatch(contenders[0], contenders[3], t);
                var m2 = m1 != null ? CreateQualifierMatch(contenders[1], contenders[2], t) : null;
                if (m1 == null || m2 == null)
                {
                    RollbackQualifierMatch(m1);
                    RollbackQualifierMatch(m2);
                    MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] Closed qualifier creation failed for {t.Name}; rolled back partial matches.");
                    continue;
                }

                st.ProcessedQualifierTourneyIds.Add(t.Id);

                var rec = new ClosedQualifierRecord
                {
                    TournamentId = t.Id,
                    TournamentName = t.Name ?? "锦标赛",
                    TierLabel = UiTheme.FormatTierName(t.Tier),
                    CreatedDate = today.ToString("yyyy-MM-dd"),
                    TeamIds = contenders.Select(c => c.Id).ToList(),
                    Semi1MatchId = m1.Id,
                    Semi2MatchId = m2.Id,
                    Completed = false
                };
                st.ActiveClosedQualifiers.Insert(0, rec);
                while (st.ActiveClosedQualifiers.Count > 12)
                    st.ActiveClosedQualifiers.RemoveAt(st.ActiveClosedQualifiers.Count - 1);

                bool userInQual = contenders.Any(c => string.Equals(c.Id, myId, StringComparison.OrdinalIgnoreCase));
                string rosterLine = string.Join(" / ", contenders.Select(c => c.Name));
                LifeStateStore.AppendLog("封闭预选赛", $"{t.Name} 封闭预选赛开战：{rosterLine}");

                if (userInQual)
                {
                    var opp = contenders[0].Id == myId ? contenders[3]
                        : contenders[3].Id == myId ? contenders[0]
                        : contenders[1].Id == myId ? contenders[2] : contenders[1];
                    SendOrganizerEmail(t,
                        $"[封闭预选赛] 受邀出战 {t.Name} 封闭预选赛",
                        $"恭喜！贵俱乐部凭借 VRS 顺位入选 {t.Name}（{rec.TierLabel}）四强线上封闭预选赛。\n\n" +
                        $"参赛四强：{rosterLine}\n" +
                        $"半决赛对手：{opp.Name}（BO3，今日开赛）\n\n" +
                        "夺得预选赛冠军即可直接锁定正赛席位！");
                }
            }
        }

        private static List<DataTeam> SelectClosedQualifierTeams(DataTournament mainEvent, string myId)
        {
            var result = new List<DataTeam>();
            var usedOrgs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (mainEvent.Participants != null)
            {
                foreach (var kv in mainEvent.Participants)
                {
                    var pt = SafeGetTeam(kv.Key);
                    if (pt != null)
                    {
                        try { usedOrgs.Add(TournamentEngine.GetOrgRegistrationKey(pt)); } catch { }
                    }
                }
            }

            var ranked = GetTeamsOrderedByVrs();
            int minRank = mainEvent.Tier == TournamentType.T1 ? 8 : 14;
            int maxRank = mainEvent.Tier == TournamentType.T1 ? 55 : 95;

            for (int idx = 0; idx < ranked.Count && result.Count < 4; idx++)
            {
                int rank = idx + 1;
                if (rank < minRank || rank > maxRank) continue;
                var team = ranked[idx];
                if (team == null || string.IsNullOrEmpty(team.Id)) continue;
                if (IsTeamInTournament(mainEvent, team.Id)) continue;
                if (!HasFiveFieldablePlayers(team)) continue;
                if (string.Equals(team.Id, myId, StringComparison.OrdinalIgnoreCase) &&
                    LifeStateStore.Current.UserWithdrawnTourneyIds.Contains(mainEvent.Id))
                    continue;
                if (!CanTeamEnterEvent(team.Id, mainEvent, out _)) continue;

                string orgKey = team.Id;
                try { orgKey = TournamentEngine.GetOrgRegistrationKey(team); } catch { }
                if (!usedOrgs.Add(orgKey)) continue;

                result.Add(team);
            }

            return result;
        }

        private static DataMatch CreateQualifierMatch(DataTeam t1, DataTeam t2, DataTournament tourney)
        {
            if (t1 == null || t2 == null || tourney == null) return null;
            DataMatch match = null;
            bool addedToStorage = false;
            try
            {
                match = new DataMatch(t1, t2, tourney, TypeMatch.QUALIFICATION, SeriesType.Bo3, GlobalValues.CurrentDate);
                MatchStorage.Add(match);
                addedToStorage = true;
                GlobalValues.TodayMatches?.Add(match);
                return match;
            }
            catch
            {
                if (addedToStorage && match != null)
                    RollbackQualifierMatch(match);
                return null;
            }
        }

        private static void RollbackQualifierMatch(DataMatch match)
        {
            if (match == null) return;
            try
            {
                if (GlobalValues.TodayMatches != null)
                {
                    for (int i = GlobalValues.TodayMatches.Count - 1; i >= 0; i--)
                    {
                        var m = GlobalValues.TodayMatches.get_Item(i);
                        if (m != null && string.Equals(m.Id, match.Id, StringComparison.OrdinalIgnoreCase))
                            GlobalValues.TodayMatches.RemoveAt(i);
                    }
                }
                if (!string.IsNullOrEmpty(match.Id))
                    MatchStorage.Remove(match.Id);
            }
            catch { }
        }

        private static void AdvanceActiveClosedQualifiers(bool allowSameDayFinal)
        {
            var st = LifeStateStore.Current;
            if (st.ActiveClosedQualifiers == null || st.ActiveClosedQualifiers.Count == 0) return;

            bool dirty = false;
            string todayIso = LifeStateStore.GetGameDate().ToString("yyyy-MM-dd");

            for (int i = 0; i < st.ActiveClosedQualifiers.Count; i++)
            {
                var q = st.ActiveClosedQualifiers[i];
                if (q == null || q.Completed) continue;

                var tourney = SafeGetTournament(q.TournamentId);
                if (tourney == null || tourney.State == TournamentState.InProgress || tourney.State == TournamentState.Finished)
                {
                    q.Completed = true;
                    dirty = true;
                    continue;
                }

                // Stage 1: Check Semifinals -> spawn Final
                if (string.IsNullOrEmpty(q.FinalMatchId))
                {
                    var m1 = SafeGetMatch(q.Semi1MatchId);
                    var m2 = SafeGetMatch(q.Semi2MatchId);
                    if (m1 == null || m2 == null || !m1.IsMatchOver || !m2.IsMatchOver) continue;
                    if (!allowSameDayFinal && q.CreatedDate == todayIso) continue;

                    var w1 = SafeGetTeam(m1.WinnerId);
                    var w2 = SafeGetTeam(m2.WinnerId);
                    if (w1 == null || w2 == null)
                    {
                        q.Completed = true;
                        dirty = true;
                        continue;
                    }

                    // Ensure semifinal losers are not left inside mainEvent.Participants.
                    try { tourney.RemoveParticipant(m1.LosserId); } catch { }
                    try { tourney.RemoveParticipant(m2.LosserId); } catch { }

                    var finalMatch = CreateQualifierMatch(w1, w2, tourney);
                    if (finalMatch != null)
                    {
                        q.FinalMatchId = finalMatch.Id;
                        dirty = true;
                        try { CalendarController.Instance?.UpdateBtnText(); } catch { }
                    }
                    continue;
                }

                // Stage 2: Check Final -> promote champion into main event!
                var fm = SafeGetMatch(q.FinalMatchId);
                if (fm == null || !fm.IsMatchOver) continue;

                string winnerId = fm.WinnerId;
                string loserId = fm.LosserId;
                q.WinnerTeamId = winnerId ?? "";

                try { tourney.RemoveParticipant(loserId); } catch { }
                if (!string.IsNullOrEmpty(winnerId))
                {
                    bool promoted = PromoteQualifierWinnerIntoMainEvent(tourney, winnerId);
                    if (!promoted)
                    {
                        MatchCenterPlugin.LogSource?.LogWarning(
                            $"[HullMatchCenter] Failed promoting qualifier winner '{winnerId}' into {tourney.Name}; keeping qualifier open for retry.");
                        continue;
                    }

                    q.Completed = true;
                    dirty = true;

                    var winTeam = SafeGetTeam(winnerId);
                    string winName = winTeam?.Name ?? winnerId;
                    LifeStateStore.AppendLog("预选赛晋级", $"{winName} 夺得 {tourney.Name} 封闭预选赛冠军，晋级正赛！");

                    if (DataTeam.IsOwnedByUser(winnerId))
                    {
                        SendOrganizerEmail(tourney,
                            $"[晋级正赛] 恭喜锁定 {tourney.Name} 参赛席位！",
                            $"贵俱乐部在 {tourney.Name} 封闭预选赛决赛中力克强敌夺冠，已正式进入正赛参赛名单！\n\n请做好赛前备战与战术准备。");
                    }
                }
                else
                {
                    q.Completed = true;
                    dirty = true;
                }
            }

            if (dirty) LifeStateStore.Save();
        }

        private static bool PromoteQualifierWinnerIntoMainEvent(DataTournament mainEvent, string winnerId)
        {
            if (mainEvent == null || string.IsNullOrEmpty(winnerId)) return false;
            string dropId = null;
            try
            {
                if (mainEvent.Participants != null && mainEvent.Participants.ContainsKey(winnerId))
                    return true;

                int targetCount = mainEvent.ParticipantCountTarget;
                if (targetCount > 0 && mainEvent.Participants != null && mainEvent.Participants.Count >= targetCount)
                {
                    dropId = FindLowestRankedAiParticipant(mainEvent);
                    if (!string.IsNullOrEmpty(dropId))
                        mainEvent.RemoveParticipant(dropId);
                }

                mainEvent.AddParticipant(winnerId);
                bool verified = mainEvent.Participants != null && mainEvent.Participants.ContainsKey(winnerId);
                if (!verified && !string.IsNullOrEmpty(dropId))
                {
                    try { mainEvent.AddParticipant(dropId); } catch { }
                }
                return verified;
            }
            catch (Exception ex)
            {
                MatchCenterPlugin.LogSource?.LogWarning($"[HullMatchCenter] PromoteQualifierWinnerIntoMainEvent error: {ex.Message}");
                if (!string.IsNullOrEmpty(dropId))
                {
                    try { mainEvent.AddParticipant(dropId); } catch { }
                }
                return false;
            }
        }

        // =====================================================================
        // 5. PRE-EVENT WITHDRAWALS & VRS REPLACEMENTS
        // =====================================================================
        private static void ProcessDailyWithdrawalsAndReplacements(DateTime today)
        {
            var st = LifeStateStore.Current;
            var active = ProLifeEngine.GetActiveTournamentsSafe();
            string myId = GlobalValues.TeamId ?? "";

            for (int i = 0; i < active.Count; i++)
            {
                var t = active[i];
                if (t == null || string.IsNullOrEmpty(t.Id)) continue;
                if (t.State != TournamentState.Registration) continue;

                int daysToStart = (ToManagedDate(t.DateStart) - today).Days;

                // If user had a pending replacement offer and tournament starts today without acceptance, backfill with AI.
                if (daysToStart <= 0)
                {
                    var offer = st.PendingReplacementOffers.FirstOrDefault(o =>
                        string.Equals(o.TournamentId, t.Id, StringComparison.OrdinalIgnoreCase));
                    if (offer != null)
                    {
                        st.PendingReplacementOffers.Remove(offer);
                        if (!IsTeamInTournament(t, myId))
                        {
                            var fallbackAi = FindBestVrsReplacement(t, excludeTeamId: myId, allowUser: false);
                            if (fallbackAi != null) t.AddParticipant(fallbackAi.Id);
                        }
                        LifeStateStore.Save();
                    }
                    continue;
                }

                if (daysToStart > 2) continue;
                if (st.ProcessedWithdrawalTourneyIds.Contains(t.Id)) continue;
                st.ProcessedWithdrawalTourneyIds.Add(t.Id);

                if (t.Participants == null || t.Participants.Count < 4) continue;

                if (!TryFindWithdrawingAiTeam(t, out string withdrawId, out string reason))
                {
                    LifeStateStore.Save();
                    continue;
                }

                var withdrawTeam = SafeGetTeam(withdrawId);
                string withdrawName = withdrawTeam?.Name ?? withdrawId;
                t.RemoveParticipant(withdrawId);

                // Check if user's club is the highest-ranked eligible VRS replacement.
                var topRep = FindBestVrsReplacement(t, excludeTeamId: withdrawId, allowUser: true);
                if (topRep == null)
                {
                    t.AddParticipant(withdrawId);
                    LifeStateStore.Save();
                    continue;
                }

                if (DataTeam.IsOwnedByUser(topRep.Id))
                {
                    st.PendingReplacementOffers.Add(new ReplacementOfferRecord
                    {
                        TournamentId = t.Id,
                        TournamentName = t.Name ?? "锦标赛",
                        TierLabel = UiTheme.FormatTierName(t.Tier),
                        WithdrawnTeamName = withdrawName,
                        Reason = reason,
                        ExpiresDate = ToManagedDate(t.DateStart).ToString("yyyy-MM-dd"),
                        IsLan = t.IsLan
                    });

                    LifeStateStore.AppendLog("VRS 递补邀请",
                        $"{withdrawName} 因{reason}退出 {t.Name}，组委会向我们发出紧急递补邀请！");

                    SendOrganizerEmail(t,
                        $"[VRS 紧急递补] {t.Name} 出现退赛空缺",
                        $"原参赛战队 {withdrawName} 因「{reason}」宣布退出即将开赛的 {t.Name}（{UiTheme.FormatTierName(t.Tier)} · {(t.IsLan ? "线下 LAN" : "线上赛")}）。\n\n" +
                        "依据最新 VRS 顺位，贵俱乐部为第一递补候选。请前往左侧「CSTV -> 赛程调度 & 递补」页面一键确认是否接受递补参赛（开赛日自动过期）。");
                }
                else
                {
                    t.AddParticipant(topRep.Id);
                    LifeStateStore.AppendLog("赛前退赛递补",
                        $"{withdrawName} 因{reason}退出 {t.Name}，{topRep.Name} 凭 VRS 顺位递补参赛");

                    if (t.Tier == TournamentType.Major || t.Tier == TournamentType.T1)
                    {
                        SendOrganizerEmail(t,
                            $"[赛事快讯] {withdrawName} 退出 {t.Name}，{topRep.Name} 递补",
                            $"赛前变动通告：{withdrawName} 因「{reason}」退出 {t.Name}，由 VRS 顺位靠前的 {topRep.Name} 紧急递补参赛。");
                    }
                }

                LifeStateStore.Save();
            }
        }

        // Vanilla TournamentType enum order is T1=0, T2=1, Major=2, T3=3, T4=4 (not prestige order).
        // Map explicitly so smaller number = higher prestige.
        private static int GetTierPrestigeRank(TournamentType tier) => tier switch
        {
            TournamentType.Major => 0,
            TournamentType.T1 => 1,
            TournamentType.T2 => 2,
            TournamentType.T3 => 3,
            TournamentType.T4 => 4,
            _ => 5
        };

        private static bool TryFindWithdrawingAiTeam(DataTournament tourney, out string withdrawId, out string reason)
        {
            withdrawId = null;
            reason = "";
            var active = ProLifeEngine.GetActiveTournamentsSafe();
            var participantIds = new List<string>();
            foreach (var kv in tourney.Participants)
                if (!string.IsNullOrEmpty(kv.Key)) participantIds.Add(kv.Key);

            // Priority 1: Schedule conflict with a higher-tier overlapping LAN / Major.
            for (int i = 0; i < participantIds.Count; i++)
            {
                string tid = participantIds[i];
                if (DataTeam.IsOwnedByUser(tid)) continue;
                for (int j = 0; j < active.Count; j++)
                {
                    var other = active[j];
                    if (other == null || other.Id == tourney.Id || !other.IsLan) continue;
                    if (other.State == TournamentState.Finished) continue;
                    if (GetTierPrestigeRank(other.Tier) >= GetTierPrestigeRank(tourney.Tier)) continue;
                    if (!IsTeamInTournament(other, tid)) continue;
                    if (!DatesOverlap(tourney, other)) continue;

                    withdrawId = tid;
                    reason = $"与更高级别线下赛 {other.Name} 撞期";
                    return true;
                }
            }

            // Priority 2: Roster cannot field 5 players.
            for (int i = 0; i < participantIds.Count; i++)
            {
                string tid = participantIds[i];
                if (DataTeam.IsOwnedByUser(tid)) continue;
                var team = SafeGetTeam(tid);
                if (team != null && !HasFiveFieldablePlayers(team))
                {
                    withdrawId = tid;
                    reason = "主力阵容人数不足";
                    return true;
                }
            }

            // Priority 3: Realistic 10% visa / travel withdrawal on non-Major LANs.
            if (tourney.IsLan && tourney.Tier != TournamentType.Major && participantIds.Count >= 8)
            {
                int hash = (tourney.Id ?? "").GetHashCode() & 0x7FFFFFFF;
                if (hash % 10 == 0)
                {
                    string pick = FindLowestRankedAiParticipant(tourney);
                    if (!string.IsNullOrEmpty(pick))
                    {
                        withdrawId = pick;
                        reason = "签证与跨洲行程突发状况";
                        return true;
                    }
                }
            }

            return false;
        }

        public static (bool ok, string message) WithdrawUserFromTournament(string tournamentId)
        {
            var t = SafeGetTournament(tournamentId);
            string myId = GlobalValues.TeamId;
            if (t == null || string.IsNullOrEmpty(myId))
                return (false, "未找到该赛事。");
            if (t.State != TournamentState.Registration)
                return (false, "赛事已开赛或已结束，无法退赛。");
            if (!IsTeamInTournament(t, myId))
                return (false, "本队当前未报名该赛事。");

            try
            {
                t.RemoveParticipant(myId);
                var st = LifeStateStore.Current;
                st.UserWithdrawnTourneyIds.Add(t.Id);

                var rep = FindBestVrsReplacement(t, excludeTeamId: myId, allowUser: false);
                string msg;
                if (rep != null)
                {
                    t.AddParticipant(rep.Id);
                    string repName = rep.Name ?? rep.Id;
                    msg = $"已正式退出 {t.Name}，席位由 {repName} 按 VRS 顺位递补。";
                }
                else
                {
                    msg = $"已正式退出 {t.Name}，空出名额交由赛事组委会另行统筹。";
                }

                LifeStateStore.AppendLog("主动退赛", msg);
                SendOrganizerEmail(t, $"[退赛确认] 已退出 {t.Name}", msg + "\n\n本次退赛不扣除已有 VRS 积分，可腾出赛程专注更重要赛事或直播调整状态。");
                return (true, msg);
            }
            catch (Exception ex)
            {
                return (false, "退赛失败：" + ex.Message);
            }
        }

        public static (bool ok, string message) AcceptReplacementOffer(string tournamentId)
        {
            var st = LifeStateStore.Current;
            var offer = st.PendingReplacementOffers.FirstOrDefault(o =>
                string.Equals(o.TournamentId, tournamentId, StringComparison.OrdinalIgnoreCase));
            var t = SafeGetTournament(tournamentId);
            string myId = GlobalValues.TeamId;

            if (offer == null || t == null || string.IsNullOrEmpty(myId))
                return (false, "递补邀请已过期或失效。");
            if (t.State != TournamentState.Registration)
            {
                st.PendingReplacementOffers.Remove(offer);
                LifeStateStore.Save();
                return (false, "该赛事已开赛，递补窗口关闭。");
            }
            var myTeam = SafeGetTeam(myId);
            if (myTeam == null || !HasFiveFieldablePlayers(myTeam))
                return (false, "主力阵容不足 5 名可出战选手，无法接受递补。");
            if (IsTeamInTournament(t, myId))
            {
                st.PendingReplacementOffers.Remove(offer);
                LifeStateStore.Save();
                return (true, $"本队已在 {t.Name} 参赛名单中。");
            }
            if (HasSameOrgParticipant(t, myTeam))
                return (false, "同俱乐部其他梯队已报名该赛事，无法重复参赛。");
            if (!CanTeamEnterEvent(myId, t, out string reason))
                return (false, $"无法接受递补：{reason}");

            string droppedId = null;
            try
            {
                int targetCount = t.ParticipantCountTarget;
                if (targetCount > 0 && t.Participants != null && t.Participants.Count >= targetCount)
                {
                    droppedId = FindLowestRankedAiParticipant(t);
                    if (!string.IsNullOrEmpty(droppedId))
                        t.RemoveParticipant(droppedId);
                }

                t.AddParticipant(myId);
                if (!IsTeamInTournament(t, myId))
                {
                    if (!string.IsNullOrEmpty(droppedId))
                        try { t.AddParticipant(droppedId); } catch { }
                    return (false, "原版赛事报名校验未通过，未能加入参赛名单。");
                }

                st.PendingReplacementOffers.Remove(offer);
                string msg = $"已接受 VRS 递补邀请，正式加入 {t.Name} 参赛名单！";
                LifeStateStore.AppendLog("接受递补", msg);
                return (true, msg);
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrEmpty(droppedId) && !IsTeamInTournament(t, droppedId))
                    try { t.AddParticipant(droppedId); } catch { }
                return (false, "递补加入失败：" + ex.Message);
            }
        }

        public static void DeclineReplacementOffer(string tournamentId)
        {
            var st = LifeStateStore.Current;
            var offer = st.PendingReplacementOffers.FirstOrDefault(o =>
                string.Equals(o.TournamentId, tournamentId, StringComparison.OrdinalIgnoreCase));
            if (offer == null) return;

            st.PendingReplacementOffers.Remove(offer);
            var t = SafeGetTournament(tournamentId);
            if (t != null && t.State == TournamentState.Registration)
            {
                var fallback = FindBestVrsReplacement(t, excludeTeamId: GlobalValues.TeamId, allowUser: false);
                if (fallback != null) t.AddParticipant(fallback.Id);
            }
            LifeStateStore.AppendLog("婉拒递补", $"婉拒了 {offer.TournamentName} 的 VRS 递补邀请。");
        }

        private static void PruneExpiredReplacementOffers(DateTime today)
        {
            var st = LifeStateStore.Current;
            if (st.PendingReplacementOffers == null || st.PendingReplacementOffers.Count == 0) return;

            bool changed = false;
            for (int i = st.PendingReplacementOffers.Count - 1; i >= 0; i--)
            {
                var o = st.PendingReplacementOffers[i];
                var t = SafeGetTournament(o.TournamentId);
                if (t == null || t.State != TournamentState.Registration || ToManagedDate(t.DateStart) < today)
                {
                    st.PendingReplacementOffers.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) LifeStateStore.Save();
        }

        // =====================================================================
        // PUBLIC QUERIES FOR TAB 4 UI
        // =====================================================================
        public static List<DataTournament> GetUserScheduledTournaments()
        {
            var res = new List<DataTournament>();
            string myId = GlobalValues.TeamId;
            if (string.IsNullOrEmpty(myId)) return res;

            var active = ProLifeEngine.GetActiveTournamentsSafe();
            for (int i = 0; i < active.Count; i++)
            {
                var t = active[i];
                if (t == null || t.State == TournamentState.Finished) continue;
                if (IsTeamInTournament(t, myId))
                    res.Add(t);
            }
            res.Sort((a, b) => ToManagedDate(a.DateStart).CompareTo(ToManagedDate(b.DateStart)));
            return res;
        }

        // =====================================================================
        // HELPERS
        // =====================================================================
        private static DataTeam FindBestVrsReplacement(DataTournament tourney, string excludeTeamId, bool allowUser)
        {
            var ranked = GetTeamsOrderedByVrs();
            var usedOrgs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (tourney.Participants != null)
            {
                foreach (var kv in tourney.Participants)
                {
                    var pt = SafeGetTeam(kv.Key);
                    if (pt != null)
                    {
                        try { usedOrgs.Add(TournamentEngine.GetOrgRegistrationKey(pt)); } catch { }
                    }
                }
            }

            int maxUserRank = tourney.Tier switch
            {
                TournamentType.Major => 32,
                TournamentType.T1 => 42,
                TournamentType.T2 => 80,
                _ => 250
            };

            for (int i = 0; i < ranked.Count; i++)
            {
                var team = ranked[i];
                if (team == null || string.IsNullOrEmpty(team.Id)) continue;
                if (string.Equals(team.Id, excludeTeamId, StringComparison.OrdinalIgnoreCase)) continue;
                if (IsTeamInTournament(tourney, team.Id)) continue;
                if (!HasFiveFieldablePlayers(team)) continue;

                bool isUser = DataTeam.IsOwnedByUser(team.Id);
                if (isUser)
                {
                    if (!allowUser) continue;
                    if (i + 1 > maxUserRank) continue;
                    if (LifeStateStore.Current.UserWithdrawnTourneyIds.Contains(tourney.Id)) continue;
                }

                if (!CanTeamEnterEvent(team.Id, tourney, out _)) continue;

                string orgKey = team.Id;
                try { orgKey = TournamentEngine.GetOrgRegistrationKey(team); } catch { }
                if (!usedOrgs.Contains(orgKey))
                    return team;
            }
            return null;
        }

        private static string FindLowestRankedAiParticipant(DataTournament tourney)
        {
            if (tourney?.Participants == null) return null;
            string worstId = null;
            int worstErs = int.MaxValue;
            foreach (var kv in tourney.Participants)
            {
                string id = kv.Key;
                if (string.IsNullOrEmpty(id) || DataTeam.IsOwnedByUser(id)) continue;
                var team = SafeGetTeam(id);
                int ers = team?.ERS ?? 0;
                if (ers < worstErs)
                {
                    worstErs = ers;
                    worstId = id;
                }
            }
            return worstId;
        }

        private static bool IsAiTeamEligibleForOnlineFill(DataTeam team, DataTournament target, List<DataTournament> active)
        {
            if (team == null || string.IsNullOrEmpty(team.Id)) return false;
            if (DataTeam.IsOwnedByUser(team.Id)) return false;
            if (!HasFiveFieldablePlayers(team)) return false;
            if (IsTeamInTournament(target, team.Id)) return false;
            try
            {
                if (!TournamentEngine.IsAutoFillEligible(team)) return false;
            }
            catch { }
            return CanTeamEnterEvent(team.Id, target, out _, active);
        }

        private static bool HasFiveFieldablePlayers(DataTeam team)
        {
            if (team == null) return false;
            try { return !MatchesEngine.CannotFieldFive(team); }
            catch
            {
                try { var sq = team.GetMainSquadPlayers(); return sq != null && sq.Count >= 5; }
                catch { return false; }
            }
        }

        private static bool IsTeamInTournament(DataTournament t, string teamId)
        {
            if (t == null || string.IsNullOrEmpty(teamId)) return false;
            try
            {
                if (t.State == TournamentState.InProgress)
                    return t.IsActiveParticipant(teamId);
                return t.Participants != null && t.Participants.ContainsKey(teamId);
            }
            catch
            {
                return false;
            }
        }

        public static bool DatesOverlap(DataTournament a, DataTournament b)
        {
            if (a == null || b == null) return false;
            DateTime aStart = ToManagedDate(a.DateStart);
            DateTime aEnd = ToManagedDate(a.DateEnd);
            if (aEnd < aStart) aEnd = aStart.AddDays(Math.Max(1, a.DayLength));

            DateTime bStart = ToManagedDate(b.DateStart);
            DateTime bEnd = ToManagedDate(b.DateEnd);
            if (bEnd < bStart) bEnd = bStart.AddDays(Math.Max(1, b.DayLength));

            return aStart <= bEnd && bStart <= aEnd;
        }

        public static DateTime ToManagedDate(Il2CppSystem.DateTime d)
        {
            if (d.Year < 1900 || d.Year > 2200) return new DateTime(2026, 1, 1);
            try { return new DateTime(d.Year, d.Month, d.Day); }
            catch { return new DateTime(2026, 1, 1); }
        }

        private static List<DataTeam> GetAllTeamsSafe()
        {
            var res = new List<DataTeam>();
            try
            {
                var src = DataTeams.List;
                var list = src?.TryCast<Il2CppSystem.Collections.Generic.List<DataTeam>>();
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var t = list.get_Item(i);
                        if (t != null) res.Add(t);
                    }
                    return res;
                }
            }
            catch { }

            try
            {
                var ers = DataTeams.ERSTable();
                if (ers != null)
                {
                    for (int i = 0; i < ers.Count; i++)
                    {
                        var t = ers.get_Item(i);
                        if (t != null) res.Add(t);
                    }
                }
            }
            catch { }
            return res;
        }

        private static List<DataTeam> GetTeamsOrderedByVrs()
        {
            var res = new List<DataTeam>();
            try
            {
                var ers = DataTeams.ERSTable();
                if (ers != null)
                {
                    for (int i = 0; i < ers.Count; i++)
                    {
                        var t = ers.get_Item(i);
                        if (t != null) res.Add(t);
                    }
                    return res;
                }
            }
            catch { }

            res = GetAllTeamsSafe();
            res.Sort((a, b) => (b?.ERS ?? 0).CompareTo(a?.ERS ?? 0));
            return res;
        }

        private static DataTeam SafeGetTeam(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return DataTeams.Get(id); } catch { return null; }
        }

        private static DataTournament SafeGetTournament(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return DataTournaments.Get(id); } catch { return null; }
        }

        private static DataMatch SafeGetMatch(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try { return MatchStorage.Get(id); } catch { return null; }
        }

        private static void SendOrganizerEmail(DataTournament tourney, string subject, string body)
        {
            try
            {
                EmailAuthor author = tourney != null
                    ? EmailAuthorFactory.Create(tourney)
                    : EmailAuthorFactory.Create(GlobalValues.DataTeam);
                var email = new DataEmail(author, true, null);
                DataEmailBuilder.WithSubject(email, subject);
                DataEmailBuilder.WithBodyBeforeContent(email, body);
                DataEmailBuilder.WithActiveState(email, false);
                DataEmails.Add(email);
            }
            catch { }
        }
    }
}
