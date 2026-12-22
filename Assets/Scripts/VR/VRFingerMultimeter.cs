using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Allows Small Fixik to diagnose repair components and fuse holders by touching both
    /// index fingertips to a target's two probe contacts (or holding [V] on PC).
    /// Displays probe dots near valid targets / when pointing, draws a crackling 5-segment
    /// diagnostic arc while charging, and relays the reading to VRPomogator.
    /// </summary>
    public class VRFingerMultimeter : MonoBehaviour
    {
        [Header("Hand References (Auto-Discovered if Empty)")]
        [SerializeField] private Grabber leftGrabber;
        [SerializeField] private Grabber rightGrabber;
        [SerializeField] private HandController leftHandController;
        [SerializeField] private HandController rightHandController;

        [Header("Probe Tuning")]
        [SerializeField] private float probeHoldSeconds = 0.35f;
        [SerializeField] private float botProbeHoldSeconds = 0.28f;
        [SerializeField] private float targetCooldownSeconds = 1.10f;
        [SerializeField] private float vrProbeRayLength = 0.85f;
        [SerializeField] private float vrBotRayLength = 1.85f;
        [SerializeField] private float vrBotRayRadius = 0.16f;
        [SerializeField] private float vrTouchRadius = 0.08f;
        [SerializeField] private float pcProbeMaxDistance = 1.80f;
        [SerializeField] private float showDotNearDistance = 0.85f;
        [SerializeField] private float targetRefreshInterval = 1.5f;

        private const int ArcPointCount = 6; // 5 crackling segments
        private const float FingertipForwardFallback = 0.075f;
        private const float DotScale = 0.018f;
        private const float RayWidth = 0.0045f;
        private const float PostFlashDuration = 0.18f;

        private readonly List<IFingerProbeTarget> _targets = new List<IFingerProbeTarget>();
        private readonly Dictionary<IFingerProbeTarget, float> _targetCooldowns = new Dictionary<IFingerProbeTarget, float>();
        private readonly List<IFingerProbeTarget> _pruneBuffer = new List<IFingerProbeTarget>();

        private Transform _leftTipTransform;
        private Transform _rightTipTransform;
        private bool _handsSearched;

        private GameObject _leftDotGo;
        private GameObject _rightDotGo;
        private Material _leftDotMat;
        private Material _rightDotMat;

        private GameObject _arcGo;
        private LineRenderer _arcRenderer;
        private Material _arcMat;

        private GameObject _leftRayGo;
        private LineRenderer _leftRayRenderer;
        private GameObject _rightRayGo;
        private LineRenderer _rightRayRenderer;
        private Material _rayMat;

        private VRPomogator _pomogator;
        private Camera _cachedCamera;
        private bool _initialRefreshDone;
        private float _nextRefreshTime;
        private float _nextPulseTime;
        private float _chargeTimer;
        private IFingerProbeTarget _chargingTarget;
        private bool _chargingViaPc;

        private float _flashUntilTime = -1f;
        private Vector3 _flashA;
        private Vector3 _flashB;
        private Color _flashColor = Color.cyan;

        public void ApplyVrProbeTuning()
        {
            vrProbeRayLength = 0.85f;
            vrBotRayLength = 1.85f;
            vrBotRayRadius = 0.16f;
            botProbeHoldSeconds = 0.28f;
        }

        private void Start()
        {
            if (vrProbeRayLength < 0.75f) ApplyVrProbeTuning();
            CreateVisuals();
            DiscoverHands();
            RefreshTargets();
        }

        private void OnDisable()
        {
            ResetCharge();
            SetDotsActive(false, false);
            HideAimRays();
            if (_arcRenderer != null) _arcRenderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_leftDotGo != null) Destroy(_leftDotGo);
            if (_rightDotGo != null) Destroy(_rightDotGo);
            if (_arcGo != null) Destroy(_arcGo);
            if (_leftRayGo != null) Destroy(_leftRayGo);
            if (_rightRayGo != null) Destroy(_rightRayGo);
            if (_leftDotMat != null) Destroy(_leftDotMat);
            if (_rightDotMat != null) Destroy(_rightDotMat);
            if (_arcMat != null) Destroy(_arcMat);
            if (_rayMat != null) Destroy(_rayMat);
        }

        private void Update()
        {
            PCRepairGameManager mgr = PCRepairGameManager.Instance;
            if (mgr != null && mgr.CurrentScaleMode != PlayerScaleMode.SmallFixik)
            {
                ResetCharge();
                SetDotsActive(false, false);
                HideAimRays();
                if (_arcRenderer != null) _arcRenderer.enabled = false;
                return;
            }

            if (!_initialRefreshDone || ((_targets.Count == 0 || _pomogator == null) && Time.unscaledTime >= _nextRefreshTime))
            {
                RefreshTargets();
            }

            if (leftGrabber == null || rightGrabber == null)
            {
                if (!_handsSearched) DiscoverHands();
            }

            PruneDeadTargets();

            bool showFlash = Time.unscaledTime < _flashUntilTime;
            bool bothHandsFree = leftGrabber != null && rightGrabber != null
                && !leftGrabber.HoldingItem && !rightGrabber.HoldingItem;
            bool xrActive = UnityEngine.XR.XRSettings.isDeviceActive;
            bool pcHeld = IsPcProbeHeld();

            Vector3 leftTip = Vector3.zero;
            Vector3 rightTip = Vector3.zero;
            bool hasVrHands = leftGrabber != null && rightGrabber != null;

            if (hasVrHands)
            {
                leftTip = GetTipWorldPosition(leftGrabber, _leftTipTransform);
                rightTip = GetTipWorldPosition(rightGrabber, _rightTipTransform);
            }

            IFingerProbeTarget vrCandidate = null;
            IFingerProbeTarget pcCandidate = null;

            if (pcHeld)
            {
                pcCandidate = FindPcRayTarget(hasVrHands, leftTip, rightTip, out Vector3 pcAimEnd, out bool pcHitTarget);
                if (hasVrHands)
                {
                    SetDotsActive(true, true);
                    if (_leftDotGo != null) _leftDotGo.transform.position = leftTip;
                    if (_rightDotGo != null) _rightDotGo.transform.position = rightTip;
                    Color rayCol = pcHitTarget ? new Color(0.20f, 1.0f, 0.72f, 0.95f) : new Color(0.18f, 0.78f, 1.0f, 0.50f);
                    DrawAimRay(_leftRayRenderer, leftTip, pcAimEnd, rayCol);
                    DrawAimRay(_rightRayRenderer, rightTip, pcAimEnd, rayCol);
                }
                else
                {
                    SetDotsActive(false, false);
                    Camera cam = GetMainCamera();
                    if (cam != null)
                    {
                        Color rayCol = pcHitTarget ? new Color(0.20f, 1.0f, 0.72f, 0.95f) : new Color(0.18f, 0.78f, 1.0f, 0.50f);
                        DrawAimRay(_rightRayRenderer, cam.transform.position - cam.transform.up * 0.08f, pcAimEnd, rayCol);
                    }
                    if (_leftRayRenderer != null) _leftRayRenderer.enabled = false;
                }
            }
            else if (xrActive && bothHandsFree)
            {
                UpdateProbeDots(true, leftTip, rightTip);
                vrCandidate = FindVrRayOrTouchTarget(leftTip, rightTip);
            }
            else
            {
                SetDotsActive(false, false);
                HideAimRays();
            }

            IFingerProbeTarget activeTarget = vrCandidate ?? pcCandidate;
            bool viaPc = vrCandidate == null && pcCandidate != null;

            if (activeTarget != null && activeTarget.IsAlive())
            {
                Vector3 contactA = activeTarget.ProbeContactA;
                Vector3 contactB = activeTarget.ProbeContactB;
                Vector3 midPoint = (contactA + contactB) * 0.5f;

                if (activeTarget.RequiresPowerOffToProbe && mgr != null && !mgr.IsPowerCut)
                {
                    SetCooldown(activeTarget);
                    ResetCharge();
                    mgr.TriggerElectricShock(ControllerHand.None, midPoint);
                    TriggerArcFlash(contactA, contactB, new Color(1f, 0.85f, 0.2f));
                    return;
                }

                if (_chargingTarget != activeTarget || _chargingViaPc != viaPc)
                {
                    _chargingTarget = activeTarget;
                    _chargingViaPc = viaPc;
                    _chargeTimer = 0f;
                    _nextPulseTime = 0f;
                }

                _chargeTimer += Time.deltaTime;
                DrawCracklingArc(contactA, contactB, new Color(0.18f, 0.92f, 1f), 0.035f);
                if (_pomogator != null)
                {
                    _pomogator.NotifyProbeCharging();
                }

                if (activeTarget is VRSaboteurBot activeBot)
                {
                    activeBot.NotifyBeingProbed();
                }

                if (Time.unscaledTime >= _nextPulseTime)
                {
                    _nextPulseTime = Time.unscaledTime + 0.09f;
                    VRHaptics.PulseBoth(0.18f, 0.16f, 0.04f);
                }

                float requiredHold = activeTarget is VRSaboteurBot ? botProbeHoldSeconds : probeHoldSeconds;
                if (_chargeTimer >= requiredHold)
                {
                    ExecuteProbeComplete(activeTarget, mgr);
                    ResetCharge();
                }
            }
            else
            {
                ResetCharge();
                if (showFlash)
                {
                    DrawCracklingArc(_flashA, _flashB, _flashColor, 0.055f);
                }
                else if (_arcRenderer != null && _arcRenderer.enabled)
                {
                    _arcRenderer.enabled = false;
                }
            }
        }

        /// <summary>
        /// Immediately rescans the scene for IFingerProbeTarget MonoBehaviours and caches VRPomogator.
        /// </summary>
        public void RefreshTargets()
        {
            _initialRefreshDone = true;
            _nextRefreshTime = Time.unscaledTime + Mathf.Max(0.5f, targetRefreshInterval);
            _targets.Clear();

            var psuParts = FindObjectsByType<VRPsuComponentPart>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < psuParts.Length; i++)
            {
                if (psuParts[i] != null && psuParts[i].IsAlive()) _targets.Add(psuParts[i]);
            }
            var fuseSlots = FindObjectsByType<VRFuseSlot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < fuseSlots.Length; i++)
            {
                if (fuseSlots[i] != null && fuseSlots[i].IsAlive()) _targets.Add(fuseSlots[i]);
            }
            var fuseItems = FindObjectsByType<VRFuseItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < fuseItems.Length; i++)
            {
                if (fuseItems[i] != null && fuseItems[i].IsAlive()) _targets.Add(fuseItems[i]);
            }
            var bots = FindObjectsByType<VRSaboteurBot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bots.Length; i++)
            {
                if (bots[i] != null && bots[i].IsAlive()) _targets.Add(bots[i]);
            }

            if (_pomogator == null)
            {
                _pomogator = FindFirstObjectByType<VRPomogator>();
            }

            if (leftGrabber == null || rightGrabber == null)
            {
                DiscoverHands();
            }
        }

        public void RegisterTarget(IFingerProbeTarget target)
        {
            if (!target.IsAlive()) return;
            if (!_targets.Contains(target))
            {
                _targets.Add(target);
            }
        }

        /// <summary>
        /// Triggers a probe reading immediately on the given target (for automated/editor tests).
        /// Respects power-off shock safety.
        /// </summary>
        public bool ForceProbeTargetForTest(IFingerProbeTarget target)
        {
            if (!target.IsAlive() || !target.CanBeFingerProbed) return false;

            PCRepairGameManager mgr = PCRepairGameManager.Instance;
            if (mgr != null && mgr.CurrentScaleMode != PlayerScaleMode.SmallFixik) return false;

            Vector3 contactA = target.ProbeContactA;
            Vector3 contactB = target.ProbeContactB;
            Vector3 midPoint = (contactA + contactB) * 0.5f;

            if (target.RequiresPowerOffToProbe && mgr != null && !mgr.IsPowerCut)
            {
                mgr.TriggerElectricShock(ControllerHand.None, midPoint);
                TriggerArcFlash(contactA, contactB, new Color(1f, 0.85f, 0.2f));
                return false;
            }

            if (_pomogator == null)
            {
                _pomogator = FindFirstObjectByType<VRPomogator>();
            }

            ExecuteProbeComplete(target, mgr);
            return true;
        }

        private void ExecuteProbeComplete(IFingerProbeTarget target, PCRepairGameManager mgr)
        {
            Vector3 contactA = target.ProbeContactA;
            Vector3 contactB = target.ProbeContactB;
            Vector3 midPoint = (contactA + contactB) * 0.5f;

            target.OnFingerProbeComplete(out string face, out Color col, out bool isFaulty, out string statusMessage);
            SetCooldown(target);

            if (_pomogator == null)
            {
                _pomogator = FindFirstObjectByType<VRPomogator>();
            }
            if (_pomogator != null)
            {
                _pomogator.ShowDiagnosticReading(face, col, 3.4f, midPoint);
            }

            if (isFaulty)
            {
                ProceduralAudio.Instance.PlayErrorBuzz();
            }
            else
            {
                ProceduralAudio.Instance.PlayProbeBeep();
            }

            VRHaptics.PulseBoth(isFaulty ? 0.55f : 0.35f, isFaulty ? 0.5f : 0.4f, isFaulty ? 0.14f : 0.08f);
            mgr?.NotifyRepairProgress(statusMessage, isFaulty);
            TriggerArcFlash(contactA, contactB, col);
        }

        private IFingerProbeTarget FindVrRayOrTouchTarget(Vector3 leftTip, Vector3 rightTip)
        {
            // 1. Two-finger laser ray aiming (both rays must hit the exact same target)
            bool leftPointing = leftHandController != null && leftHandController.PointAmount > 0.25f;
            bool rightPointing = rightHandController != null && rightHandController.PointAmount > 0.25f;
            bool showRays = leftPointing || rightPointing
                || IsNearAnyTarget(leftTip, showDotNearDistance)
                || IsNearAnyTarget(rightTip, showDotNearDistance)
                || IsNearBot(leftTip, 2.0f)
                || IsNearBot(rightTip, 2.0f);

            IFingerProbeTarget leftRayTarget = null;
            IFingerProbeTarget rightRayTarget = null;

            if (showRays && leftGrabber != null && rightGrabber != null)
            {
                Vector3 leftDir = leftGrabber.transform.forward;
                Vector3 rightDir = rightGrabber.transform.forward;
                Vector3 leftEnd = leftTip + leftDir * vrProbeRayLength;
                Vector3 rightEnd = rightTip + rightDir * vrProbeRayLength;

                if (Physics.Raycast(leftTip, leftDir, out RaycastHit hitL, vrProbeRayLength, ~0, QueryTriggerInteraction.Collide))
                {
                    leftEnd = hitL.point;
                    leftRayTarget = ResolveProbeTarget(hitL.collider);
                }
                if (leftRayTarget == null && Physics.SphereCast(leftTip, vrBotRayRadius, leftDir, out RaycastHit botHitL, vrBotRayLength, ~0, QueryTriggerInteraction.Collide))
                {
                    var b = botHitL.collider.GetComponentInParent<VRSaboteurBot>();
                    if (b != null && b.CanBeFingerProbed)
                    {
                        leftRayTarget = b;
                        leftEnd = botHitL.point;
                    }
                }

                if (Physics.Raycast(rightTip, rightDir, out RaycastHit hitR, vrProbeRayLength, ~0, QueryTriggerInteraction.Collide))
                {
                    rightEnd = hitR.point;
                    rightRayTarget = ResolveProbeTarget(hitR.collider);
                }
                if (rightRayTarget == null && Physics.SphereCast(rightTip, vrBotRayRadius, rightDir, out RaycastHit botHitR, vrBotRayLength, ~0, QueryTriggerInteraction.Collide))
                {
                    var b = botHitR.collider.GetComponentInParent<VRSaboteurBot>();
                    if (b != null && b.CanBeFingerProbed)
                    {
                        rightRayTarget = b;
                        rightEnd = botHitR.point;
                    }
                }

                Color colL = leftRayTarget != null ? new Color(0.20f, 1.0f, 0.72f, 0.92f) : new Color(0.16f, 0.80f, 1.0f, 0.45f);
                Color colR = rightRayTarget != null ? new Color(0.20f, 1.0f, 0.72f, 0.92f) : new Color(1.0f, 0.36f, 0.26f, 0.45f);
                DrawAimRay(_leftRayRenderer, leftTip, leftEnd, colL);
                DrawAimRay(_rightRayRenderer, rightTip, rightEnd, colR);

                if (leftRayTarget != null && leftRayTarget == rightRayTarget &&
                    leftRayTarget.IsAlive() && leftRayTarget.CanBeFingerProbed && !IsOnCooldown(leftRayTarget))
                {
                    return leftRayTarget;
                }
            }
            else
            {
                HideAimRays();
            }

            // 2. Tight direct physical fingertip contact fallback
            for (int i = 0; i < _targets.Count; i++)
            {
                IFingerProbeTarget t = _targets[i];
                if (!t.IsAlive() || !t.CanBeFingerProbed) continue;
                if (IsOnCooldown(t)) continue;

                float r = t is VRSaboteurBot
                    ? Mathf.Max(vrTouchRadius, Mathf.Min(0.45f, t.FingerProbeRadius))
                    : Mathf.Min(vrTouchRadius, Mathf.Max(0.02f, t.FingerProbeRadius));
                Vector3 a = t.ProbeContactA;
                Vector3 b = t.ProbeContactB;

                bool directMatch = Vector3.Distance(leftTip, a) <= r && Vector3.Distance(rightTip, b) <= r;
                bool swappedMatch = Vector3.Distance(leftTip, b) <= r && Vector3.Distance(rightTip, a) <= r;
                if (directMatch || swappedMatch)
                {
                    return t;
                }
            }
            return null;
        }

        private Camera GetMainCamera()
        {
            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled)
            {
                _cachedCamera = Camera.main;
            }
            return _cachedCamera;
        }

        private IFingerProbeTarget FindPcRayTarget(bool hasVrHands, Vector3 leftTip, Vector3 rightTip, out Vector3 endPoint, out bool hitValidTarget)
        {
            endPoint = Vector3.zero;
            hitValidTarget = false;

            Camera cam = GetMainCamera();
            if (cam == null) return null;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            endPoint = ray.origin + ray.direction * pcProbeMaxDistance;

            IFingerProbeTarget target = null;
            if (Physics.Raycast(ray, out RaycastHit hit, pcProbeMaxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                endPoint = hit.point;
                target = ResolveProbeTarget(hit.collider);
            }
            else if (Physics.SphereCast(ray, 0.025f, out RaycastHit sHit, pcProbeMaxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                IFingerProbeTarget candidate = ResolveProbeTarget(sHit.collider);
                if (candidate != null)
                {
                    endPoint = sHit.point;
                    target = candidate;
                }
            }

            if (target != null && target.IsAlive() && target.CanBeFingerProbed)
            {
                hitValidTarget = true;
                if (!IsOnCooldown(target))
                {
                    return target;
                }
            }

            return null;
        }

        private static IFingerProbeTarget ResolveProbeTarget(Collider col)
        {
            if (col == null) return null;
            var part = col.GetComponentInParent<VRPsuComponentPart>();
            if (part != null) return part;
            var fuseItem = col.GetComponentInParent<VRFuseItem>();
            if (fuseItem != null) return fuseItem;
            var fuseSlot = col.GetComponentInParent<VRFuseSlot>();
            if (fuseSlot != null) return fuseSlot;
            var bot = col.GetComponentInParent<VRSaboteurBot>();
            if (bot != null) return bot;
            return null;
        }

        private void UpdateProbeDots(bool bothHandsFree, Vector3 leftTip, Vector3 rightTip)
        {
            if (!bothHandsFree)
            {
                SetDotsActive(false, false);
                return;
            }

            bool leftNear = IsNearAnyTarget(leftTip, showDotNearDistance);
            bool rightNear = IsNearAnyTarget(rightTip, showDotNearDistance);
            bool leftPointing = leftHandController != null && leftHandController.PointAmount > 0.35f;
            bool rightPointing = rightHandController != null && rightHandController.PointAmount > 0.35f;

            bool showLeft = leftNear || leftPointing;
            bool showRight = rightNear || rightPointing;

            if (_leftDotGo != null)
            {
                _leftDotGo.transform.position = leftTip;
                if (_leftDotGo.activeSelf != showLeft) _leftDotGo.SetActive(showLeft);
            }

            if (_rightDotGo != null)
            {
                _rightDotGo.transform.position = rightTip;
                if (_rightDotGo.activeSelf != showRight) _rightDotGo.SetActive(showRight);
            }
        }

        private bool IsNearBot(Vector3 point, float maxDist)
        {
            float maxSqr = maxDist * maxDist;
            for (int i = 0; i < _targets.Count; i++)
            {
                if (!(_targets[i] is VRSaboteurBot bot) || !bot.IsAlive() || !bot.CanBeFingerProbed) continue;
                Vector3 mid = (bot.ProbeContactA + bot.ProbeContactB) * 0.5f;
                if ((point - mid).sqrMagnitude <= maxSqr) return true;
            }
            return false;
        }

        private bool IsNearAnyTarget(Vector3 point, float maxDist)
        {
            float maxSqr = maxDist * maxDist;
            for (int i = 0; i < _targets.Count; i++)
            {
                IFingerProbeTarget t = _targets[i];
                if (!t.IsAlive() || !t.CanBeFingerProbed) continue;

                Vector3 a = t.ProbeContactA;
                Vector3 b = t.ProbeContactB;
                Vector3 mid = (a + b) * 0.5f;

                if ((point - a).sqrMagnitude <= maxSqr ||
                    (point - b).sqrMagnitude <= maxSqr ||
                    (point - mid).sqrMagnitude <= maxSqr)
                {
                    return true;
                }
            }
            return false;
        }

        private void DiscoverHands()
        {
            _handsSearched = true;

            if (leftGrabber == null || rightGrabber == null)
            {
                Grabber[] grabbers = FindObjectsByType<Grabber>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < grabbers.Length; i++)
                {
                    Grabber g = grabbers[i];
                    if (g == null) continue;
                    if (g.HandSide == ControllerHand.Left && leftGrabber == null)
                    {
                        leftGrabber = g;
                    }
                    else if (g.HandSide == ControllerHand.Right && rightGrabber == null)
                    {
                        rightGrabber = g;
                    }
                }
            }

            if (leftHandController == null || rightHandController == null)
            {
                HandController[] controllers = FindObjectsByType<HandController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < controllers.Length; i++)
                {
                    HandController hc = controllers[i];
                    if (hc == null) continue;
                    if (leftGrabber != null && hc.grabber == leftGrabber)
                    {
                        leftHandController = hc;
                    }
                    else if (rightGrabber != null && hc.grabber == rightGrabber)
                    {
                        rightHandController = hc;
                    }
                    else if (leftGrabber != null && leftHandController == null && hc.GetComponentInChildren<Grabber>(true) == leftGrabber)
                    {
                        leftHandController = hc;
                    }
                    else if (rightGrabber != null && rightHandController == null && hc.GetComponentInChildren<Grabber>(true) == rightGrabber)
                    {
                        rightHandController = hc;
                    }
                }
            }

            if (leftGrabber != null && _leftTipTransform == null)
            {
                _leftTipTransform = FindIndexFingertip(leftGrabber, leftHandController);
            }
            if (rightGrabber != null && _rightTipTransform == null)
            {
                _rightTipTransform = FindIndexFingertip(rightGrabber, rightHandController);
            }
        }

        private static Transform FindIndexFingertip(Grabber grabber, HandController hc)
        {
            Transform found = null;
            if (hc != null && hc.HandAnimator != null)
            {
                found = SearchIndexTipRecursive(hc.HandAnimator.transform);
            }
            if (found == null && hc != null)
            {
                found = SearchIndexTipRecursive(hc.transform);
            }
            if (found == null && grabber != null && grabber.HandsGraphics != null)
            {
                found = SearchIndexTipRecursive(grabber.HandsGraphics);
            }
            if (found == null && grabber != null && grabber.transform.parent != null)
            {
                found = SearchIndexTipRecursive(grabber.transform.parent);
            }
            if (found == null && grabber != null)
            {
                found = SearchIndexTipRecursive(grabber.transform);
            }
            return found;
        }

        private static Transform SearchIndexTipRecursive(Transform root)
        {
            if (root == null) return null;

            Transform bestTip = null;
            Transform bestFallback = null;
            Transform[] children = root.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < children.Length; i++)
            {
                Transform tr = children[i];
                if (tr == null) continue;
                string lower = tr.name.ToLowerInvariant();
                if (!lower.Contains("index")) continue;

                if (lower.Contains("tip") || lower.Contains("end"))
                {
                    bestTip = tr;
                    break;
                }
                if (lower.Contains("distal") || lower.Contains("3"))
                {
                    if (bestFallback == null) bestFallback = tr;
                }
            }

            return bestTip != null ? bestTip : bestFallback;
        }

        private static Vector3 GetTipWorldPosition(Grabber grabber, Transform cachedTip)
        {
            if (cachedTip != null)
            {
                return cachedTip.position;
            }
            if (grabber != null)
            {
                return grabber.transform.position + grabber.transform.forward * FingertipForwardFallback;
            }
            return Vector3.zero;
        }

        private void CreateVisuals()
        {
            Shader unlitShader = FindUnlitShader();

            _leftDotMat = CreateColoredMaterial(unlitShader, new Color(0.06f, 0.20f, 0.26f), new Color(0.10f, 0.85f, 1.0f) * 1.4f);
            _rightDotMat = CreateColoredMaterial(unlitShader, new Color(0.95f, 0.16f, 0.14f), new Color(1.0f, 0.22f, 0.18f) * 1.4f);
            _arcMat = CreateColoredMaterial(unlitShader, Color.white, Color.white * 1.8f);
            _rayMat = CreateColoredMaterial(unlitShader, new Color(0.20f, 0.90f, 1.0f, 0.85f), new Color(0.20f, 0.90f, 1.0f) * 1.3f);

            _leftDotGo = CreateProbeDot("FingerProbe_Dot_Left", _leftDotMat);
            _rightDotGo = CreateProbeDot("FingerProbe_Dot_Right", _rightDotMat);

            _arcGo = new GameObject("FingerProbe_DiagnosticArc");
            _arcGo.transform.SetParent(transform, false);
            _arcRenderer = _arcGo.AddComponent<LineRenderer>();
            _arcRenderer.useWorldSpace = true;
            _arcRenderer.positionCount = ArcPointCount;
            _arcRenderer.startWidth = 0.008f;
            _arcRenderer.endWidth = 0.008f;
            _arcRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _arcRenderer.receiveShadows = false;
            _arcRenderer.enabled = false;
            if (_arcMat != null)
            {
                _arcRenderer.sharedMaterial = _arcMat;
            }

            _leftRayGo = CreateAimRayObject("FingerProbe_Ray_Left", out _leftRayRenderer);
            _rightRayGo = CreateAimRayObject("FingerProbe_Ray_Right", out _rightRayRenderer);
        }

        private GameObject CreateAimRayObject(string goName, out LineRenderer lr)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = RayWidth;
            lr.endWidth = RayWidth * 0.65f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            if (_rayMat != null)
            {
                lr.sharedMaterial = _rayMat;
            }
            return go;
        }

        private static void DrawAimRay(LineRenderer lr, Vector3 start, Vector3 end, Color color)
        {
            if (lr == null) return;
            lr.enabled = true;
            lr.startColor = color;
            lr.endColor = color;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
        }

        private void HideAimRays()
        {
            if (_leftRayRenderer != null && _leftRayRenderer.enabled) _leftRayRenderer.enabled = false;
            if (_rightRayRenderer != null && _rightRayRenderer.enabled) _rightRayRenderer.enabled = false;
        }

        private GameObject CreateProbeDot(string goName, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = goName;
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * DotScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
                if (mat != null) rend.sharedMaterial = mat;
            }

            go.SetActive(false);
            return go;
        }

        private void DrawCracklingArc(Vector3 pointA, Vector3 pointB, Color color, float jitterAmp)
        {
            if (_arcRenderer == null) return;

            _arcRenderer.enabled = true;
            _arcRenderer.positionCount = ArcPointCount;
            _arcRenderer.startColor = color;
            _arcRenderer.endColor = color;

            Vector3 dir = pointB - pointA;
            float len = dir.magnitude;
            Vector3 up = len > 0.0001f ? Vector3.Cross(dir.normalized, Vector3.up) : Vector3.up;
            if (up.sqrMagnitude < 0.001f) up = Vector3.right;
            up.Normalize();
            Vector3 side = len > 0.0001f ? Vector3.Cross(dir.normalized, up).normalized : Vector3.forward;

            float scaledJitter = Mathf.Min(jitterAmp, Mathf.Max(0.01f, len * 0.14f));
            for (int i = 0; i < ArcPointCount; i++)
            {
                float t = i / (float)(ArcPointCount - 1);
                Vector3 p = Vector3.Lerp(pointA, pointB, t);
                if (i > 0 && i < ArcPointCount - 1)
                {
                    float j1 = Random.Range(-scaledJitter, scaledJitter);
                    float j2 = Random.Range(-scaledJitter, scaledJitter);
                    p += up * j1 + side * j2;
                }
                _arcRenderer.SetPosition(i, p);
            }
        }

        private void TriggerArcFlash(Vector3 a, Vector3 b, Color color)
        {
            _flashA = a;
            _flashB = b;
            _flashColor = color;
            _flashUntilTime = Time.unscaledTime + PostFlashDuration;
            DrawCracklingArc(a, b, color, 0.055f);
        }

        private void SetDotsActive(bool leftActive, bool rightActive)
        {
            if (_leftDotGo != null && _leftDotGo.activeSelf != leftActive) _leftDotGo.SetActive(leftActive);
            if (_rightDotGo != null && _rightDotGo.activeSelf != rightActive) _rightDotGo.SetActive(rightActive);
        }

        private void ResetCharge()
        {
            _chargingTarget = null;
            _chargingViaPc = false;
            _chargeTimer = 0f;
        }

        private bool IsOnCooldown(IFingerProbeTarget target)
        {
            if (target == null) return false;
            return _targetCooldowns.TryGetValue(target, out float until) && Time.unscaledTime < until;
        }

        private void SetCooldown(IFingerProbeTarget target)
        {
            if (target == null) return;
            _targetCooldowns[target] = Time.unscaledTime + targetCooldownSeconds;
        }

        private void PruneDeadTargets()
        {
            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                if (!_targets[i].IsAlive())
                {
                    _targets.RemoveAt(i);
                }
            }

            if (_targetCooldowns.Count == 0) return;
            _pruneBuffer.Clear();
            foreach (var kv in _targetCooldowns)
            {
                if (!kv.Key.IsAlive() || Time.unscaledTime >= kv.Value + 5f)
                {
                    _pruneBuffer.Add(kv.Key);
                }
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _targetCooldowns.Remove(_pruneBuffer[i]);
            }
        }

        private static Shader FindUnlitShader()
        {
            return Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
        }

        private static Material CreateColoredMaterial(Shader shader, Color baseColor, Color emissionColor)
        {
            if (shader == null) return null;
            Material mat = new Material(shader);
            mat.color = baseColor;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor);
            }
            return mat;
        }

        private static bool IsPcProbeHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.vKey.isPressed)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.V)) return true;
#endif
            return false;
        }
    }
}
