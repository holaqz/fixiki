using System.Collections;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical snap-latch on the front wall of Giant_Supply_Container.
    /// Can be unlatched by VR hand contact (trigger/grip or deliberate dwell)
    /// or by aiming and pressing E / LMB on desktop PC.
    /// </summary>
    public class VRSupplyLatch : MonoBehaviour
    {
        [Header("Latch Setup")]
        [SerializeField] private VRSupplyContainerController owner;
        [SerializeField] private int latchIndex;
        [SerializeField] private Transform leverPivot;
        [SerializeField] private Renderer leverRenderer;
        [SerializeField] private Renderer ledRenderer;
        [SerializeField] private Vector3 unlatchedLocalEuler = new Vector3(108f, 0f, 0f);
        [SerializeField] private float dwellToUnlatchSeconds = 0.08f;
        [SerializeField] private float dwellToRelatchSeconds = 0.18f;

        private Quaternion _closedRot = Quaternion.identity;
        private bool _closedRotCached;
        private Coroutine _animRoutine;
        private MaterialPropertyBlock _mpb;

        private Collider _touchingHandCollider;
        private float _touchEnterTime;
        private float _lastTouchStayTime = -10f;
        private float _hoverUntilTime = -1f;
        private float _relatchBlockedUntil = -1f;
        private float _lastOpenHintTime = -10f;
        private bool _hoverVisualApplied;

        private static readonly Color LockedLedColor = new Color(1.00f, 0.62f, 0.12f);
        private static readonly Color UnlockedLedColor = new Color(0.18f, 0.94f, 0.48f);
        private static readonly Color LeverBaseColor = new Color(0.95f, 0.46f, 0.10f);
        private static readonly Color LeverHoverColor = new Color(1.00f, 0.80f, 0.24f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public bool IsUnlatched { get; private set; }
        public bool CanRelatchNow => IsUnlatched && Time.unscaledTime >= _relatchBlockedUntil && owner != null && owner.CanRelatchToEvacuate;
        public int LatchIndex => latchIndex;
        public VRSupplyContainerController Owner => owner;

        private void Awake()
        {
            CacheClosedRot();
            _mpb = new MaterialPropertyBlock();
            ApplyVisualState(hovered: false);
        }

        private void OnDisable()
        {
            if (_animRoutine != null)
            {
                StopCoroutine(_animRoutine);
                _animRoutine = null;
            }
            _touchingHandCollider = null;
        }

        private void Update()
        {
            if (IsUnlatched && !CanRelatchNow)
            {
                if (_hoverVisualApplied)
                {
                    _hoverVisualApplied = false;
                    ApplyVisualState(hovered: false);
                }
                return;
            }

            bool hovered = Time.unscaledTime <= _hoverUntilTime;
            if (hovered != _hoverVisualApplied || CanRelatchNow)
            {
                _hoverVisualApplied = hovered;
                ApplyVisualState(hovered);
            }

            if (_touchingHandCollider != null && Time.unscaledTime - _lastTouchStayTime > 0.25f)
            {
                _touchingHandCollider = null;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsHandCollider(other)) return;
            if (IsUnlatched && !CanRelatchNow)
            {
                NotifyOpenModeReturnHint();
                return;
            }
            _touchingHandCollider = other;
            _touchEnterTime = Time.unscaledTime;
            _lastTouchStayTime = Time.unscaledTime;

            ControllerHand hand = ResolveHand(other);
            if (IsHandConfirmPressed(hand))
            {
                if (!IsUnlatched) Unlatch(hand);
                else if (CanRelatchNow) Relatch(hand);
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (!IsHandCollider(other)) return;
            if (IsUnlatched && !CanRelatchNow) return;
            if (_touchingHandCollider != other)
            {
                _touchingHandCollider = other;
                _touchEnterTime = Time.unscaledTime;
            }
            _lastTouchStayTime = Time.unscaledTime;

            ControllerHand hand = ResolveHand(other);
            if (!IsUnlatched)
            {
                if (IsHandConfirmPressed(hand) || Time.unscaledTime - _touchEnterTime >= dwellToUnlatchSeconds)
                {
                    Unlatch(hand);
                }
            }
            else if (CanRelatchNow)
            {
                if (IsHandConfirmPressed(hand) || Time.unscaledTime - _touchEnterTime >= dwellToRelatchSeconds)
                {
                    Relatch(hand);
                }
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (_touchingHandCollider == other)
            {
                _touchingHandCollider = null;
            }
        }

        public void Configure(
            VRSupplyContainerController controller,
            int index,
            Transform pivot,
            Renderer leverRend,
            Renderer ledRend,
            Vector3? unlatchedEuler = null)
        {
            owner = controller;
            latchIndex = index;
            leverPivot = pivot;
            leverRenderer = leverRend;
            ledRenderer = ledRend;
            if (unlatchedEuler.HasValue) unlatchedLocalEuler = unlatchedEuler.Value;
            _closedRotCached = false;
            CacheClosedRot();
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            ApplyVisualState(hovered: false);
        }

        public void SetPcHover()
        {
            if (IsUnlatched && !CanRelatchNow) return;
            _hoverUntilTime = Time.unscaledTime + 0.14f;
        }

        public void Unlatch(ControllerHand hand)
        {
            if (IsUnlatched) return;
            IsUnlatched = true;
            _relatchBlockedUntil = Time.unscaledTime + 0.45f;
            _touchingHandCollider = null;
            _hoverVisualApplied = false;
            CacheClosedRot();

            if (_animRoutine != null) StopCoroutine(_animRoutine);
            if (gameObject.activeInHierarchy && leverPivot != null)
            {
                _animRoutine = StartCoroutine(UnlatchAnimRoutine());
            }
            else if (leverPivot != null)
            {
                leverPivot.localRotation = _closedRot * Quaternion.Euler(unlatchedLocalEuler);
            }

            ApplyVisualState(hovered: false);

            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.PlayRatchet();
                ProceduralAudio.Instance.PlayClick();
            }

            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, 0.75f, 0.65f, 0.06f);
            }
            else
            {
                VRHaptics.PulseBoth(0.55f, 0.45f, 0.06f);
            }

            owner?.NotifyLatchOpened(latchIndex);
        }

        public void Relatch(ControllerHand hand)
        {
            if (!IsUnlatched) return;
            IsUnlatched = false;
            _touchingHandCollider = null;
            _hoverVisualApplied = false;
            _hoverUntilTime = -1f;
            CacheClosedRot();

            if (_animRoutine != null) StopCoroutine(_animRoutine);
            if (gameObject.activeInHierarchy && leverPivot != null)
            {
                _animRoutine = StartCoroutine(RelatchAnimRoutine());
            }
            else if (leverPivot != null)
            {
                leverPivot.localRotation = _closedRot;
            }

            ApplyVisualState(hovered: false);

            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.PlayRatchet();
                ProceduralAudio.Instance.PlayClick();
            }

            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, 0.75f, 0.65f, 0.06f);
            }
            else
            {
                VRHaptics.PulseBoth(0.55f, 0.45f, 0.06f);
            }

            owner?.NotifyLatchClosed(latchIndex);
        }

        public void ForceOpenVisualWithoutNotify()
        {
            IsUnlatched = true;
            _relatchBlockedUntil = Time.unscaledTime + 0.45f;
            _touchingHandCollider = null;
            _hoverUntilTime = -1f;
            _hoverVisualApplied = false;
            if (_animRoutine != null)
            {
                StopCoroutine(_animRoutine);
                _animRoutine = null;
            }
            CacheClosedRot();
            if (leverPivot != null)
            {
                leverPivot.localRotation = _closedRot * Quaternion.Euler(unlatchedLocalEuler);
            }
            ApplyVisualState(hovered: false);
        }

        public void ResetLatch()
        {
            IsUnlatched = false;
            _relatchBlockedUntil = -1f;
            _touchingHandCollider = null;
            _hoverUntilTime = -1f;
            _hoverVisualApplied = false;
            if (_animRoutine != null)
            {
                StopCoroutine(_animRoutine);
                _animRoutine = null;
            }
            CacheClosedRot();
            if (leverPivot != null)
            {
                leverPivot.localRotation = _closedRot;
            }
            ApplyVisualState(hovered: false);
        }

        private void CacheClosedRot()
        {
            if (_closedRotCached || leverPivot == null) return;
            _closedRot = leverPivot.localRotation;
            _closedRotCached = true;
        }

        private IEnumerator UnlatchAnimRoutine()
        {
            Quaternion startRot = leverPivot.localRotation;
            Quaternion overshootRot = _closedRot * Quaternion.Euler(unlatchedLocalEuler * 1.08f);
            Quaternion targetRot = _closedRot * Quaternion.Euler(unlatchedLocalEuler);

            const float snapDur = 0.13f;
            float elapsed = 0f;
            while (elapsed < snapDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / snapDur);
                t = 1f - (1f - t) * (1f - t);
                leverPivot.localRotation = Quaternion.Slerp(startRot, overshootRot, t);
                yield return null;
            }

            const float settleDur = 0.05f;
            elapsed = 0f;
            while (elapsed < settleDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / settleDur);
                leverPivot.localRotation = Quaternion.Slerp(overshootRot, targetRot, t);
                yield return null;
            }

            leverPivot.localRotation = targetRot;
            _animRoutine = null;
        }

        private IEnumerator RelatchAnimRoutine()
        {
            Quaternion startRot = leverPivot.localRotation;
            const float snapDur = 0.14f;
            float elapsed = 0f;
            while (elapsed < snapDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / snapDur);
                t = t * t * (3f - 2f * t);
                leverPivot.localRotation = Quaternion.Slerp(startRot, _closedRot, t);
                yield return null;
            }
            leverPivot.localRotation = _closedRot;
            _animRoutine = null;
        }

        private void NotifyOpenModeReturnHint()
        {
            if (owner == null || !owner.IsDelivered || !owner.IsOpened) return;
            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && mgr.IsSealedOrder) return;
            if (owner.HingedDoor != null && Mathf.Abs(owner.HingedDoor.CurrentAngle) > 6f) return;
            if (Time.unscaledTime - _lastOpenHintTime < 2.5f) return;
            _lastOpenHintTime = Time.unscaledTime;
            mgr?.NotifyRepairProgress("Переключись в Мастера и достань капсулу ЗИП из ПК!");
        }

        private void ApplyVisualState(bool hovered)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            bool pulseRelatch = CanRelatchNow;
            if (ledRenderer != null)
            {
                Color ledCol = pulseRelatch
                    ? new Color(1.00f, 0.72f, 0.16f)
                    : (IsUnlatched ? UnlockedLedColor : LockedLedColor);
                float boost = pulseRelatch
                    ? (1.1f + 0.7f * (0.5f + 0.5f * Mathf.Sin(Time.time * 5.2f)))
                    : (IsUnlatched ? 1.8f : (hovered ? 1.9f : 1.0f));
                ledRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, ledCol);
                _mpb.SetColor(ColorId, ledCol);
                _mpb.SetColor(EmissionColorId, ledCol * boost);
                ledRenderer.SetPropertyBlock(_mpb);
            }

            if (leverRenderer != null)
            {
                Color levCol = hovered
                    ? LeverHoverColor
                    : (IsUnlatched ? new Color(0.28f, 0.72f, 0.42f) : LeverBaseColor);
                float boost = hovered ? 0.55f : 0.12f;
                leverRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, levCol);
                _mpb.SetColor(ColorId, levCol);
                _mpb.SetColor(EmissionColorId, levCol * boost);
                leverRenderer.SetPropertyBlock(_mpb);
            }
        }

        private static bool IsHandCollider(Collider other)
        {
            if (other == null) return false;
            if (other.GetComponentInParent<Grabber>() != null) return true;
            string n = other.name;
            return n.IndexOf("Hand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Finger", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Index", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static ControllerHand ResolveHand(Collider other)
        {
            var grabber = other.GetComponentInParent<Grabber>();
            if (grabber != null) return grabber.HandSide;

            Transform cur = other.transform;
            while (cur != null)
            {
                if (cur.name.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0) return ControllerHand.Left;
                if (cur.name.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0) return ControllerHand.Right;
                cur = cur.parent;
            }
            return ControllerHand.None;
        }

        private static bool IsHandConfirmPressed(ControllerHand hand)
        {
            if (InputBridge.Instance == null) return false;
            if (hand == ControllerHand.Left)
            {
                return InputBridge.Instance.LeftTrigger > 0.4f || InputBridge.Instance.LeftGrip > 0.4f;
            }
            if (hand == ControllerHand.Right)
            {
                return InputBridge.Instance.RightTrigger > 0.4f || InputBridge.Instance.RightGrip > 0.4f;
            }
            return InputBridge.Instance.LeftTrigger > 0.4f || InputBridge.Instance.RightTrigger > 0.4f ||
                   InputBridge.Instance.LeftGrip > 0.4f || InputBridge.Instance.RightGrip > 0.4f;
        }
    }
}
