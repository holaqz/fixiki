using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Reusable VR SnapZone repair task (used for GPU 8-pin power cable and RAM module seating).
    /// </summary>
    public class VRSnapRepairTask : MonoBehaviour
    {
        [Header("Task Config")]
        [SerializeField] private string taskTitle = "Деталь";
        [SerializeField] private SnapZone snapZone;
        [SerializeField] private Grabbable targetPart;
        [SerializeField] private GameObject ghostHologram;
        [SerializeField] private bool requiresPowerOff = false;
        [SerializeField] private bool shockOnGrabWhileLive = false;
        [SerializeField] private GameObject[] activateOnComplete;

        [Header("Expansion Prerequisites & Sync")]
        [SerializeField] private VRDustGroupTask prerequisiteDustTask;
        [SerializeField] private VRMacroRamSlot linkedMacroSlot;
        [SerializeField] private bool hideTargetPartUntilMacroSync = false;

        public bool IsCompleted { get; private set; }
        public bool CanBeSabotaged => IsCompleted && !_externalWinchMode && !hideTargetPartUntilMacroSync && linkedMacroSlot == null && targetPart != null && snapZone != null && gameObject.activeInHierarchy;
        public string TaskTitle => taskTitle;
        public SnapZone SnapZone => snapZone;
        public Grabbable TargetPart => targetPart;
        public bool IsPrerequisiteMet => prerequisiteDustTask == null || prerequisiteDustTask.IsCompleted;

        private PCRepairGameManager _mgr;
        private bool _externalWinchMode;
        private bool _wasReadyToSnap;
        private float _sabotageResnapBlockUntil = -10f;
        private Renderer _ghostRenderer;
        private Color _baseGhostEmission;
        private bool _hasGhostEmission;

        private bool IsPowerSafe => !requiresPowerOff || _mgr == null || _mgr.IsPowerCut;
        private bool CanAcceptPart => IsPowerSafe && IsPrerequisiteMet;

        private void OnEnable()
        {
            if (snapZone != null)
            {
                snapZone.OnSnapEvent.AddListener(HandleSnapped);
            }
            BindGameManager();
        }

        private void BindGameManager()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= RefreshPowerAndGhostState;
                _mgr.OnStateChanged += RefreshPowerAndGhostState;
            }
        }

        private void OnDisable()
        {
            if (snapZone != null)
            {
                snapZone.OnSnapEvent.RemoveListener(HandleSnapped);
            }
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= RefreshPowerAndGhostState;
            }
        }

        private void Start()
        {
            BindGameManager();

            if (ghostHologram != null)
            {
                _ghostRenderer = ghostHologram.GetComponent<Renderer>();
                if (_ghostRenderer != null && _ghostRenderer.material != null && _ghostRenderer.material.HasProperty("_EmissionColor"))
                {
                    _baseGhostEmission = _ghostRenderer.material.GetColor("_EmissionColor");
                    _hasGhostEmission = true;
                }
            }

            SetActivatedObjects(IsCompleted);
            RefreshPowerAndGhostState();
        }

        private void Update()
        {
            if (IsCompleted) return;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (snapZone != null && !_externalWinchMode && !hideTargetPartUntilMacroSync)
            {
                bool blockActive = Time.unscaledTime < _sabotageResnapBlockUntil;
                bool shouldEnable = !blockActive && CanAcceptPart;
                if (snapZone.enabled != shouldEnable)
                {
                    snapZone.enabled = shouldEnable;
                }
            }

            if (!IsPowerSafe && _mgr != null)
            {
                if (targetPart != null && targetPart.BeingHeld
                    && (shockOnGrabWhileLive || PCRepairGameManager.IsGrabbableInSnapZone(snapZone, targetPart)))
                {
                    Vector3 shockPos = snapZone != null ? snapZone.transform.position : targetPart.transform.position;
                    _mgr.BlockIfLivePower(targetPart, shockPos);
                }
                return;
            }

            bool readyToSnap = targetPart != null && targetPart.BeingHeld && snapZone != null && snapZone.ClosestGrabbable == targetPart;
            if (readyToSnap != _wasReadyToSnap)
            {
                _wasReadyToSnap = readyToSnap;
                if (_ghostRenderer != null && _ghostRenderer.material != null && _hasGhostEmission)
                {
                    _ghostRenderer.material.SetColor(
                        "_EmissionColor",
                        readyToSnap ? (_baseGhostEmission * 2.4f + new Color(0.15f, 0.35f, 0.1f)) : _baseGhostEmission);
                }

                if (readyToSnap)
                {
                    VRHaptics.Pulse(VRHaptics.GetHoldingHand(targetPart), 0.35f, 0.25f, 0.05f);
                }
            }
        }

        public void Configure(string title, SnapZone zone, Grabbable part, GameObject ghost, bool powerOffRequired, bool shockOnGrab = false)
        {
            taskTitle = title;
            snapZone = zone;
            targetPart = part;
            ghostHologram = ghost;
            requiresPowerOff = powerOffRequired;
            shockOnGrabWhileLive = shockOnGrab;
        }

        public void SetActivateOnComplete(params GameObject[] objects)
        {
            activateOnComplete = objects;
            SetActivatedObjects(IsCompleted);
        }

        private void SetActivatedObjects(bool active)
        {
            if (activateOnComplete == null) return;
            for (int i = 0; i < activateOnComplete.Length; i++)
            {
                if (activateOnComplete[i] != null)
                {
                    activateOnComplete[i].SetActive(active);
                }
            }
        }

        /// <summary>
        /// Completes the snap task cleanly (usable by automated verification).
        /// </summary>
        public void ConfigureExpansionPrerequisites(VRDustGroupTask dustPrerequisite, VRMacroRamSlot macroSlot)
        {
            prerequisiteDustTask = dustPrerequisite;
            linkedMacroSlot = macroSlot;
        }

        public void SetHideTargetPartUntilMacroSync(bool hide)
        {
            hideTargetPartUntilMacroSync = hide;
            SetActivatedObjects(IsCompleted);
            RefreshPowerAndGhostState();
        }

        public void SetExternalWinchMode(bool enabled)
        {
            _externalWinchMode = enabled;
            if (!enabled)
            {
                hideTargetPartUntilMacroSync = true;
            }
            SetActivatedObjects(IsCompleted);
            RefreshPowerAndGhostState();
        }

        public void CompleteFromWinch()
        {
            if (IsCompleted) return;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            SyncFromMacroSlot();
            SetActivatedObjects(true);
            linkedMacroSlot?.SyncFromSmallSlot();
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.85f, 0.65f, 0.14f);
            _mgr?.NotifyRepairProgress($"{taskTitle}: установлена лебёдкой!");
        }

        public void SyncFromMacroSlot()
        {
            if (IsCompleted) return;
            IsCompleted = true;

            if (targetPart != null && !targetPart.gameObject.activeSelf)
            {
                targetPart.gameObject.SetActive(true);
            }

            if (snapZone != null && targetPart != null && snapZone.HeldItem == null)
            {
                snapZone.enabled = true;
                targetPart.transform.position = snapZone.transform.position;
                targetPart.transform.rotation = snapZone.transform.rotation;
                snapZone.GrabGrabbable(targetPart);
            }

            if (snapZone != null)
            {
                snapZone.CanRemoveItem = false;
                snapZone.enabled = false;
            }

            if (ghostHologram != null)
            {
                ghostHologram.SetActive(false);
            }

            if (targetPart != null)
            {
                targetPart.enabled = false;
                var rb = targetPart.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                }
            }

            SetActivatedObjects(true);
        }

        public bool SabotageUnplug(out Grabbable ejectedPart)
        {
            ejectedPart = null;
            if (!CanBeSabotaged) return false;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            ejectedPart = targetPart;
            IsCompleted = false;
            _wasReadyToSnap = false;
            _sabotageResnapBlockUntil = Time.unscaledTime + 2.5f;

            if (snapZone != null)
            {
                snapZone.CanRemoveItem = true;
                snapZone.ReleaseAll();
                snapZone.enabled = false;
            }

            SetActivatedObjects(false);

            ejectedPart.transform.SetParent(null, true);
            ejectedPart.UpdateOriginalParent(null);
            if (snapZone != null)
            {
                ejectedPart.transform.position = snapZone.transform.position + snapZone.transform.forward * 0.35f + Vector3.up * 0.08f;
            }
            ejectedPart.gameObject.SetActive(true);
            ejectedPart.enabled = true;
            ejectedPart.CanBeSnappedToSnapZone = true;
            ejectedPart.ForceDisableKinematicOnDrop = true;

            var rb = ejectedPart.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.constraints = RigidbodyConstraints.None;
                rb.isKinematic = false;
                rb.useGravity = true;
            }

            if (ghostHologram != null) ghostHologram.SetActive(true);
            RefreshPowerAndGhostState();
            _mgr?.NotifyRepairProgress($"Саботажник выдернул разъём: {taskTitle}!", true);
            return true;
        }

        public bool ForceSnapForTest()
        {
            if (IsCompleted) return true;
            if (snapZone == null || targetPart == null) return false;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (!IsPowerSafe && _mgr != null)
            {
                _mgr.BlockIfLivePower(targetPart, snapZone.transform.position);
                return false;
            }

            if (!IsPrerequisiteMet)
            {
                _mgr?.NotifyRepairProgress($"{taskTitle}: очистите пыль под защёлкой!", true);
                return false;
            }

            snapZone.enabled = true;
            snapZone.GrabGrabbable(targetPart);
            return IsCompleted;
        }

        private void RefreshPowerAndGhostState()
        {
            if (_externalWinchMode && !IsCompleted)
            {
                if (snapZone != null)
                {
                    snapZone.enabled = false;
                }
                if (ghostHologram != null)
                {
                    ghostHologram.SetActive(IsPrerequisiteMet && IsPowerSafe);
                }
                _wasReadyToSnap = false;
                return;
            }

            bool hiddenForMacro = hideTargetPartUntilMacroSync && !IsCompleted;
            if (targetPart != null && hideTargetPartUntilMacroSync)
            {
                targetPart.gameObject.SetActive(IsCompleted);
            }

            bool canAccept = !hiddenForMacro && CanAcceptPart;

            if (snapZone != null)
            {
                snapZone.enabled = !IsCompleted && canAccept && Time.unscaledTime >= _sabotageResnapBlockUntil;
            }

            if (ghostHologram != null)
            {
                ghostHologram.SetActive(!IsCompleted && canAccept);
            }

            if (!canAccept)
            {
                _wasReadyToSnap = false;
            }
        }

        private void HandleSnapped(Grabbable snapped)
        {
            if (IsCompleted) return;
            if (Time.unscaledTime < _sabotageResnapBlockUntil)
            {
                if (snapZone != null) snapZone.ReleaseAll();
                return;
            }
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (!IsPowerSafe && _mgr != null)
            {
                if (snapZone != null)
                {
                    snapZone.ReleaseAll();
                }
                _mgr.BlockIfLivePower(snapped, snapZone != null ? snapZone.transform.position : transform.position);
                return;
            }

            if (!IsPrerequisiteMet)
            {
                if (snapZone != null)
                {
                    snapZone.ReleaseAll();
                }
                _mgr?.NotifyRepairProgress($"{taskTitle}: очистите пыль под защёлкой!", true);
                return;
            }

            IsCompleted = true;
            var hand = VRHaptics.GetHoldingHand(snapped);

            if (snapZone != null)
            {
                snapZone.CanRemoveItem = false;
            }

            if (ghostHologram != null)
            {
                ghostHologram.SetActive(false);
            }

            if (snapped != null)
            {
                snapped.enabled = false;
                var rb = snapped.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                }
            }

            SetActivatedObjects(true);
            linkedMacroSlot?.SyncFromSmallSlot();
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.Pulse(hand, 0.85f, 0.65f, 0.14f);
            _mgr?.NotifyRepairProgress($"{taskTitle}: подключено!");
        }
    }
}
