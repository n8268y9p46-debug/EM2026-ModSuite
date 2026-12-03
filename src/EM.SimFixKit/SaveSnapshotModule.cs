using System;
using System.IO;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace EM.SimFixKit
{
    internal static class SaveSnapshotModule
    {
        private static SlotSnapshotStore _store;
        private static string _saveRoot;
        private static string _armedCareer;
        private static float _armTime;
        private static float _nextPoll;
        private static string _observedSlot;
        private static DateTime _observedWrite;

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
            _nextPoll = Time.realtimeSinceStartup + 1f;
            try
            {
                string slot = SlotController.CurrentSlot;
                if (string.IsNullOrEmpty(slot) || slot != Path.GetFileName(slot)) return;
                string meta = Path.Combine(_saveRoot, slot, "SlotMeta.mpack");
                if (!File.Exists(meta)) return;
                var stamp = File.GetLastWriteTimeUtc(meta);
                if (_observedSlot == slot && stamp == _observedWrite) return;
                Capture(slot);
            }
            catch (Exception ex)
            {
                _nextPoll = Time.realtimeSinceStartup + 15f;
                SimFixKitPlugin._log.LogWarning("[SimFixKit][Save] " + ex.Message);
            }
        }

        private static void Capture(string slot)
        {
            SaveWriter.WaitForPendingSave();
            string meta = Path.Combine(_saveRoot, slot, "SlotMeta.mpack");
            var stamp = File.GetLastWriteTimeUtc(meta);
            if (_store.Capture(slot, SimFixKitPlugin.SnapshotKeepCount.Value))
                SimFixKitPlugin._log.LogInfo("[SimFixKit][Save] Complete snapshot saved for " + slot);
            _observedSlot = slot;
            _observedWrite = stamp;
        }

        internal static void Snapshot()
        {
            try { Capture(SlotController.CurrentSlot); }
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

        private void Update()
        {
            SaveSnapshotModule.Poll();
            if (Input.GetKeyDown(SimFixKitPlugin.KeySnapshot.Value)) SaveSnapshotModule.Snapshot();
            if (Input.GetKeyDown(SimFixKitPlugin.KeyRestore.Value)) SaveSnapshotModule.OnRestoreKey();
        }
    }
}
