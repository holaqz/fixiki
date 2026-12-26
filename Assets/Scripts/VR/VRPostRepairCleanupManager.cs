using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    public enum DisposableCategory
    {
        OldCapacitor = 0,
        BlownFuse = 1,
        BeaconFlag = 2,
        CollapsedWinch = 3,
        SaboteurBot = 4,
        UnusedPsuPart = 5
    }

    public class VRDisposableItemTag : MonoBehaviour
    {
        public DisposableCategory category;
        public string displayName = "Мусор";
        public bool isDisposed;
    }

    /// <summary>
    /// Tracks all Foreign Object Debris (FOD) remaining inside the PC before test boot:
    /// extracted old/blown capacitors, extracted blown fuses, sealed-order RAM rigging
    /// (beacon flag + winch), and unstowed used Pomogator tools.
    /// Provides strict disposability validation and pulsing locator highlight rings.
    /// </summary>
    public class VRPostRepairCleanupManager : MonoBehaviour
    {
        private struct RemainingEntry
        {
            public GameObject target;
            public string label;
        }

        private const int RingSegments = 28;
        private const float DefaultHighlightDuration = 12f;

        private readonly List<VRDisposableItemTag> _registeredDisposables = new List<VRDisposableItemTag>();
        private readonly HashSet<GameObject> _disposedObjects = new HashSet<GameObject>();
        private readonly List<PomogatorToolSlot> _tmpTools = new List<PomogatorToolSlot>();
        private readonly List<RemainingEntry> _remainingBuffer = new List<RemainingEntry>();
        private readonly HashSet<GameObject> _seenObjects = new HashSet<GameObject>();

        private readonly List<LineRenderer> _ringPool = new List<LineRenderer>();
        private readonly List<GameObject> _ringTargets = new List<GameObject>();
        private Material _ringMat;
        private float _highlightUntilTime = -1f;

        private VRCapacitorRepairStation _capStation;
        private VRPomogator _pomogator;
        private VRTeleportBeaconFlag _beaconFlag;
        private VRRamWinch _ramWinch;
        private VRSupplyDropManager _supplyDropManager;
        private VRPsuStabilizerPuzzle _psuStabilizer;
        private VRPsuComponentPart[] _psuParts = new VRPsuComponentPart[0];
        private VRFuseItem[] _fuses = new VRFuseItem[0];
        private float _nextSceneRefreshTime;
        private bool _allSceneRefsCached;

        public int RemainingCount
        {
            get
            {
                CollectRemaining(_remainingBuffer);
                return _remainingBuffer.Count;
            }
        }

        public bool IsAllClean => RemainingCount == 0;

        public bool IsCleanupTaskComplete =>
            PCRepairGameManager.Instance != null &&
            PCRepairGameManager.Instance.CriticalRepairsComplete &&
            IsAllClean;

        private void Awake()
        {
            RefreshSceneRefs();
            var bakedTags = FindObjectsByType<VRDisposableItemTag>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bakedTags.Length; i++)
            {
                var tag = bakedTags[i];
                if (tag != null && !tag.isDisposed && !_registeredDisposables.Contains(tag))
                {
                    _registeredDisposables.Add(tag);
                }
            }
        }

        private void Update()
        {
            if (!_allSceneRefsCached && Time.unscaledTime >= _nextSceneRefreshTime)
            {
                RefreshSceneRefs();
            }

            UpdateHighlightRings();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _ringPool.Count; i++)
            {
                if (_ringPool[i] != null)
                {
                    Destroy(_ringPool[i].gameObject);
                }
            }
            _ringPool.Clear();
            _ringTargets.Clear();

            if (_ringMat != null)
            {
                Destroy(_ringMat);
                _ringMat = null;
            }
        }

        /// <summary>
        /// Registers an extra disposable waste object (e.g. a polarity-blown replica capacitor)
        /// and attaches/updates its VRDisposableItemTag.
        /// </summary>
        public void RegisterDisposable(GameObject go, DisposableCategory category, string displayName)
        {
            if (go == null) return;

            VRDisposableItemTag tag = go.GetComponent<VRDisposableItemTag>();
            if (tag == null)
            {
                tag = go.AddComponent<VRDisposableItemTag>();
            }
            tag.category = category;
            tag.displayName = string.IsNullOrEmpty(displayName) ? "Мусор" : displayName;
            tag.isDisposed = false;

            _disposedObjects.Remove(go);
            if (!_registeredDisposables.Contains(tag))
            {
                _registeredDisposables.Add(tag);
            }
        }

        /// <summary>
        /// Marks an object as disposed (e.g. sent through VRReverseTeleportPortal).
        /// </summary>
        public void MarkDisposed(GameObject go)
        {
            if (go == null) return;
            _disposedObjects.Add(go);

            VRDisposableItemTag tag = go.GetComponent<VRDisposableItemTag>();
            if (tag != null)
            {
                tag.isDisposed = true;
            }
        }

        /// <summary>
        /// Strictly validates whether the given object may currently be disposed via the reverse portal.
        /// Blocks unextracted broken capacitors, intact/working or seated fuses, locked beacon flags,
        /// undismantled winches, and Pomogator tools.
        /// </summary>
        public bool IsItemCurrentlyDisposable(GameObject go)
        {
            if (go == null || !go.activeInHierarchy) return false;
            if (_disposedObjects.Contains(go)) return false;

            VRDisposableItemTag tag = go.GetComponent<VRDisposableItemTag>();
            if (tag == null || tag.isDisposed) return false;

            RefreshSceneRefsIfMissing();

            // Never allow disposing Pomogator tools
            if (_pomogator != null)
            {
                _pomogator.GetUnstowedUsedTools(_tmpTools);
                for (int i = 0; i < _tmpTools.Count; i++)
                {
                    if (_tmpTools[i] != null && _tmpTools[i].grabbable != null &&
                        _tmpTools[i].grabbable.gameObject == go)
                    {
                        return false;
                    }
                }
            }

            // Category-specific safety gates
            switch (tag.category)
            {
                case DisposableCategory.OldCapacitor:
                    {
                        if (_capStation != null &&
                            _capStation.BrokenCapGrabbable != null &&
                            _capStation.BrokenCapGrabbable.gameObject == go)
                        {
                            FixableCapacitor cap = PCRepairGameManager.Instance != null
                                ? PCRepairGameManager.Instance.TargetCapacitor
                                : _capStation.Capacitor;
                            if (cap != null &&
                                (cap.State == CapacitorState.Dusty ||
                                 cap.State == CapacitorState.BrokenSoldered ||
                                 cap.State == CapacitorState.BrokenLoose))
                            {
                                return false;
                            }
                        }
                        return true;
                    }
                case DisposableCategory.BlownFuse:
                    {
                        VRFuseItem fuse = go.GetComponent<VRFuseItem>();
                        if (fuse != null)
                        {
                            return fuse.IsBlown && !fuse.IsSeatedInSlot;
                        }
                        return true;
                    }
                case DisposableCategory.BeaconFlag:
                    {
                        VRTeleportBeaconFlag flag = go.GetComponent<VRTeleportBeaconFlag>();
                        if (flag != null)
                        {
                            if (flag.IsLockedByTeleport) return false;
                            if (IsInSnapZone(flag.transform)) return false;

                            PCRepairGameManager mgr = PCRepairGameManager.Instance;
                            if (mgr != null && mgr.IsSealedOrder)
                            {
                                bool winchDone = _ramWinch != null && (_ramWinch.IsCompleted || _ramWinch.IsDismantled);
                                if (!mgr.IsRamSeated && !winchDone) return false;
                            }
                        }
                        return true;
                    }
                case DisposableCategory.CollapsedWinch:
                    {
                        if (_ramWinch != null)
                        {
                            bool isWinchPack = _ramWinch.CollapsedWinchPack != null &&
                                               _ramWinch.CollapsedWinchPack.gameObject == go;
                            bool isWinchRoot = _ramWinch.gameObject == go;
                            if ((isWinchPack || isWinchRoot) && !_ramWinch.IsDismantled)
                            {
                                return false;
                            }
                        }
                        return true;
                    }
                case DisposableCategory.SaboteurBot:
                    {
                        VRSaboteurBot bot = go.GetComponent<VRSaboteurBot>();
                        return bot != null && bot.IsStunned && !bot.IsDisposed;
                    }
                case DisposableCategory.UnusedPsuPart:
                    {
                        if (_psuStabilizer == null || !_psuStabilizer.IsSolved) return false;
                        VRPsuComponentPart part = go.GetComponent<VRPsuComponentPart>();
                        return part != null && part.SeatedSlot == null;
                    }
                default:
                    return false;
            }
        }

        public List<string> GetRemainingItemNames()
        {
            CollectRemaining(_remainingBuffer);
            List<string> names = new List<string>(_remainingBuffer.Count);
            for (int i = 0; i < _remainingBuffer.Count; i++)
            {
                names.Add(_remainingBuffer[i].label);
            }
            return names;
        }

        public string GetChecklistLine()
        {
            CollectRemaining(_remainingBuffer);
            int n = _remainingBuffer.Count;
            if (IsCleanupTaskComplete)
            {
                return "<color=#4cd137>[✓] 7. Убрать лишнее из ПК</color>";
            }

            return n > 0
                ? $"[ ] 7. Убрать лишнее из ПК ({n})"
                : "[ ] 7. Убрать лишнее из ПК";
        }

        /// <summary>
        /// Spawns/reuses glowing pulsing locator rings over each remaining FOD item
        /// for durationSeconds so the player can spot everything cleanly.
        /// </summary>
        public void HighlightRemainingItems(float durationSeconds = DefaultHighlightDuration)
        {
            RefreshSceneRefs();
            CollectRemaining(_remainingBuffer);
            _highlightUntilTime = Time.unscaledTime + Mathf.Max(0.1f, durationSeconds);

            EnsureRingMaterial();
            EnsureRingPoolSize(_remainingBuffer.Count);

            _ringTargets.Clear();
            for (int i = 0; i < _ringPool.Count; i++)
            {
                if (i < _remainingBuffer.Count && _remainingBuffer[i].target != null)
                {
                    _ringTargets.Add(_remainingBuffer[i].target);
                    _ringPool[i].enabled = true;
                }
                else
                {
                    _ringPool[i].enabled = false;
                }
            }

            UpdateHighlightRings();
        }

        private void CollectRemaining(List<RemainingEntry> outList)
        {
            outList.Clear();
            _seenObjects.Clear();
            RefreshSceneRefsIfMissing();

            PCRepairGameManager mgr = PCRepairGameManager.Instance;

            // 1. Extracted Old Capacitor (VRCapacitorRepairStation.BrokenCapGrabbable)
            if (_capStation != null && _capStation.BrokenCapGrabbable != null)
            {
                GameObject oldCapGo = _capStation.BrokenCapGrabbable.gameObject;
                FixableCapacitor targetCap = mgr != null ? mgr.TargetCapacitor : _capStation.Capacitor;
                bool capExtracted = targetCap != null &&
                    targetCap.State != CapacitorState.Dusty &&
                    targetCap.State != CapacitorState.BrokenSoldered &&
                    targetCap.State != CapacitorState.BrokenLoose;

                if (capExtracted && oldCapGo.activeInHierarchy && !IsMarkedDisposed(oldCapGo))
                {
                    AddRemaining(outList, oldCapGo, GetDisplayName(oldCapGo, "старый конденсатор"));
                }
            }

            // 2. Additional registered disposables (e.g., polarity-blown replicas)
            for (int i = _registeredDisposables.Count - 1; i >= 0; i--)
            {
                VRDisposableItemTag tag = _registeredDisposables[i];
                if (tag == null)
                {
                    _registeredDisposables.RemoveAt(i);
                    continue;
                }

                GameObject go = tag.gameObject;
                if (!go.activeInHierarchy || tag.isDisposed || _disposedObjects.Contains(go))
                {
                    continue;
                }

                // Saboteur bots are optional disposal targets and never block the repair cleanup checklist
                if (tag.category == DisposableCategory.SaboteurBot || tag.category == DisposableCategory.UnusedPsuPart)
                {
                    continue;
                }

                // Respect extraction state if this happens to be the station's active broken cap
                if (tag.category == DisposableCategory.OldCapacitor &&
                    _capStation != null &&
                    _capStation.BrokenCapGrabbable != null &&
                    _capStation.BrokenCapGrabbable.gameObject == go)
                {
                    FixableCapacitor targetCap = mgr != null ? mgr.TargetCapacitor : _capStation.Capacitor;
                    if (targetCap != null &&
                        (targetCap.State == CapacitorState.Dusty ||
                         targetCap.State == CapacitorState.BrokenSoldered ||
                         targetCap.State == CapacitorState.BrokenLoose))
                    {
                        continue;
                    }
                }

                AddRemaining(outList, go, string.IsNullOrEmpty(tag.displayName) ? "мусор" : tag.displayName);
            }

            // 3. Extracted Blown Fuses
            if (_fuses != null)
            {
                for (int i = 0; i < _fuses.Length; i++)
                {
                    VRFuseItem fuse = _fuses[i];
                    if (fuse == null) continue;
                    GameObject fuseGo = fuse.gameObject;
                    if (fuse.IsBlown && !fuse.IsSeatedInSlot && fuseGo.activeInHierarchy && !IsMarkedDisposed(fuseGo))
                    {
                        AddRemaining(outList, fuseGo, GetDisplayName(fuseGo, $"сгоревший пред. {fuse.NominalAmps}А"));
                    }
                }
            }

            // 4. Sealed-Order RAM Rigging (only when mgr.IsSealedOrder)
            if (mgr != null && mgr.IsSealedOrder)
            {
                bool ramWorkflowStarted =
                    (_ramWinch != null && (_ramWinch.IsCompleted || _ramWinch.IsDismantled)) ||
                    mgr.IsRamSeated;

                if (ramWorkflowStarted)
                {
                    if (_beaconFlag != null &&
                        _beaconFlag.gameObject.activeInHierarchy &&
                        !IsMarkedDisposed(_beaconFlag.gameObject))
                    {
                        string flagLabel = _beaconFlag.IsLockedByTeleport
                            ? "флаг-маяк (после лебёдки)"
                            : "флаг-маяк";
                        AddRemaining(outList, _beaconFlag.gameObject, flagLabel);
                    }

                    if (_ramWinch != null)
                    {
                        if (!_ramWinch.IsDismantled)
                        {
                            if (_ramWinch.gameObject.activeInHierarchy)
                            {
                                AddRemaining(outList, _ramWinch.gameObject, "лебёдка ОЗУ (сверни)");
                            }
                        }
                        else if (_ramWinch.CollapsedWinchPack != null)
                        {
                            GameObject packGo = _ramWinch.CollapsedWinchPack.gameObject;
                            if (packGo.activeInHierarchy && !IsMarkedDisposed(packGo))
                            {
                                AddRemaining(outList, packGo, "свёрнутая лебёдка");
                            }
                        }
                    }
                }
            }

            // 5. Used Pomogator Tools
            if (_pomogator != null)
            {
                _pomogator.GetUnstowedUsedTools(_tmpTools);
                for (int i = 0; i < _tmpTools.Count; i++)
                {
                    PomogatorToolSlot slot = _tmpTools[i];
                    if (slot == null || slot.grabbable == null) continue;
                    GameObject toolGo = slot.grabbable.gameObject;
                    if (toolGo.activeInHierarchy)
                    {
                        AddRemaining(outList, toolGo, $"{slot.displayName} (в Помогатор)");
                    }
                }
            }

            // 6. Giant Supply Capsule still inside PC
            if (_supplyDropManager != null &&
                _supplyDropManager.IsDelivered &&
                _supplyDropManager.GiantContainer != null &&
                _supplyDropManager.GiantContainer.gameObject.activeInHierarchy)
            {
                string capLabel = (mgr != null && mgr.IsSealedOrder)
                    ? "капсула ЗИП (закрой замки)"
                    : "капсула ЗИП (достань из ПК)";
                AddRemaining(outList, _supplyDropManager.GiantContainer.gameObject, capLabel);
            }

            // 7. Unused PSU Stabilizer Parts (resistors & capacitors left over after puzzle solved)
            if (_psuStabilizer != null && _psuStabilizer.IsSolved && _psuParts != null)
            {
                for (int i = 0; i < _psuParts.Length; i++)
                {
                    VRPsuComponentPart part = _psuParts[i];
                    if (part == null || part.SeatedSlot != null) continue;
                    GameObject partGo = part.gameObject;
                    if (partGo.activeInHierarchy && !IsMarkedDisposed(partGo))
                    {
                        string partLabel = part.Kind == PsuPartKind.Resistor
                            ? "лишний резистор БП"
                            : "лишний конденсатор БП";
                        AddRemaining(outList, partGo, partLabel);
                    }
                }
            }
        }

        private void AddRemaining(List<RemainingEntry> outList, GameObject go, string label)
        {
            if (go == null || !_seenObjects.Add(go)) return;
            outList.Add(new RemainingEntry { target = go, label = label });
        }

        private bool IsMarkedDisposed(GameObject go)
        {
            if (go == null) return true;
            if (_disposedObjects.Contains(go)) return true;
            VRDisposableItemTag tag = go.GetComponent<VRDisposableItemTag>();
            return tag != null && tag.isDisposed;
        }

        private static string GetDisplayName(GameObject go, string fallback)
        {
            VRDisposableItemTag tag = go.GetComponent<VRDisposableItemTag>();
            if (tag != null && !string.IsNullOrEmpty(tag.displayName))
            {
                return tag.displayName;
            }
            return fallback;
        }

        private static bool IsInSnapZone(Transform tr)
        {
            return tr != null && tr.parent != null && tr.parent.GetComponentInParent<SnapZone>() != null;
        }

        private int _sceneRefreshAttempts;

        private void RefreshSceneRefs()
        {
            _nextSceneRefreshTime = Time.unscaledTime + 2.5f;
            _sceneRefreshAttempts++;
            if (_capStation == null) _capStation = FindFirstObjectByType<VRCapacitorRepairStation>(FindObjectsInactive.Include);
            if (_pomogator == null) _pomogator = FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
            if (_beaconFlag == null) _beaconFlag = FindFirstObjectByType<VRTeleportBeaconFlag>(FindObjectsInactive.Include);
            if (_ramWinch == null) _ramWinch = FindFirstObjectByType<VRRamWinch>(FindObjectsInactive.Include);
            if (_supplyDropManager == null) _supplyDropManager = FindFirstObjectByType<VRSupplyDropManager>(FindObjectsInactive.Include);
            if (_psuStabilizer == null) _psuStabilizer = FindFirstObjectByType<VRPsuStabilizerPuzzle>(FindObjectsInactive.Include);
            if (_fuses == null || _fuses.Length == 0)
            {
                _fuses = FindObjectsByType<VRFuseItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            if (_psuParts == null || _psuParts.Length == 0)
            {
                _psuParts = FindObjectsByType<VRPsuComponentPart>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            _allSceneRefsCached = _sceneRefreshAttempts >= 2 || (_capStation != null && _pomogator != null && _beaconFlag != null
                && _ramWinch != null && _supplyDropManager != null && _psuStabilizer != null
                && _fuses != null && _fuses.Length > 0 && _psuParts != null && _psuParts.Length > 0);
        }

        private void RefreshSceneRefsIfMissing()
        {
            if (_capStation == null) _capStation = FindFirstObjectByType<VRCapacitorRepairStation>(FindObjectsInactive.Include);
            if (_pomogator == null) _pomogator = FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
            if (_beaconFlag == null) _beaconFlag = FindFirstObjectByType<VRTeleportBeaconFlag>(FindObjectsInactive.Include);
            if (_ramWinch == null) _ramWinch = FindFirstObjectByType<VRRamWinch>(FindObjectsInactive.Include);
            if (_supplyDropManager == null) _supplyDropManager = FindFirstObjectByType<VRSupplyDropManager>(FindObjectsInactive.Include);
            if (_psuStabilizer == null) _psuStabilizer = FindFirstObjectByType<VRPsuStabilizerPuzzle>(FindObjectsInactive.Include);
        }

        private void UpdateHighlightRings()
        {
            if (_ringPool.Count == 0) return;

            bool active = Time.unscaledTime < _highlightUntilTime;
            if (!active)
            {
                for (int i = 0; i < _ringPool.Count; i++)
                {
                    if (_ringPool[i] != null && _ringPool[i].enabled)
                    {
                        _ringPool[i].enabled = false;
                    }
                }
                return;
            }

            float pulse = 1.0f + 0.22f * Mathf.Sin(Time.time * 6.0f);
            float baseRadius = 0.24f * pulse;
            float bobY = 0.14f + 0.06f * Mathf.Sin(Time.time * 3.5f);

            for (int i = 0; i < _ringPool.Count; i++)
            {
                LineRenderer lr = _ringPool[i];
                if (lr == null) continue;

                if (i >= _ringTargets.Count)
                {
                    lr.enabled = false;
                    continue;
                }

                GameObject target = _ringTargets[i];
                if (target == null || !target.activeInHierarchy || IsMarkedDisposed(target))
                {
                    lr.enabled = false;
                    continue;
                }

                lr.enabled = true;
                Vector3 center = target.transform.position + Vector3.up * bobY;
                for (int s = 0; s < RingSegments; s++)
                {
                    float ang = (s / (float)RingSegments) * Mathf.PI * 2f;
                    lr.SetPosition(s, center + new Vector3(Mathf.Cos(ang) * baseRadius, 0f, Mathf.Sin(ang) * baseRadius));
                }
            }
        }

        private void EnsureRingPoolSize(int required)
        {
            while (_ringPool.Count < required)
            {
                GameObject go = new GameObject($"CleanupHighlightRing_{_ringPool.Count}");
                go.transform.SetParent(transform, false);

                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = true;
                lr.positionCount = RingSegments;
                lr.startWidth = 0.025f;
                lr.endWidth = 0.025f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                if (_ringMat != null)
                {
                    lr.sharedMaterial = _ringMat;
                }
                lr.enabled = false;
                _ringPool.Add(lr);
            }
        }

        private void EnsureRingMaterial()
        {
            if (_ringMat != null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            if (shader == null) return;

            _ringMat = new Material(shader);
            Color col = new Color(1.0f, 0.80f, 0.16f, 0.95f);
            _ringMat.color = col;
            if (_ringMat.HasProperty("_BaseColor")) _ringMat.SetColor("_BaseColor", col);
            if (_ringMat.HasProperty("_EmissionColor"))
            {
                _ringMat.EnableKeyword("_EMISSION");
                _ringMat.SetColor("_EmissionColor", col * 1.8f);
            }
        }
    }
}
