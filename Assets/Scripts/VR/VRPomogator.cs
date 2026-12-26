using System;
using System.Collections;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    [Serializable]
    public class PomogatorToolSlot
    {
        public string displayName = "Инструмент";
        public Grabbable grabbable;
        public bool unlockedAtStart;
        public bool isUnlocked;
        public Renderer buttonRenderer;
        public Text buttonLabel;
    }

    /// <summary>
    /// Lightweight flying Pomogator companion drone inside the PC case.
    /// Progressive tool unlock: starts with Vacuum & Flashlight; other tools unlock automatically
    /// the first time the player picks them up. Summoning launches the EXACT single canonical instance
    /// along a parabolic arc without ever creating duplicates.
    /// </summary>
    public class VRPomogator : MonoBehaviour
    {
        [Header("Drone References")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private GameObject radialMenuRoot;
        [SerializeField] private Transform launchPoint;
        [SerializeField] private Renderer antennaTipRenderer;
        [SerializeField] private Text screenFaceText;
        [SerializeField] private ParticleSystem fxParticles;

        [Header("Tool Slots (Strict Single Instance)")]
        [SerializeField] private PomogatorToolSlot[] toolSlots = new PomogatorToolSlot[0];

        [Header("Materials")]
        [SerializeField] private Color unlockedBtnColor = new Color(0.16f, 0.78f, 0.98f);
        [SerializeField] private Color hoveredBtnColor = new Color(1.00f, 0.85f, 0.20f);
        [SerializeField] private Color lockedBtnColor = new Color(0.20f, 0.24f, 0.30f);
        [SerializeField] private Color flashSuccessColor = new Color(0.22f, 0.98f, 0.45f);
        [SerializeField] private Color flashErrorColor = new Color(0.98f, 0.24f, 0.18f);

        [Header("Follow & Summon Tuning")]
        [SerializeField] private Vector3 idleShoulderOffset = new Vector3(-0.42f, 0.10f, -0.68f);
        [SerializeField] private Vector3 diagnosticPresentOffset = new Vector3(-0.22f, 0.04f, 0.56f);
        [SerializeField] private Vector3 openMenuOffset = new Vector3(-0.04f, -0.02f, 0.52f);
        [SerializeField] private float followSpeed = 5.5f;
        [SerializeField] private float presentFollowSpeed = 11.0f;
        [SerializeField] private float arcDuration = 0.35f;
        [SerializeField] private float hoverDuration = 3.5f;
        [SerializeField] private float stowRadius = 0.48f;
        [SerializeField] private float pcInteractDistance = 2.6f;
        [SerializeField] private float menuOpenGraceSeconds = 0.35f;
        [SerializeField] private float hoveredScaleMultiplier = 1.24f;

        private bool _isMenuOpen;
        private bool[] _wasHeld;
        private bool[] _usedByPlayer;
        private float[] _blockStowUntil;
        private bool _prevLeftGripHigh;
        private bool _prevRightGripHigh;
        private Coroutine _activeLaunchRoutine;
        private Coroutine _screenFlashRoutine;
        private Grabbable _currentlyLaunchedTool;
        private Rigidbody _currentlyLaunchedRb;
        private readonly System.Collections.Generic.List<Grabbable> _pendingGravityRestore = new System.Collections.Generic.List<Grabbable>();
        private bool _visibleForScale = true;
        private float _lastToggleTime = -10f;
        private float _menuOpenedTime = -10f;
        private int _vrHoveredSlot = -1;
        private ControllerHand _vrHoverHand = ControllerHand.None;
        private Grabber _vrHoverGrabber;
        private Grabber _leftGrabber;
        private Grabber _rightGrabber;
        private bool _grabbersSearched;
        private Transform[] _previewPivots;
        private GameObject[] _previewRoots;
        private int _pcHoveredSlot = -1;
        private int _activeHoveredSlot = -1;
        private Color _baseAntennaColor = new Color(0.25f, 0.92f, 1.0f);
        private Camera _cachedCam;
        private readonly RaycastHit[] _pcRayHits = new RaycastHit[16];
        private readonly RaycastHit[] _wallRayHits = new RaycastHit[12];
        private float _presentFrontUntilTime = -10f;
        private float _toolHoldForwardZ = 0.16f;
        private bool _screenFaceConfigured;

        public bool IsMenuOpen => _isMenuOpen;
        public bool IsPresentingDiagnostic => Time.unscaledTime < _presentFrontUntilTime;
        public float FaceMenuDistance => openMenuOffset.z;
        public int SlotCount => toolSlots != null ? toolSlots.Length : 0;
        public int HoveredSlot => _activeHoveredSlot;
        public int UnlockedCount
        {
            get
            {
                if (toolSlots == null) return 0;
                int count = 0;
                for (int i = 0; i < toolSlots.Length; i++)
                {
                    if (toolSlots[i] != null && toolSlots[i].isUnlocked) count++;
                }
                return count;
            }
        }

        private void Awake()
        {
            InitializeSlots();
            ApplyVrErgonomics();
            ConfigureScreenFaceFit();
        }

        private void Start()
        {
            if (radialMenuRoot != null) radialMenuRoot.SetActive(false);
            if (VRGameSession.HasInstance)
            {
                SetFaceDistance(VRGameSession.Instance.PomogatorDistance);
            }
            StowAllToolsSilentlyOnStart();
            BuildRadialToolPreviews();
            RefreshAllSlotVisuals();
            SetScreenState("^_^", _baseAntennaColor);
        }

        private void OnDestroy()
        {
            DestroyRadialToolPreviews();
        }

        private void Update()
        {
            UpdatePendingGravityRestores();
            UpdateScaleVisibility();
            if (!_visibleForScale) return;

            UpdateDiscoveryAndStow();
            UpdateDroneFollow();
            HandleControls();
        }

        private void OnDisable()
        {
            if (_activeLaunchRoutine != null)
            {
                StopCoroutine(_activeLaunchRoutine);
                _activeLaunchRoutine = null;
            }
            if (_screenFlashRoutine != null)
            {
                StopCoroutine(_screenFlashRoutine);
                _screenFlashRoutine = null;
            }
            if (_currentlyLaunchedRb != null && (_currentlyLaunchedTool == null || !_currentlyLaunchedTool.BeingHeld))
            {
                _currentlyLaunchedRb.isKinematic = false;
                _currentlyLaunchedRb.useGravity = true;
            }
            _currentlyLaunchedTool = null;
            _currentlyLaunchedRb = null;
            _presentFrontUntilTime = -10f;
        }

        public void Configure(
            Transform visRoot,
            GameObject menuRoot,
            Transform muzzle,
            Renderer antennaRend,
            Text faceText,
            ParticleSystem fx,
            PomogatorToolSlot[] slots)
        {
            visualRoot = visRoot;
            radialMenuRoot = menuRoot;
            launchPoint = muzzle;
            antennaTipRenderer = antennaRend;
            screenFaceText = faceText;
            fxParticles = fx;
            toolSlots = slots;

            InitializeSlots();
            _screenFaceConfigured = false;
            ConfigureScreenFaceFit();
            RefreshAllSlotVisuals();
            SetScreenState("^_^", _baseAntennaColor);
        }

        public bool IsToolUnlocked(int index)
        {
            if (toolSlots == null || index < 0 || index >= toolSlots.Length) return false;
            return toolSlots[index].isUnlocked;
        }

        public void ForceUnlockForTest(int index)
        {
            if (toolSlots == null || index < 0 || index >= toolSlots.Length) return;
            if (!toolSlots[index].isUnlocked)
            {
                toolSlots[index].isUnlocked = true;
                RefreshSlotVisual(index);
            }
        }

        public void ToggleMenu()
        {
            if (!_visibleForScale) return;
            if (Time.unscaledTime - _lastToggleTime < 0.22f) return;
            _lastToggleTime = Time.unscaledTime;

            _isMenuOpen = !_isMenuOpen;
            if (_isMenuOpen)
            {
                _menuOpenedTime = Time.unscaledTime;
                if (_previewPivots == null || _previewPivots.Length != SlotCount)
                {
                    BuildRadialToolPreviews();
                }
            }
            else
            {
                ClearAllHover();
            }

            if (radialMenuRoot != null) radialMenuRoot.SetActive(_isMenuOpen);
            RefreshAllSlotVisuals();
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.28f, 0.22f, 0.04f);
        }

        public void SetVrHoveredSlot(int index, ControllerHand hand)
        {
            if (!_isMenuOpen || index < 0 || index >= SlotCount) return;
            _vrHoveredSlot = index;
            _vrHoverHand = hand;
            ApplyActiveHover(_vrHoveredSlot);
        }

        public void ClearVrHoveredSlot(int index)
        {
            if (_vrHoveredSlot != index) return;
            _vrHoveredSlot = -1;
            _vrHoverHand = ControllerHand.None;
            ApplyActiveHover(_pcHoveredSlot);
        }

        public bool ConfirmHoveredForTest()
        {
            if (!_isMenuOpen || _activeHoveredSlot < 0) return false;
            return SummonTool(_activeHoveredSlot);
        }

        private void ClearAllHover()
        {
            _vrHoveredSlot = -1;
            _vrHoverHand = ControllerHand.None;
            _vrHoverGrabber = null;
            _pcHoveredSlot = -1;
            _activeHoveredSlot = -1;
            ResetAllButtonScales();
            if (_screenFlashRoutine == null)
            {
                SetScreenState("^_^", _baseAntennaColor);
            }
        }

        private void ApplyActiveHover(int newHover)
        {
            if (newHover == _activeHoveredSlot) return;
            _activeHoveredSlot = newHover;
            RefreshAllSlotVisuals();

            if (_activeHoveredSlot >= 0)
            {
                bool unlocked = toolSlots[_activeHoveredSlot] != null && toolSlots[_activeHoveredSlot].isUnlocked;
                if (_vrHoverHand != ControllerHand.None)
                {
                    VRHaptics.Pulse(_vrHoverHand, 0.22f, 0.16f, 0.03f);
                }
                else
                {
                    VRHaptics.PulseBoth(0.18f, 0.14f, 0.025f);
                }

                if (_screenFlashRoutine == null)
                {
                    SetScreenState(unlocked ? "^_^" : "LOCK", unlocked ? hoveredBtnColor : flashErrorColor);
                }
            }
            else if (_screenFlashRoutine == null)
            {
                SetScreenState("^_^", _baseAntennaColor);
            }
        }

        public bool SummonTool(int index)
        {
            if (toolSlots == null || index < 0 || index >= toolSlots.Length) return false;
            PomogatorToolSlot slot = toolSlots[index];
            if (slot == null || slot.grabbable == null) return false;

            if (!slot.isUnlocked)
            {
                ProceduralAudio.Instance.PlayErrorBuzz();
                VRHaptics.PulseBoth(0.45f, 0.35f, 0.08f);
                FlashScreen("LOCK", flashErrorColor, 0.8f);
                PCRepairGameManager.Instance?.NotifyRepairProgress($"Сначала найди: {slot.displayName}", true);
                return false;
            }

            // Quick-stow: selecting an already-held tool in the radial menu stows it cleanly
            if (slot.grabbable.gameObject.activeInHierarchy && slot.grabbable.BeingHeld)
            {
                slot.grabbable.DropItem(false, true);
                var fl = slot.grabbable.GetComponent<VRFlashlightTool>();
                if (fl != null) fl.ForceDetachFromShoulder();
                EmitFx(slot.grabbable.transform.position, unlockedBtnColor);
                slot.grabbable.gameObject.SetActive(false);
                if (_wasHeld != null && index < _wasHeld.Length) _wasHeld[index] = false;
                ProceduralAudio.Instance.PlayClick();
                FlashScreen("OK", unlockedBtnColor, 0.6f);
                if (_isMenuOpen)
                {
                    _isMenuOpen = false;
                    ClearAllHover();
                    if (radialMenuRoot != null) radialMenuRoot.SetActive(false);
                }
                return true;
            }

            RecallAndLaunchSingleInstance(slot);
            if (_isMenuOpen)
            {
                _isMenuOpen = false;
                ClearAllHover();
                if (radialMenuRoot != null) radialMenuRoot.SetActive(false);
            }
            return true;
        }

        public bool SummonToolForTest(int index)
        {
            return SummonTool(index);
        }

        public void NotifyProbeCharging()
        {
            _presentFrontUntilTime = Mathf.Max(_presentFrontUntilTime, Time.unscaledTime + 0.45f);
        }

        public void ShowDiagnosticReading(string face, Color col, float duration, Vector3 fxWorldPos)
        {
            _presentFrontUntilTime = Mathf.Max(_presentFrontUntilTime, Time.unscaledTime + Mathf.Max(duration, 2.8f));
            FlashScreen(face, col, duration);
            EmitFx(fxWorldPos, col);
        }

        public void RemoveMultimeterSlot()
        {
            if (toolSlots == null || toolSlots.Length == 0) return;
            var kept = new System.Collections.Generic.List<PomogatorToolSlot>(toolSlots.Length);
            var keptHeld = new System.Collections.Generic.List<bool>(toolSlots.Length);
            var keptUsed = new System.Collections.Generic.List<bool>(toolSlots.Length);
            var keptBlock = new System.Collections.Generic.List<float>(toolSlots.Length);

            for (int i = 0; i < toolSlots.Length; i++)
            {
                var slot = toolSlots[i];
                if (slot == null) continue;
                bool isMeter = (slot.grabbable != null && (slot.grabbable.GetComponent<VRMultimeterTool>() != null || slot.grabbable.name.IndexOf("Multimeter", StringComparison.OrdinalIgnoreCase) >= 0))
                               || (!string.IsNullOrEmpty(slot.displayName) && slot.displayName.IndexOf("МУЛЬТИМЕТР", StringComparison.OrdinalIgnoreCase) >= 0);

                if (isMeter)
                {
                    if (slot.buttonRenderer != null && slot.buttonRenderer.transform.parent != null && slot.buttonRenderer.transform.parent.gameObject != radialMenuRoot)
                    {
                        slot.buttonRenderer.transform.parent.gameObject.SetActive(false);
                    }
                    else if (slot.buttonRenderer != null)
                    {
                        slot.buttonRenderer.gameObject.SetActive(false);
                    }
                    if (slot.grabbable != null)
                    {
                        if (slot.grabbable.BeingHeld) slot.grabbable.DropItem(false, true);
                        slot.grabbable.gameObject.SetActive(false);
                    }
                    continue;
                }

                kept.Add(slot);
                keptHeld.Add(_wasHeld != null && i < _wasHeld.Length && _wasHeld[i]);
                keptUsed.Add(_usedByPlayer != null && i < _usedByPlayer.Length && _usedByPlayer[i]);
                keptBlock.Add(_blockStowUntil != null && i < _blockStowUntil.Length ? _blockStowUntil[i] : 0f);
            }

            if (kept.Count == toolSlots.Length) return;

            toolSlots = kept.ToArray();
            _wasHeld = keptHeld.ToArray();
            _usedByPlayer = keptUsed.ToArray();
            _blockStowUntil = keptBlock.ToArray();
            ClearAllHover();

            // Re-index buttons and arrange neatly in a compact VR-friendly circle
            float radius = 0.29f;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                Transform btnRoot = GetSlotButtonRoot(i);
                if (btnRoot == null) continue;
                var slotBtn = btnRoot.GetComponentInChildren<VRPomogatorSlotButton>(true);
                if (slotBtn != null) slotBtn.Configure(this, false, i);

                float angleDeg = 90f - (360f / Mathf.Max(1, toolSlots.Length)) * i;
                float rad = angleDeg * Mathf.Deg2Rad;
                btnRoot.localPosition = new Vector3(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius, btnRoot.localPosition.z);
            }

            if (Application.isPlaying) BuildRadialToolPreviews();
            RefreshAllSlotVisuals();
        }

        public void GetUnstowedUsedTools(System.Collections.Generic.List<PomogatorToolSlot> outList)
        {
            if (outList == null) return;
            outList.Clear();
            if (toolSlots == null || _usedByPlayer == null) return;
            for (int i = 0; i < toolSlots.Length && i < _usedByPlayer.Length; i++)
            {
                var slot = toolSlots[i];
                if (slot == null || slot.grabbable == null || !_usedByPlayer[i]) continue;
                if (slot.grabbable.gameObject.activeInHierarchy)
                {
                    var fl = slot.grabbable.GetComponent<VRFlashlightTool>();
                    if (fl != null && fl.IsShoulderMounted) continue;
                    outList.Add(slot);
                }
            }
        }

        public bool ForceStowAllUsedToolsForTest()
        {
            if (toolSlots == null) return true;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                var slot = toolSlots[i];
                if (slot == null || slot.grabbable == null) continue;
                if (!slot.isUnlocked || !slot.grabbable.gameObject.activeInHierarchy) continue;
                if (slot.grabbable.BeingHeld) slot.grabbable.DropItem(false, true);
                var fl = slot.grabbable.GetComponent<VRFlashlightTool>();
                if (fl != null) fl.ForceDetachFromShoulder();
                slot.grabbable.gameObject.SetActive(false);
                if (_wasHeld != null && i < _wasHeld.Length) _wasHeld[i] = false;
            }
            return true;
        }

        public void StowToolSilently(Grabbable g)
        {
            if (g == null || toolSlots == null) return;
            var fl = g.GetComponent<VRFlashlightTool>();
            if (fl != null) fl.ForceDetachFromShoulder();
            if (g.BeingHeld) g.DropItem(false, true);
            g.gameObject.SetActive(false);
            for (int i = 0; i < toolSlots.Length; i++)
            {
                if (toolSlots[i] != null && toolSlots[i].grabbable == g && _wasHeld != null && i < _wasHeld.Length)
                {
                    _wasHeld[i] = false;
                }
            }
        }

        public bool IsManagedTool(Grabbable g)
        {
            if (g == null || toolSlots == null) return false;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                if (toolSlots[i] != null && toolSlots[i].grabbable == g) return true;
            }
            return false;
        }

        public void UnlockAllToolsAtStart()
        {
            if (toolSlots == null) return;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                if (toolSlots[i] == null) continue;
                toolSlots[i].unlockedAtStart = true;
                toolSlots[i].isUnlocked = true;
            }
            RefreshAllSlotVisuals();
        }

        private void StowAllToolsSilentlyOnStart()
        {
            if (toolSlots == null) return;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                var slot = toolSlots[i];
                if (slot == null || slot.grabbable == null) continue;
                Grabbable g = slot.grabbable;
                var fl = g.GetComponent<VRFlashlightTool>();
                if (fl != null) fl.ForceDetachFromShoulder();
                if (g.BeingHeld) g.DropItem(false, true);
                Transform par = g.transform.parent;
                if (par != null)
                {
                    var zone = par.GetComponentInParent<SnapZone>();
                    if (zone != null) zone.ReleaseAll();
                }
                g.transform.SetParent(null, true);
                g.UpdateOriginalParent(null);
                g.gameObject.SetActive(false);
                if (_wasHeld != null && i < _wasHeld.Length) _wasHeld[i] = false;
            }
        }

        public void SetFaceDistance(float distanceMeters)
        {
            float d = Mathf.Clamp(distanceMeters, VRGameSession.MinPomogatorDistance, VRGameSession.MaxPomogatorDistance);
            float scale = d / VRGameSession.DefaultPomogatorDistance;
            openMenuOffset = new Vector3(-0.04f, -0.02f, d);
            diagnosticPresentOffset = new Vector3(-0.22f, 0.04f, d + 0.04f);
            idleShoulderOffset = new Vector3(
                -0.42f * Mathf.Lerp(1f, scale, 0.45f),
                0.10f,
                -0.68f * Mathf.Lerp(1f, scale, 0.65f));
            _toolHoldForwardZ = Mathf.Clamp(d * 0.30f, 0.12f, 0.34f);
            pcInteractDistance = Mathf.Max(2.6f, d + 1.8f);
        }

        public void ApplyVrErgonomics()
        {
            SetFaceDistance(VRGameSession.HasInstance
                ? VRGameSession.Instance.PomogatorDistance
                : VRGameSession.DefaultPomogatorDistance);
            stowRadius = 0.48f;
            if (toolSlots == null || toolSlots.Length == 0) return;

            float radius = 0.29f;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                Transform btnRoot = GetSlotButtonRoot(i);
                if (btnRoot == null) continue;
                float angleDeg = 90f - (360f / Mathf.Max(1, toolSlots.Length)) * i;
                float rad = angleDeg * Mathf.Deg2Rad;
                btnRoot.localPosition = new Vector3(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius, btnRoot.localPosition.z);
            }
        }

        private void InitializeSlots()
        {
            int len = toolSlots != null ? toolSlots.Length : 0;
            _wasHeld = new bool[len];
            _usedByPlayer = new bool[len];
            _blockStowUntil = new float[len];
            for (int i = 0; i < len; i++)
            {
                if (toolSlots[i] == null) continue;
                toolSlots[i].unlockedAtStart = true;
                toolSlots[i].isUnlocked = true;
            }
        }

        private void UpdateScaleVisibility()
        {
            var mgr = PCRepairGameManager.Instance;
            bool shouldShow = mgr == null || mgr.CurrentScaleMode == PlayerScaleMode.SmallFixik;
            if (shouldShow != _visibleForScale)
            {
                _visibleForScale = shouldShow;
                if (visualRoot != null) visualRoot.gameObject.SetActive(shouldShow);
                if (!shouldShow && _isMenuOpen)
                {
                    _isMenuOpen = false;
                    ClearAllHover();
                    if (radialMenuRoot != null) radialMenuRoot.SetActive(false);
                }
            }
        }

        private void UpdateDiscoveryAndStow()
        {
            if (toolSlots == null) return;
            Vector3 dronePos = visualRoot != null ? visualRoot.position : transform.position;

            for (int i = 0; i < toolSlots.Length; i++)
            {
                PomogatorToolSlot slot = toolSlots[i];
                if (slot == null || slot.grabbable == null) continue;

                bool held = slot.grabbable.gameObject.activeInHierarchy && slot.grabbable.BeingHeld;
                if (held && _usedByPlayer != null && i < _usedByPlayer.Length)
                {
                    _usedByPlayer[i] = true;
                }

                // Unlock on first physical pickup
                if (!slot.isUnlocked && held)
                {
                    slot.isUnlocked = true;
                    RefreshSlotVisual(i);
                    ProceduralAudio.Instance.PlayClick();
                    VRHaptics.PulseBoth(0.65f, 0.55f, 0.12f);
                    FlashScreen("+NEW", flashSuccessColor, 1.3f);
                    EmitFx(slot.grabbable.transform.position, flashSuccessColor);
                    PCRepairGameManager.Instance?.NotifyRepairProgress($"Помогатор запомнил: {slot.displayName} ✓");
                }

                // Stow unlocked tool when dropped right beside Pomogator body (skip head-mounted flashlight & fresh direct grabs)
                if (slot.isUnlocked && _wasHeld[i] && !held && slot.grabbable != _currentlyLaunchedTool)
                {
                    if (_blockStowUntil != null && i < _blockStowUntil.Length && Time.unscaledTime < _blockStowUntil[i])
                    {
                        _wasHeld[i] = false;
                        continue;
                    }
                    var flMounted = slot.grabbable.GetComponent<VRFlashlightTool>();
                    if (flMounted != null && (flMounted.IsShoulderMounted || flMounted.IsInHeadMountCatchZone()))
                    {
                        _wasHeld[i] = false;
                        continue;
                    }
                    float dist = Vector3.Distance(slot.grabbable.transform.position, dronePos);
                    if (dist <= stowRadius)
                    {
                        EmitFx(slot.grabbable.transform.position, unlockedBtnColor);
                        slot.grabbable.gameObject.SetActive(false);
                        ProceduralAudio.Instance.PlayClick();
                        FlashScreen("OK", unlockedBtnColor, 0.6f);
                    }
                }

                _wasHeld[i] = held;
            }
        }

        private void RecallAndLaunchSingleInstance(PomogatorToolSlot slot)
        {
            Grabbable g = slot.grabbable;
            if (g == null) return;

            // 1. Emit vanish FX at tool's previous position
            if (_usedByPlayer != null && toolSlots != null)
            {
                for (int i = 0; i < toolSlots.Length && i < _usedByPlayer.Length; i++)
                {
                    if (toolSlots[i] == slot) { _usedByPlayer[i] = true; break; }
                }
            }
            if (g.gameObject.activeInHierarchy)
            {
                EmitFx(g.transform.position, unlockedBtnColor);
            }

            // 2. Detach flashlight from shoulder if mounted
            var fl = g.GetComponent<VRFlashlightTool>();
            if (fl != null)
            {
                fl.ForceDetachFromShoulder();
            }

            // 3. Release from any holding hand
            if (g.BeingHeld)
            {
                g.DropItem(false, true);
            }

            // 4. Release from any holster SnapZone holding this canonical tool
            SnapZone[] zones = FindObjectsByType<SnapZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && zones[i].HeldItem == g)
                {
                    zones[i].ReleaseAll();
                }
            }

            // 5. Reactivate and move exact single instance to launch point (ZERO Instantiate!)
            g.transform.SetParent(null, true);
            g.UpdateOriginalParent(null);
            g.gameObject.SetActive(true);
            g.ForceDisableKinematicOnDrop = true;
            g.enabled = true;

            Vector3 startPos = launchPoint != null ? launchPoint.position : transform.position;
            g.transform.position = startPos;

            var rb = g.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.constraints = RigidbodyConstraints.None;
                rb.isKinematic = false;
                rb.useGravity = false;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            EmitFx(startPos, flashSuccessColor);
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.45f, 0.4f, 0.08f);
            FlashScreen("GO!", flashSuccessColor, 0.8f);
            _presentFrontUntilTime = Mathf.Max(_presentFrontUntilTime, Time.unscaledTime + 0.9f);

            if (_activeLaunchRoutine != null)
            {
                StopCoroutine(_activeLaunchRoutine);
                if (_currentlyLaunchedRb != null && (_currentlyLaunchedTool == null || !_currentlyLaunchedTool.BeingHeld))
                {
                    _currentlyLaunchedRb.isKinematic = false;
                    _currentlyLaunchedRb.useGravity = true;
                }
            }
            if (!_pendingGravityRestore.Contains(g))
            {
                _pendingGravityRestore.Add(g);
            }
            _currentlyLaunchedTool = g;
            _currentlyLaunchedRb = rb;
            _activeLaunchRoutine = StartCoroutine(ArcLaunchAndHoverRoutine(g, rb, startPos));
        }

        private Camera GetMainCamera()
        {
            if (_cachedCam == null || !_cachedCam.isActiveAndEnabled)
            {
                _cachedCam = Camera.main;
            }
            return _cachedCam;
        }

        private IEnumerator ArcLaunchAndHoverRoutine(Grabbable g, Rigidbody rb, Vector3 startPos)
        {
            Camera cam = GetMainCamera();
            Vector3 targetPos = cam != null
                ? cam.transform.position + cam.transform.forward * 0.62f - cam.transform.up * 0.08f
                : startPos + Vector3.forward * 0.5f;

            // Parabolic arc toss from drone nozzle to comfortable catch spot
            float elapsed = 0f;
            while (elapsed < arcDuration)
            {
                if (g == null || !g.gameObject.activeInHierarchy || g.BeingHeld)
                {
                    FinishLaunch(rb, restoreGravity: false);
                    yield break;
                }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / arcDuration);
                Vector3 pos = Vector3.Lerp(startPos, targetPos, t);
                pos.y += Mathf.Sin(t * Mathf.PI) * 0.22f;
                g.transform.position = pos;
                if (rb != null && !rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                yield return null;
            }

            // Gentle zero-G hover waiting for player to catch it
            float hoverElapsed = 0f;
            while (hoverElapsed < hoverDuration)
            {
                if (g == null || !g.gameObject.activeInHierarchy || g.BeingHeld)
                {
                    FinishLaunch(rb, restoreGravity: false);
                    yield break;
                }
                hoverElapsed += Time.deltaTime;
                float bob = Mathf.Sin(hoverElapsed * 4.0f) * 0.025f;
                g.transform.position = targetPos + new Vector3(0f, bob, 0f);
                if (rb != null && !rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                yield return null;
            }

            FinishLaunch(rb, restoreGravity: true);
        }

        private void FinishLaunch(Rigidbody rb, bool restoreGravity)
        {
            if (restoreGravity && rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
            }
            if (restoreGravity && _currentlyLaunchedTool != null)
            {
                _pendingGravityRestore.Remove(_currentlyLaunchedTool);
            }
            _currentlyLaunchedTool = null;
            _currentlyLaunchedRb = null;
            _activeLaunchRoutine = null;
        }

        private void UpdatePendingGravityRestores()
        {
            for (int i = _pendingGravityRestore.Count - 1; i >= 0; i--)
            {
                Grabbable g = _pendingGravityRestore[i];
                if (g == null)
                {
                    _pendingGravityRestore.RemoveAt(i);
                    continue;
                }
                if (g == _currentlyLaunchedTool) continue;
                if (!g.gameObject.activeInHierarchy || g.BeingHeld) continue;

                var fl = g.GetComponent<VRFlashlightTool>();
                if (fl != null && fl.IsShoulderMounted) continue;
                if (g.transform.parent != null && g.transform.parent.GetComponentInParent<SnapZone>() != null) continue;

                var rb = g.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = false;
                    rb.useGravity = true;
                }
                _pendingGravityRestore.RemoveAt(i);
            }
        }

        private void UpdateDroneFollow()
        {
            Camera cam = GetMainCamera();
            if (cam == null) return;

            bool inFront = _isMenuOpen || IsPresentingDiagnostic;
            Vector3 desiredPos;
            float speed;

            if (inFront)
            {
                Vector3 offset = _isMenuOpen ? openMenuOffset : diagnosticPresentOffset;
                desiredPos = cam.transform.position
                           + cam.transform.right * offset.x
                           + cam.transform.up * offset.y
                           + cam.transform.forward * offset.z;

                // Keep drone in front of nearby walls/panels while presenting readings or menu
                Vector3 toDesired = desiredPos - cam.transform.position;
                float wantDist = toDesired.magnitude;
                if (wantDist > 0.05f)
                {
                    Vector3 dir = toDesired / wantDist;
                    int hitCount = Physics.RaycastNonAlloc(cam.transform.position, dir, _wallRayHits, wantDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    float closestWall = wantDist;
                    Transform rigRoot = cam.transform.root;
                    for (int i = 0; i < hitCount; i++)
                    {
                        var h = _wallRayHits[i];
                        if (h.collider == null) continue;
                        Transform ht = h.transform;
                        if (ht == transform || ht.IsChildOf(transform)) continue;
                        if (rigRoot != null && (ht == rigRoot || ht.IsChildOf(rigRoot))) continue;
                        if (ht.GetComponentInParent<Grabbable>() != null) continue;
                        if (h.distance < closestWall) closestWall = h.distance;
                    }
                    if (closestWall < wantDist)
                    {
                        float minWallDist = Mathf.Min(0.28f, openMenuOffset.z);
                        desiredPos = cam.transform.position + dir * Mathf.Clamp(closestWall - 0.14f, minWallDist, wantDist);
                    }
                }

                speed = presentFollowSpeed;
            }
            else
            {
                // Trail calmly behind player's back using horizontal yaw so looking down/up never swings drone into face
                Vector3 flatFwd = cam.transform.forward;
                flatFwd.y = 0f;
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                flatFwd.Normalize();
                Vector3 flatRight = Vector3.Cross(Vector3.up, flatFwd).normalized;

                Vector3 offset = IsHoldingAnyManagedTool()
                    ? new Vector3(idleShoulderOffset.x, 0.04f, _toolHoldForwardZ)
                    : idleShoulderOffset;

                desiredPos = cam.transform.position
                           + flatRight * offset.x
                           + Vector3.up * offset.y
                           + flatFwd * offset.z;
                speed = followSpeed;
            }

            desiredPos.y += Mathf.Sin(Time.time * 2.4f) * 0.03f;

            if (Vector3.Distance(transform.position, desiredPos) > 8.0f)
            {
                transform.position = desiredPos;
            }
            else
            {
                transform.position = Vector3.Lerp(transform.position, desiredPos, Time.deltaTime * speed);
            }

            // Point local +Z AWAY from camera so child WorldSpace Canvases (facing +Z) are readable & unmirrored!
            Vector3 lookAwayDir = (transform.position - cam.transform.position);
            if (lookAwayDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookAwayDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 8.0f);
            }
        }

        private void HandleControls()
        {
            bool togglePressed = WasPcTogglePressed();
            if (WasPcStowKeyPressed())
            {
                TryStowCurrentlyHeldTool();
            }

            if (InputBridge.Instance != null)
            {
                if (InputBridge.Instance.LeftThumbstickDown)
                {
                    togglePressed = true;
                }
                else if (InputBridge.Instance.XButtonDown && !IsLeftHandHoldingAnyItem())
                {
                    togglePressed = true;
                }
            }

            if (togglePressed)
            {
                ToggleMenu();
            }

            // Track high-threshold analog grip edges every frame so VR direct grab only triggers above Grabber.ReleaseGripAmount
            bool leftGripEdge = SampleHighGripEdge(ControllerHand.Left, _leftGrabber);
            bool rightGripEdge = SampleHighGripEdge(ControllerHand.Right, _rightGrabber);

            if (!_isMenuOpen) return;

            bool xrActive = UnityEngine.XR.XRSettings.isDeviceActive;
            UpdateVrHandProximityHover();
            if (!xrActive)
            {
                UpdatePcHover();
            }
            else
            {
                _pcHoveredSlot = -1;
                ApplyActiveHover(_vrHoveredSlot);
            }
            UpdateHoverScales();
            RotateToolPreviews();

            // Grace period prevents the press that opened the menu from immediately grabbing a slot
            if (Time.unscaledTime - _menuOpenedTime < menuOpenGraceSeconds) return;

            // VR direct physical grab ONLY: empty hand reaching onto a 3D tool model + firm Grip press
            bool vrGripFirmlyPressed = (_vrHoverHand == ControllerHand.Left && leftGripEdge) ||
                                       (_vrHoverHand == ControllerHand.Right && rightGripEdge);
            if (_vrHoveredSlot >= 0 && _vrHoverGrabber != null && !_vrHoverGrabber.HoldingItem && vrGripFirmlyPressed)
            {
                GrabToolDirectlyIntoHand(_vrHoveredSlot, _vrHoverGrabber);
                return;
            }

            // PC 1..6 hotkeys kept for desktop testing (launches tool along parabolic arc)
            for (int i = 0; i < SlotCount && i < 7; i++)
            {
                if (WasDigitPressed(i))
                {
                    SummonTool(i);
                    return;
                }
            }

            // Desktop PC gaze confirm (disabled in VR so VR strictly requires physical hand grab)
            if (!xrActive)
            {
                Camera pcCam = GetMainCamera();
                if (WasPcSelectPressed() && pcCam != null)
                {
                    if (_pcHoveredSlot >= 0)
                    {
                        SummonTool(_pcHoveredSlot);
                        return;
                    }

                    Ray ray = new Ray(pcCam.transform.position, pcCam.transform.forward);
                    int hitCount = Physics.RaycastNonAlloc(ray, _pcRayHits, pcInteractDistance, ~0, QueryTriggerInteraction.Collide);
                    for (int i = 0; i < hitCount; i++)
                    {
                        var btn = _pcRayHits[i].collider.GetComponent<VRPomogatorSlotButton>();
                        if (btn != null && btn.OwnerPomogator == this && btn.IsMenuToggle)
                        {
                            btn.Activate();
                            return;
                        }
                    }
                }
            }
        }

        private void EnsureGrabbersDiscovered()
        {
            if (_grabbersSearched && _leftGrabber != null && _rightGrabber != null) return;
            _grabbersSearched = true;
            var grabbers = FindObjectsByType<Grabber>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < grabbers.Length; i++)
            {
                var g = grabbers[i];
                if (g == null) continue;
                if (g.HandSide == ControllerHand.Left && _leftGrabber == null) _leftGrabber = g;
                else if (g.HandSide == ControllerHand.Right && _rightGrabber == null) _rightGrabber = g;
            }
        }

        private void UpdateVrHandProximityHover()
        {
            EnsureGrabbersDiscovered();

            int bestSlot = -1;
            Grabber bestGrabber = null;
            float bestDist = 0.16f;

            CheckGrabberProximity(_leftGrabber, ref bestSlot, ref bestGrabber, ref bestDist);
            CheckGrabberProximity(_rightGrabber, ref bestSlot, ref bestGrabber, ref bestDist);

            if (bestSlot >= 0 && bestGrabber != null)
            {
                _vrHoveredSlot = bestSlot;
                _vrHoverGrabber = bestGrabber;
                _vrHoverHand = bestGrabber.HandSide;
            }
            else
            {
                _vrHoveredSlot = -1;
                _vrHoverGrabber = null;
                _vrHoverHand = ControllerHand.None;
            }
        }

        private void CheckGrabberProximity(Grabber grabber, ref int bestSlot, ref Grabber bestGrabber, ref float bestDist)
        {
            if (grabber == null || !grabber.gameObject.activeInHierarchy || grabber.HoldingItem) return;
            if (toolSlots == null) return;

            Vector3 handPos = grabber.transform.position;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                if (toolSlots[i] == null || !toolSlots[i].isUnlocked || toolSlots[i].grabbable == null) continue;
                Transform slotTr = (_previewPivots != null && i < _previewPivots.Length && _previewPivots[i] != null)
                    ? _previewPivots[i]
                    : GetSlotButtonRoot(i);
                if (slotTr == null) continue;

                float d = Vector3.Distance(handPos, slotTr.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestSlot = i;
                    bestGrabber = grabber;
                }
            }
        }

        public bool GrabToolDirectlyIntoHand(int index, Grabber grabber)
        {
            if (toolSlots == null || index < 0 || index >= toolSlots.Length || grabber == null || grabber.HoldingItem) return false;
            PomogatorToolSlot slot = toolSlots[index];
            if (slot == null || slot.grabbable == null || !slot.isUnlocked) return false;

            Grabbable g = slot.grabbable;

            // Cancel any active arc launch if it was launching this same tool
            if (_activeLaunchRoutine != null && _currentlyLaunchedTool == g)
            {
                StopCoroutine(_activeLaunchRoutine);
                FinishLaunch(_currentlyLaunchedRb, restoreGravity: false);
            }

            if (_usedByPlayer != null && index < _usedByPlayer.Length) _usedByPlayer[index] = true;

            Vector3 slotWorldPos = (_previewPivots != null && index < _previewPivots.Length && _previewPivots[index] != null)
                ? _previewPivots[index].position
                : grabber.transform.position;

            // Detach from shoulder, other hand, or holster SnapZone
            var fl = g.GetComponent<VRFlashlightTool>();
            if (fl != null) fl.ForceDetachFromShoulder();
            if (g.BeingHeld) g.DropItem(false, true);

            SnapZone[] zones = FindObjectsByType<SnapZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && zones[i].HeldItem == g)
                {
                    zones[i].ReleaseAll();
                }
            }

            g.transform.SetParent(null, true);
            g.UpdateOriginalParent(null);
            g.gameObject.SetActive(true);
            g.ForceDisableKinematicOnDrop = true;
            g.enabled = true;
            g.transform.SetPositionAndRotation(grabber.transform.position, grabber.transform.rotation);

            var rb = g.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.constraints = RigidbodyConstraints.None;
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            if (!_pendingGravityRestore.Contains(g))
            {
                _pendingGravityRestore.Add(g);
            }

            grabber.GrabGrabbable(g);
            if (_wasHeld != null && index < _wasHeld.Length) _wasHeld[index] = true;
            if (_blockStowUntil != null && index < _blockStowUntil.Length) _blockStowUntil[index] = Time.unscaledTime + 0.65f;

            EmitFx(slotWorldPos, flashSuccessColor);
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.Pulse(grabber.HandSide, 0.55f, 0.45f, 0.07f);
            FlashScreen("OK", flashSuccessColor, 0.6f);

            if (_isMenuOpen)
            {
                _isMenuOpen = false;
                ClearAllHover();
                if (radialMenuRoot != null) radialMenuRoot.SetActive(false);
            }
            return true;
        }

        private void RotateToolPreviews()
        {
            if (_previewPivots == null) return;
            for (int i = 0; i < _previewPivots.Length; i++)
            {
                Transform pivot = _previewPivots[i];
                if (pivot == null) continue;
                float rotSpeed = (i == _activeHoveredSlot) ? 72f : 34f;
                pivot.Rotate(Vector3.up, rotSpeed * Time.deltaTime, Space.Self);
            }
        }

        private void BuildRadialToolPreviews()
        {
            DestroyRadialToolPreviews();
            if (toolSlots == null || toolSlots.Length == 0) return;

            _previewPivots = new Transform[toolSlots.Length];
            _previewRoots = new GameObject[toolSlots.Length];

            for (int i = 0; i < toolSlots.Length; i++)
            {
                PomogatorToolSlot slot = toolSlots[i];
                Transform btnRoot = GetSlotButtonRoot(i);
                if (slot == null || btnRoot == null) continue;

                // Hide ALL old cheap flat tile meshes/frames & text labels under this slot
                btnRoot.localScale = Vector3.one;
                Renderer[] oldRends = btnRoot.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < oldRends.Length; r++)
                {
                    if (oldRends[r] != null) oldRends[r].enabled = false;
                }
                Canvas[] oldCanvases = btnRoot.GetComponentsInChildren<Canvas>(true);
                for (int c = 0; c < oldCanvases.Length; c++)
                {
                    if (oldCanvases[c] != null) oldCanvases[c].gameObject.SetActive(false);
                }
                if (slot.buttonLabel != null)
                {
                    slot.buttonLabel.gameObject.SetActive(false);
                }

                // Ensure clean 3D trigger hitbox around the miniature tool for PC gaze & VR hover
                var slotBtn = btnRoot.GetComponentInChildren<VRPomogatorSlotButton>(true);
                if (slotBtn != null)
                {
                    var boxCol = slotBtn.GetComponent<BoxCollider>();
                    if (boxCol != null)
                    {
                        boxCol.isTrigger = true;
                        boxCol.center = Vector3.zero;
                        boxCol.size = Vector3.one * 0.14f;
                    }
                    var sphCol = slotBtn.GetComponent<SphereCollider>();
                    if (sphCol != null)
                    {
                        sphCol.isTrigger = true;
                        sphCol.center = Vector3.zero;
                        sphCol.radius = 0.085f;
                    }
                }

                if (slot.grabbable == null) continue;

                var pivotGo = new GameObject($"ToolPreviewPivot_{i}");
                pivotGo.transform.SetParent(btnRoot, false);
                pivotGo.transform.localPosition = Vector3.zero;
                pivotGo.transform.localRotation = Quaternion.Euler(14f, -30f + i * 25f, 8f);

                var modelRoot = new GameObject("ToolPreviewModel");
                modelRoot.transform.SetParent(pivotGo.transform, false);
                modelRoot.transform.localPosition = Vector3.zero;
                modelRoot.transform.localRotation = Quaternion.identity;

                if (CloneVisualMeshesOnly(slot.grabbable.transform, modelRoot.transform, out Bounds localBounds))
                {
                    Vector3 size = localBounds.size;
                    float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                    const float targetPreviewSize = 0.145f;
                    float uniformScale = maxDim > 0.0005f ? (targetPreviewSize / maxDim) : 0.25f;
                    modelRoot.transform.localScale = Vector3.one * uniformScale;
                    modelRoot.transform.localPosition = -localBounds.center * uniformScale;
                }

                _previewPivots[i] = pivotGo.transform;
                _previewRoots[i] = pivotGo;
            }
        }

        private void DestroyRadialToolPreviews()
        {
            if (_previewRoots == null) return;
            for (int i = 0; i < _previewRoots.Length; i++)
            {
                if (_previewRoots[i] != null)
                {
                    Destroy(_previewRoots[i]);
                }
            }
            _previewRoots = null;
            _previewPivots = null;
        }

        private static bool CloneVisualMeshesOnly(Transform sourceRoot, Transform destRoot, out Bounds combinedLocalBounds)
        {
            combinedLocalBounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            Matrix4x4 invRoot = sourceRoot.worldToLocalMatrix;

            MeshFilter[] filters = sourceRoot.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                if (!IsActiveRelativeToRoot(mf.transform, sourceRoot)) continue;
                if (IsExcludedPreviewNode(mf.transform)) continue;

                var copy = new GameObject(mf.name);
                copy.transform.SetParent(destRoot, false);
                Matrix4x4 rel = invRoot * mf.transform.localToWorldMatrix;
                ApplyLocalMatrix(copy.transform, rel);

                var newMf = copy.AddComponent<MeshFilter>();
                newMf.sharedMesh = mf.sharedMesh;
                var newMr = copy.AddComponent<MeshRenderer>();
                newMr.sharedMaterials = mr.sharedMaterials;
                newMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                newMr.receiveShadows = false;

                EncapsulateMeshBounds(mf.sharedMesh.bounds, rel, ref combinedLocalBounds, ref hasBounds);
            }

            SkinnedMeshRenderer[] skinned = sourceRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null || smr.sharedMesh == null || !smr.enabled) continue;
                if (!IsActiveRelativeToRoot(smr.transform, sourceRoot)) continue;
                if (IsExcludedPreviewNode(smr.transform)) continue;

                var copy = new GameObject(smr.name);
                copy.transform.SetParent(destRoot, false);
                Matrix4x4 rel = invRoot * smr.transform.localToWorldMatrix;
                ApplyLocalMatrix(copy.transform, rel);

                var newMf = copy.AddComponent<MeshFilter>();
                newMf.sharedMesh = smr.sharedMesh;
                var newMr = copy.AddComponent<MeshRenderer>();
                newMr.sharedMaterials = smr.sharedMaterials;
                newMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                newMr.receiveShadows = false;

                EncapsulateMeshBounds(smr.sharedMesh.bounds, rel, ref combinedLocalBounds, ref hasBounds);
            }

            return hasBounds;
        }

        private static bool IsActiveRelativeToRoot(Transform tr, Transform root)
        {
            Transform cur = tr;
            while (cur != null && cur != root)
            {
                if (!cur.gameObject.activeSelf) return false;
                cur = cur.parent;
            }
            return true;
        }

        private static bool IsExcludedPreviewNode(Transform tr)
        {
            if (tr.GetComponent<Canvas>() != null || tr.GetComponent<ParticleSystem>() != null || tr.GetComponent<LineRenderer>() != null)
            {
                return true;
            }
            string n = tr.name;
            return n.IndexOf("Beam", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Cone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Halo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Hologram", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Trigger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Canvas", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ApplyLocalMatrix(Transform tr, Matrix4x4 m)
        {
            tr.localPosition = m.GetColumn(3);
            Vector3 sx = m.GetColumn(0);
            Vector3 sy = m.GetColumn(1);
            Vector3 sz = m.GetColumn(2);
            float scaleX = sx.magnitude;
            float scaleY = sy.magnitude;
            float scaleZ = sz.magnitude;
            tr.localScale = new Vector3(scaleX, scaleY, scaleZ);
            if (scaleX > 0.0001f && scaleY > 0.0001f && scaleZ > 0.0001f)
            {
                Vector3 fwd = sz / scaleZ;
                Vector3 up = sy / scaleY;
                if (fwd.sqrMagnitude > 0.0001f && up.sqrMagnitude > 0.0001f)
                {
                    tr.localRotation = Quaternion.LookRotation(fwd, up);
                }
            }
        }

        private static void EncapsulateMeshBounds(Bounds meshBounds, Matrix4x4 relMatrix, ref Bounds target, ref bool hasBounds)
        {
            Vector3 c = meshBounds.center;
            Vector3 e = meshBounds.extents;
            for (int x = -1; x <= 1; x += 2)
            {
                for (int y = -1; y <= 1; y += 2)
                {
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Vector3 pt = relMatrix.MultiplyPoint3x4(new Vector3(c.x + e.x * x, c.y + e.y * y, c.z + e.z * z));
                        if (!hasBounds)
                        {
                            target = new Bounds(pt, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            target.Encapsulate(pt);
                        }
                    }
                }
            }
        }

        private void UpdatePcHover()
        {
            int foundSlot = -1;
            Camera pcCam = GetMainCamera();
            if (pcCam != null)
            {
                Ray ray = new Ray(pcCam.transform.position, pcCam.transform.forward);
                int hitCount = Physics.RaycastNonAlloc(ray, _pcRayHits, pcInteractDistance, ~0, QueryTriggerInteraction.Collide);
                float bestDist = float.MaxValue;
                for (int i = 0; i < hitCount; i++)
                {
                    var btn = _pcRayHits[i].collider.GetComponent<VRPomogatorSlotButton>();
                    if (btn != null && btn.OwnerPomogator == this && !btn.IsMenuToggle && _pcRayHits[i].distance < bestDist)
                    {
                        bestDist = _pcRayHits[i].distance;
                        foundSlot = btn.SlotIndex;
                    }
                }
            }
            _pcHoveredSlot = foundSlot;
            ApplyActiveHover(_vrHoveredSlot >= 0 ? _vrHoveredSlot : _pcHoveredSlot);
        }

        private void UpdateHoverScales()
        {
            if (toolSlots == null) return;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                Transform btnRoot = GetSlotButtonRoot(i);
                if (btnRoot == null) continue;
                bool heldNow = toolSlots[i]?.grabbable != null &&
                               toolSlots[i].grabbable.gameObject.activeInHierarchy &&
                               toolSlots[i].grabbable.BeingHeld;
                float mult = (i == _activeHoveredSlot) ? hoveredScaleMultiplier : (heldNow ? 0.72f : 1.0f);
                btnRoot.localScale = Vector3.Lerp(btnRoot.localScale, Vector3.one * mult, Time.deltaTime * 16f);
            }
        }

        private void ResetAllButtonScales()
        {
            if (toolSlots == null) return;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                Transform btnRoot = GetSlotButtonRoot(i);
                if (btnRoot != null) btnRoot.localScale = Vector3.one;
            }
        }

        private Transform GetSlotButtonRoot(int index)
        {
            var r = toolSlots[index]?.buttonRenderer;
            if (r == null) return null;
            return (r.transform.parent != null && r.transform.parent.gameObject != radialMenuRoot)
                ? r.transform.parent
                : r.transform;
        }

        private bool SampleHighGripEdge(ControllerHand hand, Grabber grabber)
        {
            if (InputBridge.Instance == null) return false;
            float releaseThresh = grabber != null ? grabber.ReleaseGripAmount : 0.5f;
            float firmThresh = Mathf.Clamp(Mathf.Max(0.72f, releaseThresh + 0.20f), 0.55f, 0.92f);
            if (hand == ControllerHand.Left)
            {
                bool high = InputBridge.Instance.LeftGrip >= firmThresh;
                bool edge = high && !_prevLeftGripHigh;
                _prevLeftGripHigh = high;
                return edge;
            }
            if (hand == ControllerHand.Right)
            {
                bool high = InputBridge.Instance.RightGrip >= firmThresh;
                bool edge = high && !_prevRightGripHigh;
                _prevRightGripHigh = high;
                return edge;
            }
            return false;
        }

        private bool IsHoldingAnyManagedTool()
        {
            if (toolSlots == null) return false;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                var g = toolSlots[i]?.grabbable;
                if (g != null && g.gameObject.activeInHierarchy && g.BeingHeld) return true;
            }
            return false;
        }

        private bool IsLeftHandHoldingAnyItem()
        {
            EnsureGrabbersDiscovered();
            if (_leftGrabber != null && _leftGrabber.HoldingItem) return true;
            return IsHoldingFlashlight();
        }

        private bool IsHoldingFlashlight()
        {
            if (toolSlots == null) return false;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                var g = toolSlots[i]?.grabbable;
                if (g != null && g.BeingHeld && g.GetComponent<VRFlashlightTool>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        private void RefreshAllSlotVisuals()
        {
            if (toolSlots == null) return;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                RefreshSlotVisual(i);
            }
        }

        private void RefreshSlotVisual(int index)
        {
            if (toolSlots == null || index < 0 || index >= toolSlots.Length) return;
            PomogatorToolSlot slot = toolSlots[index];
            if (slot == null) return;

            bool isHovered = _isMenuOpen && index == _activeHoveredSlot;

            if (slot.buttonRenderer != null)
            {
                Material m = Application.isPlaying ? slot.buttonRenderer.material : slot.buttonRenderer.sharedMaterial;
                if (m != null)
                {
                    Color c;
                    float em = 0f;
                    if (isHovered)
                    {
                        c = slot.isUnlocked ? hoveredBtnColor : flashErrorColor;
                        em = slot.isUnlocked ? 1.4f : 0.9f;
                    }
                    else
                    {
                        c = slot.isUnlocked ? unlockedBtnColor : lockedBtnColor;
                        em = slot.isUnlocked ? 0.7f : 0f;
                    }
                    m.color = c;
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", c * em);
                }
            }

            if (slot.buttonLabel != null)
            {
                slot.buttonLabel.text = slot.isUnlocked
                    ? (isHovered ? $"> {slot.displayName} <" : $"{index + 1}. {slot.displayName}")
                    : "🔒";
                slot.buttonLabel.color = isHovered
                    ? new Color(1.0f, 0.96f, 0.72f)
                    : (slot.isUnlocked ? Color.white : new Color(0.65f, 0.70f, 0.78f));
            }
        }

        private void FlashScreen(string face, Color col, float duration)
        {
            if (_screenFlashRoutine != null) StopCoroutine(_screenFlashRoutine);
            _screenFlashRoutine = StartCoroutine(FlashScreenRoutine(face, col, duration));
        }

        private IEnumerator FlashScreenRoutine(string face, Color col, float duration)
        {
            SetScreenState(face, col);
            yield return new WaitForSeconds(duration);
            SetScreenState("^_^", _baseAntennaColor);
            _screenFlashRoutine = null;
        }

        private void ConfigureScreenFaceFit()
        {
            if (screenFaceText == null) return;
            _screenFaceConfigured = true;

            RectTransform rt = screenFaceText.rectTransform;
            if (rt != null)
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                // Screen_Visor is 0.170m x 0.110m; at Screen_Canvas scale 0.0009, 172x102 = 0.155m x 0.092m (clean inner margin).
                rt.sizeDelta = new Vector2(172f, 102f);
            }

            screenFaceText.alignment = TextAnchor.MiddleCenter;
            screenFaceText.horizontalOverflow = HorizontalWrapMode.Wrap;
            screenFaceText.verticalOverflow = VerticalWrapMode.Truncate;
            screenFaceText.resizeTextForBestFit = true;
            screenFaceText.resizeTextMinSize = 14;
            screenFaceText.resizeTextMaxSize = 52;
        }

        private void SetScreenState(string face, Color col)
        {
            if (screenFaceText != null)
            {
                if (!_screenFaceConfigured) ConfigureScreenFaceFit();
                string formatted = (!string.IsNullOrEmpty(face) && face.IndexOf('\n') < 0)
                    ? face.Replace(' ', '\u00A0')
                    : face;
                screenFaceText.text = formatted;
                screenFaceText.color = col;
            }
            if (antennaTipRenderer != null)
            {
                Material m = Application.isPlaying ? antennaTipRenderer.material : antennaTipRenderer.sharedMaterial;
                if (m != null)
                {
                    m.color = col;
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", col * 1.8f);
                }
            }
        }

        private void EmitFx(Vector3 worldPos, Color col)
        {
            if (fxParticles == null) return;
            fxParticles.transform.position = worldPos;
            var main = fxParticles.main;
            main.startColor = col;
            fxParticles.Emit(16);
        }

        private void TryStowCurrentlyHeldTool()
        {
            if (toolSlots == null) return;
            for (int i = 0; i < toolSlots.Length; i++)
            {
                var slot = toolSlots[i];
                if (slot == null || slot.grabbable == null || !slot.isUnlocked) continue;
                if (!slot.grabbable.gameObject.activeInHierarchy || !slot.grabbable.BeingHeld) continue;
                var fl = slot.grabbable.GetComponent<VRFlashlightTool>();
                if (fl != null) fl.ForceDetachFromShoulder();
                slot.grabbable.DropItem(false, true);
                if (_wasHeld != null && i < _wasHeld.Length) _wasHeld[i] = false;
                EmitFx(slot.grabbable.transform.position, unlockedBtnColor);
                slot.grabbable.gameObject.SetActive(false);
                ProceduralAudio.Instance.PlayClick();
                FlashScreen("OK", unlockedBtnColor, 0.7f);
                PCRepairGameManager.Instance?.NotifyRepairProgress($"Убрано в Помогатор: {slot.displayName}");
                return;
            }
        }

        private static bool WasPcStowKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.tKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.T)) return true;
#endif
            return false;
        }

        private static bool WasPcTogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.rKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.R)) return true;
#endif
            return false;
        }

        private static bool WasPcSelectPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
            if (UnityEngine.InputSystem.Mouse.current != null &&
                UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0)) return true;
#endif
            return false;
        }

        private static bool WasDigitPressed(int idx)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (idx == 0 && kb.digit1Key.wasPressedThisFrame) return true;
                if (idx == 1 && kb.digit2Key.wasPressedThisFrame) return true;
                if (idx == 2 && kb.digit3Key.wasPressedThisFrame) return true;
                if (idx == 3 && kb.digit4Key.wasPressedThisFrame) return true;
                if (idx == 4 && kb.digit5Key.wasPressedThisFrame) return true;
                if (idx == 5 && kb.digit6Key.wasPressedThisFrame) return true;
                if (idx == 6 && kb.digit7Key.wasPressedThisFrame) return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Alpha1 + idx)) return true;
#endif
            return false;
        }
    }
}
