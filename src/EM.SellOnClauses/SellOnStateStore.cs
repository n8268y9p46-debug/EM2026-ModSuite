using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityEngine;

namespace EM.SellOnClauses
{
    public sealed class PendingSellOnOffer
    {
        public string OfferId { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public string PlayerNick { get; set; } = "";
        public string BuyerTeamId { get; set; } = "";
        public string BuyerTeamName { get; set; } = "";
        public string SellerTeamId { get; set; } = "";
        public string SellerTeamName { get; set; } = "";
        public int Percent { get; set; }
        public int ProposedCashFee { get; set; }
        public string UpdatedGameDate { get; set; } = "";
        public bool IsUserSeller { get; set; }
    }

    public sealed class ActiveSellOnClause
    {
        public string Id { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public string PlayerNick { get; set; } = "";
        public string BeneficiaryTeamId { get; set; } = "";
        public string BeneficiaryTeamName { get; set; } = "";
        public string HolderTeamId { get; set; } = "";
        public string HolderTeamName { get; set; } = "";
        public int Percent { get; set; }
        public int OriginalFee { get; set; }
        public string SignedDate { get; set; } = "";
    }

    public sealed class SettledSellOnRecord
    {
        public string Id { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public string PlayerNick { get; set; } = "";
        public string BeneficiaryTeamId { get; set; } = "";
        public string BeneficiaryTeamName { get; set; } = "";
        public string SellerTeamId { get; set; } = "";
        public string SellerTeamName { get; set; } = "";
        public string NewBuyerTeamId { get; set; } = "";
        public string NewBuyerTeamName { get; set; } = "";
        public int Percent { get; set; }
        public int ResaleFee { get; set; }
        public int PayoutAmount { get; set; }
        public string SettledDate { get; set; } = "";
        public string Note { get; set; } = "";
    }

    public sealed class SellOnSaveData
    {
        public int SchemaVersion { get; set; } = 1;
        public string CareerKey { get; set; } = "";
        public List<PendingSellOnOffer> PendingOffers { get; set; } = new List<PendingSellOnOffer>();
        public List<ActiveSellOnClause> ActiveClauses { get; set; } = new List<ActiveSellOnClause>();
        public List<SettledSellOnRecord> SettledClauses { get; set; } = new List<SettledSellOnRecord>();
    }

    public sealed class MainThreadSettlementAction
    {
        public string BeneficiaryTeamId { get; set; } = "";
        public string BeneficiaryTeamName { get; set; } = "";
        public string SellerTeamId { get; set; } = "";
        public string SellerTeamName { get; set; } = "";
        public string NewBuyerTeamName { get; set; } = "";
        public string PlayerNick { get; set; } = "";
        public int Percent { get; set; }
        public int ResaleFee { get; set; }
        public int PayoutAmount { get; set; }
        public bool IsBuyBackCancellation { get; set; }
    }

    public static class SellOnStateStore
    {
        private static readonly object Gate = new object();
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private static string _cachedPersistentDataPath = "";
        private static string _loadedPath = "";
        private static string _loadedCareerKey = "";
        private static string _cachedSlotName = "";
        private static string _cachedSlotCareerId = "";
        private static volatile bool _hasPendingOffers;
        private static SellOnSaveData _data = new SellOnSaveData();

        public static bool HasPendingOffers => _hasPendingOffers;

        public static readonly ConcurrentQueue<MainThreadSettlementAction> PendingMainThreadActions
            = new ConcurrentQueue<MainThreadSettlementAction>();

        public static void CacheUnityPersistentPathOnMainThread()
        {
            try
            {
                string p = Application.persistentDataPath;
                if (!string.IsNullOrWhiteSpace(p))
                    _cachedPersistentDataPath = p;
            }
            catch { }
        }

        public static string ResolveCareerKey()
        {
            try
            {
                string teamId = "";
                try { teamId = GlobalValues.TeamId ?? ""; } catch { }
                string slotName = ResolveSlotFolderName();
                string careerId = "";
                if (!string.IsNullOrWhiteSpace(slotName) && slotName != "slot_default")
                {
                    if (string.Equals(_cachedSlotName, slotName, StringComparison.Ordinal) && !string.IsNullOrEmpty(_cachedSlotCareerId))
                    {
                        careerId = _cachedSlotCareerId;
                    }
                    else
                    {
                        try
                        {
                            var meta = SlotController.GetSlotMeta(slotName) ?? SlotController.ReadSlotMeta(slotName);
                            if (meta != null && meta.SlotId == slotName)
                            {
                                careerId = string.IsNullOrEmpty(meta.CloudId) ? ("local_" + meta.StartGameDate.Ticks) : meta.CloudId;
                                _cachedSlotName = slotName;
                                _cachedSlotCareerId = careerId;
                            }
                        }
                        catch { }
                    }
                }
                return !string.IsNullOrWhiteSpace(careerId) ? $"{slotName}__{careerId}" : $"{slotName}__{teamId}";
            }
            catch
            {
                return "default";
            }
        }

        private static string ResolveSlotFolderName()
        {
            try
            {
                string rawSlot = SlotController.CurrentSlot;
                if (!string.IsNullOrWhiteSpace(rawSlot))
                    return Sanitize(rawSlot.Trim());
            }
            catch { }

            try
            {
                string team = GlobalValues.TeamId;
                if (!string.IsNullOrWhiteSpace(team))
                    return $"career_{Sanitize(team.Trim())}";
            }
            catch { }

            return "slot_default";
        }

        private static string ResolveStateFilePath(out string careerKey)
        {
            careerKey = ResolveCareerKey();
            string baseDir = _cachedPersistentDataPath;
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                baseDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "EM2026_SellOnClauses");
            }

            string slotDir = ResolveSlotFolderName();
            string dir = Path.Combine(baseDir, "Save", slotDir, "HullSellOnClauses");
            return Path.Combine(dir, $"sellon_{Sanitize(careerKey)}.json");
        }

        public static void EnsureLoadedForCurrentCareer()
        {
            string path = ResolveStateFilePath(out string careerKey);
            lock (Gate)
            {
                if (string.Equals(_loadedPath, path, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_loadedCareerKey, careerKey, StringComparison.Ordinal))
                {
                    return;
                }

                _loadedPath = path;
                _loadedCareerKey = careerKey;
                _data = LoadFromDiskLocked(path, careerKey);
                PendingChangedLocked();
            }
        }

        private static SellOnSaveData LoadFromDiskLocked(string path, string careerKey)
        {
            SellOnSaveData loaded = TryReadJson(path);
            if (loaded == null)
            {
                string bak = path + ".bak";
                loaded = TryReadJson(bak);
                if (loaded != null)
                    SellOnClausesPlugin.LogInfo($"Recovered sell-on state from backup: {bak}");
            }

            if (loaded == null)
            {
                loaded = new SellOnSaveData { CareerKey = careerKey };
            }
            else
            {
                loaded.CareerKey = careerKey;
                loaded.PendingOffers ??= new List<PendingSellOnOffer>();
                loaded.ActiveClauses ??= new List<ActiveSellOnClause>();
                loaded.SettledClauses ??= new List<SettledSellOnRecord>();
            }

            return loaded;
        }

        private static SellOnSaveData TryReadJson(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return null;
                string raw = File.ReadAllText(filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw)) return null;
                return JsonSerializer.Deserialize<SellOnSaveData>(raw, JsonOptions);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"Failed reading sell-on file {filePath}: {ex.Message}");
                return null;
            }
        }

        public static void Save()
        {
            string path = ResolveStateFilePath(out string careerKey);
            string json;
            lock (Gate)
            {
                if (!string.Equals(_loadedPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    _loadedPath = path;
                    _loadedCareerKey = careerKey;
                }
                _data.CareerKey = careerKey;
                json = JsonSerializer.Serialize(_data, JsonOptions);
            }

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tmp = path + ".tmp";
                string bak = path + ".bak";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var sw = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    sw.Write(json);
                    sw.Flush();
                    fs.Flush(true);
                }

                if (File.Exists(path))
                    File.Replace(tmp, path, bak, true);
                else
                    File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                SellOnClausesPlugin.LogWarn($"Failed atomic save of sell-on state: {ex.Message}");
            }
        }

        public static void UpsertPendingOffer(PendingSellOnOffer entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.PlayerId)) return;
            EnsureLoadedForCurrentCareer();
            lock (Gate)
            {
                _data.PendingOffers.RemoveAll(x =>
                    (!string.IsNullOrWhiteSpace(entry.OfferId) && string.Equals(x.OfferId, entry.OfferId, StringComparison.Ordinal)) ||
                    (string.Equals(x.PlayerId, entry.PlayerId, StringComparison.Ordinal) &&
                     string.Equals(x.BuyerTeamId, entry.BuyerTeamId, StringComparison.Ordinal) &&
                     string.Equals(x.SellerTeamId, entry.SellerTeamId, StringComparison.Ordinal)));

                if (entry.Percent > 0)
                    _data.PendingOffers.Add(ClonePending(entry));
                PendingChangedLocked();
            }
            Save();
        }

        // Reuse a read-only snapshot until a career switch or pending-list mutation.
        private static PendingIndex _pendingIndex;

        private static void PendingChangedLocked()
        {
            _pendingIndex = null;
            _hasPendingOffers = _data.PendingOffers.Count > 0;
        }

        internal sealed class PendingIndex
        {
            private readonly Dictionary<string, PendingSellOnOffer> _ids = new(StringComparer.Ordinal);
            private readonly Dictionary<(string, string, string), PendingSellOnOffer> _teams = new();
            private readonly List<PendingSellOnOffer> _rows = new();

            internal PendingIndex(List<PendingSellOnOffer> offers)
            {
                foreach (var entry in offers)
                {
                    if (entry == null) continue;
                    var row = ClonePending(entry);
                    _rows.Add(row);
                    if (!string.IsNullOrWhiteSpace(row.OfferId)) _ids.TryAdd(row.OfferId, row);
                    _teams.TryAdd((row.PlayerId, row.BuyerTeamId, row.SellerTeamId), row);
                }
            }

            internal PendingSellOnOffer Find(string id, string player, string buyer, string seller)
            {
                if (!string.IsNullOrWhiteSpace(id) && _ids.TryGetValue(id, out var byId))
                    return ClonePending(byId);
                if (string.IsNullOrWhiteSpace(player)) return null;
                bool anyBuyer = string.IsNullOrWhiteSpace(buyer);
                bool anySeller = string.IsNullOrWhiteSpace(seller);
                if (!anyBuyer && !anySeller)
                    return _teams.TryGetValue((player, buyer, seller), out var exact) ? ClonePending(exact) : null;

                // Partial queries still match the first row in save order.
                foreach (var row in _rows)
                    if (row.PlayerId == player && (anyBuyer || row.BuyerTeamId == buyer) &&
                        (anySeller || row.SellerTeamId == seller)) return ClonePending(row);
                return null;
            }
        }

        internal static PendingIndex GetPendingIndex()
        {
            if (!_hasPendingOffers) return null;
            EnsureLoadedForCurrentCareer();
            lock (Gate)
            {
                if (!_hasPendingOffers) return null;
                return _pendingIndex ??= new PendingIndex(_data.PendingOffers);
            }
        }

        public static PendingSellOnOffer FindPendingOffer(string offerId, string playerId, string buyerTeamId, string sellerTeamId)
            => GetPendingIndex()?.Find(offerId, playerId, buyerTeamId, sellerTeamId);

        public static PendingSellOnOffer ConsumePendingOffer(string offerId, string playerId, string buyerTeamId, string sellerTeamId)
        {
            EnsureLoadedForCurrentCareer();
            PendingSellOnOffer found = null;
            lock (Gate)
            {
                int idx = -1;
                if (!string.IsNullOrWhiteSpace(offerId))
                    idx = _data.PendingOffers.FindIndex(x => string.Equals(x.OfferId, offerId, StringComparison.Ordinal));
                if (idx < 0 && !string.IsNullOrWhiteSpace(playerId))
                {
                    idx = _data.PendingOffers.FindIndex(x =>
                        string.Equals(x.PlayerId, playerId, StringComparison.Ordinal) &&
                        string.Equals(x.BuyerTeamId, buyerTeamId, StringComparison.Ordinal) &&
                        string.Equals(x.SellerTeamId, sellerTeamId, StringComparison.Ordinal));
                }

                if (idx >= 0)
                {
                    found = ClonePending(_data.PendingOffers[idx]);
                    _data.PendingOffers.RemoveAt(idx);
                    PendingChangedLocked();
                }
            }

            if (found != null) Save();
            return found;
        }

        public static void RemovePendingOffer(string offerId, string playerId, string buyerTeamId, string sellerTeamId)
        {
            EnsureLoadedForCurrentCareer();
            bool removed;
            lock (Gate)
            {
                int before = _data.PendingOffers.Count;
                _data.PendingOffers.RemoveAll(x =>
                    (!string.IsNullOrWhiteSpace(offerId) && string.Equals(x.OfferId, offerId, StringComparison.Ordinal)) ||
                    (!string.IsNullOrWhiteSpace(playerId) &&
                     string.Equals(x.PlayerId, playerId, StringComparison.Ordinal) &&
                     string.Equals(x.BuyerTeamId, buyerTeamId, StringComparison.Ordinal) &&
                     string.Equals(x.SellerTeamId, sellerTeamId, StringComparison.Ordinal)));
                removed = _data.PendingOffers.Count != before;
                if (removed) PendingChangedLocked();
            }
            if (removed) Save();
        }

        public static void AddOrReplaceActiveClause(ActiveSellOnClause clause)
        {
            if (clause == null || string.IsNullOrWhiteSpace(clause.PlayerId) || clause.Percent <= 0) return;
            EnsureLoadedForCurrentCareer();
            lock (Gate)
            {
                // At most one active sell-on clause per (PlayerId, HolderTeamId)
                _data.ActiveClauses.RemoveAll(x =>
                    string.Equals(x.PlayerId, clause.PlayerId, StringComparison.Ordinal) &&
                    string.Equals(x.HolderTeamId, clause.HolderTeamId, StringComparison.Ordinal));
                _data.ActiveClauses.Add(clause);
            }
            Save();
        }

        public static ActiveSellOnClause FindActiveClauseForPlayer(string playerId, string holderTeamId = null)
        {
            if (string.IsNullOrWhiteSpace(playerId)) return null;
            EnsureLoadedForCurrentCareer();
            lock (Gate)
            {
                var found = _data.ActiveClauses.Find(x =>
                    string.Equals(x.PlayerId, playerId, StringComparison.Ordinal) &&
                    (string.IsNullOrWhiteSpace(holderTeamId) || string.Equals(x.HolderTeamId, holderTeamId, StringComparison.Ordinal)));
                return found != null ? CloneActive(found) : null;
            }
        }

        public static ActiveSellOnClause SettleActiveClause(
            string playerId,
            string sellerTeamId,
            string sellerTeamName,
            string newBuyerTeamId,
            string newBuyerTeamName,
            int resaleFee,
            string settledDate,
            out SettledSellOnRecord record)
        {
            record = null;
            if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(sellerTeamId)) return null;
            EnsureLoadedForCurrentCareer();
            ActiveSellOnClause settled = null;

            lock (Gate)
            {
                int idx = _data.ActiveClauses.FindIndex(x =>
                    string.Equals(x.PlayerId, playerId, StringComparison.Ordinal) &&
                    string.Equals(x.HolderTeamId, sellerTeamId, StringComparison.Ordinal));
                if (idx < 0) return null;

                settled = CloneActive(_data.ActiveClauses[idx]);
                _data.ActiveClauses.RemoveAt(idx);

                bool isBuyBack = string.Equals(newBuyerTeamId, settled.BeneficiaryTeamId, StringComparison.Ordinal);
                int payout = (!isBuyBack && resaleFee > 0)
                    ? (int)Math.Round(resaleFee * (settled.Percent / 100.0), MidpointRounding.AwayFromZero)
                    : 0;

                record = new SettledSellOnRecord
                {
                    Id = Guid.NewGuid().ToString("N"),
                    PlayerId = settled.PlayerId,
                    PlayerNick = settled.PlayerNick,
                    BeneficiaryTeamId = settled.BeneficiaryTeamId,
                    BeneficiaryTeamName = settled.BeneficiaryTeamName,
                    SellerTeamId = sellerTeamId,
                    SellerTeamName = string.IsNullOrWhiteSpace(sellerTeamName) ? settled.HolderTeamName : sellerTeamName,
                    NewBuyerTeamId = newBuyerTeamId ?? "",
                    NewBuyerTeamName = newBuyerTeamName ?? "",
                    Percent = settled.Percent,
                    ResaleFee = resaleFee,
                    PayoutAmount = payout,
                    SettledDate = settledDate ?? "",
                    Note = isBuyBack ? "原受益方回购，条款自动核销" : (payout > 0 ? "二次永久转会触发分账" : "零转会费离队，条款自动核销")
                };

                _data.SettledClauses.Insert(0, record);
                if (_data.SettledClauses.Count > 200)
                    _data.SettledClauses.RemoveRange(200, _data.SettledClauses.Count - 200);
            }

            Save();
            return settled;
        }

        public static int PruneStaleClauses(Func<ActiveSellOnClause, bool> shouldExpire)
        {
            if (shouldExpire == null) return 0;
            EnsureLoadedForCurrentCareer();
            int removed = 0;
            lock (Gate)
            {
                for (int i = _data.ActiveClauses.Count - 1; i >= 0; i--)
                {
                    var c = _data.ActiveClauses[i];
                    if (shouldExpire(c))
                    {
                        _data.ActiveClauses.RemoveAt(i);
                        removed++;
                    }
                }
            }
            if (removed > 0) Save();
            return removed;
        }

        public static void GetSnapshots(
            out List<ActiveSellOnClause> active,
            out List<SettledSellOnRecord> settled,
            out List<PendingSellOnOffer> pending)
        {
            EnsureLoadedForCurrentCareer();
            lock (Gate)
            {
                active = _data.ActiveClauses.ConvertAll(CloneActive);
                settled = _data.SettledClauses.ConvertAll(CloneSettled);
                pending = _data.PendingOffers.ConvertAll(ClonePending);
            }
        }

        private static PendingSellOnOffer ClonePending(PendingSellOnOffer s) => new PendingSellOnOffer
        {
            OfferId = s.OfferId,
            PlayerId = s.PlayerId,
            PlayerNick = s.PlayerNick,
            BuyerTeamId = s.BuyerTeamId,
            BuyerTeamName = s.BuyerTeamName,
            SellerTeamId = s.SellerTeamId,
            SellerTeamName = s.SellerTeamName,
            Percent = s.Percent,
            ProposedCashFee = s.ProposedCashFee,
            UpdatedGameDate = s.UpdatedGameDate,
            IsUserSeller = s.IsUserSeller
        };

        private static ActiveSellOnClause CloneActive(ActiveSellOnClause s) => new ActiveSellOnClause
        {
            Id = s.Id,
            PlayerId = s.PlayerId,
            PlayerNick = s.PlayerNick,
            BeneficiaryTeamId = s.BeneficiaryTeamId,
            BeneficiaryTeamName = s.BeneficiaryTeamName,
            HolderTeamId = s.HolderTeamId,
            HolderTeamName = s.HolderTeamName,
            Percent = s.Percent,
            OriginalFee = s.OriginalFee,
            SignedDate = s.SignedDate
        };

        private static SettledSellOnRecord CloneSettled(SettledSellOnRecord s) => new SettledSellOnRecord
        {
            Id = s.Id,
            PlayerId = s.PlayerId,
            PlayerNick = s.PlayerNick,
            BeneficiaryTeamId = s.BeneficiaryTeamId,
            BeneficiaryTeamName = s.BeneficiaryTeamName,
            SellerTeamId = s.SellerTeamId,
            SellerTeamName = s.SellerTeamName,
            NewBuyerTeamId = s.NewBuyerTeamId,
            NewBuyerTeamName = s.NewBuyerTeamName,
            Percent = s.Percent,
            ResaleFee = s.ResaleFee,
            PayoutAmount = s.PayoutAmount,
            SettledDate = s.SettledDate,
            Note = s.Note
        };

        private static string Sanitize(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "default";
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            return sb.Length > 0 ? sb.ToString() : "default";
        }
    }
}
