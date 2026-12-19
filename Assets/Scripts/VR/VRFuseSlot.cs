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
        Repaired = 7
    }

    /// <summary>
    /// Individual PSU fuse holder supporting multimeter diagnosis, 2-axis wiggle extraction
    /// (for both blown AND intact fuses), proximity auto-snap insertion, and nominal-rating validation (5A / 10A / 16A).
    /// </summary>
    public class VRFuseSlot : MonoBehaviour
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
        [SerializeField] private float proximitySnapRadius = 0.42f;
        [SerializeField] private float heldSnapRadius = 0.26f;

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

        public string SlotLabel => slotLabel;
        public int RequiredAmps => requiredAmps;
        public FuseSlotState State => _state;
        public bool IsDiagnosed { get; private set; }
        public int InstalledWrongAmps { get; private set; }
        public bool IsRepaired => _state == FuseSlotState.Intact || _state == FuseSlotState.Repaired;
        public Vector3 ProbeContactPosition => probeContact != null ? probeContact.position : transform.position;
        public VRFuseItem IntactRemovableFuse => intactRemovableFuse;

        public float GetDistanceToFuseContacts(Vector3 worldPoint)
        {
            Vector3 top = ProbeContactPosition;
            Vector3 bot = transform.TransformPoint(new Vector3(0f, -0.38f, 0.08f));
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
                UpdateProximityAutoSnap();
            }
            else if (_state == FuseSlotState.ReplacedWrong || _state == FuseSlotState.Repaired)
            {
                UpdateSeatedFuseRemoval();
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
            amps = requiredAmps;
            isBlown = !IsRepaired;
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

            SnapFuseDirect(fuse);
            return _state == FuseSlotState.Repaired || _state == FuseSlotState.ReplacedWrong;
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

            Vector3 handPos = g.transform.position;
            if (!_hasVrSample)
            {
                _lastVrSamplePos = handPos;
                _hasVrSample = true;
                _lastVrDirSign = 0;
                return;
            }

            if (_state == FuseSlotState.Intact || _state == FuseSlotState.BlownSeated || _state == FuseSlotState.BlownWigglingX)
            {
                if (_state == FuseSlotState.Intact) _extractingIntact = true;
                else if (_state == FuseSlotState.BlownSeated) _extractingIntact = false;

                _state = FuseSlotState.BlownWigglingX;
                float dx = handPos.x - _lastVrSamplePos.x;
                if (Mathf.Abs(dx) >= vrOscillateAmplitude)
                {
                    int sign = dx > 0 ? 1 : -1;
                    if (sign != _lastVrDirSign)
                    {
                        _lastVrDirSign = sign;
                        _lastVrSamplePos = handPos;
                        RegisterSwing(isXAxis: true, sign: sign, hand: hand);
                    }
                }
            }
            else if (_state == FuseSlotState.BlownWigglingZ)
            {
                float dz = handPos.z - _lastVrSamplePos.z;
                if (Mathf.Abs(dz) >= vrOscillateAmplitude)
                {
                    int sign = dz > 0 ? 1 : -1;
                    if (sign != _lastVrDirSign)
                    {
                        _lastVrDirSign = sign;
                        _lastVrSamplePos = handPos;
                        RegisterSwing(isXAxis: false, sign: sign, hand: hand);
                    }
                }
            }
            else if (_state == FuseSlotState.BlownReadyToPull)
            {
                float pullDist = Vector3.Distance(handPos, transform.position);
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
                if (_state == FuseSlotState.Intact) _extractingIntact = true;
                else if (_state == FuseSlotState.BlownSeated) _extractingIntact = false;

                _state = FuseSlotState.BlownWigglingX;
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
            }

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.75f, 0.6f, 0.12f);
            RefreshVisuals();

            string msg = _extractingIntact
                ? $"Исправный предохранитель {slotLabel} ({requiredAmps}A) извлечён — вставь его обратно!"
                : $"Сгоревший предохранитель извлечён! Вставь новый на {requiredAmps}A.";
            PCRepairGameManager.Instance?.NotifyRepairProgress(msg);
        }

        private void UpdateProximityAutoSnap()
        {
            if (Time.unscaledTime < _snapCooldownUntil) return;

            Vector3 anchorPos = replacementSnapZone != null ? replacementSnapZone.transform.position : ProbeContactPosition;
            VRFuseItem[] items = FindObjectsByType<VRFuseItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                VRFuseItem fuse = items[i];
                if (fuse == null || fuse.IsSeatedInSlot) continue;

                bool held = fuse.Grabbable != null && fuse.Grabbable.BeingHeld;
                float dist = Vector3.Distance(fuse.transform.position, anchorPos);
                float threshold = held ? heldSnapRadius : proximitySnapRadius;
                if (dist > threshold) continue;

                var mgr = PCRepairGameManager.Instance;
                if (mgr != null && !mgr.IsPowerCut)
                {
                    if (Time.unscaledTime - _lastWarnTime > 0.9f)
                    {
                        _lastWarnTime = Time.unscaledTime;
                        mgr.BlockIfLivePower(fuse.Grabbable, anchorPos);
                    }
                    return;
                }

                SnapFuseDirect(fuse);
                return;
            }
        }

        private void UpdateSeatedFuseRemoval()
        {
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

            ReleaseSeatedFuse(pcEject);
        }

        private void ReleaseSeatedFuse(bool pushForward)
        {
            if (_installedItem != null)
            {
                _installedItem.transform.SetParent(null, true);
                _installedItem.IsSeatedInSlot = false;
                if (pushForward)
                {
                    Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
                    _installedItem.transform.position = anchor.position + anchor.forward * 0.28f;
                }
                if (_installedItem.Grabbable != null)
                {
                    _installedItem.Grabbable.enabled = true;
                    _installedItem.Grabbable.CanBeSnappedToSnapZone = true;
                }
                var rb = _installedItem.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.constraints = RigidbodyConstraints.None;
                    rb.isKinematic = false;
                    rb.useGravity = true;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                _installedItem = null;
            }

            InstalledWrongAmps = 0;
            _state = FuseSlotState.Empty;
            _snapCooldownUntil = Time.unscaledTime + 0.9f;
            ProceduralAudio.Instance.PlayClick();
            RefreshVisuals();
            PCRepairGameManager.Instance?.NotifyRepairProgress($"Предохранитель {slotLabel} извлечён.");
        }

        private void SnapFuseDirect(VRFuseItem fuse)
        {
            if (fuse == null) return;
            if (fuse.Grabbable != null && fuse.Grabbable.BeingHeld)
            {
                fuse.Grabbable.DropItem(false, true);
            }

            Transform anchor = replacementSnapZone != null ? replacementSnapZone.transform : transform;
            fuse.IsSeatedInSlot = true;
            fuse.transform.SetParent(anchor, true);
            fuse.transform.position = anchor.position;
            fuse.transform.rotation = anchor.rotation;

            if (fuse.Grabbable != null)
            {
                fuse.Grabbable.enabled = true;
                fuse.Grabbable.CanBeSnappedToSnapZone = false;
            }

            var rb = fuse.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = false;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }

            _installedItem = fuse;
            var mgr = PCRepairGameManager.Instance;

            if (fuse.IsBlown)
            {
                _state = FuseSlotState.ReplacedWrong;
                InstalledWrongAmps = 0;
                ProceduralAudio.Instance.PlayClick();
                VRHaptics.PulseBoth(0.45f, 0.35f, 0.08f);
                RefreshVisuals();
                mgr?.NotifyRepairProgress(
                    $"Вставлен сгоревший предохранитель! На слоте {slotLabel} нужен исправный {requiredAmps}A.", true);
            }
            else if (fuse.NominalAmps == requiredAmps)
            {
                _state = FuseSlotState.Repaired;
                InstalledWrongAmps = 0;
                ProceduralAudio.Instance.PlaySuccess();
                VRHaptics.PulseBoth(0.8f, 0.65f, 0.14f);
                RefreshVisuals();
                mgr?.NotifyRepairProgress($"Предохранитель {requiredAmps}A установлен ✓");
            }
            else
            {
                _state = FuseSlotState.ReplacedWrong;
                InstalledWrongAmps = fuse.NominalAmps;
                ProceduralAudio.Instance.PlayClick();
                VRHaptics.PulseBoth(0.45f, 0.35f, 0.08f);
                RefreshVisuals();
                mgr?.NotifyRepairProgress(
                    $"Вставлен {fuse.NominalAmps}A — на слоте {slotLabel} нужен {requiredAmps}A!", true);
            }
        }

        private void HandleReplacementSnapped(Grabbable snapped)
        {
            if (_state != FuseSlotState.Empty) return;
            VRFuseItem fuse = snapped != null ? snapped.GetComponent<VRFuseItem>() : null;
            if (fuse == null)
            {
                replacementSnapZone?.ReleaseAll();
                return;
            }

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                replacementSnapZone?.ReleaseAll();
                mgr.BlockIfLivePower(snapped, replacementSnapZone != null ? replacementSnapZone.transform.position : transform.position);
                return;
            }

            SnapFuseDirect(fuse);
        }

        private bool IsPcOperatingThisSlot()
        {
            if (Camera.main == null || !IsOperateKeyHeld()) return false;
            float dist = Vector3.Distance(Camera.main.transform.position, ProbeContactPosition);
            if (dist > pcOperateRadius) return false;
            float dot = Vector3.Dot(Camera.main.transform.forward, (ProbeContactPosition - Camera.main.transform.position).normalized);
            return dot > 0.45f;
        }

        private bool IsPcLookedAtSinglePress()
        {
            if (Camera.main == null || !WasOperateKeyDownThisFrame()) return false;
            float dist = Vector3.Distance(Camera.main.transform.position, ProbeContactPosition);
            if (dist > pcOperateRadius) return false;
            float dot = Vector3.Dot(Camera.main.transform.forward, (ProbeContactPosition - Camera.main.transform.position).normalized);
            return dot > 0.65f;
        }

        private void RefreshVisuals()
        {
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
                    else if (_state == FuseSlotState.ReplacedWrong || _state == FuseSlotState.Empty)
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
