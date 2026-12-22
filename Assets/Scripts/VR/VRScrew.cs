using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Individual bolted screw on a VRScrewPanel. Enforces ScrewHeadType (Cross vs Star)
    /// and diagonal cross-pattern unscrewing order.
    /// </summary>
    public class VRScrew : MonoBehaviour
    {
        [Header("Screw Config")]
        [SerializeField] private ScrewHeadType requiredHead = ScrewHeadType.Cross;
        [SerializeField] private int cornerIndex;
        [SerializeField] private VRScrewPanel ownerPanel;
        [SerializeField] private Transform screwVisual;
        [SerializeField] private Renderer highlightRingRenderer;
        [SerializeField] private Vector3 unscrewLocalAxis = Vector3.up;
        [SerializeField] private float unscrewTravel = 0.16f;

        private Vector3 _initialVisualLocalPos;
        private float _progress;
        private float _lastClickStep;
        private float _lastWarnTime = -10f;
        private float _jamLockUntil = -1f;
        private bool _hasOrigPos;

        public int CornerIndex => cornerIndex;
        public ScrewHeadType RequiredHead => requiredHead;
        public float Progress => _progress;
        public bool IsUnscrewed { get; private set; }

        private void Awake()
        {
            CacheInitialPos();
        }

        private void Start()
        {
            SetHighlight(false, new Color(0.2f, 0.85f, 1.0f));
        }

        public void Configure(ScrewHeadType head, int corner, VRScrewPanel panel, Transform visual, Renderer ringRend, Vector3 localAxis)
        {
            requiredHead = head;
            cornerIndex = corner;
            ownerPanel = panel;
            screwVisual = visual;
            highlightRingRenderer = ringRend;
            unscrewLocalAxis = localAxis.sqrMagnitude > 0.001f ? localAxis.normalized : Vector3.up;
            _hasOrigPos = false;
            CacheInitialPos();
        }

        public bool TryUnscrew(float delta, ScrewHeadType toolHead, ControllerHand hand)
        {
            if (IsUnscrewed || delta <= 0f) return false;

            if (Time.unscaledTime < _jamLockUntil)
            {
                return false;
            }

            if (ownerPanel != null && ownerPanel.IsElectromagneticallyLocked)
            {
                _jamLockUntil = Time.unscaledTime + 0.45f;
                if (Time.unscaledTime - _lastWarnTime > 1.2f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    ProceduralAudio.Instance.PlayErrorBuzz();
                    if (hand != ControllerHand.None) VRHaptics.Pulse(hand, 0.7f, 0.35f, 0.10f);
                    ownerPanel.TriggerJamWobble(this);
                    PCRepairGameManager.Instance?.NotifyRepairProgress(ownerPanel.ElectroLockMessage, true);
                }
                return false;
            }

            if (toolHead != requiredHead)
            {
                if (Time.unscaledTime - _lastWarnTime > 1.2f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    ProceduralAudio.Instance.PlayErrorBuzz();
                    if (hand != ControllerHand.None) VRHaptics.Pulse(hand, 0.55f, 0.25f, 0.08f);
                    string need = requiredHead == ScrewHeadType.Star
                        ? "Неподходящий шлиц! Нужна отвёртка-звёздочка (★)"
                        : "Неподходящий шлиц! Нужна крестовая отвёртка (+)";
                    PCRepairGameManager.Instance?.NotifyRepairProgress(need, true);
                }
                return false;
            }

            if (ownerPanel != null && !ownerPanel.CheckCrossPatternAllowed(this))
            {
                _jamLockUntil = Time.unscaledTime + 0.45f;
                if (Time.unscaledTime - _lastWarnTime > 1.2f)
                {
                    _lastWarnTime = Time.unscaledTime;
                    ProceduralAudio.Instance.PlayErrorBuzz();
                    if (hand != ControllerHand.None) VRHaptics.Pulse(hand, 0.7f, 0.35f, 0.10f);
                    ownerPanel.TriggerJamWobble(this);
                    PCRepairGameManager.Instance?.NotifyRepairProgress(
                        "Крышку перекосило! Откручивай крест-накрест (по диагонали)!", true);
                }
                return false;
            }

            CacheInitialPos();
            _progress = Mathf.Clamp01(_progress + delta);
            ownerPanel?.NotifyScrewStarted(this);

            if (screwVisual != null)
            {
                screwVisual.localPosition = _initialVisualLocalPos + unscrewLocalAxis * (_progress * unscrewTravel);
                screwVisual.Rotate(unscrewLocalAxis, delta * 720f, Space.Self);
            }

            if (_progress - _lastClickStep >= 0.25f)
            {
                _lastClickStep = _progress;
                ProceduralAudio.Instance.PlayRatchet();
                if (hand != ControllerHand.None) VRHaptics.Pulse(hand, 0.35f, 0.35f, 0.04f);
            }

            if (_progress >= 1f)
            {
                CompleteScrew(hand);
            }

            return true;
        }

        public bool ForceUnscrewForTest(ScrewHeadType head)
        {
            if (IsUnscrewed) return true;
            _jamLockUntil = -1f;
            return TryUnscrew(1.2f, head, ControllerHand.None) && IsUnscrewed;
        }

        public void SetHighlight(bool active, Color col)
        {
            if (highlightRingRenderer == null) return;
            highlightRingRenderer.enabled = active && !IsUnscrewed;
            if (!highlightRingRenderer.enabled) return;

            Material mat = Application.isPlaying ? highlightRingRenderer.material : highlightRingRenderer.sharedMaterial;
            if (mat == null) return;
            mat.color = col;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", col * 1.8f);
        }

        private void CompleteScrew(ControllerHand hand)
        {
            IsUnscrewed = true;
            _progress = 1f;
            SetHighlight(false, Color.cyan);
            if (screwVisual != null) screwVisual.gameObject.SetActive(false);

            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;

            ProceduralAudio.Instance.PlayClick();
            if (hand != ControllerHand.None) VRHaptics.Pulse(hand, 0.65f, 0.55f, 0.08f);
            ownerPanel?.NotifyScrewUnscrewed(this);
        }

        private void CacheInitialPos()
        {
            if (_hasOrigPos || screwVisual == null) return;
            _initialVisualLocalPos = screwVisual.localPosition;
            _hasOrigPos = true;
        }
    }
}
