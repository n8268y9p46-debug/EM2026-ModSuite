using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace EM.SimFixKit
{
    // A snapshot is published only after its copied payload and checksum manifest are complete.
    internal sealed class SlotSnapshotStore
    {
        private readonly string saves;
        private readonly string snapshots;
        private readonly Func<string, string> readCareer;
        private readonly object gate = new();

        internal SlotSnapshotStore(string saves, string snapshots, Func<string, string> readCareer)
        {
            this.saves = Path.GetFullPath(saves);
            this.snapshots = Path.GetFullPath(snapshots);
            this.readCareer = readCareer;
        }

        public sealed class Manifest
        {
            public string Slot { get; set; }
            public string Career { get; set; }
            public Dictionary<string, string> Files { get; set; }
        }

        private sealed class PermanentRestoreMismatchException : IOException
        {
            public PermanentRestoreMismatchException(string message) : base(message) { }
        }

        private static void RejectLink(FileSystemInfo item)
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unexpected filesystem link: " + item.FullName);
        }

        private static string SlotPath(string root, string slot)
        {
            if (string.IsNullOrWhiteSpace(slot) || slot != Path.GetFileName(slot) || slot != slot.Trim() ||
                slot.EndsWith(".") || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("Invalid slot name.");
            return Path.Combine(root, slot);
        }

        private static void EnsureNoRecoveryMarker(string live)
        {
            if (File.Exists(Path.Combine(live, "SaveRecoveryMarker")))
                throw new IOException("原版存档正在写入或上次存盘未完成（存在 SaveRecoveryMarker），已跳过快照。");
        }

        private static IEnumerable<string> Files(string root, string dir, string slot, bool live)
        {
            var parent = new DirectoryInfo(dir);
            RejectLink(parent);
            foreach (var item in parent.EnumerateFileSystemInfos())
            {
                if (live)
                {
                    if (dir == root && (item.Name.Equals("Backups", StringComparison.OrdinalIgnoreCase) ||
                        item.Name.Equals(slot, StringComparison.OrdinalIgnoreCase) ||
                        item.Name.Equals("SaveRecoveryMarker", StringComparison.OrdinalIgnoreCase))) continue;
                    if (item is FileInfo && (item.Name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
                        item.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))) continue;
                }
                RejectLink(item);
                if (item is DirectoryInfo)
                {
                    yield return Path.GetRelativePath(root, item.FullName) + Path.DirectorySeparatorChar;
                    foreach (var nested in Files(root, item.FullName, slot, live)) yield return nested;
                }
                else yield return Path.GetRelativePath(root, item.FullName);
            }
        }

        internal static string Hash(string path)
        {
            using var file = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(file));
        }

        private static Dictionary<string, string> Inventory(string root, string slot, bool live, string copyTo = null)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in Files(root, root, slot, live))
            {
                bool directory = Path.EndsInDirectorySeparator(name);
                string path = Path.Combine(root, name);
                if (copyTo != null)
                {
                    string dest = Path.Combine(copyTo, name);
                    if (directory) Directory.CreateDirectory(dest);
                    else File.Copy(path, dest);
                    path = dest;
                }
                result.Add(name, directory ? null : Hash(path));
            }
            foreach (string required in new[] { "SlotData.mpack", "SlotMeta.mpack" })
                if (!result.ContainsKey(required) || new FileInfo(Path.Combine(root, required)).Length == 0)
                    throw new InvalidDataException("Incomplete slot: " + required);
            return result;
        }

        private static bool Equal(Dictionary<string, string> left, Dictionary<string, string> right) =>
            left != null && left.Count == right.Count && right.All(kv => left.TryGetValue(kv.Key, out var v) && v == kv.Value);

        private static bool EqualCoreGameFiles(Dictionary<string, string> left, Dictionary<string, string> right)
        {
            if (left == null || right == null) return false;
            return left.TryGetValue("SlotData.mpack", out var lData) &&
                   right.TryGetValue("SlotData.mpack", out var rData) &&
                   !string.IsNullOrEmpty(lData) &&
                   string.Equals(lData, rData, StringComparison.Ordinal);
        }

        private static Manifest ReadManifest(string dir) =>
            JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(dir, "manifest.json"))) ??
            throw new InvalidDataException("Missing snapshot manifest.");

        private static IEnumerable<string> Ordered(string dir) =>
            Directory.GetDirectories(dir, "snapshot_*").OrderByDescending(x => x, StringComparer.Ordinal);

        public bool Capture(string slot, int keep, bool manual = false, string preResolvedCareer = null, string metadataHash = null)
        {
            lock (gate)
            {
                string live = SlotPath(saves, slot);
                string dir = SlotPath(snapshots, slot);
                Directory.CreateDirectory(dir);
                EnsureNoRecoveryMarker(live);
                string career = !string.IsNullOrEmpty(preResolvedCareer) ? preResolvedCareer : readCareer(slot);

                // Hash live state first for deduplication before copying files.
                var liveBefore = Inventory(live, slot, true);
                if (!string.IsNullOrEmpty(preResolvedCareer) && liveBefore["SlotMeta.mpack"] != metadataHash)
                    throw new IOException("Slot metadata changed before snapshotting.");
                EnsureNoRecoveryMarker(live);
                string last = Ordered(dir).FirstOrDefault();
                if (last != null)
                {
                    try
                    {
                        var previous = ReadManifest(last);
                        bool unchanged = manual
                            ? Equal(previous.Files, liveBefore)
                            : EqualCoreGameFiles(previous.Files, liveBefore);
                        if (previous.Slot == slot && previous.Career == career && unchanged &&
                            Equal(previous.Files, Inventory(Path.Combine(last, "slot"), slot, false))) return false;
                    }
                    catch (IOException) { /* Publish a fresh complete snapshot if the old one is incomplete. */ }
                    catch (JsonException) { }
                    catch (InvalidDataException) { }
                }

                string temp = Path.Combine(dir, ".capture_" + Guid.NewGuid().ToString("N"));
                string payload = Path.Combine(temp, "slot");
                Directory.CreateDirectory(payload);
                try
                {
                    var files = Inventory(live, slot, true, payload);
                    EnsureNoRecoveryMarker(live);
                    bool careerMatches = string.IsNullOrEmpty(preResolvedCareer)
                        ? readCareer(slot) == career
                        : Hash(Path.Combine(live, "SlotMeta.mpack")) == metadataHash;
                    if (!Equal(files, liveBefore) || !careerMatches)
                        throw new IOException("Slot changed while snapshotting.");
                    var manifest = new Manifest { Slot = slot, Career = career, Files = files };
                    File.WriteAllText(Path.Combine(temp, "manifest.json"), JsonSerializer.Serialize(manifest));
                    Directory.Move(temp, Path.Combine(dir, "snapshot_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff")));
                    foreach (string old in Ordered(dir).Skip(Math.Max(1, keep))) Directory.Delete(old, true);
                    return true;
                }
                finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
            }
        }

        public void Queue(string slot)
        {
            lock (gate)
            {
                string live = SlotPath(saves, slot);
                string dir = SlotPath(snapshots, slot);
                EnsureNoRecoveryMarker(live);
                string career = readCareer(slot);
                if (!Directory.Exists(dir)) throw new IOException("当前生涯暂无完整快照，请先按 F7。");
                if (Directory.GetDirectories(dir, "restore_*.ready").Length != 0) throw new IOException("已有回档等待重启。");
                var current = Inventory(live, slot, true);

                int skippedCorrupt = 0;
                var orderedDirs = Ordered(dir).ToList();

                // Pass 1: Prefer snapshots whose core vanilla save (SlotData.mpack) predates/differs from current disk state,
                // so sidecar mod JSON updates written after today's autosave never hijack F8 into restoring today's save.
                // Pass 2: Fallback if only sidecar files changed and no older SlotData.mpack snapshot exists.
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (string candidateDir in orderedDirs)
                    {
                        Manifest manifest;
                        try
                        {
                            manifest = ReadManifest(candidateDir);
                            if (manifest.Slot != slot || manifest.Career != career)
                                continue;
                            if (pass == 0)
                            {
                                if (EqualCoreGameFiles(manifest.Files, current))
                                    continue;
                            }
                            else
                            {
                                if (!EqualCoreGameFiles(manifest.Files, current) || Equal(manifest.Files, current))
                                    continue;
                            }
                        }
                        catch (IOException) { if (pass == 0) skippedCorrupt++; continue; }
                        catch (JsonException) { if (pass == 0) skippedCorrupt++; continue; }
                        catch (InvalidDataException) { if (pass == 0) skippedCorrupt++; continue; }

                        string id = Guid.NewGuid().ToString("N");
                        string temp = Path.Combine(dir, ".queue_" + id);
                        string payload = Path.Combine(temp, "slot");
                        Directory.CreateDirectory(payload);
                        try
                        {
                            if (!Equal(manifest.Files, Inventory(Path.Combine(candidateDir, "slot"), slot, false, payload)))
                            {
                                if (pass == 0) skippedCorrupt++;
                                continue;
                            }
                            File.Copy(Path.Combine(candidateDir, "manifest.json"), Path.Combine(temp, "manifest.json"));
                            Directory.Move(temp, Path.Combine(dir, "restore_" + id + ".ready"));
                            return;
                        }
                        catch (IOException) { if (pass == 0) skippedCorrupt++; continue; }
                        catch (InvalidDataException) { if (pass == 0) skippedCorrupt++; continue; }
                        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
                    }
                }

                if (skippedCorrupt > 0)
                    throw new InvalidDataException($"未能找到校验通过的更早完整快照（已跳过 {skippedCorrupt} 个损坏快照）。");
                throw new IOException("尚无早于当前磁盘状态的完整快照。");
            }
        }

        public void ApplyPending(Action<string> log)
        {
            if (!Directory.Exists(snapshots)) return;
            foreach (string dir in Directory.GetDirectories(snapshots))
            {
                string slot = Path.GetFileName(dir);
                if (File.Exists(Path.Combine(dir, "restore.pending")))
                    log("旧版单文件回档请求已保留，请在当前生涯创建并选择完整快照。");
                foreach (string orphan in Directory.GetDirectories(dir, ".capture_*").Concat(Directory.GetDirectories(dir, ".queue_*")))
                {
                    try { Directory.Delete(orphan, true); } catch { }
                }
                foreach (string transaction in Directory.GetDirectories(dir, "restore_*.ready"))
                {
                    try { Apply(slot, transaction, log); log("Restored complete slot " + slot); }
                    catch (PermanentRestoreMismatchException ex)
                    {
                        QuarantineTransaction(transaction, ex.Message, log);
                    }
                    catch (InvalidDataException ex)
                    {
                        QuarantineTransaction(transaction, ex.Message, log);
                    }
                    catch (JsonException ex)
                    {
                        QuarantineTransaction(transaction, ex.Message, log);
                    }
                    catch (Exception ex) { log("Restore failed for " + slot + ": " + ex.Message); }
                }
            }
        }

        private static void QuarantineTransaction(string transaction, string reason, Action<string> log)
        {
            try
            {
                if (!Directory.Exists(transaction)) return;
                string parent = Path.GetDirectoryName(transaction);
                string baseName = Path.GetFileNameWithoutExtension(transaction);
                string uniq = Guid.NewGuid().ToString("N").Substring(0, 6);
                string dest = Path.Combine(parent, $"_quarantined_{baseName}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{uniq}");
                Directory.Move(transaction, dest);
                log?.Invoke($"Quarantined invalid/mismatched pending restore '{Path.GetFileName(transaction)}' -> '{Path.GetFileName(dest)}': {reason}");
            }
            catch (Exception qex)
            {
                log?.Invoke($"Restore rejected ({reason}) and quarantine failed: {qex.Message}");
            }
        }

        private void Apply(string slot, string transaction, Action<string> log)
        {
            string live = SlotPath(saves, slot);
            string id = Path.GetFileNameWithoutExtension(transaction).Substring("restore_".Length);
            if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidDataException("Invalid transaction name.");
            string snapDir = Path.GetDirectoryName(transaction);
            string backup = Path.Combine(snapDir, "_prerestore_" + id);
            string payload = Path.Combine(transaction, "slot");
            try
            {
                if (Directory.Exists(payload))
                {
                    string manifestPath = Path.Combine(transaction, "manifest.json");
                    if (!File.Exists(manifestPath))
                        throw new InvalidDataException("Pending snapshot manifest.json is missing.");
                    var manifest = ReadManifest(transaction);
                    if (manifest.Slot != slot || !Equal(manifest.Files, Inventory(payload, slot, false)))
                        throw new InvalidDataException("Pending snapshot verification failed.");
                    if (Directory.Exists(live))
                    {
                        if (Directory.Exists(backup))
                            throw new IOException("Transaction backup directory already exists.");
                        if (manifest.Career != readCareer(slot))
                            throw new PermanentRestoreMismatchException("Slot career identity changed since restore was queued.");
                        Directory.Move(live, backup);
                    }
                    else if (!Directory.Exists(backup)) throw new IOException("Original slot missing.");
                    Directory.Move(payload, live);
                }
                else if (Directory.Exists(live) && !Directory.Exists(backup))
                {
                    throw new InvalidDataException("Pending restore transaction is missing payload directory while live slot is intact.");
                }
                if (!Directory.Exists(live) || !Directory.Exists(backup)) throw new IOException("Incomplete restore transaction.");

                // Move vanilla Backups/ back into the restored slot.
                try
                {
                    string oldBackups = Path.Combine(backup, "Backups");
                    string restoredBackups = Path.Combine(live, "Backups");
                    if (Directory.Exists(oldBackups) && !Directory.Exists(restoredBackups))
                        Directory.Move(oldBackups, restoredBackups);
                }
                catch (Exception ex)
                {
                    log?.Invoke("Restored slot " + slot + " but could not move vanilla Backups/ back (still preserved in " + Path.GetFileName(backup) + "): " + ex.Message);
                }

                Directory.Delete(transaction, true);

                // Retain latest 3 pre-restore backups.
                try
                {
                    foreach (string stale in Directory.GetDirectories(snapDir, "_prerestore_*")
                        .Where(d => !string.Equals(d, backup, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(Directory.GetLastWriteTimeUtc)
                        .Skip(2))
                    {
                        Directory.Delete(stale, true);
                    }
                }
                catch { }
            }
            catch
            {
                if (!Directory.Exists(live) && Directory.Exists(backup)) Directory.Move(backup, live);
                throw;
            }
        }
    }
}
