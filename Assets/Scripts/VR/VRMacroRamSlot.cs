using System.Collections;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Macro 1:1 RAM slot on the workshop desktop PC. Rejects insertion while live or while the
    /// Fixik-scale RAM latch micro-dust hasn't been cleaned, and stays synchronized with the giant PC RAM task.
    /// </summary>
    public class VRMacroRamSlot : MonoBehaviour
    {
        [Header("Macro RAM Config")]
        [SerializeField] private SnapZone macroSnapZone;
        [SerializeField] private Grabbable macroRamStick;
        [SerializeField] private GameObject macroGhostHologram;
        [SerializeField] private Renderer statusLampRenderer;

        [Header("Linked Giant PC State")]
        [SerializeField] private VRSnapRepairTask smallRamSeatTask;
        [SerializeField] private VRDustGroupTask ramLatchDustTask;

        private PCRepairGameManager _mgr;
        private GrabbablesInTrigger _snapTrigger;
        private bool _visualsInitialized;
        private bool _lastVisualCompleted;
        private bool _lastVisualAccept;
        private bool _isCompleted;
        private bool _isSealedBlocked;
        private bool _wasBlockedClose;
        private float _lastHintTime = -10f;

        public bool IsCompleted => _isCompleted || (smallRamSeatTask != null && smallRamSeatTask.IsCompleted);
        public bool IsSealedBlocked => _isSealedBlocked;
        public Grabbable MacroRamStick => macroRamStick;
        private bool IsPowerSafe => _mgr == null || _mgr.IsPowerCut;
        private bool IsLatchClean => ramLatchDustTask == null || ramLatchDustTask.IsCompleted;
        private bool CanAcceptNow => !IsCompleted && !_isSealedBlocked && IsPowerSafe && IsLatchClean;

        private void Awake()
        {
            if (macroSnapZone == null)
            {
                macroSnapZone = GetComponentInChildren<SnapZone>();
            }
            if (macroSnapZone != null)
            {
                _snapTrigger = macroSnapZone.GetComponent<GrabbablesInTrigger>();
            }
        }

        private void OnEnable()
        {
            if (macroSnapZone != null && macroSnapZone.OnSnapEvent != null)
            {
                macroSnapZone.OnSnapEvent.AddListener(HandleMacroSnapped);
            }
        }

        private void Start()
        {
            _mgr = PCRepairGameManager.Instance;
            RefreshVisualState();
        }

        private void OnDisable()
        {
            if (macroSnapZone != null && macroSnapZone.OnSnapEvent != null)
            {
                macroSnapZone.OnSnapEvent.RemoveListener(HandleMacroSnapped);
            }
        }

        private void Update()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            RefreshVisualState();
            CheckBlockedApproach();
        }

        public void Configure(
            SnapZone zone,
            Grabbable stick,
            GameObject ghost,
            Renderer lamp,
            VRSnapRepairTask smallTask,
            VRDustGroupTask latchDust)
        {
            if (macroSnapZone != null && macroSnapZone != zone && macroSnapZone.OnSnapEvent != null)
            {
                macroSnapZone.OnSnapEvent.RemoveListener(HandleMacroSnapped);
            }

            macroSnapZone = zone;
            _snapTrigger = macroSnapZone != null ? macroSnapZone.GetComponent<GrabbablesInTrigger>() : null;
            macroRamStick = stick;
            macroGhostHologram = ghost;
            statusLampRenderer = lamp;
            smallRamSeatTask = smallTask;
            ramLatchDustTask = latchDust;

            if (Application.isPlaying && isActiveAndEnabled && macroSnapZone != null && macroSnapZone.OnSnapEvent != null)
            {
                macroSnapZone.OnSnapEvent.RemoveListener(HandleMacroSnapped);
                macroSnapZone.OnSnapEvent.AddListener(HandleMacroSnapped);
            }

            RefreshVisualState();
        }

        public void SetSealedBlocked(bool blocked)
        {
            _isSealedBlocked = blocked;
            RefreshVisualState();
        }

        public void SyncFromSmallSlot()
        {
            if (_isCompleted) return;
            _isCompleted = true;

            if (!_isSealedBlocked && macroSnapZone != null && macroRamStick != null && macroSnapZone.HeldItem == null)
            {
                macroRamStick.gameObject.SetActive(true);
                macroSnapZone.enabled = true;
                macroSnapZone.GrabGrabbable(macroRamStick);
            }

            LockMacroStick();
            RefreshVisualState();
        }

        public bool ForceSnapForTest()
        {
            if (IsCompleted) return true;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (_isSealedBlocked)
            {
                _mgr?.NotifyRepairProgress("Корпус на гарантии (пломбы)! Брось ОЗУ в урну-телепорт", true);
                return false;
            }

            if (!IsPowerSafe && _mgr != null && macroSnapZone != null)
            {
                _mgr.BlockIfLivePower(macroRamStick, macroSnapZone.transform.position);
                return false;
            }

            if (!IsLatchClean)
            {
                _mgr?.NotifyRepairProgress("ОЗУ не фиксируется: пыль под защёлкой слота!", true);
                return false;
            }

            if (macroSnapZone != null && macroRamStick != null)
            {
                macroSnapZone.enabled = true;
                macroSnapZone.GrabGrabbable(macroRamStick);
            }
            else
            {
                HandleMacroSnapped(macroRamStick);
            }

            return IsCompleted;
        }

        private void HandleMacroSnapped(Grabbable snapped)
        {
            if (_isCompleted) return;
            if (macroRamStick != null && snapped != macroRamStick) return;

            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (_isSealedBlocked)
            {
                macroSnapZone?.ReleaseAll();
                NotifySealedBlocked();
                return;
            }

            if (!IsPowerSafe && _mgr != null && macroSnapZone != null)
            {
                macroSnapZone.ReleaseAll();
                _mgr.BlockIfLivePower(snapped, macroSnapZone.transform.position);
                return;
            }

            if (!IsLatchClean)
            {
                macroSnapZone?.ReleaseAll();
                NotifyLatchBlocked();
                return;
            }

            _isCompleted = true;
            LockMacroStick();
            smallRamSeatTask?.SyncFromMacroSlot();
            VRHaptics.PulseBoth(0.55f, 0.55f, 0.08f);
            _mgr?.NotifyRepairProgress("ОЗУ установлена в системный блок!", false);
            RefreshVisualState();
        }

        private void CheckBlockedApproach()
        {
            if (IsCompleted || macroSnapZone == null || macroRamStick == null)
            {
                _wasBlockedClose = false;
                return;
            }

            bool nearSlot = _snapTrigger != null && _snapTrigger.NearbyGrabbables != null && _snapTrigger.NearbyGrabbables.ContainsValue(macroRamStick);
            if (!nearSlot)
            {
                _wasBlockedClose = false;
                return;
            }

            if (_isSealedBlocked)
            {
                if (!_wasBlockedClose)
                {
                    _wasBlockedClose = true;
                    NotifySealedBlocked();
                }
                return;
            }

            if (!IsPowerSafe && _mgr != null)
            {
                if (!_wasBlockedClose)
                {
                    _wasBlockedClose = true;
                    _mgr.BlockIfLivePower(macroRamStick, macroSnapZone.transform.position);
                }
                return;
            }

            if (!IsLatchClean && !_wasBlockedClose)
            {
                _wasBlockedClose = true;
                NotifyLatchBlocked();
            }
        }

        private void NotifySealedBlocked()
        {
            if (Time.unscaledTime - _lastHintTime < 1.5f) return;
            _lastHintTime = Time.unscaledTime;
            VRHaptics.PulseBoth(0.45f, 0.25f, 0.1f);
            _mgr?.NotifyRepairProgress("Корпус на гарантии (пломбы)! Брось ОЗУ в урну-телепорт.", true);
        }

        private void NotifyLatchBlocked()
        {
            if (Time.unscaledTime - _lastHintTime < 1.5f) return;
            _lastHintTime = Time.unscaledTime;
            VRHaptics.PulseBoth(0.45f, 0.25f, 0.1f);
            _mgr?.NotifyRepairProgress("Слот ОЗУ заедает: внутри под защёлкой скопилась пыль.", true);
        }

        private void LockMacroStick()
        {
            if (macroSnapZone != null)
            {
                macroSnapZone.CanRemoveItem = false;
                macroSnapZone.enabled = false;
            }

            if (macroRamStick != null)
            {
                macroRamStick.CanBeSnappedToSnapZone = false;
                macroRamStick.enabled = false;
                var rb = macroRamStick.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                }
            }
        }

        private void RefreshVisualState()
        {
            bool completed = IsCompleted;
            bool accept = CanAcceptNow;
            if (_visualsInitialized && _lastVisualCompleted == completed && _lastVisualAccept == accept)
            {
                return;
            }
            _visualsInitialized = true;
            _lastVisualCompleted = completed;
            _lastVisualAccept = accept;

            if (macroSnapZone != null)
            {
                macroSnapZone.enabled = accept;
            }

            if (macroGhostHologram != null)
            {
                macroGhostHologram.SetActive(accept);
            }

            Material lampMat = statusLampRenderer != null
                ? (Application.isPlaying ? statusLampRenderer.material : statusLampRenderer.sharedMaterial)
                : null;
            if (lampMat != null)
            {
                Color c;
                if (completed)
                {
                    c = new Color(0.15f, 0.95f, 0.45f);
                }
                else if (accept)
                {
                    c = new Color(0.25f, 0.78f, 1.0f);
                }
                else
                {
                    c = new Color(0.95f, 0.55f, 0.12f);
                }

                lampMat.color = c;
                lampMat.EnableKeyword("_EMISSION");
                lampMat.SetColor("_EmissionColor", c * 1.4f);
            }
        }
    }
}
