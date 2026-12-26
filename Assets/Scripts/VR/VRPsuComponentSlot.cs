using System;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    public enum PsuSlotKind
    {
        ResistorClips = 0,
        ScrewInCapacitor = 1
    }

    /// <summary>
    /// Component socket for the PSU Stabilizer puzzle.
    /// Supports push-in resistor clips and oil-filter style 270° screw-in capacitors.
    /// </summary>
    public class VRPsuComponentSlot : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color IdleRingColor = new Color(0.42f, 0.50f, 0.58f, 1f);
        private static readonly Color ResistorSeatedColor = new Color(0.18f, 0.90f, 0.65f, 1f);
        private static readonly Color CapAmberPulseColor = new Color(1.00f, 0.66f, 0.14f, 1f);
        private static readonly Color CapLockedColor = new Color(0.45f, 0.96f, 1.00f, 1f);

        [Header("Slot Configuration")]
        [SerializeField] private string slotId = "Slot";
        [SerializeField] private PsuSlotKind slotKind = PsuSlotKind.ResistorClips;
        [SerializeField] private Transform seatPoint;
        [SerializeField] private Renderer ringRenderer;
        [SerializeField] private GameObject ghostVisual;

        [Header("Ergonomics")]
        [SerializeField] private Vector3 twistAxisLocal = Vector3.up;
        [SerializeField] private float snapRadius = 0.38f;
        [SerializeField] private float pullOutDistance = 0.16f;
        [SerializeField] private float threadHeightOffset = 0.10f;
        [SerializeField] private float requiredTwistDegrees = 270f;
        [SerializeField] private float pcInteractRadius = 2.8f;

        private VRPsuComponentPart _seatedPart;
        private float _twistDegrees;
        private bool _wasLocked;
        private bool _permanentlyLocked;
        private int _lastDetentIndex;

        private Grabber _twistGrabber;
        private Vector3 _prevTwistDir;
        private bool _hasPrevTwistDir;

        private VRPsuComponentPart _lastEjectedPart;
        private float _ejectCooldownUntil;

        private MaterialPropertyBlock _ringMpb;
        private Color _lastRingColor;
        private float _lastRingEmission = -1f;

        public event Action<VRPsuComponentSlot> OnSlotStateChanged;

        public string SlotId => slotId;
        public PsuSlotKind SlotKind => slotKind;
        public Transform SeatPoint => seatPoint != null ? seatPoint : transform;
        public VRPsuComponentPart SeatedPart => _seatedPart;
        public float TwistDegrees => _twistDegrees;
        public bool IsOccupied => _seatedPart != null;
        public bool IsPermanentlyLocked => _permanentlyLocked;
        public bool IsLocked => IsOccupied && (slotKind == PsuSlotKind.ResistorClips || _twistDegrees >= requiredTwistDegrees - 5f);

        private void Awake()
        {
            float minRadius = slotKind == PsuSlotKind.ScrewInCapacitor ? 0.42f : 0.34f;
            if (snapRadius < minRadius) snapRadius = minRadius;
            if (pullOutDistance < 0.20f) pullOutDistance = 0.20f;
            _ringMpb = new MaterialPropertyBlock();
            UpdateGhostVisibility();
            ApplyRingVisual(IdleRingColor, 0.2f, force: true);
        }

        public void LockPermanently()
        {
            _permanentlyLocked = true;
            if (_seatedPart != null && _seatedPart.Grabbable != null)
            {
                if (_seatedPart.Grabbable.BeingHeld) _seatedPart.Grabbable.DropItem(false, true);
                _seatedPart.Grabbable.enabled = false;
            }
            if (_seatedPart != null) ApplySeatedPose();
            UpdateRingVisual(force: true);
        }

        public void UnlockForReset()
        {
            _permanentlyLocked = false;
            if (_seatedPart != null && _seatedPart.Grabbable != null)
            {
                _seatedPart.Grabbable.enabled = true;
            }
            UpdateRingVisual(force: true);
        }

        private void Update()
        {
            if (_permanentlyLocked)
            {
                UpdateRingVisual();
                return;
            }

            if (!IsOccupied)
            {
                TryAutoSeatNearbyPart();
            }
            else
            {
                UpdateSeatedVRInteraction();
            }

            HandlePcInput();
            UpdateRingVisual();
        }

        private void LateUpdate()
        {
            if (_seatedPart == null || _permanentlyLocked) return;
            ApplySeatedPose();
        }

        public void Configure(string id, PsuSlotKind kind, Transform seat, Renderer ring, GameObject ghost)
        {
            slotId = id;
            slotKind = kind;
            snapRadius = (kind == PsuSlotKind.ScrewInCapacitor) ? 0.42f : 0.34f;
            seatPoint = seat;
            ringRenderer = ring;
            ghostVisual = ghost;
            if (_ringMpb == null) _ringMpb = new MaterialPropertyBlock();
            UpdateGhostVisibility();
            UpdateRingVisual(force: true);
        }

        public void ForceSeatAndLockForTest(VRPsuComponentPart part)
        {
            if (part == null) return;
            if (_seatedPart != null && _seatedPart != part)
            {
                EjectPart(pushOut: false);
            }
            if (part.SeatedSlot != null && part.SeatedSlot != this)
            {
                part.SeatedSlot.ClearPartReference(part);
            }

            SeatPartInternal(part, playAudio: false);
            if (slotKind == PsuSlotKind.ScrewInCapacitor)
            {
                _twistDegrees = requiredTwistDegrees;
                _lastDetentIndex = Mathf.FloorToInt(_twistDegrees / 90f);
                _wasLocked = true;
            }
            ApplySeatedPose();
            UpdateGhostVisibility();
            UpdateRingVisual(force: true);
            OnSlotStateChanged?.Invoke(this);
        }

        public void EjectPart(bool pushOut = true)
        {
            if (_seatedPart == null || _permanentlyLocked) return;
            VRPsuComponentPart part = _seatedPart;
            _seatedPart = null;
            _twistDegrees = 0f;
            _lastDetentIndex = 0;
            _wasLocked = false;
            ResetTwistTracking();

            _lastEjectedPart = part;
            _ejectCooldownUntil = Time.time + 0.45f;

            part.SeatedSlot = null;

            Grabbable grab = part.Grabbable;
            bool wasHeld = grab != null && grab.BeingHeld;
            if (grab != null)
            {
                if (wasHeld) grab.DropItem(false, true);
                grab.ForceDisableKinematicOnDrop = true;
                grab.enabled = true;
                grab.UpdateOriginalParent(null);
            }

            part.transform.SetParent(null, true);
            if (pushOut)
            {
                part.transform.position = SeatPoint.position + GetTwistAxisWorld() * (threadHeightOffset + 0.08f);
            }

            Rigidbody body = part.Rigidbody;
            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.constraints = RigidbodyConstraints.None;
                body.isKinematic = false;
                body.useGravity = true;
                if (pushOut)
                {
                    body.linearVelocity = GetTwistAxisWorld() * 0.35f;
                }
            }

            UpdateGhostVisibility();
            UpdateRingVisual(force: true);
            OnSlotStateChanged?.Invoke(this);
        }

        /// <summary>
        /// Clears slot ownership silently when a part is forcibly returned to the tray.
        /// </summary>
        public void ClearPartReference(VRPsuComponentPart part)
        {
            if (_seatedPart != part) return;
            _seatedPart = null;
            _twistDegrees = 0f;
            _lastDetentIndex = 0;
            _wasLocked = false;
            ResetTwistTracking();
            UpdateGhostVisibility();
            UpdateRingVisual(force: true);
            OnSlotStateChanged?.Invoke(this);
        }

        private void TryAutoSeatNearbyPart()
        {
            PsuPartKind expected = slotKind == PsuSlotKind.ResistorClips
                ? PsuPartKind.Resistor
                : PsuPartKind.Capacitor;

            Vector3 seatPos = SeatPoint.position;
            VRPsuComponentPart best = null;
            float bestDist = snapRadius;

            var parts = VRPsuComponentPart.ActiveParts;
            for (int i = 0; i < parts.Count; i++)
            {
                VRPsuComponentPart p = parts[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                if (p.Kind != expected || p.SeatedSlot != null) continue;
                if (p == _lastEjectedPart && Time.time < _ejectCooldownUntil) continue;

                float d = Vector3.Distance(p.transform.position, seatPos);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = p;
                }
            }

            if (best != null)
            {
                SeatPartInternal(best, playAudio: true);
                OnSlotStateChanged?.Invoke(this);
            }
        }

        private void SeatPartInternal(VRPsuComponentPart part, bool playAudio)
        {
            _seatedPart = part;
            _seatedPart.SeatedSlot = this;
            _twistDegrees = 0f;
            _lastDetentIndex = 0;
            _wasLocked = slotKind == PsuSlotKind.ResistorClips;
            ResetTwistTracking();

            Grabbable grab = part.Grabbable;
            ControllerHand holdingHand = grab != null ? VRHaptics.GetHoldingHand(grab) : ControllerHand.None;
            if (grab != null)
            {
                // Release from player hand on snap so VR doesn't immediately ping-pong eject past pullOutDistance
                if (grab.BeingHeld)
                {
                    grab.DropItem(false, true);
                }
                // Keep enabled so player can re-grip to pull resistor out or twist/unscrew capacitor
                grab.enabled = true;
                grab.ForceDisableKinematicOnDrop = true;
            }

            Rigidbody body = part.Rigidbody;
            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.constraints = RigidbodyConstraints.FreezeAll;
                body.isKinematic = true;
                // Keep useGravity = true while FreezeAll holds the part so BNG caches usedGravity=true on VR grab
                body.useGravity = true;
            }

            ApplySeatedPose();
            UpdateGhostVisibility();
            UpdateRingVisual(force: true);

            if (playAudio)
            {
                ProceduralAudio.Instance.PlayClick();
                if (holdingHand != ControllerHand.None)
                {
                    VRHaptics.Pulse(holdingHand, 0.5f, 0.45f, 0.06f);
                }
                else
                {
                    VRHaptics.PulseBoth(0.45f, 0.35f, 0.05f);
                }
            }
        }

        private void UpdateSeatedVRInteraction()
        {
            if (_permanentlyLocked) return;
            Grabbable grab = _seatedPart.Grabbable;
            if (grab == null || !grab.BeingHeld)
            {
                ResetTwistTracking();
                return;
            }

            Grabber primary = grab.GetPrimaryGrabber();
            if (primary == null)
            {
                ResetTwistTracking();
                return;
            }

            float grabDist = Vector3.Distance(primary.transform.position, SeatPoint.position);

            if (slotKind == PsuSlotKind.ResistorClips)
            {
                if (grabDist > pullOutDistance)
                {
                    DetachIntoPlayerHand();
                }
                return;
            }

            // ScrewInCapacitor: pull out only when nearly unscrewed (<= 10°)
            if (_twistDegrees <= 10f && grabDist > pullOutDistance)
            {
                DetachIntoPlayerHand();
                return;
            }

            Vector3 axis = GetTwistAxisWorld();
            Vector3 projDir = Vector3.ProjectOnPlane(primary.transform.right, axis);
            if (projDir.sqrMagnitude < 0.0004f)
            {
                return;
            }
            projDir.Normalize();

            if (_twistGrabber != primary || !_hasPrevTwistDir)
            {
                // Seamless re-grip without angle jump
                _twistGrabber = primary;
                _prevTwistDir = projDir;
                _hasPrevTwistDir = true;
                return;
            }

            float delta = Vector3.SignedAngle(_prevTwistDir, projDir, axis);
            _prevTwistDir = projDir;

            if (Mathf.Abs(delta) > 0.05f)
            {
                ApplyTwistDelta(delta, primary.HandSide);
            }
        }

        private void ApplyTwistDelta(float deltaDeg, ControllerHand hapticHand)
        {
            float prevDeg = _twistDegrees;
            _twistDegrees = Mathf.Clamp(_twistDegrees + deltaDeg, 0f, requiredTwistDegrees);
            if (Mathf.Abs(_twistDegrees - prevDeg) < 0.001f) return;

            int newDetent = Mathf.FloorToInt((_twistDegrees + 0.5f) / 90f);
            if (newDetent != _lastDetentIndex)
            {
                _lastDetentIndex = newDetent;
                ProceduralAudio.Instance.PlayRatchet();
                if (hapticHand != ControllerHand.None)
                {
                    VRHaptics.Pulse(hapticHand, 0.55f, 0.5f, 0.045f);
                }
            }

            bool nowLocked = _twistDegrees >= requiredTwistDegrees - 5f;
            if (nowLocked != _wasLocked)
            {
                _wasLocked = nowLocked;
                if (nowLocked)
                {
                    ProceduralAudio.Instance.PlayClick();
                    if (hapticHand != ControllerHand.None)
                    {
                        VRHaptics.Pulse(hapticHand, 0.8f, 0.65f, 0.08f);
                    }
                    else
                    {
                        VRHaptics.PulseBoth(0.75f, 0.55f, 0.08f);
                    }
                }
                OnSlotStateChanged?.Invoke(this);
            }

            ApplySeatedPose();
            UpdateRingVisual(force: true);
        }

        private void DetachIntoPlayerHand()
        {
            VRPsuComponentPart part = _seatedPart;
            _seatedPart = null;
            _twistDegrees = 0f;
            _lastDetentIndex = 0;
            _wasLocked = false;
            ResetTwistTracking();

            _lastEjectedPart = part;
            _ejectCooldownUntil = Time.time + 0.45f;

            part.SeatedSlot = null;
            if (part.Rigidbody != null)
            {
                part.Rigidbody.constraints = RigidbodyConstraints.None;
                part.Rigidbody.useGravity = true;
            }
            if (part.Grabbable != null)
            {
                part.Grabbable.ForceDisableKinematicOnDrop = true;
                part.Grabbable.UpdateOriginalParent(null);
            }

            ProceduralAudio.Instance.PlayClick();
            UpdateGhostVisibility();
            UpdateRingVisual(force: true);
            OnSlotStateChanged?.Invoke(this);
        }

        private void ApplySeatedPose()
        {
            Transform sp = SeatPoint;
            if (slotKind == PsuSlotKind.ResistorClips)
            {
                _seatedPart.transform.position = sp.position;
                _seatedPart.transform.rotation = sp.rotation;
                return;
            }

            Vector3 axisWorld = GetTwistAxisWorld();
            float t = requiredTwistDegrees > 0.01f ? Mathf.Clamp01(_twistDegrees / requiredTwistDegrees) : 1f;
            float height = Mathf.Lerp(threadHeightOffset, 0f, t);
            _seatedPart.transform.position = sp.position + axisWorld * height;
            _seatedPart.transform.rotation = Quaternion.AngleAxis(_twistDegrees, axisWorld) * sp.rotation;
        }

        private void HandlePcInput()
        {
            if (_permanentlyLocked) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            if (!IsAimingAtSlot(cam)) return;

            bool ePressed = WasEPressed();
            bool qPressed = WasQPressed();
            float scroll = GetScrollDelta();

            if (slotKind == PsuSlotKind.ResistorClips)
            {
                if (!ePressed) return;
                if (!IsOccupied)
                {
                    VRPsuComponentPart held = FindHeldMatchingPart(PsuPartKind.Resistor);
                    if (held != null)
                    {
                        if (held.Grabbable != null && held.Grabbable.BeingHeld)
                        {
                            held.Grabbable.DropItem(false, true);
                        }
                        SeatPartInternal(held, playAudio: true);
                        OnSlotStateChanged?.Invoke(this);
                    }
                }
                else
                {
                    EjectPart(pushOut: true);
                    ProceduralAudio.Instance.PlayClick();
                }
                return;
            }

            // ScrewInCapacitor PC controls
            if (!IsOccupied)
            {
                if (!ePressed) return;
                VRPsuComponentPart held = FindHeldMatchingPart(PsuPartKind.Capacitor);
                if (held != null)
                {
                    if (held.Grabbable != null && held.Grabbable.BeingHeld)
                    {
                        held.Grabbable.DropItem(false, true);
                    }
                    SeatPartInternal(held, playAudio: true);
                    OnSlotStateChanged?.Invoke(this);
                }
                return;
            }

            if (ePressed || scroll > 0.01f)
            {
                ApplyTwistDelta(90f, ControllerHand.None);
            }
            else if (qPressed || scroll < -0.01f)
            {
                if (_twistDegrees <= 1f)
                {
                    EjectPart(pushOut: true);
                    ProceduralAudio.Instance.PlayClick();
                }
                else
                {
                    ApplyTwistDelta(-90f, ControllerHand.None);
                }
            }
        }

        private bool IsAimingAtSlot(Camera cam)
        {
            Vector3 targetPos = SeatPoint.position;
            Vector3 toTarget = targetPos - cam.transform.position;
            float dist = toTarget.magnitude;
            if (dist > pcInteractRadius || dist < 0.05f) return false;

            float forwardDot = Vector3.Dot(cam.transform.forward, toTarget / dist);
            if (forwardDot < 0.85f) return false;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            float proj = Vector3.Dot(targetPos - ray.origin, ray.direction);
            Vector3 closest = ray.origin + ray.direction * proj;
            if (Vector3.Distance(closest, targetPos) <= 0.28f) return true;

            if (Physics.Raycast(ray, out RaycastHit hit, pcInteractRadius, ~0, QueryTriggerInteraction.Collide))
            {
                Transform hitT = hit.collider.transform;
                if (hitT == transform || hitT.IsChildOf(transform)) return true;
                if (_seatedPart != null && (hitT == _seatedPart.transform || hitT.IsChildOf(_seatedPart.transform)))
                {
                    return true;
                }
            }
            return false;
        }

        private static VRPsuComponentPart FindHeldMatchingPart(PsuPartKind expected)
        {
            var parts = VRPsuComponentPart.ActiveParts;
            for (int i = 0; i < parts.Count; i++)
            {
                VRPsuComponentPart p = parts[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                if (p.Kind != expected || p.SeatedSlot != null) continue;
                if (p.Grabbable != null && p.Grabbable.BeingHeld) return p;
            }
            return null;
        }

        private Vector3 GetTwistAxisWorld()
        {
            Vector3 local = twistAxisLocal.sqrMagnitude > 0.0001f ? twistAxisLocal.normalized : Vector3.up;
            return SeatPoint.TransformDirection(local).normalized;
        }

        private void ResetTwistTracking()
        {
            _twistGrabber = null;
            _hasPrevTwistDir = false;
        }

        private void UpdateGhostVisibility()
        {
            if (ghostVisual != null)
            {
                ghostVisual.SetActive(false);
            }
        }

        private void UpdateRingVisual(bool force = false)
        {
            if (ringRenderer == null) return;
            if (!IsOccupied)
            {
                ApplyRingVisual(IdleRingColor, 0.15f, force);
            }
            else if (slotKind == PsuSlotKind.ResistorClips)
            {
                ApplyRingVisual(ResistorSeatedColor, 1.15f, force);
            }
            else if (IsLocked)
            {
                ApplyRingVisual(CapLockedColor, 1.45f, force);
            }
            else
            {
                float pulse = 0.7f + 0.55f * Mathf.Sin(Time.time * 6f);
                ApplyRingVisual(CapAmberPulseColor, pulse, force);
            }
        }

        private void ApplyRingVisual(Color c, float emissionBoost, bool force)
        {
            if (ringRenderer == null) return;
            if (!force &&
                Mathf.Abs(emissionBoost - _lastRingEmission) < 0.02f &&
                _lastRingColor == c)
            {
                return;
            }

            _lastRingColor = c;
            _lastRingEmission = emissionBoost;
            if (_ringMpb == null) _ringMpb = new MaterialPropertyBlock();
            ringRenderer.GetPropertyBlock(_ringMpb);
            _ringMpb.SetColor(BaseColorId, c);
            _ringMpb.SetColor(ColorId, c);
            _ringMpb.SetColor(EmissionColorId, c * emissionBoost);
            ringRenderer.SetPropertyBlock(_ringMpb);
        }

        private static bool WasEPressed()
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

        private static bool WasQPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.qKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Q)) return true;
#endif
            return false;
        }

        private static float GetScrollDelta()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null)
            {
                float y = UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(y) > 0.01f) return y;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            float legacy = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(legacy) > 0.001f) return legacy;
#endif
            return 0f;
        }
    }
}
