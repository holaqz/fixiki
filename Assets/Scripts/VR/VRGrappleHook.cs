using System.Collections;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Comfort-first wrist grappling hook on the Left hand:
    /// aims at VRGrappleAnchor points when Left hand is empty, fires a physical cable line on Left Trigger,
    /// fades the screen gently via BNG.ScreenFader, teleports to the anchor landing point, and fades back in.
    /// </summary>
    public class VRGrappleHook : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform muzzleTransform;
        [SerializeField] private Grabber leftGrabber;
        [SerializeField] private BNGPlayerController playerController;
        [SerializeField] private CharacterController characterController;
        [SerializeField] private ScreenFader screenFader;

        [Header("Grapple Settings")]
        [SerializeField] private float maxRange = 24f;
        [SerializeField] private float aimSphereRadius = 0.45f;
        [SerializeField] private float cableFlyDuration = 0.16f;
        [SerializeField] private float fadeHoldDuration = 0.16f;
        [SerializeField] private float cooldownSeconds = 0.35f;
        [SerializeField] private LayerMask anchorLayers = ~0;

        [Header("Hook Flight Animation")]
        [SerializeField] private float hookFlySpeed = 16f;
        [SerializeField] private float minFlyDuration = 0.30f;
        [SerializeField] private float maxFlyDuration = 0.62f;
        [SerializeField] private float latchHoldDuration = 0.26f;
        [SerializeField] private int ropeSegments = 16;

        [Header("Lines")]
        [SerializeField] private LineRenderer aimLine;
        [SerializeField] private LineRenderer ropeLine;

        private VRGrappleAnchor _hoveredAnchor;
        private VRGrappleAnchor _latchedAnchor;
        private bool _isGrappling;
        private float _lastGrappleTime = -10f;

        // Runtime 3D grappling hook projectile + latch sparks
        private GameObject _hookRoot;
        private Transform[] _clawPivots;
        private ParticleSystem _latchSparks;
        private Material _hookMetalMat;
        private Material _hookGlowMat;
        private Material _ropeMat;
        private Material _sparkMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private VRInGameMenuController _inGameMenu;

        public bool IsGrappling => _isGrappling;
        public VRGrappleAnchor HoveredAnchor => _hoveredAnchor;

        private void Awake()
        {
            if (playerController == null) playerController = GetComponentInChildren<BNGPlayerController>();
            if (characterController == null && playerController != null) characterController = playerController.GetComponent<CharacterController>();
            if (screenFader == null) screenFader = GetComponentInChildren<ScreenFader>(true);
        }

        private void OnDestroy()
        {
            if (_hookRoot != null) Destroy(_hookRoot);
            if (_hookMetalMat != null) Destroy(_hookMetalMat);
            if (_hookGlowMat != null) Destroy(_hookGlowMat);
            if (_ropeMat != null) Destroy(_ropeMat);
            if (_sparkMat != null) Destroy(_sparkMat);
        }

        private void Update()
        {
            if (_isGrappling)
            {
                HideAimLine();
                return;
            }

            if (_inGameMenu == null) _inGameMenu = FindFirstObjectByType<VRInGameMenuController>();
            if (_inGameMenu != null && (_inGameMenu.IsPauseOpen || _inGameMenu.IsCompleteOverlayOpen))
            {
                SetHoveredAnchor(null);
                HideAimLine();
                return;
            }

            if (PCRepairGameManager.Instance != null &&
                PCRepairGameManager.Instance.CurrentScaleMode == PlayerScaleMode.BigHuman)
            {
                SetHoveredAnchor(null);
                HideAimLine();
                return;
            }

            bool leftHandBusy = leftGrabber != null && leftGrabber.HoldingItem;
            if (leftHandBusy || muzzleTransform == null)
            {
                SetHoveredAnchor(null);
                HideAimLine();
                return;
            }

            UpdateAim();

            if (_hoveredAnchor != null && Time.time - _lastGrappleTime >= cooldownSeconds && ReadLeftTriggerDown())
            {
                StartCoroutine(GrappleWithFadeRoutine(_hoveredAnchor));
            }
        }

        public void Configure(
            Transform muzzle,
            Grabber grabber,
            BNGPlayerController bngController,
            CharacterController cc,
            ScreenFader fader,
            LineRenderer aim,
            LineRenderer rope,
            LayerMask layers)
        {
            muzzleTransform = muzzle;
            leftGrabber = grabber;
            playerController = bngController;
            characterController = cc;
            screenFader = fader;
            aimLine = aim;
            ropeLine = rope;
            anchorLayers = layers;
        }

        private void OnDisable()
        {
            CancelGrapple();
        }

        public void CancelGrapple()
        {
            bool wasGrappling = _isGrappling;
            if (_isGrappling)
            {
                StopAllCoroutines();
                _isGrappling = false;
            }
            if (_latchedAnchor != null)
            {
                _latchedAnchor.SetLatchedVisual(false);
                _latchedAnchor = null;
            }
            SetHoveredAnchor(null);
            HideAimLine();
            HideHookAndRope();
            if (wasGrappling && screenFader != null)
            {
                screenFader.DoFadeOut();
            }
        }

        /// <summary>
        /// Fires the grapple hook at a specific anchor (usable by automated verification).
        /// </summary>
        public bool TryFireAtAnchor(VRGrappleAnchor anchor)
        {
            if (anchor == null || _isGrappling) return false;
            StartCoroutine(GrappleWithFadeRoutine(anchor));
            return true;
        }

        private void UpdateAim()
        {
            Vector3 origin = muzzleTransform.position;
            Vector3 dir = muzzleTransform.forward;

            VRGrappleAnchor found = null;
            Vector3 endPoint = origin + dir * maxRange;

            if (Physics.SphereCast(origin, aimSphereRadius, dir, out RaycastHit hit, maxRange, anchorLayers, QueryTriggerInteraction.Collide))
            {
                var anchor = hit.collider.GetComponentInParent<VRGrappleAnchor>();
                if (anchor != null)
                {
                    // Ignore anchors right at our feet (< 1.4m) so we don't misfire onto our own platform
                    if (Vector3.Distance(origin, anchor.HookPosition) > 1.4f)
                    {
                        found = anchor;
                        endPoint = anchor.HookPosition;
                    }
                }
            }

            SetHoveredAnchor(found);
            DrawAimLine(origin, endPoint, found != null);
        }

        private IEnumerator GrappleWithFadeRoutine(VRGrappleAnchor target)
        {
            _isGrappling = true;
            _lastGrappleTime = Time.time;
            SetHoveredAnchor(null);
            HideAimLine();

            EnsureHookVisuals();

            Vector3 hookPos = target.HookPosition;
            Vector3 landingPos = target.LandingPosition;
            Quaternion landingRot = target.LandingRotation;
            bool rotatePlayer = target.RotatePlayerOnLand;

            Vector3 launchOrigin = muzzleTransform != null ? muzzleTransform.position : transform.position;
            float distance = Vector3.Distance(launchOrigin, hookPos);
            float minDur = Mathf.Max(minFlyDuration, cableFlyDuration);
            float flyDuration = Mathf.Clamp(distance / Mathf.Max(4f, hookFlySpeed), minDur, maxFlyDuration);
            float arcHeight = Mathf.Clamp(distance * 0.055f, 0.06f, 0.42f);

            ProceduralAudio.Instance.PlayGrappleShoot();
            VRHaptics.Pulse(ControllerHand.Left, 0.55f, 0.45f, 0.08f);

            if (_hookRoot != null)
            {
                _hookRoot.SetActive(true);
                _hookRoot.transform.position = launchOrigin;
                SetClawOpenAngle(-12f); // Streamlined folded claws on launch
            }

            if (ropeLine != null)
            {
                ropeLine.positionCount = Mathf.Max(2, ropeSegments);
                ropeLine.enabled = true;
            }

            // 1. Flight phase: 3D grappling hook flies out of the player's hand to the target with a whipping cable
            float elapsed = 0f;
            float spinAngle = 0f;
            Vector3 prevHookPos = launchOrigin;
            while (elapsed < flyDuration)
            {
                if (IsAbortedByBigMode())
                {
                    AbortGrappleCleanly();
                    yield break;
                }

                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / flyDuration);
                // Slight ease-out ballistic feel: crisp launch, readable approach
                float progress = 1f - Mathf.Pow(1f - u, 1.45f);

                Vector3 start = muzzleTransform != null ? muzzleTransform.position : transform.position;
                Vector3 linearPos = Vector3.Lerp(launchOrigin, hookPos, progress);
                float arcOffset = Mathf.Sin(progress * Mathf.PI) * arcHeight;
                Vector3 currentHookPos = linearPos + Vector3.up * arcOffset;

                if (_hookRoot != null)
                {
                    _hookRoot.transform.position = currentHookPos;
                    Vector3 travelDir = currentHookPos - prevHookPos;
                    if (travelDir.sqrMagnitude < 0.00001f) travelDir = hookPos - start;
                    if (travelDir.sqrMagnitude > 0.00001f)
                    {
                        spinAngle += Time.deltaTime * 540f * (1f - u * 0.55f);
                        _hookRoot.transform.rotation = Quaternion.LookRotation(travelDir.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, spinAngle);
                    }

                    // Claws flare wide open right before reaching the anchor
                    float flare = Mathf.SmoothStep(-12f, 48f, Mathf.InverseLerp(0.55f, 0.96f, u));
                    SetClawOpenAngle(flare);
                }

                float whipAmp = Mathf.Clamp(distance * 0.035f, 0.04f, 0.22f) * (1f - u * 0.72f);
                UpdateRopeCurve(start, currentHookPos, whipAmp, elapsed * 26f, 2.5f);

                prevHookPos = currentHookPos;
                yield return null;
            }

            // 2. Latch phase: hook hits anchor, claws clamp shut, sparks burst, rope pulls taut BEFORE fade
            Vector3 latchStart = muzzleTransform != null ? muzzleTransform.position : transform.position;
            Vector3 impactDir = (hookPos - latchStart);
            Quaternion latchRot = impactDir.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(impactDir.normalized, Vector3.up)
                : Quaternion.identity;

            if (_hookRoot != null)
            {
                _hookRoot.transform.position = hookPos;
                _hookRoot.transform.rotation = latchRot;
                SetClawOpenAngle(48f);
            }

            if (_latchSparks != null)
            {
                _latchSparks.transform.position = hookPos;
                _latchSparks.transform.rotation = Quaternion.LookRotation(-(latchRot * Vector3.forward), Vector3.up);
                _latchSparks.Play();
            }

            _latchedAnchor = target;
            if (_latchedAnchor != null) _latchedAnchor.SetLatchedVisual(true);

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.Pulse(ControllerHand.Left, 0.85f, 0.65f, 0.12f);

            float latchElapsed = 0f;
            float holdDur = Mathf.Max(0.14f, latchHoldDuration);
            while (latchElapsed < holdDur)
            {
                if (IsAbortedByBigMode())
                {
                    AbortGrappleCleanly();
                    yield break;
                }

                latchElapsed += Time.deltaTime;
                float lu = Mathf.Clamp01(latchElapsed / holdDur);

                // Snappy claw clamp + slight pull-back tension recoil
                float clampT = Mathf.Clamp01(latchElapsed / 0.085f);
                float clawAngle = Mathf.Lerp(48f, 10f, clampT * clampT);
                SetClawOpenAngle(clawAngle);

                if (_hookRoot != null)
                {
                    // Subtle micro-jerk back along rope when tension engages
                    float yank = Mathf.Sin(Mathf.Clamp01((latchElapsed - 0.06f) / 0.12f) * Mathf.PI) * 0.035f;
                    _hookRoot.transform.position = hookPos - (latchRot * Vector3.forward) * yank;
                }

                Vector3 handPos = muzzleTransform != null ? muzzleTransform.position : transform.position;
                // Guitar-string vibration quickly damping to a dead-straight taut cable
                float vibAmp = Mathf.Lerp(0.055f, 0f, Mathf.Clamp01(lu * 1.45f));
                UpdateRopeCurve(handPos, _hookRoot != null ? _hookRoot.transform.position : hookPos, vibAmp, latchElapsed * 55f, 1.0f);

                yield return null;
            }

            // 3. Comfort fade to black (starts only after hook has visibly latched and pulled taut!)
            if (screenFader != null)
            {
                screenFader.FadeInSpeed = 8f;
                screenFader.DoFadeIn();

                float fadeElapsed = 0f;
                while (fadeElapsed < fadeHoldDuration)
                {
                    if (IsAbortedByBigMode())
                    {
                        AbortGrappleCleanly();
                        yield break;
                    }

                    fadeElapsed += Time.deltaTime;
                    Vector3 handPos = muzzleTransform != null ? muzzleTransform.position : transform.position;
                    UpdateRopeCurve(handPos, hookPos, 0f, 0f, 1f);
                    yield return null;
                }
            }

            if (IsAbortedByBigMode())
            {
                AbortGrappleCleanly();
                yield break;
            }

            // 4. Move player cleanly to landing spot while faded
            MoveCharacterToDestination(landingPos, landingRot, rotatePlayer);

            if (_latchedAnchor != null)
            {
                _latchedAnchor.SetLatchedVisual(false);
                _latchedAnchor = null;
            }
            HideHookAndRope();

            yield return new WaitForEndOfFrame();

            // 5. Fade screen back in
            if (screenFader != null)
            {
                screenFader.FadeOutSpeed = 6f;
                screenFader.DoFadeOut();
            }

            VRHaptics.Pulse(ControllerHand.Left, 0.4f, 0.3f, 0.08f);
            _isGrappling = false;
        }

        private bool IsAbortedByBigMode()
        {
            return PCRepairGameManager.Instance != null &&
                   PCRepairGameManager.Instance.CurrentScaleMode == PlayerScaleMode.BigHuman;
        }

        private void AbortGrappleCleanly()
        {
            if (_latchedAnchor != null)
            {
                _latchedAnchor.SetLatchedVisual(false);
                _latchedAnchor = null;
            }
            HideHookAndRope();
            if (screenFader != null) screenFader.DoFadeOut();
            _isGrappling = false;
        }

        private void HideHookAndRope()
        {
            if (ropeLine != null) ropeLine.enabled = false;
            if (_hookRoot != null) _hookRoot.SetActive(false);
            if (_latchSparks != null && _latchSparks.isPlaying) _latchSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void UpdateRopeCurve(Vector3 start, Vector3 end, float waveAmp, float phase, float cycles)
        {
            if (ropeLine == null) return;
            int count = ropeLine.positionCount;
            if (count < 2)
            {
                ropeLine.positionCount = 2;
                ropeLine.SetPosition(0, start);
                ropeLine.SetPosition(1, end);
                return;
            }

            Vector3 dir = end - start;
            Vector3 up = Vector3.up;
            Vector3 side = Vector3.Cross(dir.normalized, up);
            if (side.sqrMagnitude < 0.001f) side = Vector3.right;
            else side.Normalize();
            Vector3 orthoUp = Vector3.Cross(side, dir.normalized).normalized;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                if (waveAmp > 0.0001f && i > 0 && i < count - 1)
                {
                    float env = Mathf.Sin(t * Mathf.PI);
                    float wave = Mathf.Sin(t * Mathf.PI * 2f * cycles - phase);
                    p += orthoUp * (env * wave * waveAmp) + side * (env * Mathf.Cos(t * Mathf.PI * 2f * cycles - phase) * waveAmp * 0.45f);
                }
                ropeLine.SetPosition(i, p);
            }
        }

        private void SetClawOpenAngle(float degrees)
        {
            if (_clawPivots == null) return;
            for (int i = 0; i < _clawPivots.Length; i++)
            {
                if (_clawPivots[i] != null)
                {
                    _clawPivots[i].localRotation = Quaternion.Euler(degrees, 0f, 0f);
                }
            }
        }

        private void EnsureHookVisuals()
        {
            if (_hookRoot != null) return;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _hookMetalMat = new Material(litShader);
            SetMatColor(_hookMetalMat, new Color(0.42f, 0.44f, 0.47f, 1f), Color.black, 0.65f, 0.45f);

            _hookGlowMat = new Material(litShader);
            SetMatColor(_hookGlowMat, new Color(0.62f, 0.64f, 0.67f, 1f), Color.black, 0.72f, 0.52f);

            // Make the grappling cable clean matte steel gray (URP/Unlit so LineRenderer never renders pitch-black without normals!)
            if (ropeLine != null)
            {
                Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? litShader;
                _ropeMat = new Material(unlitShader);
                Color matteSteel = new Color(0.54f, 0.57f, 0.62f, 1f);
                if (_ropeMat.HasProperty("_BaseColor")) _ropeMat.SetColor("_BaseColor", matteSteel);
                if (_ropeMat.HasProperty("_Color")) _ropeMat.SetColor("_Color", matteSteel);
                ropeLine.sharedMaterial = _ropeMat;
                ropeLine.startColor = matteSteel;
                ropeLine.endColor = matteSteel;
                ropeLine.startWidth = 0.016f;
                ropeLine.endWidth = 0.012f;
            }

            _hookRoot = new GameObject("VR_GrappleHook_Projectile");

            // Central steel body shaft (aligned along +Z forward)
            CreateVisualPart(_hookRoot.transform, "Shaft", PrimitiveType.Cylinder,
                new Vector3(0f, 0f, -0.05f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.055f, 0.13f, 0.055f), _hookMetalMat);

            // Nose cone cap
            CreateVisualPart(_hookRoot.transform, "Nose", PrimitiveType.Sphere,
                new Vector3(0f, 0f, 0.095f), Quaternion.identity, new Vector3(0.068f, 0.068f, 0.095f), _hookMetalMat);

            // Glowing cyan collar ring so the flying hook is unmistakable even in dark PC case corners
            CreateVisualPart(_hookRoot.transform, "GlowCollar", PrimitiveType.Cylinder,
                new Vector3(0f, 0f, 0.02f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.072f, 0.022f, 0.072f), _hookGlowMat);

            // 3 articulated grappling claws arranged at 120° around the nose
            _clawPivots = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                var mount = new GameObject($"ClawMount_{i}");
                mount.transform.SetParent(_hookRoot.transform, false);
                mount.transform.localPosition = new Vector3(0f, 0f, 0.055f);
                mount.transform.localRotation = Quaternion.Euler(0f, 0f, i * 120f);

                var pivot = new GameObject($"ClawPivot_{i}");
                pivot.transform.SetParent(mount.transform, false);
                pivot.transform.localPosition = new Vector3(0f, 0.028f, 0f);
                _clawPivots[i] = pivot.transform;

                // Swept claw arm extending back and outward
                CreateVisualPart(pivot.transform, "Arm", PrimitiveType.Cube,
                    new Vector3(0f, 0.055f, -0.045f), Quaternion.Euler(32f, 0f, 0f), new Vector3(0.022f, 0.135f, 0.026f), _hookMetalMat);

                // Pointed hook barb angled inward for catching the ring
                CreateVisualPart(pivot.transform, "Barb", PrimitiveType.Cube,
                    new Vector3(0f, 0.095f, -0.115f), Quaternion.Euler(-38f, 0f, 0f), new Vector3(0.018f, 0.078f, 0.022f), _hookGlowMat);
            }

            // Lightweight spark burst on latch
            var sparkGo = new GameObject("VR_GrappleHook_Sparks");
            sparkGo.transform.SetParent(_hookRoot.transform, false);
            _latchSparks = sparkGo.AddComponent<ParticleSystem>();
            _latchSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _latchSparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.048f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.86f, 0.42f, 1f), new Color(1f, 0.62f, 0.22f, 1f));
            main.gravityModifier = 0.7f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;

            var emission = _latchSparks.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });

            var shape = _latchSparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 58f;
            shape.radius = 0.04f;

            var psRend = sparkGo.GetComponent<ParticleSystemRenderer>();
            if (psRend != null)
            {
                Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                _sparkMat = new Material(particleShader);
                SetMatColor(_sparkMat, new Color(1f, 0.9f, 0.45f, 1f), Color.black, 0f, 0f);
                psRend.material = _sparkMat;
            }

            _hookRoot.SetActive(false);
        }

        private static void CreateVisualPart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private static void SetMatColor(Material mat, Color color, Color emission, float metallic, float smoothness)
        {
            if (mat == null) return;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, color);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0.001f && mat.HasProperty(EmissionColorId))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, emission);
            }
        }

        private void MoveCharacterToDestination(Vector3 destination, Quaternion rotation, bool rotatePlayer)
        {
            if (characterController != null && playerController != null)
            {
                characterController.enabled = false;

                // Keep exact foot clearance above destination regardless of dynamic HMD / Emulator capsule height
                float footOffsetFromTransform = characterController.center.y - (characterController.height * 0.5f);
                Vector3 targetPos = destination;
                targetPos.y = destination.y + 0.05f - footOffsetFromTransform;

                characterController.transform.position = targetPos;

                if (rotatePlayer)
                {
                    characterController.transform.rotation = rotation;
                    characterController.transform.eulerAngles = new Vector3(0f, characterController.transform.eulerAngles.y, 0f);
                }

                playerController.LastTeleportTime = Time.time;
                characterController.enabled = true;
            }
            else
            {
                transform.position = destination;
            }
        }

        private bool ReadLeftTriggerDown()
        {
            if (InputBridge.Instance == null) return false;
            return InputBridge.Instance.LeftTriggerDown;
        }

        private void SetHoveredAnchor(VRGrappleAnchor next)
        {
            if (_hoveredAnchor == next) return;
            if (_hoveredAnchor != null) _hoveredAnchor.SetHighlighted(false);
            _hoveredAnchor = next;
            if (_hoveredAnchor != null) _hoveredAnchor.SetHighlighted(true);
        }

        private void DrawAimLine(Vector3 start, Vector3 end, bool valid)
        {
            if (aimLine == null) return;
            aimLine.enabled = true;
            aimLine.SetPosition(0, start);
            aimLine.SetPosition(1, end);

            Color c = valid ? new Color(0.2f, 1.0f, 0.45f, 0.85f) : new Color(0.75f, 0.8f, 0.85f, 0.25f);
            aimLine.startColor = c;
            aimLine.endColor = c;
        }

        private void HideAimLine()
        {
            if (aimLine != null && aimLine.enabled)
            {
                aimLine.enabled = false;
            }
        }
    }
}
