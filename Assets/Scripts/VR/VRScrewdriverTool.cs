using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    public enum ScrewHeadType
    {
        Cross = 0,
        Star = 1
    }

    /// <summary>
    /// Physical VR screwdriver tool (Cross '+' or Star '★').
    /// Unscrews matching VRScrew bolts by rolling the wrist in VR or holding E / scrolling Mouse on PC.
    /// </summary>
    public class VRScrewdriverTool : MonoBehaviour
    {
        [Header("Tool Config")]
        [SerializeField] private ScrewHeadType headType = ScrewHeadType.Cross;
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Transform tipPoint;
        [SerializeField] private Transform spinVisual;
        [SerializeField] private float tipRadius = 0.28f;
        [SerializeField] private float pcScanRadius = 2.4f;
        [SerializeField] private float unscrewSpeedPerSec = 0.72f;
        [SerializeField] private float scrollStep = 0.14f;

        private bool _hasPrevRoll;
        private float _prevRollDeg;
        private VRScrew[] _cachedScrews;
        private bool _playerCollisionsIgnored;

        public ScrewHeadType HeadType => headType;
        public Grabbable Grabbable => grabbable;

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            ConfigureSmoothHold();
        }

        private void Start()
        {
            ConfigureSmoothHold();
            IgnorePlayerCollisions();
        }

        private void ConfigureSmoothHold()
        {
            if (grabbable != null)
            {
                grabbable.GrabPhysics = GrabPhysics.Kinematic;
                grabbable.ParentToHands = false;
                grabbable.ForceDisableKinematicOnDrop = true;
            }

            var rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.interpolation = RigidbodyInterpolation.None;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            }
        }

        private void IgnorePlayerCollisions()
        {
            if (_playerCollisionsIgnored) return;
            var ownCols = GetComponentsInChildren<Collider>(true);
            if (ownCols == null || ownCols.Length == 0) return;

            var playerCtrl = FindFirstObjectByType<BNGPlayerController>();
            Collider charCol = playerCtrl != null ? playerCtrl.GetComponent<Collider>() : null;
            GameObject headObj = GameObject.Find("HeadCollision");
            Collider headCol = headObj != null ? headObj.GetComponent<Collider>() : null;

            for (int i = 0; i < ownCols.Length; i++)
            {
                if (ownCols[i] == null) continue;
                if (charCol != null && ownCols[i] != charCol)
                {
                    Physics.IgnoreCollision(ownCols[i], charCol, true);
                }
                if (headCol != null && ownCols[i] != headCol)
                {
                    Physics.IgnoreCollision(ownCols[i], headCol, true);
                }
            }
            _playerCollisionsIgnored = true;
        }

        private void Update()
        {
            bool held = grabbable != null && grabbable.enabled && grabbable.BeingHeld;
            if (!held)
            {
                _hasPrevRoll = false;
                return;
            }

            VRScrew target = FindBestTargetScrew(out bool tipClose);
            if (target == null)
            {
                _hasPrevRoll = false;
                return;
            }

            float delta = 0f;
            ControllerHand hand = VRHaptics.GetHoldingHand(grabbable);

            if (tipClose)
            {
                float roll = transform.eulerAngles.z;
                if (_hasPrevRoll)
                {
                    float dRoll = Mathf.Abs(Mathf.DeltaAngle(_prevRollDeg, roll));
                    if (dRoll > 0.5f)
                    {
                        delta += dRoll / 360f;
                    }
                }
                _prevRollDeg = roll;
                _hasPrevRoll = true;

                if (InputBridge.Instance != null)
                {
                    bool trig = (hand == ControllerHand.Right && InputBridge.Instance.RightTrigger > 0.2f)
                             || (hand == ControllerHand.Left && InputBridge.Instance.LeftTrigger > 0.2f);
                    if (trig)
                    {
                        delta += unscrewSpeedPerSec * Time.deltaTime;
                    }
                }
            }
            else
            {
                _hasPrevRoll = false;
            }

            // PC fallback while holding the screwdriver near a screw panel
            if (IsEKeyHeld())
            {
                delta += unscrewSpeedPerSec * Time.deltaTime;
            }

            float scroll = ReadMouseScrollSign();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                delta += scrollStep;
            }

            if (delta > 0f)
            {
                if (target.TryUnscrew(delta, headType, hand))
                {
                    if (spinVisual != null)
                    {
                        spinVisual.Rotate(Vector3.forward, delta * 720f, Space.Self);
                    }
                }
            }
        }

        public void Configure(ScrewHeadType type, Grabbable grab, Transform tip, Transform visual)
        {
            headType = type;
            grabbable = grab;
            tipPoint = tip;
            spinVisual = visual;
        }

        private VRScrew FindBestTargetScrew(out bool tipClose)
        {
            tipClose = false;
            if (_cachedScrews == null || _cachedScrews.Length == 0)
            {
                _cachedScrews = FindObjectsByType<VRScrew>(FindObjectsSortMode.None);
            }

            Vector3 tipPos = tipPoint != null ? tipPoint.position : transform.position;
            Vector3 camPos = Camera.main != null ? Camera.main.transform.position : tipPos;
            Vector3 camFwd = Camera.main != null ? Camera.main.transform.forward : transform.forward;

            VRScrew bestTip = null;
            float bestTipDist = tipRadius;

            VRScrew bestLook = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < _cachedScrews.Length; i++)
            {
                VRScrew s = _cachedScrews[i];
                if (s == null || !s.gameObject.activeInHierarchy || s.IsUnscrewed) continue;

                float dTip = Vector3.Distance(tipPos, s.transform.position);
                if (dTip <= bestTipDist)
                {
                    bestTipDist = dTip;
                    bestTip = s;
                }

                float dCam = Vector3.Distance(camPos, s.transform.position);
                if (dCam <= pcScanRadius)
                {
                    Vector3 toScrew = (s.transform.position - camPos).normalized;
                    float dot = Vector3.Dot(camFwd, toScrew);
                    if (dot > 0.45f)
                    {
                        float score = dCam - dot * 1.2f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestLook = s;
                        }
                    }
                }
            }

            if (bestTip != null)
            {
                tipClose = true;
                return bestTip;
            }

            return bestLook;
        }

        private static bool IsEKeyHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.isPressed)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.E))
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
