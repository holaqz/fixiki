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

        private Quaternion _closedLocalRot;
        private float _currentAngle;
        private float _angularVelocity;
        private bool _wasNearClosed = true;

        private readonly List<Grabber> _grabbers = new List<Grabber>();
        private readonly Dictionary<Grabber, Vector3> _prevGrabberWorldPos = new Dictionary<Grabber, Vector3>();
        private readonly Dictionary<Grabber, int> _grabberSide = new Dictionary<Grabber, int>();
        private float _lastScanTime = -10f;
        private BNGPlayerController _playerCtrl;
        private Vector3 _prevPlayerPos;
        private bool _hasPrevPlayerPos;

        public bool IsLocked { get; private set; }
        public float CurrentAngle => _currentAngle;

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

        public void UnlockDoor()
        {
            if (!IsLocked) return;
            IsLocked = false;
            _angularVelocity = unlockKickAngleSpeed;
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
                hingePivot.localRotation = _closedLocalRot;
                return;
            }

            if (Time.unscaledTime - _lastScanTime > 1.0f)
            {
                RefreshActors(force: false);
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.00001f) return;

            HandleHandPushes(dt);
            HandleBodyPush(dt);
            HandlePcFallback();

            // Integrate angular velocity with smooth rotational damping
            _currentAngle += _angularVelocity * dt;
            _angularVelocity *= Mathf.Exp(-damping * dt);
            if (Mathf.Abs(_angularVelocity) < 0.25f) _angularVelocity = 0f;

            ClampAndApplyRotation();
        }

        private void HandleHandPushes(float dt)
        {
            float touchDepth = panelHalfThickness + 0.16f;
            float grabReach = panelHalfThickness + 0.42f;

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
                           && Mathf.Abs(localPos.y) <= doorHeight * 0.54f;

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
                if (holdingGripOrTrig && !g.HoldingItem && Mathf.Abs(localPos.z) <= grabReach)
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

            if (localPos.x < 0.15f || localPos.x > doorWidth || Mathf.Abs(localPos.y) > doorHeight * 0.55f) return;
            if (Mathf.Abs(localPos.z) > bodyRadius) return;

            Vector3 localVel = hingePivot.InverseTransformDirection(playerVel);
            float velDeg = (-localVel.z / Mathf.Max(0.40f, localPos.x)) * Mathf.Rad2Deg;
            if (Mathf.Abs(velDeg) > 4f)
            {
                _angularVelocity = Mathf.Clamp(velDeg * 1.1f, -220f, 220f);
            }
        }

        private void HandlePcFallback()
        {
            Camera cam = Camera.main;
            if (cam == null || !WasInteractPressed()) return;

            Vector3 doorCenter = hingePivot.TransformPoint(new Vector3(doorWidth * 0.5f, 0f, 0f));
            if (Vector3.Distance(cam.transform.position, doorCenter) > pcInteractRadius) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, pcInteractRadius)) return;
            if (hit.collider == null || !hit.collider.transform.IsChildOf(hingePivot)) return;

            // Push away from camera view direction; if already near open limit, push closed!
            float openMid = (minAngle + maxAngle) * 0.5f;
            bool isOpen = Mathf.Abs(_currentAngle) > Mathf.Abs(openMid) * 0.45f;
            float openDir = Mathf.Abs(maxAngle) >= Mathf.Abs(minAngle) ? 1f : -1f;
            _angularVelocity = (isOpen ? -openDir : openDir) * 145f;
            ProceduralAudio.Instance.PlayClick();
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

            hingePivot.localRotation = _closedLocalRot * Quaternion.Euler(0f, _currentAngle, 0f);

            bool nearClosed = Mathf.Abs(_currentAngle) < 2.5f;
            if (nearClosed && !_wasNearClosed)
            {
                ProceduralAudio.Instance.PlayClick();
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
