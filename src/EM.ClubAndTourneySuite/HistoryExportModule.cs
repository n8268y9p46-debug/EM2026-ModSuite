using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using BepInEx;

namespace EM.ClubAndTourneySuite
{
    /// <summary>
    /// Exports Esports Manager 2026 career, tournament, match, player, and VRS ranking history
    /// in standardized `#!EM2026CHRONICLE v1` JSONL-in-.txt format for TimelineAnalyzer (Desktop & iOS).
    /// </summary>
    public static class HistoryExportModule
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private static string FormatIl2CppDate(Il2CppSystem.DateTime dt)
        {
            try
            {
                if (dt.Year < 1900 || dt.Year > 2200) return "";
                return $"{dt.Year:D4}-{dt.Month:D2}-{dt.Day:D2}";
            }
            catch { return ""; }
        }

        private static string SanitizeFilePart(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "Club";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s.Trim())
            {
                if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' || (ch >= 0x4E00 && ch <= 0x9FFF))
                    sb.Append(ch);
                else if (char.IsWhiteSpace(ch))
                    sb.Append('_');
            }
            string res = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(res) ? "Club" : (res.Length > 32 ? res.Substring(0, 32) : res);
        }

        private static string SerializeLine(Dictionary<string, object> obj) =>
            JsonSerializer.Serialize(obj, JsonOpts);

        public static string ExportToFile(out string exportedPath)
        {
            exportedPath = null;
            try
            {
                string exportsDir = Path.Combine(Paths.ConfigPath, "EM.ModSuite", "exports");
                Directory.CreateDirectory(exportsDir);

                var fromDt = new Il2CppSystem.DateTime(2010, 1, 1);
                var toDt = new Il2CppSystem.DateTime(2100, 1, 1);
                var teams = Il2CppListUtil.ToManaged(DataTeams.List) ?? new List<DataTeam>();
                var players = Il2CppListUtil.ToManaged(DataPlayers.List) ?? new List<DataPlayer>();
                var tours = Il2CppListUtil.ToManaged(DataTournaments.GetByDateRange(fromDt, toDt, null)) ?? new List<DataTournament>();
                var matches = Il2CppListUtil.ToManaged(MatchStorage.GetByDateRange(fromDt, toDt, null)) ?? new List<DataMatch>();

                var teamById = new Dictionary<string, DataTeam>(StringComparer.OrdinalIgnoreCase);
                DataTeam userTeam = null;
                foreach (var tm in teams)
                {
                    if (tm == null || string.IsNullOrEmpty(tm.Id)) continue;
                    teamById[tm.Id] = tm;
                    try
                    {
                        if (userTeam == null && DataTeam.IsOwnedByUser(tm))
                            userTeam = tm;
                    }
                    catch { }
                }

                var playerById = new Dictionary<string, DataPlayer>(StringComparer.OrdinalIgnoreCase);
                foreach (var pl in players)
                {
                    if (pl != null && !string.IsNullOrEmpty(pl.Id))
                        playerById[pl.Id] = pl;
                }

                var tourById = new Dictionary<string, DataTournament>(StringComparer.OrdinalIgnoreCase);
                foreach (var tr in tours)
                {
                    if (tr != null && !string.IsNullOrEmpty(tr.Id))
                        tourById[tr.Id] = tr;
                }

                // Compute VRS ranks (non-disbanded sorted by ERS desc)
                var rankedTeams = teams
                    .Where(t => t != null && !t.IsDisbanded && !t.IsAcademy && !t.IsFemale)
                    .OrderByDescending(t => t.ERS)
                    .ThenByDescending(t => t.Rating)
                    .ToList();
                var rankByTeamId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < rankedTeams.Count; i++)
                    rankByTeamId[rankedTeams[i].Id] = i + 1;

                string gameDate = "";
                try { gameDate = FormatIl2CppDate(GlobalValues.CurrentDate); } catch { }
                if (string.IsNullOrEmpty(gameDate)) gameDate = DateTime.Now.ToString("yyyy-MM-dd");

                string userTeamId = userTeam?.Id ?? "";
                string userTeamName = !string.IsNullOrWhiteSpace(userTeam?.Name) ? userTeam.Name : (userTeam?.Nick ?? "UnknownClub");
                var userRoster = new List<string>();
                var userMainSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (userTeam != null)
                {
                    try
                    {
                        var mainSq = Il2CppListUtil.ToManaged(userTeam.MainSquad);
                        if (mainSq != null)
                        {
                            foreach (var pid in mainSq)
                            {
                                if (string.IsNullOrEmpty(pid)) continue;
                                userMainSet.Add(pid);
                                if (playerById.TryGetValue(pid, out var p) && !string.IsNullOrWhiteSpace(p.Nick))
                                    userRoster.Add(p.Nick);
                            }
                        }
                    }
                    catch { }
                }

                DateTimeOffset exportNow = DateTimeOffset.Now;
                string fileName = $"EM2026_History_{SanitizeFilePart(userTeamName)}_{gameDate}_exp{exportNow:yyyyMMdd_HHmmss}.txt";
                string outPath = Path.Combine(exportsDir, fileName);

                int tourExported = 0;
                int matchExported = 0;
                int userMatchCount = 0;
                int playerExported = 0;
                int teamExported = 0;

                using (var sw = new StreamWriter(outPath, false, new UTF8Encoding(false)))
                {
                    sw.WriteLine("#!EM2026CHRONICLE v1");

                    // 1. Meta record
                    sw.WriteLine(SerializeLine(new Dictionary<string, object>
                    {
                        ["rec"] = "meta",
                        ["schema"] = 1,
                        ["game"] = "em2026",
                        ["exported_utc"] = exportNow.UtcDateTime.ToString("O"),
                        ["exported_local"] = exportNow.ToString("yyyy-MM-dd HH:mm:ss zzz"),
                        ["exported_unix"] = exportNow.ToUnixTimeSeconds(),
                        ["game_date"] = gameDate,
                        ["club_id"] = userTeamId,
                        ["club_name"] = userTeamName,
                        ["club_nick"] = userTeam?.Nick ?? userTeamName,
                        ["club_country"] = userTeam?.Country ?? "",
                        ["vrs_rank"] = rankByTeamId.TryGetValue(userTeamId, out int ur) ? ur : 0,
                        ["ers"] = userTeam?.ERS ?? 0,
                        ["trophies"] = userTeam?.TrophyCount ?? 0,
                        ["budget"] = userTeam != null ? (long)userTeam.OperationalBudget + userTeam.TransferBudget : 0L,
                        ["roster"] = userRoster
                    }));

                    // 2. Tournaments (Finished or InProgress)
                    foreach (var tr in tours.OrderBy(x => x != null ? FormatIl2CppDate(x.DateEnd) : ""))
                    {
                        if (tr == null) continue;
                        if (tr.State != TournamentState.Finished && tr.State != TournamentState.InProgress)
                            continue;

                        string winnerId = "";
                        string winnerName = "";
                        string runnerUpName = "";
                        int userPlace = 0;
                        bool userPlayed = false;

                        try
                        {
                            var fl = Il2CppListUtil.ToManaged(tr.FinalList);
                            if (fl != null && fl.Count > 0)
                            {
                                var orderedFinal = fl.Where(f => f != null && !string.IsNullOrEmpty(f.TeamId))
                                    .OrderBy(f => f.Place > 0 ? f.Place : 999)
                                    .ToList();
                                if (orderedFinal.Count > 0)
                                {
                                    winnerId = orderedFinal[0].TeamId ?? "";
                                    if (teamById.TryGetValue(winnerId, out var wt))
                                        winnerName = wt.Name ?? wt.Nick ?? winnerId;
                                }
                                if (orderedFinal.Count > 1)
                                {
                                    string rid = orderedFinal[1].TeamId ?? "";
                                    if (!string.IsNullOrEmpty(rid) && teamById.TryGetValue(rid, out var rt))
                                        runnerUpName = rt.Name ?? rt.Nick ?? rid;
                                }
                                if (!string.IsNullOrEmpty(userTeamId))
                                {
                                    for (int idx = 0; idx < orderedFinal.Count; idx++)
                                    {
                                        if (string.Equals(orderedFinal[idx].TeamId, userTeamId, StringComparison.OrdinalIgnoreCase))
                                        {
                                            userPlace = orderedFinal[idx].Place > 0 ? orderedFinal[idx].Place : (idx + 1);
                                            userPlayed = true;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        catch { }

                        int partCount = 0;
                        try
                        {
                            if (tr.Participants != null)
                            {
                                partCount = tr.Participants.Count;
                                if (!userPlayed && !string.IsNullOrEmpty(userTeamId) && tr.Participants.ContainsKey(userTeamId))
                                    userPlayed = true;
                            }
                        }
                        catch { }

                        string mvpName = "";
                        try
                        {
                            if (!string.IsNullOrEmpty(tr.MVPId) && playerById.TryGetValue(tr.MVPId, out var mp))
                                mvpName = mp.Nick ?? tr.MVPId;
                        }
                        catch { }

                        sw.WriteLine(SerializeLine(new Dictionary<string, object>
                        {
                            ["rec"] = "tournament",
                            ["id"] = tr.Id ?? "",
                            ["name"] = tr.Name ?? "",
                            ["tier"] = tr.Tier.ToString(),
                            ["city"] = tr.City ?? "",
                            ["country"] = tr.Country ?? "",
                            ["is_lan"] = tr.IsLan,
                            ["date_start"] = FormatIl2CppDate(tr.DateStart),
                            ["date_end"] = FormatIl2CppDate(tr.DateEnd),
                            ["prize"] = tr.PrizeFund,
                            ["state"] = tr.State.ToString(),
                            ["winner_id"] = winnerId,
                            ["winner_name"] = winnerName,
                            ["runner_up"] = runnerUpName,
                            ["mvp_name"] = mvpName,
                            ["user_played"] = userPlayed,
                            ["user_place"] = userPlace,
                            ["participants"] = partCount
                        }));
                        tourExported++;
                    }

                    // 3. Matches (all finished matches)
                    foreach (var m in matches.OrderBy(x => x != null ? FormatIl2CppDate(x.Date) : ""))
                    {
                        if (m == null || !m.IsMatchOver) continue;
                        string t1Id = m.Team1Id ?? "";
                        string t2Id = m.Team2Id ?? "";
                        string t1Name = teamById.TryGetValue(t1Id, out var t1) ? (t1.Name ?? t1.Nick ?? t1Id) : t1Id;
                        string t2Name = teamById.TryGetValue(t2Id, out var t2) ? (t2.Name ?? t2.Nick ?? t2Id) : t2Id;
                        string winId = "";
                        try { winId = m.WinnerId ?? ""; } catch { }
                        if (string.IsNullOrEmpty(winId))
                            winId = m.Team1Score >= m.Team2Score ? t1Id : t2Id;
                        string winName = teamById.TryGetValue(winId, out var wt) ? (wt.Name ?? wt.Nick ?? winId) : winId;

                        bool isUser = !string.IsNullOrEmpty(userTeamId) &&
                                      (string.Equals(t1Id, userTeamId, StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(t2Id, userTeamId, StringComparison.OrdinalIgnoreCase));
                        bool userWon = isUser && string.Equals(winId, userTeamId, StringComparison.OrdinalIgnoreCase);

                        string tourId = m.TournamentId ?? "";
                        string tourName = "";
                        string tierStr = "";
                        if (!string.IsNullOrEmpty(tourId) && tourById.TryGetValue(tourId, out var tr))
                        {
                            tourName = tr.Name ?? "";
                            tierStr = tr.Tier.ToString();
                        }

                        string mvpName = "";
                        try
                        {
                            if (!string.IsNullOrEmpty(m.MVPId) && playerById.TryGetValue(m.MVPId, out var mp))
                                mvpName = mp.Nick ?? m.MVPId;
                        }
                        catch { }

                        sw.WriteLine(SerializeLine(new Dictionary<string, object>
                        {
                            ["rec"] = "match",
                            ["id"] = m.Id ?? "",
                            ["date"] = FormatIl2CppDate(m.Date),
                            ["tournament_id"] = tourId,
                            ["tournament_name"] = tourName,
                            ["tier"] = tierStr,
                            ["bo"] = m.SeriesType.ToString(),
                            ["team1_id"] = t1Id,
                            ["team1_name"] = t1Name,
                            ["team2_id"] = t2Id,
                            ["team2_name"] = t2Name,
                            ["score1"] = m.Team1Score,
                            ["score2"] = m.Team2Score,
                            ["winner_id"] = winId,
                            ["winner_name"] = winName,
                            ["is_user"] = isUser,
                            ["user_won"] = userWon,
                            ["mvp_name"] = mvpName,
                            ["ers_change"] = m.ERSChange
                        }));
                        matchExported++;
                        if (isUser) userMatchCount++;
                    }

                    // 4. Players (user club players + top 120 active players by Rating)
                    var exportedPlayerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var selectedPlayers = new List<DataPlayer>();
                    foreach (var pl in players)
                    {
                        if (pl == null || string.IsNullOrEmpty(pl.Id)) continue;
                        if (!string.IsNullOrEmpty(userTeamId) && string.Equals(pl.TeamId, userTeamId, StringComparison.OrdinalIgnoreCase))
                        {
                            if (exportedPlayerIds.Add(pl.Id))
                                selectedPlayers.Add(pl);
                        }
                    }
                    foreach (var pl in players.Where(p => p != null && !p.Retired).OrderByDescending(p => p.Rating).Take(120))
                    {
                        if (!string.IsNullOrEmpty(pl.Id) && exportedPlayerIds.Add(pl.Id))
                            selectedPlayers.Add(pl);
                    }

                    foreach (var pl in selectedPlayers)
                    {
                        string ptId = pl.TeamId ?? "";
                        string ptName = teamById.TryGetValue(ptId, out var pt) ? (pt.Name ?? pt.Nick ?? ptId) : "自由球员";
                        bool isUserPl = !string.IsNullOrEmpty(userTeamId) && string.Equals(ptId, userTeamId, StringComparison.OrdinalIgnoreCase);

                        sw.WriteLine(SerializeLine(new Dictionary<string, object>
                        {
                            ["rec"] = "player",
                            ["id"] = pl.Id ?? "",
                            ["nick"] = pl.Nick ?? "",
                            ["country"] = pl.Country ?? "",
                            ["age"] = pl.Age,
                            ["role"] = pl.MainRole.ToString(),
                            ["rating"] = Math.Round(pl.Rating, 2),
                            ["team_id"] = ptId,
                            ["team_name"] = ptName,
                            ["is_user_team"] = isUserPl,
                            ["is_main_squad"] = userMainSet.Contains(pl.Id ?? ""),
                            ["career_earnings"] = pl.CareerEarnings,
                            ["retired"] = pl.Retired
                        }));
                        playerExported++;
                    }

                    // 5. Teams (top 100 VRS + user team + any disbanded teams)
                    var exportedTeamIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var selectedTeams = new List<DataTeam>();
                    if (userTeam != null && exportedTeamIds.Add(userTeam.Id))
                        selectedTeams.Add(userTeam);
                    foreach (var tm in rankedTeams.Take(100))
                    {
                        if (exportedTeamIds.Add(tm.Id))
                            selectedTeams.Add(tm);
                    }
                    foreach (var tm in teams.Where(t => t != null && t.IsDisbanded))
                    {
                        if (!string.IsNullOrEmpty(tm.Id) && exportedTeamIds.Add(tm.Id))
                            selectedTeams.Add(tm);
                    }

                    foreach (var tm in selectedTeams)
                    {
                        sw.WriteLine(SerializeLine(new Dictionary<string, object>
                        {
                            ["rec"] = "team",
                            ["id"] = tm.Id ?? "",
                            ["name"] = tm.Name ?? tm.Nick ?? "",
                            ["nick"] = tm.Nick ?? "",
                            ["country"] = tm.Country ?? "",
                            ["rank"] = rankByTeamId.TryGetValue(tm.Id ?? "", out int rk) ? rk : 0,
                            ["ers"] = tm.ERS,
                            ["rating"] = Math.Round(tm.Rating, 1),
                            ["trophies"] = tm.TrophyCount,
                            ["is_user"] = string.Equals(tm.Id, userTeamId, StringComparison.OrdinalIgnoreCase),
                            ["is_disbanded"] = tm.IsDisbanded
                        }));
                        teamExported++;
                    }
                }

                exportedPath = outPath;
                try { UnityEngine.GUIUtility.systemCopyBuffer = outPath; } catch { }
                SafeSuiteBridge.RecordEvent("em2026_history_export", $"Tours={tourExported}, Matches={matchExported} (User={userMatchCount}), Players={playerExported}, Teams={teamExported}");
                return $"已导出历史战绩（{exportNow:yyyy-MM-dd HH:mm:ss} | {tourExported} 项赛事 / {matchExported} 场比赛，含主队 {userMatchCount} 场，路径已复制）：{outPath}";
            }
            catch (Exception ex)
            {
                return $"导出历史战绩失败：{ex.Message}";
            }
        }
    }
}
