using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Simple physical hinged door that stays bolted while locked and then opens/closes
    /// naturally when pushed by VR/simulator hands, the player's body, or [E] on PC.
    /// Assumes the door leaf extends along hingePivot's local +X [0..doorWidth] with faces at ±Z.
    /// </summary>
    public class VRHingedDoor : MonoBehaviour
    {
        [Header("Hinge & Limits")]
        [SerializeField] private Transform hingePivot;
        [SerializeField] private float minAngle = 0f;
        [SerializeField] private float maxAngle = 105f;
        [SerializeField] private float doorWidth = 3.84f;
        [SerializeField] private float doorHeight = 4.16f;
        [SerializeField] private float panelHalfThickness = 0.08f;

        [Header("Motion Feel")]
        [SerializeField] private float damping = 4.2f;
        [SerializeField] private float unlockKickAngleSpeed = 95f;
        [SerializeField] private float pcInteractRadius = 3.4f;
        [SerializeField] private bool startLocked = true;

        [Header("Pull Handle (Simple Shop-Style Door)")]
        [SerializeField] private Transform handleTransform;
        [SerializeField] private float handleGrabRadius = 0.38f;
        [SerializeField] private Renderer handleRenderer;

        private Quaternion _closedLocalRot;
        private float _currentAngle;
        private float _angularVelocity;
        private bool _wasNearClosed = true;

        private Grabber _activePullGrabber;
        private float _grabAngleOffset;
        private MaterialPropertyBlock _handleMpb;
        private float _pcHoverUntil = -1f;
        private bool _lastHandleHighlight;
        private Color _baseHandleColor = new Color(0.95f, 0.46f, 0.10f);
        private bool _baseHandleColorCached;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly List<Grabber> _grabbers = new List<Grabber>();
        private readonly Dictionary<Grabber, Vector3> _prevGrabberWorldPos = new Dictionary<Grabber, Vector3>();
        private readonly Dictionary<Grabber, int> _grabberSide = new Dictionary<Grabber, int>();
        private readonly RaycastHit[] _pcLatchHits = new RaycastHit[16];
        private float _lastScanTime = -10f;
        private float _lastLockedAttemptTime = -10f;
        private BNGPlayerController _playerCtrl;
        private Vector3 _prevPlayerPos;
        private bool _hasPrevPlayerPos;

        public event System.Action OnLockedInteractAttempt;

        public bool IsLocked { get; private set; }
        public float CurrentAngle => _currentAngle;
        public bool HasHandle => handleTransform != null;
        public bool IsBeingPulled => _activePullGrabber != null;
        public float MinAngle => minAngle;
        public float MaxAngle => maxAngle;

        private void Awake()
        {
            if (hingePivot == null) hingePivot = transform;
            _closedLocalRot = hingePivot.localRotation;
            _currentAngle = 0f;
            IsLocked = startLocked;
        }

        private void Start()
        {
            RefreshActors(force: true);
        }

        public void Configure(
            Transform pivot,
            float minDeg,
            float maxDeg,
            float width,
            float height,
            float halfThickness,
            float kickSpeed,
            bool locked = true)
        {
            hingePivot = pivot != null ? pivot : transform;
            minAngle = Mathf.Min(minDeg, maxDeg);
            maxAngle = Mathf.Max(minDeg, maxDeg);
            doorWidth = Mathf.Max(0.2f, width);
            doorHeight = Mathf.Max(0.2f, height);
            panelHalfThickness = Mathf.Max(0.01f, halfThickness);
            unlockKickAngleSpeed = kickSpeed;
            startLocked = locked;

            _closedLocalRot = hingePivot.localRotation;
            _currentAngle = 0f;
            _angularVelocity = 0f;
            IsLocked = locked;
        }

        public void ConfigureHandle(Transform handle, Renderer rend = null, float grabRadius = 0.38f)
        {
            handleTransform = handle;
            handleRenderer = rend;
            handleGrabRadius = Mathf.Max(0.18f, grabRadius);
            _baseHandleColorCached = false;
            CacheBaseHandleColor();
            if (_handleMpb == null) _handleMpb = new MaterialPropertyBlock();
            ApplyHandleHighlight(false);
        }

        public void SetUnlockKickSpeed(float kickDegPerSec)
        {
            unlockKickAngleSpeed = kickDegPerSec;
        }

        public void SetLockState(bool locked)
        {
            IsLocked = locked;
            _activePullGrabber = null;
            if (locked)
            {
                _currentAngle = 0f;
                _angularVelocity = 0f;
                if (hingePivot != null) hingePivot.localRotation = _closedLocalRot;
                ApplyHandleHighlight(false);
            }
        }

        public void SetAngleImmediateForTest(float angleDeg)
        {
            if (hingePivot == null) return;
            IsLocked = false;
            _currentAngle = Mathf.Clamp(angleDeg, minAngle, maxAngle);
            _angularVelocity = 0f;
            ClampAndApplyRotation();
        }

        public void UnlockDoor()
        {
            if (!IsLocked) return;
            IsLocked = false;
            _angularVelocity = unlockKickAngleSpeed;
        }

        private float _lastAppliedAngle = float.NaN;
        private Camera _cachedCam;

        private Camera GetMainCamera()
        {
            if (_cachedCam == null || !_cachedCam.isActiveAndEnabled) _cachedCam = Camera.main;
            return _cachedCam;
        }

        public void ApplyPushImpulseForTest(float degPerSec)
        {
            if (IsLocked) return;
            _angularVelocity += degPerSec;
        }

        private void Update()
        {
            if (hingePivot == null) return;
            if (IsLocked)
            {
                _currentAngle = 0f;
                _angularVelocity = 0f;
                if (float.IsNaN(_lastAppliedAngle) || Mathf.Abs(_lastAppliedAngle) > 0.001f)
                {
                    hingePivot.localRotation = _closedLocalRot;
                    _lastAppliedAngle = 0f;
                }
                CheckLockedInteractAttempt();
                return;
            }

            if ((_grabbers.Count == 0 || _playerCtrl == null) && Time.unscaledTime - _lastScanTime > 2.0f)
            {
                RefreshActors(force: false);
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.00001f) return;

            bool pulling = HandlePullGrab(dt);
            if (!pulling)
            {
                HandleHandPushes(dt);
                HandleBodyPush(dt);
            }
            HandlePcFallback();
            UpdateHandleVisual(pulling);

            // Integrate angular velocity with smooth rotational damping when not actively held by handle
            if (!pulling)
            {
                _currentAngle += _angularVelocity * dt;
                _angularVelocity *= Mathf.Exp(-damping * dt);
                if (Mathf.Abs(_angularVelocity) < 0.25f) _angularVelocity = 0f;
            }

            ClampAndApplyRotation();
        }

        private bool HandlePullGrab(float dt)
        {
            if (handleTransform == null)
            {
                _activePullGrabber = null;
                return false;
            }

            Quaternion closedWorldRot = hingePivot.parent != null
                ? hingePivot.parent.rotation * _closedLocalRot
                : _closedLocalRot;
            Vector3 closedRight = closedWorldRot * Vector3.right;
            Vector3 closedFwd = closedWorldRot * Vector3.forward;

            // Start grab when an empty hand near the handle presses Grip/Trigger
            if (_activePullGrabber == null)
            {
                for (int i = 0; i < _grabbers.Count; i++)
                {
                    Grabber g = _grabbers[i];
                    if (g == null || !g.gameObject.activeInHierarchy || g.HoldingItem) continue;
                    if (!IsGrabberHoldingButton(g)) continue;

                    float dHandle = Vector3.Distance(g.transform.position, handleTransform.position);
                    if (dHandle <= handleGrabRadius)
                    {
                        // Yield priority to nearby Supply Latches so relatching a closed capsule door never yanks the door open
                        bool closerToLatch = false;
                        var latches = GetComponentsInChildren<VRSupplyLatch>(false);
                        for (int li = 0; li < latches.Length; li++)
                        {
                            if (latches[li] != null && Vector3.Distance(g.transform.position, latches[li].transform.position) < dHandle)
                            {
                                closerToLatch = true;
                                break;
                            }
                        }
                        if (closerToLatch) continue;

                        Vector3 toHand = g.transform.position - hingePivot.position;
                        float handPhi = Mathf.Atan2(-Vector3.Dot(toHand, closedFwd), Vector3.Dot(toHand, closedRight)) * Mathf.Rad2Deg;
                        _activePullGrabber = g;
                        _grabAngleOffset = Mathf.DeltaAngle(handPhi, _currentAngle);
                        VRHaptics.Pulse(g.HandSide, 0.30f, 0.25f, 0.03f);
                        break;
                    }
                }
            }

            if (_activePullGrabber == null) return false;

            // Release if button released, hand grabbed something else, or pulled way past reach
            if (!_activePullGrabber.gameObject.activeInHierarchy ||
                _activePullGrabber.HoldingItem ||
                !IsGrabberHoldingButton(_activePullGrabber) ||
                Vector3.Distance(_activePullGrabber.transform.position, hingePivot.position) > Mathf.Max(doorWidth + 1.2f, 2.2f))
            {
                _activePullGrabber = null;
                return false;
            }

            Vector3 curToHand = _activePullGrabber.transform.position - hingePivot.position;
            float curPhi = Mathf.Atan2(-Vector3.Dot(curToHand, closedFwd), Vector3.Dot(curToHand, closedRight)) * Mathf.Rad2Deg;
            float rawTarget = curPhi + _grabAngleOffset;
            float delta = Mathf.DeltaAngle(_currentAngle, rawTarget);
            float desired = Mathf.Clamp(_currentAngle + delta, minAngle, maxAngle);
            float nextAngle = Mathf.MoveTowards(_currentAngle, desired, 680f * dt);
            _angularVelocity = ((nextAngle - _currentAngle) / dt) * 0.55f;
            _currentAngle = nextAngle;
            return true;
        }

        private void CacheBaseHandleColor()
        {
            if (_baseHandleColorCached || handleRenderer == null) return;
            Material m = handleRenderer.sharedMaterial;
            if (m != null)
            {
                if (m.HasProperty(BaseColorId)) _baseHandleColor = m.GetColor(BaseColorId);
                else _baseHandleColor = m.color;
            }
            _baseHandleColorCached = true;
        }

        private void UpdateHandleVisual(bool pulling)
        {
            bool nearHand = false;
            if (handleTransform != null && !pulling)
            {
                for (int i = 0; i < _grabbers.Count; i++)
                {
                    Grabber g = _grabbers[i];
                    if (g == null || !g.gameObject.activeInHierarchy || g.HoldingItem) continue;
                    if (Vector3.Distance(g.transform.position, handleTransform.position) <= handleGrabRadius)
                    {
                        nearHand = true;
                        break;
                    }
                }
            }
            bool highlight = pulling || nearHand || Time.unscaledTime <= _pcHoverUntil;
            if (highlight != _lastHandleHighlight)
            {
                _lastHandleHighlight = highlight;
                ApplyHandleHighlight(highlight);
            }
        }

        private void ApplyHandleHighlight(bool active)
        {
            if (handleRenderer == null) return;
            CacheBaseHandleColor();
            if (_handleMpb == null) _handleMpb = new MaterialPropertyBlock();
            Color col = active ? new Color(1.0f, 0.80f, 0.24f) : _baseHandleColor;
            float boost = active ? 0.85f : 0.0f;
            handleRenderer.GetPropertyBlock(_handleMpb);
            _handleMpb.SetColor(BaseColorId, col);
            _handleMpb.SetColor(ColorId, col);
            _handleMpb.SetColor(EmissionColorId, col * boost);
            handleRenderer.SetPropertyBlock(_handleMpb);
        }

        private float GetDoorCenterLocalY()
        {
            if (handleTransform != null && hingePivot != null && handleTransform.IsChildOf(hingePivot))
            {
                float hY = hingePivot.InverseTransformPoint(handleTransform.position).y;
                if (Mathf.Abs(hY) > 0.30f) return hY;
            }
            return 0f;
        }

        private void HandleHandPushes(float dt)
        {
            float touchDepth = panelHalfThickness + 0.16f;
            float grabReach = panelHalfThickness + 0.42f;
            float centerY = GetDoorCenterLocalY();

            for (int i = 0; i < _grabbers.Count; i++)
            {
                Grabber g = _grabbers[i];
                if (g == null || !g.gameObject.activeInHierarchy) continue;

                Vector3 worldPos = g.transform.position;
                Vector3 worldVel = Vector3.zero;
                if (_prevGrabberWorldPos.TryGetValue(g, out Vector3 prevWorldPos))
                {
                    worldVel = (worldPos - prevWorldPos) / dt;
                }
                _prevGrabberWorldPos[g] = worldPos;

                Vector3 localPos = hingePivot.InverseTransformPoint(worldPos);
                bool inSpan = localPos.x >= 0.08f && localPos.x <= doorWidth + 0.18f
                           && Mathf.Abs(localPos.y - centerY) <= doorHeight * 0.56f;

                if (!inSpan || Mathf.Abs(localPos.z) > grabReach)
                {
                    _grabberSide.Remove(g);
                    continue;
                }

                // Track which side of the door leaf the hand approached from
                if (!_grabberSide.TryGetValue(g, out int side))
                {
                    side = localPos.z >= 0f ? 1 : -1;
                    _grabberSide[g] = side;
                }

                bool holdingGripOrTrig = IsGrabberHoldingButton(g);

                // If player grips while touching door leaf and not holding an item, let them pull/swing it directly
                // (when a dedicated pull handle is fitted, grabbing the handle handles 1:1 pulling cleanly)
                if (handleTransform == null && holdingGripOrTrig && !g.HoldingItem && Mathf.Abs(localPos.z) <= grabReach)
                {
                    float targetDelta = -Mathf.Rad2Deg * Mathf.Atan2(localPos.z, Mathf.Max(0.30f, localPos.x));
                    float step = Mathf.Clamp(targetDelta * 10f * dt, -300f * dt, 300f * dt);
                    _currentAngle += step;
                    _angularVelocity = step / dt * 0.45f;
                    _grabberSide[g] = localPos.z >= 0f ? 1 : -1;
                    continue;
                }

                // Push contact: hand enters contact zone on the side it came from
                bool pushingFromPosZ = side > 0 && localPos.z < touchDepth;
                bool pushingFromNegZ = side < 0 && localPos.z > -touchDepth;
                if (pushingFromPosZ || pushingFromNegZ)
                {
                    float desiredZ = side > 0 ? touchDepth : -touchDepth;
                    float penetrationDelta = Mathf.Rad2Deg * Mathf.Atan2(desiredZ - localPos.z, Mathf.Max(0.30f, localPos.x));
                    _currentAngle += penetrationDelta * 0.85f;

                    Vector3 localVel = hingePivot.InverseTransformDirection(worldVel);
                    float velDeg = (-localVel.z / Mathf.Max(0.35f, localPos.x)) * Mathf.Rad2Deg;
                    // Only transfer forward push velocity (or gentle swing)
                    if ((side > 0 && velDeg > 0f) || (side < 0 && velDeg < 0f))
                    {
                        _angularVelocity = Mathf.Clamp(velDeg * 1.15f, -260f, 260f);
                    }
                }
            }
        }

        private void HandleBodyPush(float dt)
        {
            if (_playerCtrl == null) return;
            Vector3 playerPos = _playerCtrl.transform.position;
            Vector3 playerVel = _hasPrevPlayerPos ? (playerPos - _prevPlayerPos) / dt : Vector3.zero;
            _prevPlayerPos = playerPos;
            _hasPrevPlayerPos = true;

            if (playerVel.sqrMagnitude < 0.01f) return;

            Vector3 chestWorld = playerPos + Vector3.up * 0.9f;
            Vector3 localPos = hingePivot.InverseTransformPoint(chestWorld);
            float bodyRadius = panelHalfThickness + 0.42f;

            float centerY = GetDoorCenterLocalY();
            if (localPos.x < 0.15f || localPos.x > doorWidth || Mathf.Abs(localPos.y - centerY) > doorHeight * 0.56f) return;
            if (Mathf.Abs(localPos.z) > bodyRadius) return;

            Vector3 localVel = hingePivot.InverseTransformDirection(playerVel);
            float velDeg = (-localVel.z / Mathf.Max(0.40f, localPos.x)) * Mathf.Rad2Deg;
            if (Mathf.Abs(velDeg) > 4f)
            {
                _angularVelocity = Mathf.Clamp(velDeg * 1.1f, -220f, 220f);
            }
        }

        private void CheckLockedInteractAttempt()
        {
            if (handleTransform == null || Time.unscaledTime - _lastLockedAttemptTime <= 1.2f) return;

            if ((_grabbers.Count == 0 || _playerCtrl == null) && Time.unscaledTime - _lastScanTime > 2.0f)
            {
                RefreshActors(force: false);
            }

            bool attempted = false;
            for (int i = 0; i < _grabbers.Count; i++)
            {
                Grabber g = _grabbers[i];
                if (g == null || !g.gameObject.activeInHierarchy || g.HoldingItem) continue;
                if (!IsGrabberHoldingButton(g)) continue;
                if (Vector3.Distance(g.transform.position, handleTransform.position) <= handleGrabRadius)
                {
                    attempted = true;
                    break;
                }
            }

            if (!attempted && !UnityEngine.XR.XRSettings.isDeviceActive)
            {
                Camera cam = GetMainCamera();
                if (cam != null)
                {
                    Vector3 doorCenter = hingePivot.TransformPoint(new Vector3(doorWidth * 0.5f, GetDoorCenterLocalY(), 0f));
                    if (Vector3.Distance(cam.transform.position, doorCenter) <= pcInteractRadius)
                    {
                        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
                        if (Physics.Raycast(ray, out RaycastHit hit, pcInteractRadius, ~0, QueryTriggerInteraction.Collide) &&
                            hit.collider != null && hit.collider.transform.IsChildOf(hingePivot))
                        {
                            bool hitHandle = hit.collider.transform == handleTransform || hit.collider.transform.IsChildOf(handleTransform);
                            bool uiBlocked = UnityEngine.EventSystems.EventSystem.current != null &&
                                             UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
                            if (WasInteractPressed() || (hitHandle && !uiBlocked && WasMouseLeftPressed()))
                            {
                                attempted = true;
                            }
                        }
                    }
                }
            }

            if (attempted)
            {
                _lastLockedAttemptTime = Time.unscaledTime;
                OnLockedInteractAttempt?.Invoke();
            }
        }

        private void HandlePcFallback()
        {
            if (UnityEngine.XR.XRSettings.isDeviceActive) return;
            Camera cam = GetMainCamera();
            if (cam == null) return;

            Vector3 doorCenter = hingePivot.TransformPoint(new Vector3(doorWidth * 0.5f, GetDoorCenterLocalY(), 0f));
            if (Vector3.Distance(cam.transform.position, doorCenter) > pcInteractRadius) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            int lCount = Physics.RaycastNonAlloc(ray, _pcLatchHits, pcInteractRadius, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < lCount; i++)
            {
                var col = _pcLatchHits[i].collider;
                if (col == null) continue;
                var latch = col.GetComponent<VRSupplyLatch>();
                if (latch == null) latch = col.GetComponentInParent<VRSupplyLatch>();
                if (latch != null && (!latch.IsUnlatched || latch.CanRelatchNow))
                {
                    return;
                }
            }
            if (!Physics.Raycast(ray, out RaycastHit hit, pcInteractRadius, ~0, QueryTriggerInteraction.Collide)) return;
            if (hit.collider == null || !hit.collider.transform.IsChildOf(hingePivot)) return;

            bool hitHandle = handleTransform != null && (hit.collider.transform == handleTransform || hit.collider.transform.IsChildOf(handleTransform));
            if (hitHandle)
            {
                _pcHoverUntil = Time.unscaledTime + 0.14f;
            }

            bool uiBlocked = UnityEngine.EventSystems.EventSystem.current != null &&
                             UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
            bool pressed = WasInteractPressed() || (hitHandle && !uiBlocked && WasMouseLeftPressed());
            if (!pressed) return;

            // Swing open / closed smoothly with crisp momentum
            float openMid = (minAngle + maxAngle) * 0.5f;
            bool isOpen = Mathf.Abs(_currentAngle) > Mathf.Abs(openMid) * 0.45f;
            float openDir = Mathf.Abs(maxAngle) >= Mathf.Abs(minAngle) ? 1f : -1f;
            _angularVelocity = (isOpen ? -openDir : openDir) * 280f;
            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
        }

        private void ClampAndApplyRotation()
        {
            if (_currentAngle <= minAngle)
            {
                _currentAngle = minAngle;
                if (_angularVelocity < 0f) _angularVelocity = 0f;
            }
            else if (_currentAngle >= maxAngle)
            {
                _currentAngle = maxAngle;
                if (_angularVelocity > 0f) _angularVelocity = 0f;
            }

            if (float.IsNaN(_lastAppliedAngle) || Mathf.Abs(_currentAngle - _lastAppliedAngle) > 0.001f)
            {
                hingePivot.localRotation = _closedLocalRot * Quaternion.Euler(0f, _currentAngle, 0f);
                _lastAppliedAngle = _currentAngle;
            }

            bool nearClosed = Mathf.Abs(_currentAngle) < 2.5f;
            if (nearClosed && !_wasNearClosed)
            {
                if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
            }
            _wasNearClosed = nearClosed;
        }

        private void RefreshActors(bool force)
        {
            _lastScanTime = Time.unscaledTime;
            _grabbers.Clear();
            Grabber[] found = FindObjectsByType<Grabber>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null) _grabbers.Add(found[i]);
            }

            if (_playerCtrl == null || force)
            {
                _playerCtrl = FindFirstObjectByType<BNGPlayerController>();
            }
        }

        private static bool IsGrabberHoldingButton(Grabber g)
        {
            if (InputBridge.Instance == null) return false;
            if (g.HandSide == ControllerHand.Right)
            {
                return InputBridge.Instance.RightGrip > 0.35f || InputBridge.Instance.RightTrigger > 0.35f;
            }
            if (g.HandSide == ControllerHand.Left)
            {
                return InputBridge.Instance.LeftGrip > 0.35f || InputBridge.Instance.LeftTrigger > 0.35f;
            }
            return false;
        }

        private static bool WasMouseLeftPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null &&
                UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetMouseButtonDown(0)) return true;
#endif
            return false;
        }

        private static bool WasInteractPressed()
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
    }
}
