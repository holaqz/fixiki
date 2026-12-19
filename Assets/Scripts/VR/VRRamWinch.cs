using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    public enum WinchPhase
    {
        Idle = 0,
        Hoisting = 1,
        Lowering = 2,
        Completed = 3
    }

    /// <summary>
    /// Two-phase heavy RAM winch inside the Giant PC:
    /// Phase 1 (Hoisting): pull RAM stick onto overhead pulley above the slot [E / Scroll Up / forward crank].
    /// Phase 2 (Lowering): unwind winch down into RAM_Slot_SnapZone [Q / Scroll Down / reverse crank],
    /// gated until RAM_Latch_Dust_Task is cleaned.
    /// </summary>
    public class VRRamWinch : MonoBehaviour
    {
        [Header("Winch Components")]
        [SerializeField] private Grabbable crankGrabbable;
        [SerializeField] private Transform crankPivot;
        [SerializeField] private Transform drumVisual;
        [SerializeField] private Transform mastPulleyAnchor;
        [SerializeField] private Transform pulleyAnchor;
        [SerializeField] private Transform cableOrigin;
        [SerializeField] private LineRenderer cableRenderer;
        [SerializeField] private Renderer handleRenderer;
        [SerializeField] private Text progressLabel;

        [Header("Linked Tasks")]
        [SerializeField] private SnapZone ramSlotSnapZone;
        [SerializeField] private VRSnapRepairTask smallRamTask;
        [SerializeField] private VRDustGroupTask ramLatchDustTask;

        [Header("Two-Phase Motion Tuning")]
        [SerializeField] private float hoverHeightAboveSlot = 3.6f;
        [SerializeField] private float hoistArcExtraLift = 1.6f;
        [SerializeField] private float pcOperateRadius = 2.8f;
        [SerializeField] private float hoistHoldSpeed = 0.14f;
        [SerializeField] private float hoistScrollTick = 0.025f;
        [SerializeField] private float lowerHoldSpeed = 0.32f;
        [SerializeField] private float lowerScrollTick = 0.06f;
        [SerializeField] private float blockedDustCap = 0.55f;

        private Transform _ramTransform;
        private Vector3 _startPos;
        private Quaternion _startRot;
        private Vector3 _hoverPos;
        private Vector3 _endPos;
        private Quaternion _endRot;

        private WinchPhase _phase = WinchPhase.Idle;
        private float _hoistProgress;
        private float _lowerProgress;
        private float _lastClickProgress;
        private float _lastWarnTime = -10f;
        private bool _hasPrevHandAngle;
        private float _prevHandAngle;

        public WinchPhase Phase => _phase;
        public bool IsActivated => _phase != WinchPhase.Idle;
        public bool IsCompleted => _phase == WinchPhase.Completed;
        public float HoistProgress => _hoistProgress;
        public float LowerProgress => _lowerProgress;
        public float Progress
        {
            get
            {
                if (_phase == WinchPhase.Completed) return 1f;
                if (_phase == WinchPhase.Lowering) return 0.75f + _lowerProgress * 0.25f;
                return _hoistProgress * 0.75f;
            }
        }

        private void Start()
        {
            if (cableRenderer != null) cableRenderer.enabled = false;
            RefreshVisuals();
        }

        private void Update()
        {
            if (_phase == WinchPhase.Idle || _phase == WinchPhase.Completed || _ramTransform == null)
            {
                return;
            }

            ControllerHand hand = VRHaptics.GetHoldingHand(crankGrabbable);
            if (_phase == WinchPhase.Hoisting)
            {
                float delta = ReadHoistInput();
                if (delta > 0f)
                {
                    AdvanceHoistInternal(delta, hand);
                }
            }
            else if (_phase == WinchPhase.Lowering)
            {
                float delta = ReadLowerInput();
                if (delta > 0f)
                {
                    AdvanceLowerInternal(delta, hand);
                }
            }

            UpdateCableVisual();
        }

        public void Configure(
            Grabbable crank,
            Transform pivot,
            Transform drum,
            Transform pulley,
            Transform origin,
            LineRenderer line,
            Renderer handleRend,
            Text label,
            SnapZone snapZone,
            VRSnapRepairTask ramTask,
            VRDustGroupTask latchDust)
        {
            Configure(crank, pivot, drum, mastPulleyAnchor, pulley, origin, line, handleRend, label, snapZone, ramTask, latchDust);
        }

        public void Configure(
            Grabbable crank,
            Transform pivot,
            Transform drum,
            Transform mastPulley,
            Transform pulley,
            Transform origin,
            LineRenderer line,
            Renderer handleRend,
            Text label,
            SnapZone snapZone,
            VRSnapRepairTask ramTask,
            VRDustGroupTask latchDust)
        {
            crankGrabbable = crank;
            crankPivot = pivot;
            drumVisual = drum;
            mastPulleyAnchor = mastPulley;
            pulleyAnchor = pulley;
            cableOrigin = origin;
            cableRenderer = line;
            handleRenderer = handleRend;
            progressLabel = label;
            ramSlotSnapZone = snapZone;
            smallRamTask = ramTask;
            ramLatchDustTask = latchDust;
            RefreshVisuals();
        }

        public void ActivateForRam(Transform ramTr)
        {
            if (ramTr == null) return;
            _ramTransform = ramTr;
            _startPos = ramTr.position;
            _startRot = ramTr.rotation;
            _endPos = ramSlotSnapZone != null ? ramSlotSnapZone.transform.position : _startPos;
            _endRot = ramSlotSnapZone != null ? ramSlotSnapZone.transform.rotation : _startRot;
            _hoverPos = _endPos + Vector3.up * hoverHeightAboveSlot;

            _phase = WinchPhase.Hoisting;
            _hoistProgress = 0f;
            _lowerProgress = 0f;
            _lastClickProgress = 0f;
            _hasPrevHandAngle = false;

            if (cableRenderer != null)
            {
                cableRenderer.positionCount = mastPulleyAnchor != null ? 4 : 3;
                cableRenderer.enabled = true;
            }

            UpdateCableVisual();
            RefreshVisuals();
        }

        public bool AdvanceWinchForTest(float amount)
        {
            if (_phase == WinchPhase.Hoisting)
            {
                return AdvanceHoistForTest(amount);
            }
            if (_phase == WinchPhase.Lowering)
            {
                return AdvanceLowerForTest(amount);
            }
            return _phase == WinchPhase.Completed;
        }

        public bool AdvanceHoistForTest(float amount)
        {
            if (_phase != WinchPhase.Hoisting) return _phase == WinchPhase.Lowering || _phase == WinchPhase.Completed;
            AdvanceHoistInternal(Mathf.Max(0f, amount), ControllerHand.None);
            return _phase == WinchPhase.Lowering;
        }

        public bool AdvanceLowerForTest(float amount)
        {
            if (_phase != WinchPhase.Lowering) return _phase == WinchPhase.Completed;
            AdvanceLowerInternal(Mathf.Max(0f, amount), ControllerHand.None);
            return _phase == WinchPhase.Completed;
        }

        private float ReadHoistInput()
        {
            float delta = 0f;

            if (crankGrabbable != null && crankGrabbable.BeingHeld)
            {
                float dAng = ReadVrCrankAngleDelta();
                if (dAng > 0.01f)
                {
                    delta += dAng / 2880f; // 8 full turns forward
                }

                if (InputBridge.Instance != null)
                {
                    var hand = VRHaptics.GetHoldingHand(crankGrabbable);
                    bool trig = (hand == ControllerHand.Right && InputBridge.Instance.RightTrigger > 0.2f)
                             || (hand == ControllerHand.Left && InputBridge.Instance.LeftTrigger > 0.2f);
                    if (trig)
                    {
                        delta += hoistHoldSpeed * Time.deltaTime;
                    }
                }
            }
            else
            {
                _hasPrevHandAngle = false;
            }

            if (CanOperateFromPc())
            {
                if (IsKeyHeld(isEKey: true))
                {
                    delta += hoistHoldSpeed * Time.deltaTime;
                }

                float scroll = ReadMouseScrollSign();
                if (scroll > 0f)
                {
                    delta += hoistScrollTick;
                }
            }

            return delta;
        }

        private float ReadLowerInput()
        {
            float delta = 0f;

            if (crankGrabbable != null && crankGrabbable.BeingHeld)
            {
                float dAng = ReadVrCrankAngleDelta();
                if (dAng < -0.01f)
                {
                    delta += Mathf.Abs(dAng) / 1080f; // 3 full turns in reverse
                }

                if (InputBridge.Instance != null)
                {
                    var hand = VRHaptics.GetHoldingHand(crankGrabbable);
                    bool unwindBtn = (hand == ControllerHand.Right && InputBridge.Instance.AButton)
                                  || (hand == ControllerHand.Left && InputBridge.Instance.XButton);
                    if (unwindBtn)
                    {
                        delta += lowerHoldSpeed * Time.deltaTime;
                    }
                }
            }
            else
            {
                _hasPrevHandAngle = false;
            }

            if (CanOperateFromPc())
            {
                if (IsKeyHeld(isEKey: false))
                {
                    delta += lowerHoldSpeed * Time.deltaTime;
                }

                float scroll = ReadMouseScrollSign();
                if (scroll < 0f)
                {
                    delta += lowerScrollTick;
                }
            }

            return delta;
        }

        private float ReadVrCrankAngleDelta()
        {
            Grabber primary = crankGrabbable.GetPrimaryGrabber();
            if (primary == null || crankPivot == null) return 0f;

            Vector3 localPos = crankPivot.InverseTransformPoint(primary.transform.position);
            float ang = Mathf.Atan2(localPos.y, localPos.z) * Mathf.Rad2Deg;
            float dAng = 0f;
            if (_hasPrevHandAngle)
            {
                dAng = Mathf.DeltaAngle(_prevHandAngle, ang);
            }
            _prevHandAngle = ang;
            _hasPrevHandAngle = true;
            return dAng;
        }

        private bool CanOperateFromPc()
        {
            bool isSmall = PCRepairGameManager.Instance == null || PCRepairGameManager.Instance.CurrentScaleMode == PlayerScaleMode.SmallFixik;
            bool nearWinch = isSmall && Camera.main != null && crankPivot != null
                && Vector3.Distance(Camera.main.transform.position, crankPivot.position) <= pcOperateRadius;
            return nearWinch || (crankGrabbable != null && crankGrabbable.BeingHeld);
        }

        private void AdvanceHoistInternal(float deltaProgress, ControllerHand hapticsHand)
        {
            float next = Mathf.Clamp01(_hoistProgress + deltaProgress);
            float applied = next - _hoistProgress;
            _hoistProgress = next;

            if (applied > 0.0001f)
            {
                float spinDeg = applied * 2880f;
                if (crankPivot != null) crankPivot.Rotate(Vector3.right, spinDeg, Space.Self);
                if (drumVisual != null) drumVisual.Rotate(Vector3.right, spinDeg, Space.Self);

                ApplyHoistPosition(_hoistProgress);

                if (_hoistProgress - _lastClickProgress >= 0.05f)
                {
                    _lastClickProgress = _hoistProgress;
                    ProceduralAudio.Instance.PlayClick();
                    if (hapticsHand != ControllerHand.None)
                    {
                        VRHaptics.Pulse(hapticsHand, 0.45f, 0.35f, 0.04f);
                    }
                }
            }

            if (_hoistProgress >= 1f)
            {
                _phase = WinchPhase.Lowering;
                _lowerProgress = 0f;
                _lastClickProgress = 0f;
                ApplyLowerPosition(0f);
                ProceduralAudio.Instance.PlayClick();
                VRHaptics.PulseBoth(0.55f, 0.45f, 0.08f);
                PCRepairGameManager.Instance?.NotifyRepairProgress(
                    "ОЗУ над слотом! Раскрути лебёдку вниз [Q / Колёсико вниз]");
            }
            else
            {
                PCRepairGameManager.Instance?.NotifyRepairProgress();
            }

            RefreshVisuals();
        }

        private void AdvanceLowerInternal(float deltaProgress, ControllerHand hapticsHand)
        {
            float next = Mathf.Clamp01(_lowerProgress + deltaProgress);

            bool dustBlocked = ramLatchDustTask != null && !ramLatchDustTask.IsCompleted;
            if (dustBlocked && next > blockedDustCap)
            {
                next = blockedDustCap;
                if (Time.unscaledTime - _lastWarnTime > 1.5f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    ProceduralAudio.Instance.PlayClick();
                    PCRepairGameManager.Instance?.NotifyRepairProgress(
                        "Слот ОЗУ заедает: убери пыль под защёлкой!", true);
                }
            }

            float applied = next - _lowerProgress;
            _lowerProgress = next;

            if (applied > 0.0001f)
            {
                float spinDeg = -applied * 1080f;
                if (crankPivot != null) crankPivot.Rotate(Vector3.right, spinDeg, Space.Self);
                if (drumVisual != null) drumVisual.Rotate(Vector3.right, spinDeg, Space.Self);

                ApplyLowerPosition(_lowerProgress);

                if (_lowerProgress - _lastClickProgress >= 0.12f)
                {
                    _lastClickProgress = _lowerProgress;
                    ProceduralAudio.Instance.PlayClick();
                    if (hapticsHand != ControllerHand.None)
                    {
                        VRHaptics.Pulse(hapticsHand, 0.45f, 0.35f, 0.04f);
                    }
                }
            }

            RefreshVisuals();

            if (_lowerProgress >= 1f && !dustBlocked)
            {
                CompleteWinch();
            }
            else
            {
                PCRepairGameManager.Instance?.NotifyRepairProgress();
            }
        }

        private void ApplyHoistPosition(float t)
        {
            if (_ramTransform == null) return;
            float smoothT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            Vector3 p = Vector3.Lerp(_startPos, _hoverPos, smoothT);
            p.y += Mathf.Sin(smoothT * Mathf.PI) * hoistArcExtraLift;
            _ramTransform.position = p;
            _ramTransform.rotation = Quaternion.Slerp(_startRot, _endRot, smoothT);
        }

        private void ApplyLowerPosition(float t)
        {
            if (_ramTransform == null) return;
            float smoothT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            _ramTransform.position = Vector3.Lerp(_hoverPos, _endPos, smoothT);
            _ramTransform.rotation = _endRot;
        }

        private void CompleteWinch()
        {
            _phase = WinchPhase.Completed;
            _hoistProgress = 1f;
            _lowerProgress = 1f;

            if (_ramTransform != null)
            {
                _ramTransform.position = _endPos;
                _ramTransform.rotation = _endRot;
            }

            if (cableRenderer != null)
            {
                cableRenderer.enabled = false;
            }

            if (crankGrabbable != null && crankGrabbable.BeingHeld)
            {
                crankGrabbable.DropItem(false, true);
            }

            if (smallRamTask != null)
            {
                smallRamTask.CompleteFromWinch();
            }

            RefreshVisuals();
            ProceduralAudio.Instance.PlaySuccess();
            VRHaptics.PulseBoth(0.85f, 0.7f, 0.16f);
        }

        private void UpdateCableVisual()
        {
            if (cableRenderer == null || !cableRenderer.enabled || _ramTransform == null) return;
            Vector3 p0 = cableOrigin != null ? cableOrigin.position : transform.position + Vector3.up * 1.1f;
            Vector3 pTop = _ramTransform.position + Vector3.up * 2.15f;
            if (mastPulleyAnchor != null)
            {
                cableRenderer.positionCount = 4;
                Vector3 p1 = mastPulleyAnchor.position;
                Vector3 p2 = pulleyAnchor != null ? pulleyAnchor.position : p1;
                cableRenderer.SetPosition(0, p0);
                cableRenderer.SetPosition(1, p1);
                cableRenderer.SetPosition(2, p2);
                cableRenderer.SetPosition(3, pTop);
            }
            else
            {
                cableRenderer.positionCount = 3;
                Vector3 p1 = pulleyAnchor != null ? pulleyAnchor.position : p0 + Vector3.up * 3.5f;
                cableRenderer.SetPosition(0, p0);
                cableRenderer.SetPosition(1, p1);
                cableRenderer.SetPosition(2, pTop);
            }
        }

        private void RefreshVisuals()
        {
            if (progressLabel != null)
            {
                switch (_phase)
                {
                    case WinchPhase.Completed:
                        progressLabel.text = "ЛЕБЁДКА ОЗУ\nЗАТЯНУТА ✓";
                        break;
                    case WinchPhase.Hoisting:
                        progressLabel.text = $"ПОДТЯНИ К СЛОТУ\n{Mathf.RoundToInt(_hoistProgress * 100f)}% [E / Колёсико ↑]";
                        break;
                    case WinchPhase.Lowering:
                        progressLabel.text = $"ОПУСТИ В СЛОТ\n{Mathf.RoundToInt(_lowerProgress * 100f)}% [Q / Колёсико ↓]";
                        break;
                    default:
                        progressLabel.text = "ЛЕБЁДКА ОЗУ\n(Ждёт ОЗУ)";
                        break;
                }
            }

            if (handleRenderer != null)
            {
                Material mat = Application.isPlaying ? handleRenderer.material : handleRenderer.sharedMaterial;
                if (mat != null)
                {
                    Color c;
                    if (_phase == WinchPhase.Completed)
                    {
                        c = new Color(0.15f, 0.95f, 0.45f);
                    }
                    else if (_phase == WinchPhase.Hoisting)
                    {
                        c = new Color(1.0f, 0.78f, 0.12f);
                    }
                    else if (_phase == WinchPhase.Lowering)
                    {
                        c = new Color(0.18f, 0.88f, 1.0f);
                    }
                    else
                    {
                        c = new Color(0.35f, 0.4f, 0.45f);
                    }
                    mat.color = c;
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", (_phase == WinchPhase.Hoisting || _phase == WinchPhase.Lowering) ? c * 1.2f : Color.black);
                }
            }
        }

        private static bool IsKeyHeld(bool isEKey)
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                bool held = isEKey
                    ? UnityEngine.InputSystem.Keyboard.current.eKey.isPressed
                    : UnityEngine.InputSystem.Keyboard.current.qKey.isPressed;
                if (held) return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(isEKey ? KeyCode.E : KeyCode.Q))
            {
                return true;
            }
#endif
            return false;
        }

        private static float ReadMouseScrollSign()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null)
            {
                float y = UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(y) > 0.01f) return Mathf.Sign(y);
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            float legacyY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(legacyY) > 0.01f) return Mathf.Sign(legacyY);
#endif
            return 0f;
        }
    }
}
