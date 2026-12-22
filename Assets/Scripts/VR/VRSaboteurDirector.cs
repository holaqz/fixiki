using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Spawns 1-3 randomized rival-workshop saboteur micro-robots inside the Giant PC,
    /// throttles sabotage pacing (grace period, global cooldown, per-target immunity),
    /// and validates every sabotage target for reachability and zero-softlock safety.
    /// </summary>
    public class VRSaboteurDirector : MonoBehaviour
    {
        [Header("Spawning")]
        [SerializeField] private int minBots = 1;
        [SerializeField] private int maxBots = 3;
        [SerializeField] private bool enableOnStart = true;

        [Header("Pacing")]
        [SerializeField] private float initialGraceSeconds = 18f;
        [SerializeField] private float globalSabotageCooldown = 22f;
        [SerializeField] private float perTargetImmunitySeconds = 55f;

        private VRSaboteurWaypointGraph _graph;
        private PCRepairGameManager _mgr;
        private VRFingerMultimeter _fingerMultimeter;
        private VRPostRepairCleanupManager _cleanupManager;
        private VRCapacitorRepairStation _capStation;

        private readonly List<VRSaboteurBot> _bots = new List<VRSaboteurBot>();
        private readonly Dictionary<string, float> _targetImmunityUntil = new Dictionary<string, float>();
        private readonly HashSet<string> _reservedKeys = new HashSet<string>();

        private float _smallTimeElapsed;
        private float _globalCooldownUntil;
        private bool _spawned;
        private int _disposedCount;
        private Transform _botsRoot;

        public IReadOnlyList<VRSaboteurBot> ActiveBots => _bots;
        public int SpawnedCount => _bots.Count;
        public int DisposedCount => _disposedCount;
        public VRSaboteurWaypointGraph Graph => _graph;

        public bool IsNorthOpen => _mgr == null || _mgr.CobwebBarrier == null || _mgr.CobwebBarrier.IsCleared;
        public bool IsPsuDoorOpen => _mgr == null || _mgr.PsuQuestManager == null || _mgr.PsuQuestManager.IsPsuDoorOpened;

        private void Awake()
        {
            _graph = GetComponent<VRSaboteurWaypointGraph>();
            if (_graph == null) _graph = gameObject.AddComponent<VRSaboteurWaypointGraph>();
        }

        private void Start()
        {
            _mgr = PCRepairGameManager.Instance;
            _fingerMultimeter = GetComponent<VRFingerMultimeter>();
            if (_fingerMultimeter == null) _fingerMultimeter = FindFirstObjectByType<VRFingerMultimeter>();
            _cleanupManager = _mgr != null ? _mgr.CleanupManager : FindFirstObjectByType<VRPostRepairCleanupManager>();
            _capStation = FindFirstObjectByType<VRCapacitorRepairStation>();
            _graph.BuildGraph();

            if (enableOnStart && !_spawned)
            {
                int count = Random.Range(Mathf.Max(1, minBots), Mathf.Max(minBots, maxBots) + 1);
                SpawnBots(count);
            }
        }

        private void Update()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr != null && _mgr.CurrentScaleMode == PlayerScaleMode.SmallFixik && !_mgr.IsSystemRunning)
            {
                _smallTimeElapsed += Time.deltaTime;
            }
        }

        public void ForceSpawnCountForTest(int count)
        {
            if (_graph == null) _graph = GetComponent<VRSaboteurWaypointGraph>();
            if (_graph == null) _graph = gameObject.AddComponent<VRSaboteurWaypointGraph>();
            if (!_graph.IsBuilt) _graph.BuildGraph();
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_fingerMultimeter == null) _fingerMultimeter = GetComponent<VRFingerMultimeter>();
            if (_fingerMultimeter == null) _fingerMultimeter = FindFirstObjectByType<VRFingerMultimeter>();
            if (_cleanupManager == null) _cleanupManager = _mgr != null ? _mgr.CleanupManager : FindFirstObjectByType<VRPostRepairCleanupManager>();

            ClearExistingBots();
            SpawnBots(Mathf.Clamp(count, 1, 3));
        }

        private void SpawnBots(int count)
        {
            _spawned = true;
            if (_botsRoot == null)
            {
                var rootGo = new GameObject("VR_Saboteur_Bots");
                _botsRoot = rootGo.transform;
            }

            Vector3 playerPos = Camera.main != null ? Camera.main.transform.position : new Vector3(-1.5f, 0.05f, -22.0f);
            bool hasGpuBalconyTask = _mgr != null && _mgr.GpuPowerTask != null && _mgr.GpuPowerTask.gameObject.activeInHierarchy;

            // Default spawn plans: Bot 0 on Floor 1, Bot 1 on GPU Balcony (if active) so 8-pin is physically reachable, Bot 2 on Floor 1
            for (int i = 0; i < count; i++)
            {
                int floor = (i == 1 && hasGpuBalconyTask) ? 1 : 0;
                Vector3 spawnPos = _graph.SampleSpawnPoint(floor, IsNorthOpen, IsPsuDoorOpen, playerPos, 6.0f);

                // Keep bots spread apart slightly
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    bool tooClose = false;
                    for (int j = 0; j < _bots.Count; j++)
                    {
                        if (_bots[j] != null && _bots[j].FloorIndex == floor && Vector3.Distance(_bots[j].transform.position, spawnPos) < 4.0f)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (!tooClose) break;
                    spawnPos = _graph.SampleSpawnPoint(floor, IsNorthOpen, IsPsuDoorOpen, spawnPos, 4.5f);
                }

                var botGo = new GameObject($"Saboteur_Bot_{i + 1}");
                botGo.transform.SetParent(_botsRoot, false);
                var bot = botGo.AddComponent<VRSaboteurBot>();
                bot.Initialize(this, _graph, floor, spawnPos);
                _bots.Add(bot);

                _fingerMultimeter?.RegisterTarget(bot);
                _cleanupManager?.RegisterDisposable(botGo, DisposableCategory.SaboteurBot, "Микроробот конкурентов");
            }
        }

        private void ClearExistingBots()
        {
            for (int i = 0; i < _bots.Count; i++)
            {
                if (_bots[i] != null) Destroy(_bots[i].gameObject);
            }
            _bots.Clear();
            _reservedKeys.Clear();
            _targetImmunityUntil.Clear();
            _disposedCount = 0;
            _spawned = false;
        }

        public bool TryAssignTargetForBot(VRSaboteurBot bot)
        {
            if (bot == null || bot.IsDisposed || bot.IsStunned) return false;
            if (_mgr == null || _mgr.CurrentScaleMode != PlayerScaleMode.SmallFixik || _mgr.IsSystemRunning) return false;
            if (_smallTimeElapsed < initialGraceSeconds) return false;
            if (Time.unscaledTime < _globalCooldownUntil) return false;

            var candidates = CollectAvailableCandidates(bot);
            if (candidates.Count == 0) return false;

            SabotageCandidate chosen = candidates[Random.Range(0, candidates.Count)];
            if (bot.AssignSabotageTarget(chosen))
            {
                _reservedKeys.Add(chosen.key);
                return true;
            }
            return false;
        }

        public void ReleaseReservation(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                _reservedKeys.Remove(key);
            }
        }

        public void NotifyBotDisposed(VRSaboteurBot bot)
        {
            _disposedCount++;
        }

        public bool IsCandidateStillValid(SabotageCandidate c)
        {
            if (c == null || c.targetRef == null) return false;
            switch (c.kind)
            {
                case SabotageKind.Fuse:
                    {
                        var slot = c.targetRef as VRFuseSlot;
                        return slot != null && IsPsuDoorOpen &&
                               (_mgr == null || _mgr.PsuQuestManager == null || _mgr.PsuQuestManager.IsFuseShieldOpened) &&
                               slot.CanBeSabotaged;
                    }
                case SabotageKind.Connector:
                    {
                        var task = c.targetRef as VRSnapRepairTask;
                        return task != null && task.CanBeSabotaged;
                    }
                case SabotageKind.DustGroup:
                    {
                        var grp = c.targetRef as VRDustGroupTask;
                        if (grp == null || !grp.CanBeSabotaged) return false;
                        // Do not re-dirty RAM latch dust if RAM is already seated
                        if (_mgr != null && grp == _mgr.RamLatchDustTask && _mgr.IsRamSeated) return false;
                        return true;
                    }
                case SabotageKind.CobwebDustOnly:
                    {
                        var pile = c.targetRef as DustPile;
                        return pile != null && pile.IsCleaned;
                    }
                case SabotageKind.FrayedCable:
                    {
                        var cable = c.targetRef as VRFrayedCableTask;
                        return cable != null && cable.CanBeSabotaged;
                    }
                case SabotageKind.UnsolderedCapacitor:
                    {
                        var station = c.targetRef as VRCapacitorRepairStation;
                        return station != null && station.CanStealUnsolderedCapacitor;
                    }
                default:
                    return false;
            }
        }

        public bool ExecuteSabotage(VRSaboteurBot bot, SabotageCandidate c, out Grabbable stolenItem)
        {
            stolenItem = null;
            if (c == null) return false;
            ReleaseReservation(c.key);
            if (!IsCandidateStillValid(c)) return false;

            bool ok = false;
            switch (c.kind)
            {
                case SabotageKind.Fuse:
                    {
                        var slot = c.targetRef as VRFuseSlot;
                        if (slot != null && slot.SabotageYankFuse(out VRFuseItem fuse))
                        {
                            stolenItem = fuse != null ? fuse.Grabbable : null;
                            ok = true;
                        }
                        break;
                    }
                case SabotageKind.Connector:
                    {
                        var task = c.targetRef as VRSnapRepairTask;
                        if (task != null && task.SabotageUnplug(out Grabbable part))
                        {
                            stolenItem = part;
                            ok = true;
                        }
                        break;
                    }
                case SabotageKind.DustGroup:
                    {
                        var grp = c.targetRef as VRDustGroupTask;
                        ok = grp != null && grp.SabotageReDirty();
                        break;
                    }
                case SabotageKind.CobwebDustOnly:
                    {
                        var pile = c.targetRef as DustPile;
                        if (pile != null)
                        {
                            pile.RestoreDust();
                            _mgr?.NotifyRepairProgress("Саботажник раскидал пыль под видеокартой!", true);
                            ok = true;
                        }
                        break;
                    }
                case SabotageKind.FrayedCable:
                    {
                        var cable = c.targetRef as VRFrayedCableTask;
                        ok = cable != null && cable.SabotageStripTape();
                        break;
                    }
                case SabotageKind.UnsolderedCapacitor:
                    {
                        var station = c.targetRef as VRCapacitorRepairStation;
                        if (station != null && station.SabotageStealUnsolderedCapacitor(out Grabbable cap))
                        {
                            stolenItem = cap;
                            ok = true;
                        }
                        break;
                    }
            }

            if (ok)
            {
                _targetImmunityUntil[c.key] = Time.unscaledTime + perTargetImmunitySeconds;
                _globalCooldownUntil = Time.unscaledTime + globalSabotageCooldown;
                if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayBotTinker();
            }
            return ok;
        }

        private List<SabotageCandidate> CollectAvailableCandidates(VRSaboteurBot bot)
        {
            var list = new List<SabotageCandidate>();
            if (_mgr == null || _graph == null) return list;
            bool allowNorth = IsNorthOpen;
            bool allowPsu = IsPsuDoorOpen;
            float now = Time.unscaledTime;

            void TryAdd(SabotageKind kind, string key, Vector3 pos, int floor, object refObj)
            {
                if (floor != bot.FloorIndex) return;
                if (_reservedKeys.Contains(key)) return;
                if (_targetImmunityUntil.TryGetValue(key, out float until) && now < until) return;
                if (!_graph.IsGoalReachable(bot.transform.position, pos, bot.FloorIndex, allowNorth, allowPsu)) return;
                list.Add(new SabotageCandidate { kind = kind, key = key, worldPos = pos, floorIndex = floor, targetRef = refObj });
            }

            // 1. Fuses (only if PSU door & Fuse shield are open)
            if (_mgr.PsuQuestManager != null && _mgr.PsuQuestManager.IsPsuDoorOpened && _mgr.PsuQuestManager.IsFuseShieldOpened)
            {
                var slots = _mgr.PsuQuestManager.FuseSlots;
                if (slots != null)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] != null && slots[i].CanBeSabotaged)
                        {
                            TryAdd(SabotageKind.Fuse, "Fuse_" + slots[i].SlotLabel, slots[i].transform.position, 0, slots[i]);
                        }
                    }
                }
            }

            // 2. Plugged connectors (GPU 8-pin on balcony, never RAM!)
            if (_mgr.GpuPowerTask != null && _mgr.GpuPowerTask.CanBeSabotaged)
            {
                int f = _mgr.GpuPowerTask.transform.position.y > 4f ? 1 : 0;
                TryAdd(SabotageKind.Connector, "Conn_GPU8Pin", _mgr.GpuPowerTask.transform.position, f, _mgr.GpuPowerTask);
            }

            // 3. Dust in places where it previously existed
            if (_mgr.RamLatchDustTask != null && _mgr.RamLatchDustTask.CanBeSabotaged && !_mgr.IsRamSeated)
            {
                TryAdd(SabotageKind.DustGroup, "Dust_RamLatch", _mgr.RamLatchDustTask.transform.position, 0, _mgr.RamLatchDustTask);
            }
            if (_mgr.CobwebBarrier != null && _mgr.CobwebBarrier.IsCleared && _mgr.CobwebBarrier.CobwebPiles != null)
            {
                var cleanedIndices = new List<int>();
                for (int i = 0; i < _mgr.CobwebBarrier.CobwebPiles.Length; i++)
                {
                    DustPile p = _mgr.CobwebBarrier.CobwebPiles[i];
                    if (p != null && p.IsCleaned) cleanedIndices.Add(i);
                }
                if (cleanedIndices.Count > 0)
                {
                    int pick = cleanedIndices[Random.Range(0, cleanedIndices.Count)];
                    DustPile p = _mgr.CobwebBarrier.CobwebPiles[pick];
                    // Visual pile only — does NOT re-enable blocking collider!
                    TryAdd(SabotageKind.CobwebDustOnly, "CobwebPile_" + pick, p.transform.position, 0, p);
                }
            }

            // 4. Stripped tape on frayed cable
            if (_mgr.FrayedCableTask != null && _mgr.FrayedCableTask.CanBeSabotaged)
            {
                TryAdd(SabotageKind.FrayedCable, "FrayedCable", _mgr.FrayedCableTask.CableCenter.position, 0, _mgr.FrayedCableTask);
            }

            // 5. Unsoldered new capacitor (never soldered Repaired!)
            if (_capStation == null) _capStation = FindFirstObjectByType<VRCapacitorRepairStation>();
            if (_capStation != null && _capStation.CanStealUnsolderedCapacitor)
            {
                TryAdd(SabotageKind.UnsolderedCapacitor, "Cap_Unsoldered", _capStation.NewCapGrabbable.transform.position, 0, _capStation);
            }

            return list;
        }
    }
}
