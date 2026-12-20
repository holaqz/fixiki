using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Portable flashlight for darkened sealed-PC interiors.
    /// Can be held in hand or mounted on the player's shoulder/headlamp (F toggles beam, G or A/X mounts).
    /// </summary>
    public class VRFlashlightTool : MonoBehaviour
    {
        [Header("Flashlight Components")]
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Rigidbody rb;
        [SerializeField] private Light spotLight;
        [SerializeField] private Renderer lensRenderer;

        [Header("Shoulder Headlamp Settings")]
        [SerializeField] private Vector3 shoulderLocalOffset = new Vector3(0.14f, 0.08f, 0.14f);
        [SerializeField] private Color beamEmissionColor = new Color(1.0f, 0.94f, 0.72f);

        private Transform _defaultParent;
        private bool _isLightOn = true;
        private bool _isShoulderMounted;
        private bool _wasSmallDarkMode = true;
        private float _lastToggleTime = -10f;
        private bool _playerShadowsDisabled;
        private bool _headCollisionIgnored;

        public bool IsLightOn => _isLightOn;
        public bool IsShoulderMounted => _isShoulderMounted;

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (spotLight == null) spotLight = GetComponentInChildren<Light>(true);
            _defaultParent = transform.parent;
            DisableOwnAndRigShadows(forceRigScan: false);
        }

        private void Start()
        {
            DisableOwnAndRigShadows(forceRigScan: true);
            IgnoreHeadCollision();
            RefreshLightVisuals();
        }

        private void Update()
        {
            bool held = grabbable != null && grabbable.BeingHeld;

            if (held && _isShoulderMounted)
            {
                DetachFromShoulder(keepKinematics: false);
            }

            bool toggleLightPressed = IsKeyPressedThisFrame(true);
            bool toggleMountPressed = IsKeyPressedThisFrame(false);

            if (held && InputBridge.Instance != null)
            {
                var hand = VRHaptics.GetHoldingHand(grabbable);
                if ((hand == ControllerHand.Right && InputBridge.Instance.RightTriggerDown) ||
                    (hand == ControllerHand.Left && InputBridge.Instance.LeftTriggerDown))
                {
                    toggleLightPressed = true;
                }

                if ((hand == ControllerHand.Right && InputBridge.Instance.AButtonDown) ||
                    (hand == ControllerHand.Left && InputBridge.Instance.XButtonDown))
                {
                    toggleMountPressed = true;
                }
            }

            if (toggleLightPressed && Time.unscaledTime - _lastToggleTime > 0.18f)
            {
                _lastToggleTime = Time.unscaledTime;
                SetLight(!_isLightOn);
                ProceduralAudio.Instance.PlayClick();
                if (held)
                {
                    VRHaptics.Pulse(VRHaptics.GetHoldingHand(grabbable), 0.35f, 0.25f, 0.04f);
                }
            }

            if (toggleMountPressed && !_wasSmallDarkMode && !_isShoulderMounted)
            {
                toggleMountPressed = false;
            }

            if (toggleMountPressed && Time.unscaledTime - _lastToggleTime > 0.18f)
            {
                _lastToggleTime = Time.unscaledTime;
                ToggleShoulderMount();
            }
        }

        public void Configure(Grabbable grab, Rigidbody body, Light spot, Renderer lens)
        {
            grabbable = grab;
            rb = body;
            spotLight = spot;
            lensRenderer = lens;
            _defaultParent = transform.parent;
            RefreshLightVisuals();
        }

        public void SetLight(bool on)
        {
            _isLightOn = on;
            RefreshLightVisuals();
        }

        public void ForceDetachFromShoulder()
        {
            DetachFromShoulder(keepKinematics: false);
        }

        public bool ToggleShoulderMount()
        {
            if (_isShoulderMounted)
            {
                DetachFromShoulder(keepKinematics: false);
                ProceduralAudio.Instance.PlayClick();
                PCRepairGameManager.Instance?.NotifyRepairProgress("Фонарик снят с плеча");
                return false;
            }

            Transform mountTarget = Camera.main != null ? Camera.main.transform : null;
            if (mountTarget == null) return false;

            if (grabbable != null && grabbable.BeingHeld)
            {
                grabbable.DropItem(false, true);
            }

            _isShoulderMounted = true;
            DisableOwnAndRigShadows(forceRigScan: true);
            IgnoreHeadCollision();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            transform.SetParent(mountTarget, false);
            transform.localPosition = shoulderLocalOffset;
            transform.localRotation = Quaternion.identity;

            if (!_isLightOn) _isLightOn = true;
            RefreshLightVisuals();

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.35f, 0.3f, 0.05f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Фонарик закреплён на плече (руки свободны)");
            return true;
        }

        public void NotifyScaleModeChanged(PlayerScaleMode mode, bool isSealedOrder)
        {
            _wasSmallDarkMode = (mode == PlayerScaleMode.SmallFixik);
            RefreshLightVisuals();
        }

        private void DetachFromShoulder(bool keepKinematics)
        {
            if (!_isShoulderMounted) return;
            _isShoulderMounted = false;
            transform.SetParent(_defaultParent, true);
            if (grabbable != null)
            {
                grabbable.UpdateOriginalParent(_defaultParent);
            }
            if (!keepKinematics && rb != null && (grabbable == null || !grabbable.BeingHeld))
            {
                rb.isKinematic = false;
                rb.useGravity = true;
            }
        }

        private void DisableOwnAndRigShadows(bool forceRigScan)
        {
            var ownRends = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < ownRends.Length; i++)
            {
                if (ownRends[i] != null)
                {
                    ownRends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            if (_playerShadowsDisabled && !forceRigScan) return;

            var playerCtrl = FindFirstObjectByType<BNGPlayerController>();
            if (playerCtrl != null)
            {
                Transform rigRoot = playerCtrl.transform.root;
                var rigRends = rigRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rigRends.Length; i++)
                {
                    if (rigRends[i] != null)
                    {
                        rigRends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
                _playerShadowsDisabled = true;
            }
        }

        private void IgnoreHeadCollision()
        {
            if (_headCollisionIgnored) return;
            var headFade = FindFirstObjectByType<HeadCollisionFade>();
            Collider headCol = headFade != null ? headFade.GetComponent<Collider>() : null;
            if (headCol == null) return;

            var ownCols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < ownCols.Length; i++)
            {
                if (ownCols[i] != null && ownCols[i] != headCol)
                {
                    Physics.IgnoreCollision(ownCols[i], headCol, true);
                }
            }
            _headCollisionIgnored = true;
        }

        private void RefreshLightVisuals()
        {
            bool effectiveOn = _isLightOn && _wasSmallDarkMode;
            if (spotLight != null)
            {
                spotLight.enabled = effectiveOn;
            }

            if (lensRenderer != null)
            {
                Material mat = Application.isPlaying ? lensRenderer.material : lensRenderer.sharedMaterial;
                if (mat != null)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", effectiveOn ? beamEmissionColor * 2.5f : Color.black);
                }
            }
        }

        private static bool IsKeyPressedThisFrame(bool isFKey)
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                bool pressed = isFKey
                    ? UnityEngine.InputSystem.Keyboard.current.fKey.wasPressedThisFrame
                    : UnityEngine.InputSystem.Keyboard.current.gKey.wasPressedThisFrame;
                if (pressed) return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(isFKey ? KeyCode.F : KeyCode.G))
            {
                return true;
            }
#endif
            return false;
        }
    }
}
