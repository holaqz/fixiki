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
        private Grabber _proximityCrankGrabber;
        private readonly System.Collections.Generic.List<Grabber> _allGrabbers = new System.Collections.Generic.List<Grabber>();
        private float _nextGrabberScanTime;
        private VRTeleportBeaconFlag _beaconFlag;
        private VRPomogator _pomogator;
        private Grabbable _collapsedWinchPack;
        private Material _packMat;
        private Material _handleMat;
        private bool _handleEmissionEnabled;
        private bool _isDismantled;
        private float _dismantleReadyTime = -10f;
        private bool _waitHandReleaseForDismantle;
        private static readonly int HandleEmissionColorId = Shader.PropertyToID("_EmissionColor");

        public WinchPhase Phase => _phase;
        public bool IsActivated => _phase != WinchPhase.Idle;
        public bool IsCompleted => _phase == WinchPhase.Completed;
        public bool IsDismantled => _isDismantled;
        public Grabbable CollapsedWinchPack => _collapsedWinchPack;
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
            if (progressLabel != null)
            {
                Canvas c = progressLabel.GetComponentInParent<Canvas>();
                if (c != null) c.gameObject.SetActive(false);
            }
            EnsureCrankGrabbableSetup();
            RefreshVisuals();
        }

        private void EnsureCrankGrabbableSetup()
        {
            if (crankGrabbable == null) return;
            crankGrabbable.GrabButton = GrabButton.Grip;
            crankGrabbable.Grabtype = HoldType.HoldDown;
            crankGrabbable.GrabPhysics = GrabPhysics.None;
            crankGrabbable.GrabMechanic = GrabType.Precise;
            crankGrabbable.RemoteGrabbable = true;
            crankGrabbable.RemoteGrabDistance = 1.2f;
            crankGrabbable.ParentToHands = false;
            crankGrabbable.ParentHandModel = false;
            crankGrabbable.CanBeSnappedToSnapZone = false;
            int grabLayer = LayerMask.NameToLayer("Grabbable");
            if (grabLayer >= 0) crankGrabbable.gameObject.layer = grabLayer;
            var cap = crankGrabbable.GetComponent<CapsuleCollider>();
            if (cap != null)
            {
                cap.radius = 1.8f;
                cap.height = 4.2f;
            }
        }

        private void Update()
        {
            if (_phase == WinchPhase.Completed && !_isDismantled)
            {
                if (handleRenderer != null)
                {
                    if (_handleMat == null)
                    {
                        _handleMat = Application.isPlaying ? handleRenderer.material : handleRenderer.sharedMaterial;
                    }
                    if (_handleMat != null)
                    {
                        if (!_handleEmissionEnabled)
                        {
                            _handleMat.EnableKeyword("_EMISSION");
                            _handleEmissionEnabled = true;
                        }
                        float pulse = 0.6f + 0.7f * (0.5f + 0.5f * Mathf.Sin(Time.time * 5.0f));
                        _handleMat.SetColor(HandleEmissionColorId, new Color(0.18f, 0.88f, 1.0f) * pulse);
                    }
                }
                Grabber activeDismantleGrab = GetActiveCrankGrabber();
                bool anyGrab = (crankGrabbable != null && crankGrabbable.BeingHeld) || activeDismantleGrab != null;
                if (_waitHandReleaseForDismantle)
                {
                    if (!anyGrab) _waitHandReleaseForDismantle = false;
                }
                else if (Time.unscaledTime >= _dismantleReadyTime)
                {
                    bool pcPress = CanOperateFromPc() && WasEKeyPressedThisFrame();
                    if (anyGrab || pcPress)
                    {
                        DismantleWinch();
                    }
                }
                return;
            }

            if (_phase == WinchPhase.Idle || _phase == WinchPhase.Completed || _ramTransform == null)
            {
                return;
            }

            Grabber activeGrabber = GetActiveCrankGrabber();
            ControllerHand hand = activeGrabber != null ? activeGrabber.HandSide : VRHaptics.GetHoldingHand(crankGrabbable);
            if (_phase == WinchPhase.Hoisting)
            {
                float delta = ReadHoistInput(activeGrabber);
                if (delta > 0f)
                {
                    AdvanceHoistInternal(delta, hand);
                }
            }
            else if (_phase == WinchPhase.Lowering)
            {
                float delta = ReadLowerInput(activeGrabber);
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
            _handleMat = null;
            _handleEmissionEnabled = false;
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

        private Grabber GetActiveCrankGrabber()
        {
            if (crankGrabbable != null && crankGrabbable.BeingHeld)
            {
                _proximityCrankGrabber = null;
                return crankGrabbable.GetPrimaryGrabber();
            }

            if (Time.unscaledTime >= _nextGrabberScanTime && _allGrabbers.Count < 2)
            {
                _nextGrabberScanTime = Time.unscaledTime + 1.5f;
                _allGrabbers.Clear();
                var found = FindObjectsByType<Grabber>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null) _allGrabbers.Add(found[i]);
                }
            }

            if (crankGrabbable == null || InputBridge.Instance == null)
            {
                _proximityCrankGrabber = null;
                return null;
            }

            if (_proximityCrankGrabber != null)
            {
                bool stillHeld = _proximityCrankGrabber.gameObject.activeInHierarchy &&
                                 !_proximityCrankGrabber.HoldingItem &&
                                 IsHandGripOrTriggerHeld(_proximityCrankGrabber.HandSide) &&
                                 Vector3.Distance(_proximityCrankGrabber.transform.position, crankGrabbable.transform.position) <= 0.65f;
                if (!stillHeld) _proximityCrankGrabber = null;
                else return _proximityCrankGrabber;
            }

            for (int i = 0; i < _allGrabbers.Count; i++)
            {
                Grabber g = _allGrabbers[i];
                if (g == null || !g.gameObject.activeInHierarchy || g.HoldingItem) continue;
                if (!IsHandGripOrTriggerHeld(g.HandSide)) continue;
                if (Vector3.Distance(g.transform.position, crankGrabbable.transform.position) <= 0.36f)
                {
                    _proximityCrankGrabber = g;
                    _hasPrevHandAngle = false;
                    return g;
                }
            }
            return null;
        }

        private static bool IsHandGripOrTriggerHeld(ControllerHand hand)
        {
            if (InputBridge.Instance == null) return false;
            if (hand == ControllerHand.Right) return InputBridge.Instance.RightGrip > 0.35f || InputBridge.Instance.RightTrigger > 0.35f;
            if (hand == ControllerHand.Left) return InputBridge.Instance.LeftGrip > 0.35f || InputBridge.Instance.LeftTrigger > 0.35f;
            return false;
        }

        private float ReadHoistInput(Grabber activeGrabber)
        {
            float delta = 0f;

            if (activeGrabber != null)
            {
                float dAng = ReadVrCrankAngleDelta(activeGrabber);
                if (dAng > 0.01f)
                {
                    delta += dAng / 1440f; // 4 full turns forward
                }

                if (InputBridge.Instance != null)
                {
                    var hand = activeGrabber.HandSide;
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

        private float ReadLowerInput(Grabber activeGrabber)
        {
            float delta = 0f;

            if (activeGrabber != null)
            {
                float dAng = ReadVrCrankAngleDelta(activeGrabber);
                if (dAng < -0.01f)
                {
                    delta += Mathf.Abs(dAng) / 720f; // 2 full turns in reverse
                }

                if (InputBridge.Instance != null)
                {
                    var hand = activeGrabber.HandSide;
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

        private float ReadVrCrankAngleDelta(Grabber activeGrabber)
        {
            if (activeGrabber == null || crankPivot == null) return 0f;

            // Measure hand angle in the STATIONARY winch frame (crankPivot.parent), NOT inside rotating crankPivot!
            Transform frame = crankPivot.parent != null ? crankPivot.parent : transform;
            Vector3 rel = frame.InverseTransformPoint(activeGrabber.transform.position) - crankPivot.localPosition;
            float ang = Mathf.Atan2(rel.z, rel.y) * Mathf.Rad2Deg;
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
            float range = Mathf.Max(pcOperateRadius, 3.2f);
            bool nearWinch = false;
            if (isSmall && Camera.main != null)
            {
                Vector3 camPos = Camera.main.transform.position;
                if (crankPivot != null && Vector3.Distance(camPos, crankPivot.position) <= range)
                    nearWinch = true;
                else if (Vector3.Distance(camPos, transform.position) <= range)
                    nearWinch = true;
            }
            return nearWinch || (crankGrabbable != null && crankGrabbable.BeingHeld);
        }

        private void AdvanceHoistInternal(float deltaProgress, ControllerHand hapticsHand)
        {
            float next = Mathf.Clamp01(_hoistProgress + deltaProgress);
            float applied = next - _hoistProgress;
            _hoistProgress = next;

            if (applied > 0.0001f)
            {
                float spinDeg = applied * 1440f;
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

            RefreshVisuals();
        }

        private void AdvanceLowerInternal(float deltaProgress, ControllerHand hapticsHand)
        {
            float next = Mathf.Clamp01(_lowerProgress + deltaProgress);

            bool dustBlocked = ramLatchDustTask != null && !ramLatchDustTask.IsCompleted;
            if (dustBlocked && next > blockedDustCap)
            {
                next = blockedDustCap;
                if (Time.unscaledTime - _lastWarnTime > 3.2f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    if (_pomogator == null) _pomogator = FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
                    Vector3 dustPos = ramLatchDustTask != null ? ramLatchDustTask.transform.position : transform.position;
                    _pomogator?.ShowDiagnosticReading("! ПЫЛЬ !\nВ СЛОТЕ", new Color(1.0f, 0.56f, 0.14f), 3.2f, dustPos);
                    if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayErrorBuzz();
                    VRHaptics.PulseBoth(0.45f, 0.35f, 0.08f);
                    PCRepairGameManager.Instance?.NotifyRepairProgress(
                        "Слот ОЗУ заедает: убери пыль под защёлкой!", true);
                }
            }

            float applied = next - _lowerProgress;
            _lowerProgress = next;

            if (applied > 0.0001f)
            {
                float spinDeg = -applied * 720f;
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
            _dismantleReadyTime = Time.unscaledTime + 0.65f;
            _waitHandReleaseForDismantle = true;
            _proximityCrankGrabber = null;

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

            if (_beaconFlag == null)
            {
                _beaconFlag = FindFirstObjectByType<VRTeleportBeaconFlag>(FindObjectsInactive.Include);
            }
            _beaconFlag?.UnlockForCleanup();

            if (crankGrabbable != null)
            {
                crankGrabbable.enabled = true;
            }

            RefreshVisuals();
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.85f, 0.7f, 0.16f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("ОЗУ в слоте! Схвати рукоять лебёдки, чтобы свернуть её");
        }

        public bool ForceDismantleForTest()
        {
            if (_isDismantled) return true;
            if (_phase != WinchPhase.Completed) return false;
            DismantleWinch();
            return _isDismantled;
        }

        private void DismantleWinch()
        {
            if (_isDismantled) return;
            _isDismantled = true;

            if (crankGrabbable != null && crankGrabbable.BeingHeld)
            {
                crankGrabbable.DropItem(false, true);
            }
            if (cableRenderer != null)
            {
                cableRenderer.enabled = false;
            }

            Vector3 spawnPos = transform.position + Vector3.up * 0.45f;
            GameObject pack = new GameObject("VR_Collapsed_Winch_Pack");
            pack.transform.position = spawnPos;
            int grabLayer = LayerMask.NameToLayer("Grabbable");
            if (grabLayer >= 0) pack.layer = grabLayer;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Pack_Body";
            body.transform.SetParent(pack.transform, false);
            body.transform.localScale = new Vector3(0.42f, 0.24f, 0.34f);
            var bodyCol = body.GetComponent<Collider>();
            if (bodyCol != null) Destroy(bodyCol);
            var bodyRend = body.GetComponent<Renderer>();
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (bodyRend != null && lit != null)
            {
                _packMat = new Material(lit);
                _packMat.color = new Color(0.95f, 0.68f, 0.16f);
                if (_packMat.HasProperty("_BaseColor")) _packMat.SetColor("_BaseColor", _packMat.color);
                if (_packMat.HasProperty("_Metallic")) _packMat.SetFloat("_Metallic", 0.55f);
                bodyRend.sharedMaterial = _packMat;
            }

            var spool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spool.name = "Pack_Spool";
            spool.transform.SetParent(pack.transform, false);
            spool.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            spool.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            spool.transform.localScale = new Vector3(0.18f, 0.14f, 0.18f);
            var spoolCol = spool.GetComponent<Collider>();
            if (spoolCol != null) Destroy(spoolCol);

            var col = pack.AddComponent<BoxCollider>();
            col.size = new Vector3(0.48f, 0.36f, 0.40f);
            var rb = pack.AddComponent<Rigidbody>();
            rb.mass = 0.6f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.useGravity = true;
            rb.isKinematic = false;

            var grab = pack.AddComponent<Grabbable>();
            grab.GrabButton = GrabButton.Grip;
            grab.Grabtype = HoldType.HoldDown;
            grab.GrabPhysics = GrabPhysics.Kinematic;
            grab.ParentToHands = false;
            grab.GrabMechanic = GrabType.Precise;
            grab.RemoteGrabbable = true;
            grab.RemoteGrabDistance = 2.0f;
            grab.CanBeSnappedToSnapZone = true;
            grab.ForceDisableKinematicOnDrop = true;

            var tag = pack.AddComponent<VRDisposableItemTag>();
            tag.category = DisposableCategory.CollapsedWinch;
            tag.displayName = "свёрнутая лебёдка";
            _collapsedWinchPack = grab;

            var mgr = PCRepairGameManager.Instance;
            mgr?.CleanupManager?.RegisterDisposable(pack, DisposableCategory.CollapsedWinch, "свёрнутая лебёдка");
            FindFirstObjectByType<VRItemSafetyRespawn>()?.RegisterItem(grab);

            // Hide winch frame visuals now that it is folded into a pack
            for (int i = 0; i < transform.childCount; i++)
            {
                transform.GetChild(i).gameObject.SetActive(false);
            }

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.6f, 0.5f, 0.10f);
            mgr?.NotifyRepairProgress("Лебёдка свёрнута — положи в капсулу ЗИП и закрой дверь!");
        }

        private void OnDestroy()
        {
            if (_packMat != null)
            {
                Destroy(_packMat);
                _packMat = null;
            }
        }

        private static bool WasEKeyPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
            return false;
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

        private WinchPhase _lastVisualPhase = (WinchPhase)(-1);
        private int _lastVisualPct = -1;
        private bool _lastVisualDismantled;
        private Material _cachedHandleMat;

        private void RefreshVisuals()
        {
            int curPct = _phase == WinchPhase.Hoisting
                ? Mathf.RoundToInt(_hoistProgress * 100f)
                : (_phase == WinchPhase.Lowering ? Mathf.RoundToInt(_lowerProgress * 100f) : -1);

            if (_phase == _lastVisualPhase && curPct == _lastVisualPct && _isDismantled == _lastVisualDismantled)
            {
                return;
            }
            bool phaseChanged = _phase != _lastVisualPhase;
            _lastVisualPhase = _phase;
            _lastVisualPct = curPct;
            _lastVisualDismantled = _isDismantled;

            if (progressLabel != null && progressLabel.gameObject.activeInHierarchy)
            {
                switch (_phase)
                {
                    case WinchPhase.Completed:
                        progressLabel.text = _isDismantled
                            ? "ЛЕБЁДКА СВЁРНУТА"
                            : "ЛЕБЁДКА ОЗУ ✓\nСверни [E / Захват]";
                        break;
                    case WinchPhase.Hoisting:
                        progressLabel.text = $"ПОДТЯНИ К СЛОТУ\n{curPct}% [E / Колёсико ↑]";
                        break;
                    case WinchPhase.Lowering:
                        progressLabel.text = $"ОПУСТИ В СЛОТ\n{curPct}% [Q / Колёсико ↓]";
                        progressLabel.color = Color.white;
                        break;
                    default:
                        progressLabel.text = "ЛЕБЁДКА ОЗУ\n(Ждёт ОЗУ)";
                        break;
                }
            }

            if (phaseChanged && handleRenderer != null)
            {
                if (_cachedHandleMat == null)
                {
                    _cachedHandleMat = Application.isPlaying ? handleRenderer.material : handleRenderer.sharedMaterial;
                }
                if (_cachedHandleMat != null)
                {
                    Color c;
                    if (_phase == WinchPhase.Completed)
                    {
                        c = new Color(0.18f, 0.88f, 1.0f);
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
                    _cachedHandleMat.color = c;
                    _cachedHandleMat.EnableKeyword("_EMISSION");
                    _cachedHandleMat.SetColor("_EmissionColor", (_phase == WinchPhase.Hoisting || _phase == WinchPhase.Lowering) ? c * 1.2f : Color.black);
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
