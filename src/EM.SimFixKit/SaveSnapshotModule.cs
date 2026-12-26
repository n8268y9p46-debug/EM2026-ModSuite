using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EM.SimFixKit
{
    internal static class SaveSnapshotModule
    {
        private static SlotSnapshotStore _store;
        private static string _saveRoot;
        private static string _armedCareer;
        private static float _armTime;
        private static float _nextPoll;
        private static float _nextAutoCapture;
        private static string _observedSlot;
        private static DateTime _observedWrite;
        private static int _captureInFlight;

        public static void Install(SimFixKitPlugin plugin)
        {
            string root = Application.persistentDataPath;
            _saveRoot = Path.Combine(root, "Save");
            _store = new SlotSnapshotStore(_saveRoot, Path.Combine(root, "EM2026_SimFixKit", "Snapshots"), Career);
            _store.ApplyPending(message => SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + message));
            ClassInjector.RegisterTypeInIl2Cpp<SnapshotKeyListener>();
            plugin.AddComponent<SnapshotKeyListener>();
        }

        private static string Career(string slot)
        {
            var meta = SlotController.ReadSlotMeta(slot);
            if (meta == null || meta.SlotId != slot) throw new IOException("无法核对槽位元数据。");
            return string.IsNullOrEmpty(meta.CloudId) ? "local:" + meta.StartGameDate.Ticks : meta.CloudId;
        }

        internal static void Poll()
        {
            if (!SimFixKitPlugin.AutoSnapshotPerDay.Value || Time.realtimeSinceStartup < _nextPoll) return;
            _nextPoll = Time.realtimeSinceStartup + 2.5f;
            if (RoundEndWatchdogModule.IsInActiveMatchScene) return;
            if (Volatile.Read(ref _captureInFlight) != 0) return;
            if (Time.realtimeSinceStartup < _nextAutoCapture) return;
            try
            {
                string slot = SlotController.CurrentSlot;
                if (string.IsNullOrEmpty(slot) || slot != Path.GetFileName(slot)) return;
                string slotDir = Path.Combine(_saveRoot, slot);
                // Do NOT block main thread on SaveWriter.WaitForPendingSave(); if vanilla is mid-write, retry next poll.
                if (File.Exists(Path.Combine(slotDir, "SaveRecoveryMarker"))) return;
                string meta = Path.Combine(slotDir, "SlotMeta.mpack");
                if (!File.Exists(meta)) return;
                var stamp = File.GetLastWriteTimeUtc(meta);
                if (_observedSlot == slot && stamp == _observedWrite) return;
                CaptureAsync(slot, stamp, manual: false);
            }
            catch (Exception ex)
            {
                _nextPoll = Time.realtimeSinceStartup + 15f;
                SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + ex.Message);
            }
        }

        private static void CaptureAsync(string slot, DateTime stamp, bool manual)
        {
            if (Interlocked.CompareExchange(ref _captureInFlight, 1, 0) != 0)
            {
                if (manual) SimFixKitPlugin._log.LogInfo("[SimFixKit][Save] 后台快照正在进行中，请稍候。");
                return;
            }

            string career;
            string metadataHash;
            int keep = SimFixKitPlugin.SnapshotKeepCount.Value;
            try
            {
                string metadata = Path.Combine(_saveRoot, slot, "SlotMeta.mpack");
                metadataHash = SlotSnapshotStore.Hash(metadata);
                career = Career(slot);
                if (metadataHash != SlotSnapshotStore.Hash(metadata))
                    throw new IOException("Slot metadata changed while reading career.");
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref _captureInFlight, 0);
                SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + ex.Message);
                return;
            }

            if (!manual) _nextAutoCapture = Time.realtimeSinceStartup + 25f;

            Task.Run(() =>
            {
                try
                {
                    bool created = _store.Capture(slot, keep, manual, career, metadataHash);
                    // Poll reads these only after the interlocked completion below.
                    _observedSlot = slot;
                    _observedWrite = stamp;
                    if (created)
                        SimFixKitPlugin._log.LogInfo("[SimFixKit][Save] Complete snapshot saved (async) for " + slot);
                }
                catch (Exception ex)
                {
                    SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + ex.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _captureInFlight, 0);
                }
            });
        }

        internal static void Snapshot()
        {
            try
            {
                string slot = SlotController.CurrentSlot;
                if (string.IsNullOrEmpty(slot) || slot != Path.GetFileName(slot)) return;
                string meta = Path.Combine(_saveRoot, slot, "SlotMeta.mpack");
                var stamp = File.Exists(meta) ? File.GetLastWriteTimeUtc(meta) : DateTime.MinValue;
                CaptureAsync(slot, stamp, manual: true);
            }
            catch (Exception ex) { SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + ex.Message); }
        }

        internal static void OnRestoreKey()
        {
            try
            {
                string slot = SlotController.CurrentSlot;
                if (string.IsNullOrEmpty(slot)) throw new IOException("请先载入存档。");
                SaveWriter.WaitForPendingSave();
                string identity = slot + "/" + Career(slot);
                if (_armedCareer != identity || Time.realtimeSinceStartup - _armTime > 5f)
                {
                    _armedCareer = identity;
                    _armTime = Time.realtimeSinceStartup;
                    SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] 五秒内再次按回档键以确认。");
                    return;
                }
                _armedCareer = null;
                _store.Queue(slot);
                SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] 完整快照已排队，重启后生效。");
            }
            catch (Exception ex) { SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + ex.Message); }
        }
    }

    public sealed class SnapshotKeyListener : MonoBehaviour
    {
        public SnapshotKeyListener(IntPtr pointer) : base(pointer) { }

        private static bool IsAnyInputFieldFocused()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var sel = es.currentSelectedGameObject;
                if (sel == null) return false;
                var tmp = sel.GetComponent<TMP_InputField>();
                if (tmp != null && tmp.isFocused) return true;
                var legacy = sel.GetComponent<InputField>();
                if (legacy != null && legacy.isFocused) return true;
            }
            catch { }
            return false;
        }

        private static bool IsInMatchSimulation()
        {
            try
            {
                if (UnityEngine.Object.FindObjectOfType<SimulationMod>() != null)
                    return true;
                string sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
                if (sc.IndexOf("Simulation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sc.IndexOf("Match", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            return false;
        }

        private void Update()
        {
            SaveSnapshotModule.Poll();
            RoundEndWatchdogModule.Tick(Time.unscaledDeltaTime);

            bool snapPressed = Input.GetKeyDown(SimFixKitPlugin.KeySnapshot.Value);
            bool restorePressed = Input.GetKeyDown(SimFixKitPlugin.KeyRestore.Value);
            if (!snapPressed && !restorePressed) return;
            if (IsAnyInputFieldFocused() || IsInMatchSimulation()) return;

            if (snapPressed) SaveSnapshotModule.Snapshot();
            if (restorePressed) SaveSnapshotModule.OnRestoreKey();
        }
    }
}
