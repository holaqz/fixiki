using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Portable flashlight for darkened sealed-PC interiors.
    /// Can be held in hand or mounted on the player's shoulder/headlamp (F toggles beam, G or A/X mounts).
    /// </summary>
    [DefaultExecutionOrder(-10)]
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

        [Header("Head-Mount Slot Settings (Hand Drop Above Head)")]
        [SerializeField] private Vector3 headMountLocalOffset = new Vector3(0.0f, 0.16f, 0.08f);
        [SerializeField] private Vector3 headMountZoneLocalCenter = new Vector3(0.0f, 0.14f, 0.06f);
        [SerializeField] private float headMountCatchRadius = 0.24f;
        [SerializeField] private float headMountPreviewRadius = 0.44f;
        [SerializeField] private Color beamEmissionColor = new Color(1.0f, 0.94f, 0.72f);

        private Transform _defaultParent;
        private Transform _playerRoot;
        private bool _isLightOn = true;
        private bool _isShoulderMounted;
        private bool _wasMountedBeforeBigHuman;
        private bool _wasSmallDarkMode = true;
        private bool _isSealedOrder = true;
        private bool _userToggledLight;
        private bool _wasEffectivelyOn;
        private bool _wasHeldLastFrame;
        private bool _wasInHeadZone;
        private float _remountBlockedUntil = -1f;
        private float _currentIntensity = 12f;
        private float _targetIntensity = 12f;
        private float _nextProbeTime;
        private Camera _cachedCam;
        private float _lastToggleTime = -10f;
        private bool _playerShadowsDisabled;
        private bool _headCollisionIgnored;
        private readonly RaycastHit[] _probeHits = new RaycastHit[12];
        private GameObject _headSlotPreviewGo;
        private Renderer _headSlotPreviewRend;
        private Material _previewMat;
        private MaterialPropertyBlock _previewMpb;
        private MaterialPropertyBlock _lensMpb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public bool IsLightOn => _isLightOn;
        public bool IsShoulderMounted => _isShoulderMounted;

        /// <summary>
        /// True when the flashlight is currently inside the player's above-head headlamp mount catch zone.
        /// Used by VRPomogator so releasing the flashlight to head-mount is never swallowed by drone auto-stow.
        /// </summary>
        private Camera GetMainCamera()
        {
            if (_cachedCam == null || !_cachedCam.isActiveAndEnabled) _cachedCam = Camera.main;
            return _cachedCam;
        }

        public bool IsInHeadMountCatchZone()
        {
            if (!_wasSmallDarkMode || _isShoulderMounted || Time.unscaledTime < _remountBlockedUntil) return false;
            Camera cam = GetMainCamera();
            if (cam == null) return false;
            Vector3 slotWorld = cam.transform.TransformPoint(headMountZoneLocalCenter);
            return Vector3.Distance(transform.position, slotWorld) <= headMountCatchRadius + 0.05f;
        }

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

        private void OnDisable()
        {
            HideHeadSlotPreview();
            _wasHeldLastFrame = false;
            _wasInHeadZone = false;
        }

        private void OnDestroy()
        {
            if (_headSlotPreviewGo != null)
            {
                Destroy(_headSlotPreviewGo);
                _headSlotPreviewGo = null;
            }
            if (_previewMat != null)
            {
                Destroy(_previewMat);
                _previewMat = null;
            }
        }

        private void Update()
        {
            bool held = grabbable != null && grabbable.BeingHeld;
            ControllerHand holdHand = held ? VRHaptics.GetHoldingHand(grabbable) : ControllerHand.None;

            if (held && _isShoulderMounted)
            {
                DetachFromShoulder(keepKinematics: false);
                _remountBlockedUntil = Time.unscaledTime + 0.55f;
            }

            // Head-mount slot: bring flashlight above head & release by hand (no VR button needed)
            Camera cam = GetMainCamera();
            bool inMountWindow = _wasSmallDarkMode && !_isShoulderMounted && cam != null && Time.unscaledTime >= _remountBlockedUntil;
            if (held && inMountWindow)
            {
                Vector3 slotWorld = cam.transform.TransformPoint(headMountZoneLocalCenter);
                float distToSlot = Vector3.Distance(transform.position, slotWorld);
                bool showPreview = distToSlot <= headMountPreviewRadius;
                bool inCatchZone = distToSlot <= headMountCatchRadius;
                if (showPreview)
                {
                    UpdateHeadSlotPreview(cam.transform.TransformPoint(headMountLocalOffset), cam.transform.rotation, inCatchZone);
                }
                else
                {
                    HideHeadSlotPreview();
                }

                if (inCatchZone && !_wasInHeadZone && holdHand != ControllerHand.None)
                {
                    VRHaptics.Pulse(holdHand, 0.30f, 0.24f, 0.035f);
                }
                _wasInHeadZone = inCatchZone;
            }
            else if (_wasHeldLastFrame && !held && inMountWindow)
            {
                HideHeadSlotPreview();
                Vector3 slotWorld = cam.transform.TransformPoint(headMountZoneLocalCenter);
                if (Vector3.Distance(transform.position, slotWorld) <= headMountCatchRadius)
                {
                    MountToHead();
                }
                _wasInHeadZone = false;
            }
            else
            {
                HideHeadSlotPreview();
                _wasInHeadZone = false;
            }
            _wasHeldLastFrame = held;

            bool toggleLightPressed = IsKeyPressedThisFrame(true);
            // [G] kept strictly as desktop keyboard fallback; VR uses physical head-slot release
            bool toggleMountPressed = IsKeyPressedThisFrame(false);

            if (held && InputBridge.Instance != null)
            {
                if ((holdHand == ControllerHand.Right && InputBridge.Instance.RightTriggerDown) ||
                    (holdHand == ControllerHand.Left && InputBridge.Instance.LeftTriggerDown))
                {
                    toggleLightPressed = true;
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
                    VRHaptics.Pulse(holdHand, 0.35f, 0.25f, 0.04f);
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
            _wasMountedBeforeBigHuman = false;
            HideHeadSlotPreview();
            DetachFromShoulder(keepKinematics: false);
        }

        public bool ForceMountToHeadForTest()
        {
            return MountToHead();
        }

        public bool ToggleShoulderMount()
        {
            if (_isShoulderMounted)
            {
                DetachFromShoulder(keepKinematics: false);
                ProceduralAudio.Instance.PlayClick();
                PCRepairGameManager.Instance?.NotifyRepairProgress("Фонарик снят с головы");
                return false;
            }

            return MountToHead();
        }

        private bool MountToHead()
        {
            Transform mountTarget = Camera.main != null ? Camera.main.transform : null;
            if (mountTarget == null) return false;

            if (grabbable != null && grabbable.BeingHeld)
            {
                grabbable.DropItem(false, true);
            }

            _isShoulderMounted = true;
            _wasMountedBeforeBigHuman = false;
            HideHeadSlotPreview();
            DisableOwnAndRigShadows(forceRigScan: true);
            IgnoreHeadCollision();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = true;
                rb.useGravity = false;
            }
            if (grabbable != null)
            {
                grabbable.enabled = true;
            }

            transform.SetParent(mountTarget, false);
            transform.localPosition = headMountLocalOffset;
            transform.localRotation = Quaternion.identity;

            if (!_isLightOn) _isLightOn = true;
            _userToggledLight = true;
            RefreshLightVisuals();

            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.35f, 0.3f, 0.05f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Фонарик закреплён на голове ✓");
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

            if (mode != PlayerScaleMode.SmallFixik && _isShoulderMounted)
            {
                _wasMountedBeforeBigHuman = true;
                HideHeadSlotPreview();
                gameObject.SetActive(false);
                return;
            }
            if (mode == PlayerScaleMode.SmallFixik && _wasMountedBeforeBigHuman)
            {
                _wasMountedBeforeBigHuman = false;
                if (_isShoulderMounted) gameObject.SetActive(true);
            }

            RefreshLightVisuals();
        }

        private void UpdateHeadSlotPreview(Vector3 worldPos, Quaternion worldRot, bool inCatchZone)
        {
            if (_headSlotPreviewGo == null)
            {
                _headSlotPreviewGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                _headSlotPreviewGo.name = "Flashlight_HeadSlot_Preview";
                var col = _headSlotPreviewGo.GetComponent<Collider>();
                if (col != null) Destroy(col);
                _headSlotPreviewRend = _headSlotPreviewGo.GetComponent<Renderer>();
                if (_headSlotPreviewRend != null)
                {
                    _headSlotPreviewRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _headSlotPreviewRend.receiveShadows = false;
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                    if (sh != null)
                    {
                        _previewMat = new Material(sh);
                        if (_previewMat.HasProperty("_Surface")) _previewMat.SetFloat("_Surface", 1f);
                        _previewMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        _previewMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        _previewMat.SetInt("_ZWrite", 0);
                        _previewMat.renderQueue = 3100;
                        _headSlotPreviewRend.sharedMaterial = _previewMat;
                    }
                }
                _headSlotPreviewGo.transform.localScale = new Vector3(0.11f, 0.012f, 0.11f);
            }

            _headSlotPreviewGo.transform.position = worldPos;
            _headSlotPreviewGo.transform.rotation = worldRot * Quaternion.Euler(90f, 0f, 0f);
            if (!_headSlotPreviewGo.activeSelf) _headSlotPreviewGo.SetActive(true);

            if (_headSlotPreviewRend != null)
            {
                if (_previewMpb == null) _previewMpb = new MaterialPropertyBlock();
                Color c = inCatchZone ? new Color(0.22f, 0.96f, 0.55f, 0.72f) : new Color(0.20f, 0.80f, 1.0f, 0.35f);
                _headSlotPreviewRend.GetPropertyBlock(_previewMpb);
                _previewMpb.SetColor(BaseColorId, c);
                _previewMpb.SetColor(ColorId, c);
                _headSlotPreviewRend.SetPropertyBlock(_previewMpb);
            }
        }

        private void HideHeadSlotPreview()
        {
            if (_headSlotPreviewGo != null && _headSlotPreviewGo.activeSelf)
            {
                _headSlotPreviewGo.SetActive(false);
            }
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

            if (snapImmediate || Time.unscaledTime >= _nextProbeTime)
            {
                _nextProbeTime = Time.unscaledTime + 0.05f; // 20Hz raycast probe (smoothly lerped at 90Hz below)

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
                _targetIntensity = Mathf.Clamp(irr * effectiveDist * effectiveDist, minAdaptiveIntensity, maxAdaptiveIntensity);
            }

            if (snapImmediate)
            {
                _currentIntensity = _targetIntensity;
            }
            else
            {
                float t = 1f - Mathf.Exp(-intensityAdaptSpeed * Time.deltaTime);
                _currentIntensity = Mathf.Lerp(_currentIntensity, _targetIntensity, t);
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
                if (_lensMpb == null) _lensMpb = new MaterialPropertyBlock();
                lensRenderer.GetPropertyBlock(_lensMpb);
                _lensMpb.SetColor(EmissionColorId, effectiveOn ? beamEmissionColor * lensEmissionMultiplier : Color.black);
                lensRenderer.SetPropertyBlock(_lensMpb);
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
