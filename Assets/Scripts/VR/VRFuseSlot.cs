using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    public enum FuseSlotState
    {
        Intact = 0,
        BlownSeated = 1,
        BlownWigglingX = 2,
        BlownWigglingZ = 3,
        BlownReadyToPull = 4,
        Empty = 5,
        ReplacedWrong = 6,
        Repaired = 7,
        HalfSeated = 8
    }

    /// <summary>
    /// Individual PSU fuse holder supporting multimeter diagnosis, 2-axis wiggle extraction
    /// (for both blown AND intact fuses), less-sensitive two-stage cartridge insertion
    /// (seat one end at a tilt, then push/click the protruding end flush), and nominal-rating validation (5A / 10A / 16A).
    /// </summary>
    public class VRFuseSlot : MonoBehaviour, IFingerProbeTarget
    {
        [Header("Slot Config")]
        [SerializeField] private string slotLabel = "F2";
        [SerializeField] private int requiredAmps = 10;
        [SerializeField] private Transform fuseVisual;
        [SerializeField] private Grabbable blownFuseGrabbable;
        [SerializeField] private Renderer statusLedRenderer;
        [SerializeField] private Text progressLabel;
        [SerializeField] private SnapZone replacementSnapZone;
        [SerializeField] private Transform probeContact;
        [SerializeField] private ParticleSystem blownSparks;
        [SerializeField] private GameObject emptyGhostVisual;
        [SerializeField] private VRFuseItem intactRemovableFuse;

        [Header("Wiggle & Snap Tuning")]
        [SerializeField] private float vrOscillateAmplitude = 0.045f;
        [SerializeField] private float vrPullDistance = 0.08f;
        [SerializeField] private float pcOperateRadius = 2.6f;
        [SerializeField] private int swingsPerAxis = 3;
        [SerializeField] private float clipSnapRadiusHeld = 0.14f;
        [SerializeField] private float clipSnapRadiusReleased = 0.16f;
        [SerializeField] private float maxJawPlaneZOffset = 0.12f;
        [SerializeField] private float maxInsertTiltAngle = 46f;
        [SerializeField] private float heldInsertDwellSeconds = 0.14f;
        [SerializeField] private float halfSeatedTiltAngle = 28f;
        [SerializeField] private float pushTipRadius = 0.18f;
        [SerializeField] private float pushInwardThreshold = 0.035f;
        [SerializeField] private float halfSeatedPullDistance = 0.17f;
        [SerializeField] private float seatAnimDuration = 0.085f;

        private FuseSlotState _state = FuseSlotState.Intact;
        private Vector3 _baseVisualLocalPos;
        private Vector3 _lastVrSamplePos;
        private bool _hasVrSample;
        private int _lastVrDirSign;
        private int _xSwings;
        private int _zSwings;
        private int _lastPcDirSign;
        private float _mouseAccum;
        private VRFuseItem _installedItem;
        private float _lastWarnTime = -10f;
        private float _snapCooldownUntil = -10f;
        private bool _extractingIntact;

        private Transform _clipTop;
        private Transform _clipBottom;
        private bool _halfSeatedTopEnd;
        private float _currentTiltAngle;
        private float _halfSeatedEnteredTime = -10f;
        private float _stateChangeCooldownUntil = -10f;
        private VRFuseItem _dwellCandidate;
        private float _dwellTimer;
        private bool _dwellSeatTopEnd;
        private bool _isAnimatingHalfSeat;
        private Vector3 _animStartPos;
        private Quaternion _animStartRot;
        private float _animTimer;
        private bool _isAnimatingClickIn;
        private float _clickInStartAngle;
        private bool _wasGrabbedWhileHalfSeated;
        private Vector3 _grabStartHandPos;
        private Grabber[] _cachedGrabbers;
        private VRFuseItem[] _cachedFuses;
        private readonly System.Collections.Generic.Dictionary<int, float> _handPushEntryZ = new System.Collections.Generic.Dictionary<int, float>();
        private Renderer _ghostRenderer;
        private Color _ghostBaseColor;
        private bool _ghostHighlighted;

        public string SlotLabel => slotLabel;
        public int RequiredAmps => requiredAmps;
        public FuseSlotState State => _state;
        public bool IsDiagnosed { get; private set; }
        public int InstalledWrongAmps { get; private set; }
        public bool IsRepaired => _state == FuseSlotState.Intact || _state == FuseSlotState.Repaired;
        public bool CanBeSabotaged => gameObject.activeInHierarchy &&
            (_state == FuseSlotState.Repaired || _state == FuseSlotState.ReplacedWrong || _state == FuseSlotState.HalfSeated) &&
            _installedItem != null;
        public bool IsHalfSeated => _state == FuseSlotState.HalfSeated;
        public bool HalfSeatedTopEnd => _halfSeatedTopEnd;
        public VRFuseItem InstalledItem => _installedItem;
        public Vector3 ProtrudingEndWorldPosition => GetProtrudingEndWorldPosition();
        public Vector3 ProbeContactPosition => probeContact != null ? probeContact.position : transform.position;
        public VRFuseItem IntactRemovableFuse => intactRemovableFuse;

        private bool IsFuseShieldAccessible()
        {
            var mgr = PCRepairGameManager.Instance;
            if (mgr == null || mgr.PsuQuestManager == null) return true;
            return mgr.PsuQuestManager.IsFuseShieldOpened;
        }

        // IFingerProbeTarget
        public bool CanBeFingerProbed => gameObject.activeInHierarchy && _state != FuseSlotState.Empty && IsFuseShieldAccessible();
        public bool RequiresPowerOffToProbe => true;
        public Vector3 ProbeContactA => _clipTop != null ? _clipTop.position : ProbeContactPosition;
        public Vector3 ProbeContactB => _clipBottom != null ? _clipBottom.position : transform.TransformPoint(new Vector3(0f, -0.24f, 0.08f));
        public float FingerProbeRadius => 0.18f;

        public void OnFingerProbeComplete(out string pomagatorFace, out Color feedbackColor, out bool isFaulty, out string statusMessage)
        {
            ProbeWithMultimeter(out bool isBlown, out int amps);
            if (_state == FuseSlotState.HalfSeated && _installedItem != null && !_installedItem.IsBlown)
            {
                isFaulty = true;
                pomagatorFace = "НЕ ДОЖ.";
                feedbackColor = new Color(1.0f, 0.72f, 0.15f);
                statusMessage = $"{slotLabel}: {_installedItem.NominalAmps}A не дожат до щелчка!";
                return;
            }
            if (_state == FuseSlotState.ReplacedWrong && _installedItem != null && !_installedItem.IsBlown)
            {
                isFaulty = true;
                pomagatorFace = $"{_installedItem.NominalAmps}A ≠ {requiredAmps}A";
                feedbackColor = new Color(1.0f, 0.58f, 0.12f);
                statusMessage = $"{slotLabel}: неверный номинал ({_installedItem.NominalAmps}A, нужен {requiredAmps}A)!";
                return;
            }
            isFaulty = isBlown;
            if (isBlown)
            {
                pomagatorFace = "OL ✕";
                feedbackColor = new Color(1.0f, 0.25f, 0.20f);
                statusMessage = $"{slotLabel}: ОБРЫВ ({amps}A)";
            }
            else
            {
                pomagatorFace = $"{amps}A ✓";
                feedbackColor = new Color(0.20f, 0.96f, 0.45f);
                statusMessage = $"{slotLabel}: норма ({amps}A)";
            }
        }

        public float GetDistanceToFuseContacts(Vector3 worldPoint)
        {
            Vector3 top = ProbeContactA;
            Vector3 bot = ProbeContactB;
            Vector3 ab = top - bot;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.0001f) return Vector3.Distance(worldPoint, top);
            float t = Mathf.Clamp01(Vector3.Dot(worldPoint - bot, ab) / lenSq);
            Vector3 closest = bot + ab * t;
            return Vector3.Distance(worldPoint, closest);
        }

        private void Awake()
        {
            if (fuseVisual != null) _baseVisualLocalPos = fuseVisual.localPosition;
            _clipTop = transform.Find("Clip_Top");
            _clipBottom = transform.Find("Clip_Bottom");
            if (emptyGhostVisual != null)
            {
                _ghostRenderer = emptyGhostVisual.GetComponent<Renderer>();
                if (_ghostRenderer != null && _ghostRenderer.sharedMaterial != null)
                {
                    _ghostBaseColor = _ghostRenderer.sharedMaterial.color;
                }
            }
            if (replacementSnapZone != null)
            {
                replacementSnapZone.enabled = false;
            }
        }

        private void OnEnable()
        {
            if (replacementSnapZone != null && replacementSnapZone.OnSnapEvent != null)
            {
                replacementSnapZone.OnSnapEvent.AddListener(HandleReplacementSnapped);
            }
        }

        private void OnDisable()
        {
            if (replacementSnapZone != null && replacementSnapZone.OnSnapEvent != null)
            {
                replacementSnapZone.OnSnapEvent.RemoveListener(HandleReplacementSnapped);
            }
        }

        private void Start()
        {
            RefreshVisuals();
        }

        private void Update()
        {
            UpdateSeatAnimations();

            if (_state == FuseSlotState.Intact ||
                _state == FuseSlotState.BlownSeated ||
                _state == FuseSlotState.BlownWigglingX ||
                _state == FuseSlotState.BlownWigglingZ ||
                _state == FuseSlotState.BlownReadyToPull)
            {
                UpdateWiggleExtraction();
            }
            else if (_state == FuseSlotState.Empty)
            {
                UpdateClipInsertion();
            }
            else if (_state == FuseSlotState.HalfSeated)
            {
                UpdateHalfSeatedInteraction();
            }
            else if (_state == FuseSlotState.ReplacedWrong || _state == FuseSlotState.Repaired)
            {
                if (Time.unscaledTime < _stateChangeCooldownUntil || _isAnimatingClickIn) return;
                UpdateSeatedFuseRemoval();
            }
        }

        private void LateUpdate()
        {
            if (_state == FuseSlotState.HalfSeated &&
                _installedItem != null &&
                _wasGrabbedWhileHalfSeated &&
                !_isAnimatingHalfSeat)
            {
                ApplyHingedPose(_installedItem, _halfSeatedTopEnd, _currentTiltAngle);
            }
        }

        public void Configure(
            string label,
            int amps,
            Transform visual,
            Grabbable blownGrab,
            Renderer ledRend,
            Text progLabel,
            SnapZone snapZone,
            Transform contact,
            ParticleSystem sparks,
            GameObject emptyGhost = null,
            VRFuseItem intactFuse = null)
        {
            if (replacementSnapZone != null && replacementSnapZone != snapZone && replacementSnapZone.OnSnapEvent != null)
            {
                replacementSnapZone.OnSnapEvent.RemoveListener(HandleReplacementSnapped);
            }

            slotLabel = label;
            requiredAmps = amps;
            fuseVisual = visual;
            blownFuseGrabbable = blownGrab;
            statusLedRenderer = ledRend;
            progressLabel = progLabel;
            replacementSnapZone = snapZone;
            probeContact = contact;
            blownSparks = sparks;
            if (emptyGhost != null) emptyGhostVisual = emptyGhost;
            if (intactFuse != null) intactRemovableFuse = intactFuse;

            if (fuseVisual != null) _baseVisualLocalPos = fuseVisual.localPosition;
            if (Application.isPlaying && isActiveAndEnabled && replacementSnapZone != null && replacementSnapZone.OnSnapEvent != null)
            {
                replacementSnapZone.OnSnapEvent.RemoveListener(HandleReplacementSnapped);
                replacementSnapZone.OnSnapEvent.AddListener(HandleReplacementSnapped);
            }
            RefreshVisuals();
        }

        public void SetEmptyGhostAndRemovable(GameObject emptyGhost, VRFuseItem intactFuse)
        {
            emptyGhostVisual = emptyGhost;
            intactRemovableFuse = intactFuse;
            RefreshVisuals();
        }

        public void SetBlown(bool blown)
        {
            IsDiagnosed = false;
            InstalledWrongAmps = 0;
            _installedItem = null;
            _xSwings = 0;
            _zSwings = 0;
            _lastPcDirSign = 0;
            _hasVrSample = false;
            _extractingIntact = !blown;
            _isAnimatingHalfSeat = false;
            _isAnimatingClickIn = false;
            _dwellCandidate = null;
            _dwellTimer = 0f;
            _handPushEntryZ.Clear();
            _wasGrabbedWhileHalfSeated = false;
            _currentTiltAngle = 0f;
            _halfSeatedTopEnd = false;
            SetGhostHighlight(false);

            _state = blown ? FuseSlotState.BlownSeated : FuseSlotState.Intact;
            if (fuseVisual != null)
            {
                fuseVisual.gameObject.SetActive(true);
                fuseVisual.localPosition = _baseVisualLocalPos;
                fuseVisual.localRotation = Quaternion.identity;
            }
            if (blownFuseGrabbable != null)
            {
                // Both blown AND intact fuses can now be wiggled and pulled out!
                blownFuseGrabbable.enabled = true;
                var rb = blownFuseGrabbable.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = false;
                    rb.useGravity = false;
                    rb.constraints = RigidbodyConstraints.FreezeAll;
                }
            }
            if (intactRemovableFuse != null)
            {
                intactRemovableFuse.IsSeatedInSlot = false;
                intactRemovableFuse.SetBlownState(blown);
                intactRemovableFuse.gameObject.SetActive(false);
            }
            if (replacementSnapZone != null)
            {
                replacementSnapZone.enabled = false;
            }
            RefreshVisuals();
        }

        public void ProbeWithMultimeter(out bool isBlown, out int amps)
        {
            amps = _installedItem != null ? _installedItem.NominalAmps : requiredAmps;
            bool wiggling = _state == FuseSlotState.BlownWigglingX ||
                            _state == FuseSlotState.BlownWigglingZ ||
                            _state == FuseSlotState.BlownReadyToPull;
            bool installedBlown = _installedItem != null && _installedItem.IsBlown;
            isBlown = _state == FuseSlotState.BlownSeated ||
                      (wiggling && !_extractingIntact) ||
                      installedBlown ||
                      _state == FuseSlotState.Empty;
            if (isBlown) IsDiagnosed = true;
            RefreshVisuals();
        }

        public bool ForceExtractForTest()
        {
            if (_state != FuseSlotState.Intact &&
                _state != FuseSlotState.BlownSeated &&
                _state != FuseSlotState.BlownWigglingX &&
                _state != FuseSlotState.BlownWigglingZ &&
                _state != FuseSlotState.BlownReadyToPull)
            {
                return _state == FuseSlotState.Empty;
            }

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                mgr.TriggerElectricShock(ControllerHand.None, ProbeContactPosition);
                return false;
            }

            _extractingIntact = (_state == FuseSlotState.Intact);
            _xSwings = swingsPerAxis;
            _zSwings = swingsPerAxis;
            CompleteExtraction(ControllerHand.None);
            return _state == FuseSlotState.Empty;
        }

        public bool ForceInsertFuseForTest(VRFuseItem fuse)
        {
            if (fuse == null) return false;
            if (_state != FuseSlotState.Empty) return false;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                Vector3 pos = replacementSnapZone != null ? replacementSnapZone.transform.position : ProbeContactPosition;
                mgr.BlockIfLivePower(fuse.Grabbable, pos);
                return false;
            }

            EnterHalfSeated(fuse, false, instant: true);
            CompleteFullSeat(ControllerHand.None, instant: true);
            return _state == FuseSlotState.Repaired || _state == FuseSlotState.ReplacedWrong;
        }

        public bool ForceHalfSeatForTest(VRFuseItem fuse, bool seatTopEnd = false)
        {
            if (fuse == null) return false;
            if (_state != FuseSlotState.Empty) return false;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                Vector3 pos = replacementSnapZone != null ? replacementSnapZone.transform.position : ProbeContactPosition;
                mgr.BlockIfLivePower(fuse.Grabbable, pos);
                return false;
            }

            EnterHalfSeated(fuse, seatTopEnd, instant: true);
            return _state == FuseSlotState.HalfSeated;
        }

        public bool ForceClickInHalfSeatedForTest()
        {
            if (_state != FuseSlotState.HalfSeated || _installedItem == null) return false;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                mgr.TriggerElectricShock(ControllerHand.None, GetProtrudingEndWorldPosition());
                return false;
            }

            CompleteFullSeat(ControllerHand.None, instant: true);
            return _state == FuseSlotState.Repaired || _state == FuseSlotState.ReplacedWrong;
        }

        public bool ForceReleaseHalfSeatedForTest()
        {
            if (_state != FuseSlotState.HalfSeated) return false;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                mgr.TriggerElectricShock(ControllerHand.None, GetProtrudingEndWorldPosition());
                return false;
            }

            ReleaseSeatedFuse(pushForward: true);
            return _state == FuseSlotState.Empty;
        }

        public void BlowUnderRatedFuse()
        {
            if (_state != FuseSlotState.ReplacedWrong) return;
            if (blownSparks != null) blownSparks.Play();
            ProceduralAudio.Instance.PlayElectricShock();

            if (_installedItem != null)
            {
                if (replacementSnapZone != null) replacementSnapZone.ReleaseAll();
                _installedItem.ResetToTray();
                _installedItem = null;
            }

            InstalledWrongAmps = 0;
            _state = FuseSlotState.Empty;
            _snapCooldownUntil = Time.unscaledTime + 0.5f;
            RefreshVisuals();
        }

        private void UpdateWiggleExtraction()
        {
            if (!IsFuseShieldAccessible())
            {
                if (blownFuseGrabbable != null && blownFuseGrabbable.BeingHeld) blownFuseGrabbable.DropItem(false, true);
                _hasVrSample = false;
                return;
            }
            bool vrHeld = blownFuseGrabbable != null && blownFuseGrabbable.BeingHeld;
            bool pcActive = !vrHeld && IsPcOperatingThisSlot();

            if (!vrHeld && !pcActive)
            {
                _hasVrSample = false;
                if (fuseVisual != null && (_state == FuseSlotState.Intact || _state == FuseSlotState.BlownSeated))
                {
                    fuseVisual.localPosition = _baseVisualLocalPos;
                }
                return;
            }

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                if (Time.unscaledTime - _lastWarnTime > 0.9f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    if (vrHeld)
                    {
                        mgr.BlockIfLivePower(blownFuseGrabbable, ProbeContactPosition);
                    }
                    else
                    {
                        mgr.TriggerElectricShock(ControllerHand.None, ProbeContactPosition);
                    }
                }
                return;
            }

            ControllerHand hand = VRHaptics.GetHoldingHand(blownFuseGrabbable);

            if (vrHeld)
            {
                HandleVrWiggle(hand);
            }
            else if (pcActive)
            {
                HandlePcWiggle();
            }
        }

        private void HandleVrWiggle(ControllerHand hand)
        {
            Grabber g = blownFuseGrabbable.GetPrimaryGrabber();
            if (g == null) return;

            Vector3 localHand = transform.InverseTransformPoint(g.transform.position);
            if (!_hasVrSample)
            {
                _lastVrSamplePos = localHand;
                _hasVrSample = true;
                _lastVrDirSign = 0;
                return;
            }

            if (_state == FuseSlotState.Intact || _state == FuseSlotState.BlownSeated || _state == FuseSlotState.BlownWigglingX)
            {
                float dx = localHand.x - _lastVrSamplePos.x;
                if (Mathf.Abs(dx) >= vrOscillateAmplitude)
                {
                    int sign = dx > 0 ? 1 : -1;
                    if (sign != _lastVrDirSign)
                    {
                        _lastVrDirSign = sign;
                        _lastVrSamplePos = localHand;
                        RegisterSwing(isXAxis: true, sign: sign, hand: hand);
                    }
                }
            }
            else if (_state == FuseSlotState.BlownWigglingZ)
            {
                float dy = localHand.y - _lastVrSamplePos.y;
                if (Mathf.Abs(dy) >= vrOscillateAmplitude)
                {
                    int sign = dy > 0 ? 1 : -1;
                    if (sign != _lastVrDirSign)
                    {
                        _lastVrDirSign = sign;
                        _lastVrSamplePos = localHand;
                        RegisterSwing(isXAxis: false, sign: sign, hand: hand);
                    }
                }
            }
            else if (_state == FuseSlotState.BlownReadyToPull)
            {
                float pullDist = Vector3.Distance(g.transform.position, transform.position);
                if (pullDist >= vrPullDistance + 0.30f)
                {
                    CompleteExtraction(hand);
                }
            }
        }

        private void HandlePcWiggle()
        {
            if (_state == FuseSlotState.Intact || _state == FuseSlotState.BlownSeated || _state == FuseSlotState.BlownWigglingX)
            {
                int keySign = ReadKeyPairSign(left: true);
                float mouseDelta = ReadMouseDelta(axisX: true);
                if (Mathf.Abs(mouseDelta) > 0.01f)
                {
                    _mouseAccum += mouseDelta;
                    if (Mathf.Abs(_mouseAccum) >= 14f)
                    {
                        keySign = _mouseAccum > 0f ? 1 : -1;
                        _mouseAccum = 0f;
                    }
                }

                if (keySign != 0 && keySign != _lastPcDirSign)
                {
                    _lastPcDirSign = keySign;
                    RegisterSwing(isXAxis: true, sign: keySign, hand: ControllerHand.None);
                }
            }
            else if (_state == FuseSlotState.BlownWigglingZ)
            {
                int keySign = ReadKeyPairSign(left: false);
                float mouseDelta = ReadMouseDelta(axisX: false);
                if (Mathf.Abs(mouseDelta) > 0.01f)
                {
                    _mouseAccum += mouseDelta;
                    if (Mathf.Abs(_mouseAccum) >= 14f)
                    {
                        keySign = _mouseAccum > 0f ? 1 : -1;
                        _mouseAccum = 0f;
                    }
                }

                if (keySign != 0 && keySign != _lastPcDirSign)
                {
                    _lastPcDirSign = keySign;
                    RegisterSwing(isXAxis: false, sign: keySign, hand: ControllerHand.None);
                }
            }
            else if (_state == FuseSlotState.BlownReadyToPull)
            {
                if (WasPullKeyPressed())
                {
                    CompleteExtraction(ControllerHand.None);
                }
            }
        }

        private void RegisterSwing(bool isXAxis, int sign, ControllerHand hand)
        {
            if (_state == FuseSlotState.Intact)
            {
                _extractingIntact = true;
                _state = FuseSlotState.BlownWigglingX;
            }
            else if (_state == FuseSlotState.BlownSeated)
            {
                _extractingIntact = false;
                _state = FuseSlotState.BlownWigglingX;
            }

            if (isXAxis)
            {
                _xSwings++;
                if (fuseVisual != null) fuseVisual.localPosition = _baseVisualLocalPos + new Vector3(sign * 0.05f, 0f, 0f);
                if (_xSwings >= swingsPerAxis)
                {
                    _state = FuseSlotState.BlownWigglingZ;
                    _lastVrDirSign = 0;
                    _lastPcDirSign = 0;
                    _mouseAccum = 0f;
                }
            }
            else
            {
                _zSwings++;
                if (fuseVisual != null) fuseVisual.localPosition = _baseVisualLocalPos + new Vector3(0f, sign * 0.05f, 0.03f);
                if (_zSwings >= swingsPerAxis)
                {
                    _state = FuseSlotState.BlownReadyToPull;
                }
            }

            ProceduralAudio.Instance.PlayClick();
            float amp = (_xSwings + _zSwings) / (float)(swingsPerAxis * 2);
            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, 0.25f + amp * 0.65f, 0.35f + amp * 0.45f, 0.05f);
            }

            RefreshVisuals();
        }

        private void CompleteExtraction(ControllerHand hand)
        {
            _state = FuseSlotState.Empty;
            _snapCooldownUntil = Time.unscaledTime + 0.9f;

            if (blownFuseGrabbable != null)
            {
                if (blownFuseGrabbable.BeingHeld) blownFuseGrabbable.DropItem(false, true);
                blownFuseGrabbable.enabled = false;
            }
            if (fuseVisual != null) fuseVisual.gameObject.SetActive(false);

            if (intactRemovableFuse != null)
            {
                Vector3 popPos = ProbeContactPosition + transform.forward * 0.28f;
                intactRemovableFuse.transform.SetParent(null, true);
                intactRemovableFuse.transform.position = popPos;
                intactRemovableFuse.transform.rotation = transform.rotation;
                intactRemovableFuse.IsSeatedInSlot = false;
                intactRemovableFuse.SetBlownState(!_extractingIntact);
                intactRemovableFuse.gameObject.SetActive(true);
                intactRemovableFuse.ConfigureOrigin(popPos, transform.rotation, null);

                if (intactRemovableFuse.Grabbable != null)
                {
                    intactRemovableFuse.Grabbable.ForceDisableKinematicOnDrop = true;
                    intactRemovableFuse.Grabbable.CanBeSnappedToSnapZone = true;
                    intactRemovableFuse.Grabbable.enabled = true;
                }

                var rb = intactRemovableFuse.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.constraints = RigidbodyConstraints.None;
                    rb.isKinematic = false;
                    rb.useGravity = true;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }

                if (!_extractingIntact)
                {
                    PCRepairGameManager.Instance?.CleanupManager?.RegisterDisposable(
                        intactRemovableFuse.gameObject,
                        DisposableCategory.BlownFuse,
                        $"сгоревший пред. {requiredAmps}А");
                }
            }

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.75f, 0.6f, 0.12f);
            RefreshVisuals();

            string msg = _extractingIntact
                ? $"Исправный предохранитель {slotLabel} ({requiredAmps}A) извлечён — вставь его обратно!"
                : $"Сгоревший предохранитель извлечён! Вставь новый на {requiredAmps}A.";
            PCRepairGameManager.Instance?.NotifyRepairProgress(msg);
        }

        private void UpdateSeatAnimations()
        {
            if (_installedItem == null)
            {
                _isAnimatingHalfSeat = false;
                _isAnimatingClickIn = false;
                return;
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            float dur = Mathf.Max(0.01f, seatAnimDuration);

            if (_isAnimatingHalfSeat)
            {
                _animTimer += Time.deltaTime;
                float t = Mathf.Clamp01(_animTimer / dur);
                float eased = 1f - (1f - t) * (1f - t);
                ComputeHingedPose(_installedItem, _halfSeatedTopEnd, halfSeatedTiltAngle, out Vector3 targetPos, out Quaternion targetRot);
                _installedItem.transform.position = Vector3.Lerp(_animStartPos, targetPos, eased);
                _installedItem.transform.rotation = Quaternion.Slerp(_animStartRot, targetRot, eased);
                if (t >= 1f)
                {
                    _isAnimatingHalfSeat = false;
                    _currentTiltAngle = halfSeatedTiltAngle;
                }
            }
            else if (_isAnimatingClickIn)
            {
                _animTimer += Time.deltaTime;
                float t = Mathf.Clamp01(_animTimer / dur);
                float eased = t * t * (3f - 2f * t);
                _currentTiltAngle = Mathf.Lerp(_clickInStartAngle, 0f, eased);
                ApplyHingedPose(_installedItem, _halfSeatedTopEnd, _currentTiltAngle);
                if (t >= 1f)
                {
                    _isAnimatingClickIn = false;
                    _currentTiltAngle = 0f;
                    _installedItem.transform.position = anchor.position;
                    _installedItem.transform.rotation = anchor.rotation;
                }
            }
        }

        private void ComputeHingedPose(VRFuseItem fuse, bool seatTopEnd, float tiltDeg, out Vector3 pos, out Quaternion rot)
        {
            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            float pivotOffset = fuse.CapHalfSpan + 0.03f;
            if (!seatTopEnd)
            {
                Vector3 pivotWorld = anchor.position - anchor.up * pivotOffset;
                rot = anchor.rotation * Quaternion.AngleAxis(tiltDeg, Vector3.right);
                Vector3 hingedUp = rot * Vector3.up;
                pos = pivotWorld + hingedUp * pivotOffset;
            }
            else
            {
                Vector3 pivotWorld = anchor.position + anchor.up * pivotOffset;
                rot = anchor.rotation * Quaternion.AngleAxis(-tiltDeg, Vector3.right);
                Vector3 hingedUp = rot * Vector3.up;
                pos = pivotWorld - hingedUp * pivotOffset;
            }
        }

        private void ApplyHingedPose(VRFuseItem fuse, bool seatTopEnd, float tiltDeg)
        {
            if (fuse == null) return;
            ComputeHingedPose(fuse, seatTopEnd, tiltDeg, out Vector3 pos, out Quaternion rot);
            fuse.transform.position = pos;
            fuse.transform.rotation = rot;
        }

        private Vector3 GetProtrudingEndWorldPosition()
        {
            if (_installedItem == null) return ProbeContactPosition;
            ComputeHingedPose(_installedItem, _halfSeatedTopEnd, _currentTiltAngle, out Vector3 pos, out Quaternion rot);
            Vector3 hingedUp = rot * Vector3.up;
            return _halfSeatedTopEnd
                ? (pos - hingedUp * _installedItem.CapHalfSpan)
                : (pos + hingedUp * _installedItem.CapHalfSpan);
        }

        private void SetGhostHighlight(bool highlight)
        {
            if (_ghostHighlighted == highlight) return;
            _ghostHighlighted = highlight;
            if (_ghostRenderer == null) return;
            Material mat = Application.isPlaying ? _ghostRenderer.material : _ghostRenderer.sharedMaterial;
            if (mat == null) return;
            if (highlight)
            {
                Color c = new Color(0.25f, 0.95f, 0.55f, Mathf.Max(_ghostBaseColor.a, 0.65f));
                mat.color = c;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(0.20f, 0.90f, 0.45f) * 0.8f);
            }
            else
            {
                mat.color = _ghostBaseColor;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", _ghostBaseColor);
                mat.SetColor("_EmissionColor", Color.black);
            }
        }

        private void UpdateClipInsertion()
        {
            if (!IsFuseShieldAccessible() || Time.unscaledTime < _snapCooldownUntil)
            {
                _dwellCandidate = null;
                _dwellTimer = 0f;
                SetGhostHighlight(false);
                return;
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            float jawZ = replacementSnapZone != null ? replacementSnapZone.transform.localPosition.z : 0.12f;
            Vector3 topClipJaw = _clipTop != null
                ? transform.TransformPoint(new Vector3(_clipTop.localPosition.x, _clipTop.localPosition.y, jawZ))
                : anchor.position + anchor.up * 0.34f;
            Vector3 botClipJaw = _clipBottom != null
                ? transform.TransformPoint(new Vector3(_clipBottom.localPosition.x, _clipBottom.localPosition.y, jawZ))
                : anchor.position - anchor.up * 0.34f;

            float minDot = Mathf.Cos(maxInsertTiltAngle * Mathf.Deg2Rad);
            if (_cachedFuses == null || _cachedFuses.Length == 0)
            {
                _cachedFuses = FindObjectsByType<VRFuseItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }

            VRFuseItem bestCandidate = null;
            bool bestSeatTopEnd = false;
            bool bestHeld = false;
            float closestBestDist = float.MaxValue;

            for (int i = 0; i < _cachedFuses.Length; i++)
            {
                VRFuseItem fuse = _cachedFuses[i];
                if (fuse == null || !fuse.gameObject.activeInHierarchy || fuse.IsSeatedInSlot) continue;

                if (Mathf.Abs(Vector3.Dot(fuse.transform.up, anchor.up)) < minDot) continue;

                float capHalf = fuse.CapHalfSpan;
                Vector3 pos = fuse.transform.position;
                Vector3 up = fuse.transform.up;
                Vector3 endA = pos + up * capHalf;
                Vector3 endB = pos - up * capHalf;

                float dATop = Vector3.Distance(endA, topClipJaw);
                float dBTop = Vector3.Distance(endB, topClipJaw);
                float distTop = Mathf.Min(dATop, dBTop);
                Vector3 closestTopEnd = dATop <= dBTop ? endA : endB;

                float dABot = Vector3.Distance(endA, botClipJaw);
                float dBBot = Vector3.Distance(endB, botClipJaw);
                float distBot = Mathf.Min(dABot, dBBot);
                Vector3 closestBotEnd = dABot <= dBBot ? endA : endB;

                // Ties prefer bottom-anchored so the top sticks out naturally to press.
                bool seatTopEnd = (distTop + 0.015f < distBot);
                float bestDist = seatTopEnd ? distTop : distBot;
                Vector3 closestEnd = seatTopEnd ? closestTopEnd : closestBotEnd;

                bool held = fuse.Grabbable != null && fuse.Grabbable.BeingHeld;
                float radius = held ? clipSnapRadiusHeld : clipSnapRadiusReleased;

                Vector3 localEnd = transform.InverseTransformPoint(closestEnd);
                if (Mathf.Abs(localEnd.z - jawZ) > maxJawPlaneZOffset) continue;
                if (Mathf.Abs(localEnd.x) > radius) continue;
                if (bestDist > radius) continue;

                if (bestDist < closestBestDist)
                {
                    closestBestDist = bestDist;
                    bestCandidate = fuse;
                    bestSeatTopEnd = seatTopEnd;
                    bestHeld = held;
                }
            }

            SetGhostHighlight(bestCandidate != null);

            if (bestCandidate == null)
            {
                _dwellCandidate = null;
                _dwellTimer = 0f;
                return;
            }

            if (bestHeld)
            {
                if (_dwellCandidate != bestCandidate || _dwellSeatTopEnd != bestSeatTopEnd)
                {
                    _dwellCandidate = bestCandidate;
                    _dwellSeatTopEnd = bestSeatTopEnd;
                    _dwellTimer = 0f;
                }
                _dwellTimer += Time.deltaTime;
                if (_dwellTimer < heldInsertDwellSeconds) return;
            }
            else
            {
                _dwellCandidate = null;
                _dwellTimer = 0f;
            }

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                if (Time.unscaledTime - _lastWarnTime > 0.9f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    mgr.BlockIfLivePower(bestCandidate.Grabbable, anchor.position);
                }
                return;
            }

            EnterHalfSeated(bestCandidate, bestSeatTopEnd, instant: false);
        }

        private void EnterHalfSeated(VRFuseItem fuse, bool seatTopEnd, bool instant)
        {
            if (fuse == null) return;
            if (fuse.Grabbable != null && fuse.Grabbable.BeingHeld)
            {
                fuse.Grabbable.DropItem(false, true);
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            Vector3 startPos = fuse.transform.position;
            Quaternion startRot = fuse.transform.rotation;

            fuse.IsSeatedInSlot = true;
            fuse.transform.SetParent(anchor, true);

            if (fuse.Grabbable != null)
            {
                fuse.Grabbable.enabled = true;
                fuse.Grabbable.CanBeSnappedToSnapZone = false;
            }

            var rb = fuse.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = false;
                // Keep useGravity = true under FreezeAll so BNG caches usedGravity=true when player grabs fuse out
                rb.useGravity = true;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }

            _installedItem = fuse;
            _halfSeatedTopEnd = seatTopEnd;
            _currentTiltAngle = halfSeatedTiltAngle;
            _state = FuseSlotState.HalfSeated;
            _halfSeatedEnteredTime = Time.unscaledTime;
            _dwellCandidate = null;
            _dwellTimer = 0f;
            _wasGrabbedWhileHalfSeated = false;
            _handPushEntryZ.Clear();
            _isAnimatingClickIn = false;
            SetGhostHighlight(false);

            if (instant)
            {
                _isAnimatingHalfSeat = false;
                ApplyHingedPose(fuse, seatTopEnd, halfSeatedTiltAngle);
            }
            else
            {
                _isAnimatingHalfSeat = true;
                _animStartPos = startPos;
                _animStartRot = startRot;
                _animTimer = 0f;
            }

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.35f, 0.25f, 0.05f);
            RefreshVisuals();

            string endLabel = seatTopEnd ? "верхний" : "нижний";
            PCRepairGameManager.Instance?.NotifyRepairProgress(
                $"Вставлен {endLabel} край в {slotLabel} — дожми второй край до щелчка!");
        }

        private void UpdateHalfSeatedInteraction()
        {
            if (!IsFuseShieldAccessible()) return;
            if (_installedItem == null)
            {
                _state = FuseSlotState.Empty;
                _wasGrabbedWhileHalfSeated = false;
                _handPushEntryZ.Clear();
                RefreshVisuals();
                return;
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            bool vrGrabbed = _installedItem.Grabbable != null && _installedItem.Grabbable.BeingHeld;
            var mgr = PCRepairGameManager.Instance;

            if (vrGrabbed)
            {
                Grabber g = _installedItem.Grabbable.GetPrimaryGrabber();
                if (g == null) return;

                if (mgr != null && !mgr.IsPowerCut)
                {
                    if (Time.unscaledTime - _lastWarnTime > 0.9f)
                    {
                        _lastWarnTime = Time.unscaledTime;
                        mgr.BlockIfLivePower(_installedItem.Grabbable, GetProtrudingEndWorldPosition());
                    }
                    ApplyHingedPose(_installedItem, _halfSeatedTopEnd, halfSeatedTiltAngle);
                    return;
                }

                if (!_wasGrabbedWhileHalfSeated)
                {
                    _wasGrabbedWhileHalfSeated = true;
                    _grabStartHandPos = g.transform.position;
                    return;
                }

                Vector3 delta = g.transform.position - _grabStartHandPos;
                float inward = Vector3.Dot(delta, -anchor.forward);
                float pullDist = delta.magnitude;

                if (inward >= 0.055f)
                {
                    CompleteFullSeat(VRHaptics.GetHoldingHand(_installedItem.Grabbable), instant: false);
                    return;
                }
                if (pullDist >= halfSeatedPullDistance)
                {
                    ReleaseHalfSeatedToHand();
                    return;
                }

                _currentTiltAngle = Mathf.Lerp(halfSeatedTiltAngle, 12f, Mathf.Clamp01(inward / 0.055f));
                return;
            }

            if (_wasGrabbedWhileHalfSeated)
            {
                _wasGrabbedWhileHalfSeated = false;
                _currentTiltAngle = halfSeatedTiltAngle;
                if (!_isAnimatingHalfSeat)
                {
                    ApplyHingedPose(_installedItem, _halfSeatedTopEnd, _currentTiltAngle);
                }
            }

            // VR hand push/tap on the protruding opposite end (debounced after Stage 1)
            if (!_isAnimatingHalfSeat && Time.unscaledTime - _halfSeatedEnteredTime >= 0.25f)
            {
                if (_cachedGrabbers == null || _cachedGrabbers.Length == 0)
                {
                    _cachedGrabbers = FindObjectsByType<Grabber>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                }

                Vector3 tipWorld = GetProtrudingEndWorldPosition();
                float tipLocalZ = anchor.InverseTransformPoint(tipWorld).z;
                float targetTilt = halfSeatedTiltAngle;

                for (int i = 0; i < _cachedGrabbers.Length; i++)
                {
                    Grabber g = _cachedGrabbers[i];
                    if (g == null || !g.gameObject.activeInHierarchy) continue;
                    if (g.HeldGrabbable == _installedItem.Grabbable) continue;

                    int id = g.GetInstanceID();
                    float dist = Vector3.Distance(g.transform.position, tipWorld);
                    if (dist <= pushTipRadius)
                    {
                        float handLocalZ = anchor.InverseTransformPoint(g.transform.position).z;
                        if (!_handPushEntryZ.ContainsKey(id))
                        {
                            _handPushEntryZ[id] = Mathf.Max(handLocalZ, tipLocalZ);
                        }
                        float pressedIn = _handPushEntryZ[id] - handLocalZ;
                        bool triggerDown = IsGrabberTriggerDown(g);

                        float frac = Mathf.Clamp01(pressedIn / Mathf.Max(0.005f, pushInwardThreshold));
                        targetTilt = Mathf.Min(targetTilt, Mathf.Lerp(halfSeatedTiltAngle, 12f, frac));

                        if (pressedIn >= pushInwardThreshold || triggerDown)
                        {
                            if (mgr != null && !mgr.IsPowerCut)
                            {
                                if (Time.unscaledTime - _lastWarnTime > 0.9f)
                                {
                                    _lastWarnTime = Time.unscaledTime;
                                    mgr.TriggerElectricShock(g.HandSide, tipWorld);
                                }
                                return;
                            }
                            CompleteFullSeat(g.HandSide, instant: false);
                            return;
                        }
                    }
                    else if (dist > pushTipRadius + 0.04f)
                    {
                        _handPushEntryZ.Remove(id);
                    }
                }

                if (Mathf.Abs(_currentTiltAngle - targetTilt) > 0.05f)
                {
                    _currentTiltAngle = Mathf.Lerp(_currentTiltAngle, targetTilt, Mathf.Clamp01(Time.deltaTime * 18f));
                    ApplyHingedPose(_installedItem, _halfSeatedTopEnd, _currentTiltAngle);
                }
            }

            // PC fallback: look at protruding end or slot and press E / Left Click to click in, or Space to pull back out
            if (Camera.main != null && Time.unscaledTime - _halfSeatedEnteredTime >= 0.15f)
            {
                Vector3 camPos = Camera.main.transform.position;
                Vector3 camFwd = Camera.main.transform.forward;
                Vector3 tipWorld = GetProtrudingEndWorldPosition();
                float dist = Mathf.Min(Vector3.Distance(camPos, tipWorld), Vector3.Distance(camPos, ProbeContactPosition));
                float dotTip = Vector3.Dot(camFwd, (tipWorld - camPos).normalized);
                float dotSlot = Vector3.Dot(camFwd, (ProbeContactPosition - camPos).normalized);
                float bestDot = Mathf.Max(dotTip, dotSlot);

                if (dist <= pcOperateRadius && bestDot > 0.60f)
                {
                    bool clickInViaKey = WasOperateKeyDownThisFrame();
                    bool clickInViaMouse = !clickInViaKey &&
                                           dist <= 2.2f &&
                                           bestDot > 0.78f &&
                                           !AnyGrabberHoldingItem() &&
                                           WasPrimaryClickDownThisFrame();

                    if (clickInViaKey || clickInViaMouse)
                    {
                        if (mgr != null && !mgr.IsPowerCut)
                        {
                            mgr.TriggerElectricShock(ControllerHand.None, tipWorld);
                            return;
                        }
                        CompleteFullSeat(ControllerHand.None, instant: false);
                        return;
                    }

                    if (WasPullKeyPressed())
                    {
                        if (mgr != null && !mgr.IsPowerCut)
                        {
                            mgr.TriggerElectricShock(ControllerHand.None, tipWorld);
                            return;
                        }
                        ReleaseSeatedFuse(pushForward: true);
                        return;
                    }
                }
            }
        }

        private void ReleaseHalfSeatedToHand()
        {
            if (_installedItem != null)
            {
                _installedItem.IsSeatedInSlot = false;
                _installedItem.transform.SetParent(null, true);
                if (_installedItem.Grabbable != null)
                {
                    _installedItem.Grabbable.UpdateOriginalParent(null);
                    _installedItem.Grabbable.enabled = true;
                    _installedItem.Grabbable.CanBeSnappedToSnapZone = true;
                }
                var rb = _installedItem.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.constraints = RigidbodyConstraints.None;
                    rb.isKinematic = false;
                    rb.useGravity = true;
                }
                _installedItem = null;
            }

            _isAnimatingHalfSeat = false;
            _isAnimatingClickIn = false;
            _wasGrabbedWhileHalfSeated = false;
            _handPushEntryZ.Clear();
            _currentTiltAngle = 0f;
            _state = FuseSlotState.Empty;
            _snapCooldownUntil = Time.unscaledTime + 0.85f;
            ProceduralAudio.Instance.PlayClick();
            RefreshVisuals();
            PCRepairGameManager.Instance?.NotifyRepairProgress($"Предохранитель вынут из слота {slotLabel}.");
        }

        private void CompleteFullSeat(ControllerHand hand, bool instant)
        {
            if (_installedItem == null) return;
            VRFuseItem fuse = _installedItem;
            if (fuse.Grabbable != null && fuse.Grabbable.BeingHeld)
            {
                fuse.Grabbable.DropItem(false, true);
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            fuse.IsSeatedInSlot = true;
            fuse.transform.SetParent(anchor, true);

            if (fuse.Grabbable != null)
            {
                fuse.Grabbable.enabled = true;
                fuse.Grabbable.CanBeSnappedToSnapZone = false;
            }

            var rb = fuse.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = false;
                // Keep useGravity = true under FreezeAll so BNG caches usedGravity=true when player grabs fuse out
                rb.useGravity = true;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }

            _isAnimatingHalfSeat = false;
            _wasGrabbedWhileHalfSeated = false;
            _handPushEntryZ.Clear();
            _stateChangeCooldownUntil = Time.unscaledTime + 0.35f;

            if (instant)
            {
                _isAnimatingClickIn = false;
                _currentTiltAngle = 0f;
                fuse.transform.position = anchor.position;
                fuse.transform.rotation = anchor.rotation;
            }
            else
            {
                _isAnimatingClickIn = true;
                _clickInStartAngle = _currentTiltAngle;
                _animTimer = 0f;
            }

            var mgr = PCRepairGameManager.Instance;
            if (fuse.IsBlown)
            {
                _state = FuseSlotState.ReplacedWrong;
                InstalledWrongAmps = 0;
                ProceduralAudio.Instance.PlayErrorBuzz();
                PulseClickIn(hand, 0.55f, 0.40f, 0.08f);
                RefreshVisuals();
                mgr?.NotifyRepairProgress(
                    $"Вставлен сгоревший предохранитель! На слоте {slotLabel} нужен исправный {requiredAmps}A.", true);
            }
            else if (fuse.NominalAmps == requiredAmps)
            {
                _state = FuseSlotState.Repaired;
                InstalledWrongAmps = 0;
                ProceduralAudio.Instance.PlayRatchet();
                PulseClickIn(hand, 0.85f, 0.70f, 0.12f);
                RefreshVisuals();
                mgr?.NotifyRepairProgress($"Предохранитель {requiredAmps}A защёлкнут ✓");
            }
            else
            {
                _state = FuseSlotState.ReplacedWrong;
                InstalledWrongAmps = fuse.NominalAmps;
                ProceduralAudio.Instance.PlayErrorBuzz();
                PulseClickIn(hand, 0.55f, 0.40f, 0.08f);
                RefreshVisuals();
                mgr?.NotifyRepairProgress(
                    $"Вставлен {fuse.NominalAmps}A — на слоте {slotLabel} нужен {requiredAmps}A!", true);
            }
        }

        private void PulseClickIn(ControllerHand hand, float amp, float freq, float dur)
        {
            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, amp, freq, dur);
            }
            else
            {
                VRHaptics.PulseBoth(amp, freq, dur);
            }
        }

        private bool IsGrabberTriggerDown(Grabber g)
        {
            if (g == null || InputBridge.Instance == null) return false;
            if (g.HandSide == ControllerHand.Left) return InputBridge.Instance.LeftTriggerDown;
            if (g.HandSide == ControllerHand.Right) return InputBridge.Instance.RightTriggerDown;
            return false;
        }

        private bool AnyGrabberHoldingItem()
        {
            if (_cachedGrabbers == null || _cachedGrabbers.Length == 0)
            {
                _cachedGrabbers = FindObjectsByType<Grabber>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            }
            for (int i = 0; i < _cachedGrabbers.Length; i++)
            {
                if (_cachedGrabbers[i] != null && _cachedGrabbers[i].HeldGrabbable != null) return true;
            }
            return false;
        }

        private void UpdateSeatedFuseRemoval()
        {
            if (!IsFuseShieldAccessible())
            {
                if (_installedItem != null && _installedItem.Grabbable != null && _installedItem.Grabbable.BeingHeld)
                {
                    _installedItem.Grabbable.DropItem(false, true);
                }
                return;
            }
            if (_installedItem == null)
            {
                _state = FuseSlotState.Empty;
                RefreshVisuals();
                return;
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            bool vrGrabbed = _installedItem.Grabbable != null && _installedItem.Grabbable.BeingHeld;
            bool movedAway = Vector3.Distance(_installedItem.transform.position, anchor.position) > 0.14f;
            bool pcEject = IsPcLookedAtSinglePress();

            if (!vrGrabbed && !movedAway && !pcEject) return;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                if (Time.unscaledTime - _lastWarnTime > 0.9f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    if (vrGrabbed)
                    {
                        mgr.BlockIfLivePower(_installedItem.Grabbable, anchor.position);
                    }
                    else
                    {
                        mgr.TriggerElectricShock(ControllerHand.None, anchor.position);
                    }
                }
                if (vrGrabbed || movedAway)
                {
                    _installedItem.transform.position = anchor.position;
                    _installedItem.transform.rotation = anchor.rotation;
                }
                return;
            }

            ReleaseSeatedFuse(pushForward: pcEject, forceDropFromHand: !(vrGrabbed && !pcEject));
        }

        public bool SabotageYankFuse(out VRFuseItem yankedFuse)
        {
            yankedFuse = null;
            if (!CanBeSabotaged) return false;
            yankedFuse = _installedItem;
            ReleaseSeatedFuse(pushForward: true, forceDropFromHand: true);
            _snapCooldownUntil = Time.unscaledTime + 2.0f;
            PCRepairGameManager.Instance?.NotifyRepairProgress($"Саботажник выдернул предохранитель {slotLabel}!", true);
            return yankedFuse != null;
        }

        private void ReleaseSeatedFuse(bool pushForward, bool forceDropFromHand = true)
        {
            if (_installedItem != null)
            {
                if (forceDropFromHand && _installedItem.Grabbable != null && _installedItem.Grabbable.BeingHeld)
                {
                    _installedItem.Grabbable.DropItem(false, true);
                }
                _installedItem.transform.SetParent(null, true);
                _installedItem.IsSeatedInSlot = false;
                if (pushForward)
                {
                    Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
                    _installedItem.transform.position = anchor.position + anchor.forward * 0.28f;
                }
                if (_installedItem.Grabbable != null)
                {
                    _installedItem.Grabbable.UpdateOriginalParent(null);
                    _installedItem.Grabbable.enabled = true;
                    _installedItem.Grabbable.CanBeSnappedToSnapZone = true;
                }
                var rb = _installedItem.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    bool heldInHand = _installedItem.Grabbable != null && _installedItem.Grabbable.BeingHeld;
                    if (!rb.isKinematic)
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                    rb.constraints = RigidbodyConstraints.None;
                    rb.useGravity = true;
                    if (!heldInHand)
                    {
                        rb.isKinematic = false;
                    }
                }
                _installedItem = null;
            }

            _isAnimatingHalfSeat = false;
            _isAnimatingClickIn = false;
            _wasGrabbedWhileHalfSeated = false;
            _handPushEntryZ.Clear();
            _currentTiltAngle = 0f;
            InstalledWrongAmps = 0;
            _state = FuseSlotState.Empty;
            _snapCooldownUntil = Time.unscaledTime + 0.9f;
            ProceduralAudio.Instance.PlayClick();
            RefreshVisuals();
            PCRepairGameManager.Instance?.NotifyRepairProgress($"Предохранитель {slotLabel} извлечён.");
        }

        private void HandleReplacementSnapped(Grabbable snapped)
        {
            replacementSnapZone?.ReleaseAll();
            if (_state != FuseSlotState.Empty) return;
            VRFuseItem fuse = snapped != null ? snapped.GetComponent<VRFuseItem>() : null;
            if (fuse == null) return;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                mgr.BlockIfLivePower(snapped, replacementSnapZone != null ? replacementSnapZone.transform.position : transform.position);
                return;
            }

            EnterHalfSeated(fuse, false, instant: false);
        }

        private bool IsPcOperatingThisSlot()
        {
            if (!IsOperateKeyHeld()) return false;
            Camera cam = Camera.main;
            if (cam == null) return false;
            float dist = Vector3.Distance(cam.transform.position, ProbeContactPosition);
            if (dist > pcOperateRadius) return false;
            float dot = Vector3.Dot(cam.transform.forward, (ProbeContactPosition - cam.transform.position).normalized);
            return dot > 0.45f;
        }

        private bool IsPcLookedAtSinglePress()
        {
            if (!WasOperateKeyDownThisFrame()) return false;
            Camera cam = Camera.main;
            if (cam == null) return false;
            float dist = Vector3.Distance(cam.transform.position, ProbeContactPosition);
            if (dist > pcOperateRadius) return false;
            float dot = Vector3.Dot(cam.transform.forward, (ProbeContactPosition - cam.transform.position).normalized);
            return dot > 0.65f;
        }

        private void RefreshVisuals()
        {
            if (fuseVisual != null)
            {
                Transform heroVis = fuseVisual.Find("Blender_Hero_Visual");
                Transform blownVis = fuseVisual.Find("Blender_Blown_Visual");
                if (heroVis != null && blownVis != null)
                {
                    bool showBlown = !_extractingIntact &&
                        (_state == FuseSlotState.BlownSeated ||
                         _state == FuseSlotState.BlownWigglingX ||
                         _state == FuseSlotState.BlownWigglingZ ||
                         _state == FuseSlotState.BlownReadyToPull);
                    heroVis.gameObject.SetActive(!showBlown);
                    blownVis.gameObject.SetActive(showBlown);
                }
            }

            if (emptyGhostVisual != null)
            {
                emptyGhostVisual.SetActive(_state == FuseSlotState.Empty);
            }

            if (progressLabel != null)
            {
                switch (_state)
                {
                    case FuseSlotState.Intact:
                        progressLabel.text = $"{slotLabel}: {requiredAmps}A\nВ норме [E+A/D вынуть]";
                        break;
                    case FuseSlotState.BlownSeated:
                    case FuseSlotState.BlownWigglingX:
                        string tagX = _extractingIntact ? "СНЯТИЕ" : "СГОРЕЛ";
                        progressLabel.text = $"{slotLabel}: {requiredAmps}A {tagX}\nКачай [E + A/D]: {_xSwings}/{swingsPerAxis}";
                        break;
                    case FuseSlotState.BlownWigglingZ:
                        progressLabel.text = $"{slotLabel}: {requiredAmps}A (50%)\nКачай [E + W/S]: {_zSwings}/{swingsPerAxis}";
                        break;
                    case FuseSlotState.BlownReadyToPull:
                        progressLabel.text = $"{slotLabel}: {requiredAmps}A (100%)\nВЫТЯНИ [Space]";
                        break;
                    case FuseSlotState.Empty:
                        progressLabel.text = $"{slotLabel}: ПУСТО\nПоднеси пред {requiredAmps}A";
                        break;
                    case FuseSlotState.HalfSeated:
                        string side = _halfSeatedTopEnd ? "нижний" : "верхний";
                        progressLabel.text = $"{slotLabel}: ПОЧТИ ВСТАВЛЕН\nДожми {side} край [E/ЛКМ]";
                        break;
                    case FuseSlotState.ReplacedWrong:
                        progressLabel.text = $"{slotLabel}: {InstalledWrongAmps}A (!)\nНужен {requiredAmps}A [E вынуть]";
                        break;
                    case FuseSlotState.Repaired:
                        progressLabel.text = $"{slotLabel}: {requiredAmps}A\nЗАМЕНЁН ✓ [E вынуть]";
                        break;
                }
            }

            if (statusLedRenderer != null)
            {
                Material mat = Application.isPlaying ? statusLedRenderer.material : statusLedRenderer.sharedMaterial;
                if (mat != null)
                {
                    Color c;
                    if (_state == FuseSlotState.Intact || _state == FuseSlotState.Repaired)
                    {
                        c = new Color(0.15f, 0.95f, 0.40f);
                    }
                    else if (_state == FuseSlotState.HalfSeated || _state == FuseSlotState.ReplacedWrong || _state == FuseSlotState.Empty)
                    {
                        c = new Color(1.0f, 0.65f, 0.10f);
                    }
                    else
                    {
                        c = new Color(0.95f, 0.18f, 0.15f);
                    }
                    mat.color = c;
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * 1.5f);
                }
            }
        }

        private static bool IsOperateKeyHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.isPressed)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.E)) return true;
#endif
            return false;
        }

        private static bool WasOperateKeyDownThisFrame()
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

        private static bool WasPrimaryClickDownThisFrame()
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

        private static bool WasPullKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Space)) return true;
#endif
            return false;
        }

        private static int ReadKeyPairSign(bool left)
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (left)
                {
                    if (kb.aKey.wasPressedThisFrame) return -1;
                    if (kb.dKey.wasPressedThisFrame) return 1;
                }
                else
                {
                    if (kb.sKey.wasPressedThisFrame) return -1;
                    if (kb.wKey.wasPressedThisFrame) return 1;
                }
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (left)
            {
                if (Input.GetKeyDown(KeyCode.A)) return -1;
                if (Input.GetKeyDown(KeyCode.D)) return 1;
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.S)) return -1;
                if (Input.GetKeyDown(KeyCode.W)) return 1;
            }
#endif
            return 0;
        }

        private static float ReadMouseDelta(bool axisX)
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null)
            {
                Vector2 d = UnityEngine.InputSystem.Mouse.current.delta.ReadValue();
                return axisX ? d.x : d.y;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetAxisRaw(axisX ? "Mouse X" : "Mouse Y") * 10f;
#else
            return 0f;
#endif
        }
    }
}
