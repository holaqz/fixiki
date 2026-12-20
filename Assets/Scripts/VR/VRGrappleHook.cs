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

        [Header("Lines")]
        [SerializeField] private LineRenderer aimLine;
        [SerializeField] private LineRenderer ropeLine;

        private VRGrappleAnchor _hoveredAnchor;
        private bool _isGrappling;
        private float _lastGrappleTime = -10f;

        public bool IsGrappling => _isGrappling;
        public VRGrappleAnchor HoveredAnchor => _hoveredAnchor;

        private void Awake()
        {
            if (playerController == null) playerController = GetComponentInChildren<BNGPlayerController>();
            if (characterController == null && playerController != null) characterController = playerController.GetComponent<CharacterController>();
            if (screenFader == null) screenFader = GetComponentInChildren<ScreenFader>(true);
        }

        private void Update()
        {
            if (_isGrappling)
            {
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
            if (_isGrappling)
            {
                StopAllCoroutines();
                _isGrappling = false;
            }
            SetHoveredAnchor(null);
            HideAimLine();
            if (ropeLine != null) ropeLine.enabled = false;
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

            Vector3 hookPos = target.HookPosition;
            Vector3 landingPos = target.LandingPosition;
            Quaternion landingRot = target.LandingRotation;
            bool rotatePlayer = target.RotatePlayerOnLand;

            ProceduralAudio.Instance.PlayGrappleShoot();
            VRHaptics.Pulse(ControllerHand.Left, 0.55f, 0.45f, 0.08f);

            // 1. Shoot visual rope to the anchor point
            if (ropeLine != null)
            {
                ropeLine.enabled = true;
                float t = 0f;
                while (t < cableFlyDuration)
                {
                    t += Time.deltaTime;
                    float frac = Mathf.Clamp01(t / cableFlyDuration);
                    Vector3 start = muzzleTransform != null ? muzzleTransform.position : transform.position;
                    ropeLine.SetPosition(0, start);
                    ropeLine.SetPosition(1, Vector3.Lerp(start, hookPos, frac));
                    yield return null;
                }
            }

            // Hook latched click + pulse
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.Pulse(ControllerHand.Left, 0.85f, 0.6f, 0.1f);

            // 2. Comfort fade to black (prevents VR motion sickness)
            if (screenFader != null)
            {
                screenFader.FadeInSpeed = 8f;
                screenFader.DoFadeIn();
                yield return new WaitForSeconds(fadeHoldDuration);
            }

            // Abort cleanly if the player switched to Big Mode mid-fade
            if (PCRepairGameManager.Instance != null &&
                PCRepairGameManager.Instance.CurrentScaleMode == PlayerScaleMode.BigHuman)
            {
                if (ropeLine != null) ropeLine.enabled = false;
                if (screenFader != null) screenFader.DoFadeOut();
                _isGrappling = false;
                yield break;
            }

            // 3. Move player cleanly to landing spot while faded
            MoveCharacterToDestination(landingPos, landingRot, rotatePlayer);

            if (ropeLine != null)
            {
                ropeLine.enabled = false;
            }

            yield return new WaitForEndOfFrame();

            // 4. Fade screen back in
            if (screenFader != null)
            {
                screenFader.FadeOutSpeed = 6f;
                screenFader.DoFadeOut();
            }

            VRHaptics.Pulse(ControllerHand.Left, 0.4f, 0.3f, 0.08f);
            _isGrappling = false;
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
