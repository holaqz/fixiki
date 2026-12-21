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

        [Header("Beam & Anti-Glare Settings")]
        [SerializeField] private float wideSpotAngle = 108f;
        [SerializeField] private float wideInnerSpotAngle = 52f;
        [SerializeField] private float beamRange = 36f;
        [SerializeField] private Color beamColor = new Color(1.0f, 0.965f, 0.90f);
        [SerializeField, Range(0f, 1f)] private float shadowStrength = 0.65f;
        [SerializeField] private float targetSurfaceIrradiance = 1.15f;
        [SerializeField] private float unsealedIrradianceMultiplier = 0.50f;
        [SerializeField] private float minAdaptiveIntensity = 0.24f;
        [SerializeField] private float maxAdaptiveIntensity = 45f;
        [SerializeField] private float probeMaxDistance = 11f;
        [SerializeField] private float probeConeAngleDeg = 18f;
        [SerializeField] private float probeBackOffset = 0.15f;
        [SerializeField] private float intensityAdaptSpeed = 10f;
        [SerializeField] private float lensEmissionMultiplier = 1.35f;

        [Header("Shoulder Headlamp Settings")]
        [SerializeField] private Vector3 shoulderLocalOffset = new Vector3(0.14f, 0.08f, 0.14f);
        [SerializeField] private Color beamEmissionColor = new Color(1.0f, 0.94f, 0.72f);

        private Transform _defaultParent;
        private Transform _playerRoot;
        private bool _isLightOn = true;
        private bool _isShoulderMounted;
        private bool _wasSmallDarkMode = true;
        private bool _isSealedOrder = true;
        private bool _userToggledLight;
        private bool _wasEffectivelyOn;
        private float _currentIntensity = 12f;
        private float _lastToggleTime = -10f;
        private bool _playerShadowsDisabled;
        private bool _headCollisionIgnored;
        private readonly RaycastHit[] _probeHits = new RaycastHit[12];

        public bool IsLightOn => _isLightOn;
        public bool IsShoulderMounted => _isShoulderMounted;

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (spotLight == null) spotLight = GetComponentInChildren<Light>(true);
            _defaultParent = transform.parent;
            ConfigureSpotBeamDefaults();
            DisableOwnAndRigShadows(forceRigScan: false);
        }

        private void OnEnable()
        {
            RefreshLightVisuals();
        }

        private void Start()
        {
            ConfigureSpotBeamDefaults();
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
                _userToggledLight = true;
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

        private void LateUpdate()
        {
            if (spotLight != null && spotLight.enabled)
            {
                UpdateAdaptiveIntensity(snapImmediate: false);
            }
        }

        public void Configure(Grabbable grab, Rigidbody body, Light spot, Renderer lens)
        {
            grabbable = grab;
            rb = body;
            spotLight = spot;
            lensRenderer = lens;
            _defaultParent = transform.parent;
            ConfigureSpotBeamDefaults();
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
            _userToggledLight = true;
            RefreshLightVisuals();

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.35f, 0.3f, 0.05f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Фонарик закреплён на плече (руки свободны)");
            return true;
        }

        public void NotifyScaleModeChanged(PlayerScaleMode mode, bool isSealedOrder)
        {
            _wasSmallDarkMode = (mode == PlayerScaleMode.SmallFixik);
            _isSealedOrder = isSealedOrder;
            if (!_userToggledLight)
            {
                _isLightOn = isSealedOrder;
            }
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
                _playerRoot = playerCtrl.transform.root;
                Transform rigRoot = _playerRoot;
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

        private void ConfigureSpotBeamDefaults()
        {
            if (spotLight == null) return;
            spotLight.spotAngle = wideSpotAngle;
            spotLight.innerSpotAngle = Mathf.Min(wideInnerSpotAngle, wideSpotAngle - 4f);
            spotLight.range = beamRange;
            spotLight.color = beamColor;
            spotLight.shadows = LightShadows.Soft;
            spotLight.shadowStrength = shadowStrength;
            spotLight.shadowBias = 0.04f;
            spotLight.shadowNormalBias = 0.35f;
            spotLight.shadowNearPlane = 0.15f;
            spotLight.renderMode = LightRenderMode.ForcePixel;
        }

        private void UpdateAdaptiveIntensity(bool snapImmediate)
        {
            if (spotLight == null) return;

            Transform lt = spotLight.transform;
            Vector3 fwd = lt.forward;
            Vector3 right = lt.right;
            Vector3 up = lt.up;
            Vector3 origin = lt.position - fwd * probeBackOffset;
            float maxRayDist = probeMaxDistance + probeBackOffset;

            float centerDist = CastValidDistance(origin, fwd, maxRayDist);
            float minDist = centerDist;

            float dRight = CastValidDistance(origin, Quaternion.AngleAxis(probeConeAngleDeg, up) * fwd, maxRayDist);
            float dLeft = CastValidDistance(origin, Quaternion.AngleAxis(-probeConeAngleDeg, up) * fwd, maxRayDist);
            float dUp = CastValidDistance(origin, Quaternion.AngleAxis(-probeConeAngleDeg, right) * fwd, maxRayDist);
            float dDown = CastValidDistance(origin, Quaternion.AngleAxis(probeConeAngleDeg, right) * fwd, maxRayDist);

            if (dRight < minDist) minDist = dRight;
            if (dLeft < minDist) minDist = dLeft;
            if (dUp < minDist) minDist = dUp;
            if (dDown < minDist) minDist = dDown;

            float effectiveDist = Mathf.Min(centerDist, minDist * 1.40f);
            float irr = _isSealedOrder ? targetSurfaceIrradiance : targetSurfaceIrradiance * unsealedIrradianceMultiplier;
            float targetIntensity = Mathf.Clamp(irr * effectiveDist * effectiveDist, minAdaptiveIntensity, maxAdaptiveIntensity);

            if (snapImmediate)
            {
                _currentIntensity = targetIntensity;
            }
            else
            {
                float t = 1f - Mathf.Exp(-intensityAdaptSpeed * Time.deltaTime);
                _currentIntensity = Mathf.Lerp(_currentIntensity, targetIntensity, t);
            }

            spotLight.intensity = _currentIntensity;
        }

        private float CastValidDistance(Vector3 origin, Vector3 dir, float maxDist)
        {
            int count = Physics.RaycastNonAlloc(origin, dir, _probeHits, maxDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closest = maxDist;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                var hit = _probeHits[i];
                if (hit.transform == null) continue;
                if (hit.transform.IsChildOf(transform)) continue;
                if (_playerRoot != null && hit.transform.IsChildOf(_playerRoot)) continue;

                if (hit.distance < closest)
                {
                    closest = hit.distance;
                    found = true;
                }
            }

            if (!found) return probeMaxDistance;
            return Mathf.Max(0.25f, closest - probeBackOffset);
        }

        private void RefreshLightVisuals()
        {
            bool effectiveOn = _isLightOn && _wasSmallDarkMode;
            if (spotLight != null)
            {
                spotLight.enabled = effectiveOn;
                if (effectiveOn && !_wasEffectivelyOn)
                {
                    UpdateAdaptiveIntensity(snapImmediate: true);
                }
            }
            _wasEffectivelyOn = effectiveOn;

            if (lensRenderer != null)
            {
                Material mat = Application.isPlaying ? lensRenderer.material : lensRenderer.sharedMaterial;
                if (mat != null)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", effectiveOn ? beamEmissionColor * lensEmissionMultiplier : Color.black);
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
