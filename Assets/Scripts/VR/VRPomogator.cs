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
        [SerializeField] private Vector3 idleShoulderOffset = new Vector3(-0.68f, 0.10f, 0.50f);
        [SerializeField] private Vector3 openMenuOffset = new Vector3(-0.18f, 0.02f, 0.68f);
        [SerializeField] private float followSpeed = 6.5f;
        [SerializeField] private float arcDuration = 0.35f;
        [SerializeField] private float hoverDuration = 3.5f;
        [SerializeField] private float stowRadius = 0.26f;
        [SerializeField] private float pcInteractDistance = 2.6f;
        [SerializeField] private float menuOpenGraceSeconds = 0.35f;
        [SerializeField] private float hoveredScaleMultiplier = 1.24f;

        private bool _isMenuOpen;
        private bool[] _wasHeld;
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
        private int _pcHoveredSlot = -1;
        private int _activeHoveredSlot = -1;
        private Color _baseAntennaColor = new Color(0.25f, 0.92f, 1.0f);

        public bool IsMenuOpen => _isMenuOpen;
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
        }

        private void Start()
        {
            if (radialMenuRoot != null) radialMenuRoot.SetActive(false);
            RefreshAllSlotVisuals();
            SetScreenState("^_^", _baseAntennaColor);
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
            if (_currentlyLaunchedRb != null && (_currentlyLaunchedTool == null || !_currentlyLaunchedTool.BeingHeld))
            {
                _currentlyLaunchedRb.isKinematic = false;
                _currentlyLaunchedRb.useGravity = true;
            }
            _currentlyLaunchedTool = null;
            _currentlyLaunchedRb = null;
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
            _pcHoveredSlot = -1;
            _activeHoveredSlot = -1;
            ResetAllButtonScales();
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
                    SetScreenState(unlocked ? "OK?" : "LOCK", unlocked ? hoveredBtnColor : flashErrorColor);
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

        private void InitializeSlots()
        {
            int len = toolSlots != null ? toolSlots.Length : 0;
            _wasHeld = new bool[len];
            for (int i = 0; i < len; i++)
            {
                if (toolSlots[i] == null) continue;
                toolSlots[i].isUnlocked = toolSlots[i].unlockedAtStart;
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

                // Unlock on first physical pickup
                if (!slot.isUnlocked && held)
                {
                    slot.isUnlocked = true;
                    RefreshSlotVisual(i);
                    ProceduralAudio.Instance.PlaySuccess();
                    VRHaptics.PulseBoth(0.65f, 0.55f, 0.12f);
                    FlashScreen("+NEW", flashSuccessColor, 1.3f);
                    EmitFx(slot.grabbable.transform.position, flashSuccessColor);
                    PCRepairGameManager.Instance?.NotifyRepairProgress($"Помогатор запомнил: {slot.displayName} ✓");
                }

                // Stow unlocked tool when dropped right beside Pomogator body
                if (slot.isUnlocked && _wasHeld[i] && !held && slot.grabbable != _currentlyLaunchedTool)
                {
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
            ProceduralAudio.Instance.PlaySuccess();
            VRHaptics.PulseBoth(0.45f, 0.4f, 0.08f);
            FlashScreen("GO!", flashSuccessColor, 0.8f);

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

        private IEnumerator ArcLaunchAndHoverRoutine(Grabbable g, Rigidbody rb, Vector3 startPos)
        {
            Camera cam = Camera.main;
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
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 offset = _isMenuOpen ? openMenuOffset : idleShoulderOffset;
            Vector3 desiredPos = cam.transform.position
                               + cam.transform.right * offset.x
                               + cam.transform.up * offset.y
                               + cam.transform.forward * offset.z;
            desiredPos.y += Mathf.Sin(Time.time * 2.4f) * 0.03f;

            if (Vector3.Distance(transform.position, desiredPos) > 8.0f)
            {
                transform.position = desiredPos;
            }
            else
            {
                transform.position = Vector3.Lerp(transform.position, desiredPos, Time.deltaTime * followSpeed);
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

            if (InputBridge.Instance != null)
            {
                if (InputBridge.Instance.LeftThumbstickDown)
                {
                    togglePressed = true;
                }
                else if (InputBridge.Instance.XButtonDown && !IsHoldingFlashlight())
                {
                    togglePressed = true;
                }
            }

            if (togglePressed)
            {
                ToggleMenu();
            }

            if (!_isMenuOpen) return;

            UpdatePcHover();
            UpdateHoverScales();

            // Grace period prevents the press that opened the menu from immediately confirming a slot
            if (Time.unscaledTime - _menuOpenedTime < menuOpenGraceSeconds) return;

            // VR confirm: hovering hand must press Trigger or Grip
            if (_vrHoveredSlot >= 0 && WasVrConfirmPressed(_vrHoverHand))
            {
                SummonTool(_vrHoveredSlot);
                return;
            }

            // PC 1..7 hotkeys when radial menu is open
            for (int i = 0; i < SlotCount && i < 7; i++)
            {
                if (WasDigitPressed(i))
                {
                    SummonTool(i);
                    return;
                }
            }

            // PC confirm: E / Left Click confirms the hovered slot (or drone toggle body)
            if (WasPcSelectPressed() && Camera.main != null)
            {
                if (_pcHoveredSlot >= 0)
                {
                    SummonTool(_pcHoveredSlot);
                    return;
                }

                Ray ray = new Ray(Camera.main.transform.position, Camera.main.transform.forward);
                RaycastHit[] hits = Physics.RaycastAll(ray, pcInteractDistance, ~0, QueryTriggerInteraction.Collide);
                for (int i = 0; i < hits.Length; i++)
                {
                    var btn = hits[i].collider.GetComponent<VRPomogatorSlotButton>();
                    if (btn != null && btn.OwnerPomogator == this && btn.IsMenuToggle)
                    {
                        btn.Activate();
                        return;
                    }
                }
            }
        }

        private void UpdatePcHover()
        {
            int foundSlot = -1;
            if (Camera.main != null)
            {
                Ray ray = new Ray(Camera.main.transform.position, Camera.main.transform.forward);
                RaycastHit[] hits = Physics.RaycastAll(ray, pcInteractDistance, ~0, QueryTriggerInteraction.Collide);
                float bestDist = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    var btn = hits[i].collider.GetComponent<VRPomogatorSlotButton>();
                    if (btn != null && btn.OwnerPomogator == this && !btn.IsMenuToggle && hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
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
                Vector3 target = (i == _activeHoveredSlot) ? Vector3.one * hoveredScaleMultiplier : Vector3.one;
                btnRoot.localScale = Vector3.Lerp(btnRoot.localScale, target, Time.deltaTime * 16f);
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
            return (r != null && r.transform.parent != null) ? r.transform.parent : null;
        }

        private static bool WasVrConfirmPressed(ControllerHand hand)
        {
            if (InputBridge.Instance == null) return false;
            bool rightConfirm = InputBridge.Instance.RightTriggerDown || InputBridge.Instance.RightGripDown;
            bool leftConfirm = InputBridge.Instance.LeftTriggerDown || InputBridge.Instance.LeftGripDown;
            if (hand == ControllerHand.Right) return rightConfirm;
            if (hand == ControllerHand.Left) return leftConfirm;
            return rightConfirm || leftConfirm;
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

        private void SetScreenState(string face, Color col)
        {
            if (screenFaceText != null)
            {
                screenFaceText.text = face;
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
