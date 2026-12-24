using System.Collections.Generic;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    public enum PsuPartKind
    {
        Resistor = 0,
        Capacitor = 1
    }

    /// <summary>
    /// Tray component (resistor or capacitor) for the PSU Stabilizer puzzle.
    /// Rating and fault state remain visually ambiguous until diagnosed with the
    /// two-finger probe (IFingerProbeTarget).
    /// </summary>
    public class VRPsuComponentPart : MonoBehaviour, IFingerProbeTarget
    {
        private static readonly List<VRPsuComponentPart> _activeParts = new List<VRPsuComponentPart>();
        public static IReadOnlyList<VRPsuComponentPart> ActiveParts => _activeParts;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _activeParts.Clear();
        }

        [Header("Component Spec")]
        [SerializeField] private PsuPartKind kind = PsuPartKind.Resistor;
        [SerializeField, Range(1, 3)] private int ratingValue = 1;
        [SerializeField] private bool isBurnt;
        [SerializeField] private bool isDiagnosed;

        [Header("References")]
        [SerializeField] private Transform contactA;
        [SerializeField] private Transform contactB;
        [SerializeField] private GameObject badgeRoot;
        [SerializeField] private Text badgeText;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Rigidbody rb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Vector3 _trayHomePos;
        private Quaternion _trayHomeRot = Quaternion.identity;
        private Transform _trayParent;
        private bool _trayHomeCached;
        private MaterialPropertyBlock _bodyMpb;

        public static Color GetNominalColor(PsuPartKind partKind, int rating)
        {
            int clamped = Mathf.Clamp(rating, 1, 3);
            if (partKind == PsuPartKind.Resistor)
            {
                if (clamped == 1) return new Color(0.18f, 0.68f, 0.34f, 1f); // Green (-1V)
                if (clamped == 2) return new Color(0.90f, 0.72f, 0.14f, 1f); // Yellow (-2V)
                return new Color(0.84f, 0.22f, 0.20f, 1f);                   // Red (-3V)
            }
            if (clamped == 1) return new Color(0.12f, 0.72f, 0.84f, 1f);     // Cyan/Teal (-1R)
            if (clamped == 2) return new Color(0.20f, 0.42f, 0.86f, 1f);     // Cobalt Blue (-2R)
            return new Color(0.58f, 0.24f, 0.80f, 1f);                       // Violet/Purple (-3R)
        }

        public PsuPartKind Kind => kind;
        public int RatingValue => ratingValue;
        public bool IsBurnt => isBurnt;
        public bool IsDiagnosed => isDiagnosed;
        public Grabbable Grabbable => grabbable;
        public Rigidbody Rigidbody => rb;
        public VRPsuComponentSlot SeatedSlot { get; set; }

        // IFingerProbeTarget
        public bool CanBeFingerProbed => enabled && gameObject.activeInHierarchy;
        public bool RequiresPowerOffToProbe => false;
        public Vector3 ProbeContactA => contactA != null ? contactA.position : transform.position + transform.right * 0.08f;
        public Vector3 ProbeContactB => contactB != null ? contactB.position : transform.position - transform.right * 0.08f;
        public float FingerProbeRadius => 0.14f;

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (grabbable != null)
            {
                grabbable.CanBeSnappedToSnapZone = true;
            }
            CacheTrayHomeIfNeeded();
            ApplyNominalBodyColor();
            EnsureDisposableTag();
            if (!isDiagnosed && badgeRoot != null)
            {
                badgeRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (!_activeParts.Contains(this))
            {
                _activeParts.Add(this);
            }
        }

        private void OnDisable()
        {
            _activeParts.Remove(this);
        }

        private void LateUpdate()
        {
            if (badgeRoot == null || !badgeRoot.activeInHierarchy) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 toBadge = badgeRoot.transform.position - cam.transform.position;
            if (toBadge.sqrMagnitude > 0.0001f)
            {
                badgeRoot.transform.rotation = Quaternion.LookRotation(toBadge, cam.transform.up);
            }
        }

        public void Configure(
            PsuPartKind partKind,
            int rating,
            bool burnt,
            Transform cA,
            Transform cB,
            GameObject badge,
            Text bText,
            Renderer bodyRend,
            Grabbable grab,
            Rigidbody body)
        {
            kind = partKind;
            ratingValue = Mathf.Clamp(rating, 1, 3);
            isBurnt = burnt;
            contactA = cA;
            contactB = cB;
            badgeRoot = badge;
            badgeText = bText;
            bodyRenderer = bodyRend;
            grabbable = grab != null ? grab : GetComponent<Grabbable>();
            rb = body != null ? body : GetComponent<Rigidbody>();
            if (grabbable != null)
            {
                grabbable.CanBeSnappedToSnapZone = true;
            }

            ApplySeedSpec(ratingValue, isBurnt);
            CacheTrayHomeIfNeeded();
        }

        /// <summary>
        /// Updates rating and burnt state while hiding diagnostic readout so the physical
        /// body never reveals fault or value before finger-probing.
        /// </summary>
        public void ApplySeedSpec(int rating, bool burnt)
        {
            ratingValue = Mathf.Clamp(rating, 1, 3);
            isBurnt = burnt;
            isDiagnosed = false;

            ApplyNominalBodyColor();
            EnsureDisposableTag();

            if (badgeRoot != null)
            {
                badgeRoot.SetActive(false);
            }
            if (badgeText != null)
            {
                badgeText.text = string.Empty;
            }
        }

        public void ApplyNominalBodyColor()
        {
            if (bodyRenderer == null) return;
            if (_bodyMpb == null) _bodyMpb = new MaterialPropertyBlock();
            Color col = GetNominalColor(kind, ratingValue);
            bodyRenderer.GetPropertyBlock(_bodyMpb);
            _bodyMpb.SetColor(BaseColorId, col);
            _bodyMpb.SetColor(ColorId, col);
            bodyRenderer.SetPropertyBlock(_bodyMpb);
        }

        public void ConfigureTrayHome(Vector3 worldPos, Quaternion worldRot, Transform parent)
        {
            _trayHomePos = worldPos;
            _trayHomeRot = worldRot;
            _trayParent = parent;
            _trayHomeCached = true;
        }

        public void ReturnToTray()
        {
            CacheTrayHomeIfNeeded();

            if (grabbable != null && grabbable.BeingHeld)
            {
                grabbable.DropItem(false, true);
            }

            if (SeatedSlot != null)
            {
                VRPsuComponentSlot slot = SeatedSlot;
                SeatedSlot = null;
                slot.ClearPartReference(this);
            }

            transform.SetParent(_trayParent, true);
            transform.position = _trayHomePos;
            transform.rotation = _trayHomeRot;
            gameObject.SetActive(true);

            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.constraints = RigidbodyConstraints.None;
                rb.isKinematic = false;
                rb.useGravity = true;
            }

            if (grabbable != null)
            {
                grabbable.ForceDisableKinematicOnDrop = true;
                grabbable.CanBeSnappedToSnapZone = true;
                grabbable.enabled = true;
                grabbable.UpdateOriginalParent(_trayParent);
            }
        }

        public void OnFingerProbeComplete(
            out string pomagatorFace,
            out Color feedbackColor,
            out bool isFaulty,
            out string statusMessage)
        {
            isDiagnosed = true;

            string symbol;
            if (kind == PsuPartKind.Resistor)
            {
                if (isBurnt)
                {
                    symbol = "✕";
                    feedbackColor = HexColor(0xff3b30);
                    pomagatorFace = "BRK";
                    isFaulty = true;
                    statusMessage = "Резистор: ОБРЫВ ✕";
                }
                else
                {
                    symbol = new string('▼', Mathf.Clamp(ratingValue, 1, 3));
                    feedbackColor = GetNominalColor(kind, ratingValue);
                    pomagatorFace = $"-{ratingValue}V";
                    isFaulty = false;
                    statusMessage = $"Резистор: -{ratingValue}V ✓";
                }
            }
            else
            {
                if (isBurnt)
                {
                    symbol = "✕⚡";
                    feedbackColor = HexColor(0xff3b30);
                    pomagatorFace = "SHORT";
                    isFaulty = true;
                    statusMessage = "Конденсатор: КЗ ✕";
                }
                else
                {
                    symbol = new string('∿', Mathf.Clamp(ratingValue, 1, 3));
                    feedbackColor = GetNominalColor(kind, ratingValue);
                    pomagatorFace = $"-{ratingValue}R";
                    isFaulty = false;
                    statusMessage = $"Конденсатор: -{ratingValue}R ✓";
                }
            }

            if (badgeText != null)
            {
                badgeText.text = symbol;
                badgeText.color = feedbackColor;
            }
            if (badgeRoot != null)
            {
                badgeRoot.SetActive(false);
            }
        }

        public void ForceDiagnoseForTest()
        {
            OnFingerProbeComplete(out _, out _, out _, out _);
        }

        private void EnsureDisposableTag()
        {
            VRDisposableItemTag tag = GetComponent<VRDisposableItemTag>();
            if (tag == null)
            {
                tag = gameObject.AddComponent<VRDisposableItemTag>();
            }
            tag.category = DisposableCategory.UnusedPsuPart;
            tag.displayName = kind == PsuPartKind.Resistor
                ? $"лишний резистор (-{ratingValue}V)"
                : $"лишний конденсатор (-{ratingValue}R)";
        }

        private void CacheTrayHomeIfNeeded()
        {
            if (_trayHomeCached) return;
            _trayHomePos = transform.position;
            _trayHomeRot = transform.rotation;
            _trayParent = transform.parent;
            _trayHomeCached = true;
        }

        private static Color HexColor(uint rgb)
        {
            float r = ((rgb >> 16) & 0xFF) / 255f;
            float g = ((rgb >> 8) & 0xFF) / 255f;
            float b = (rgb & 0xFF) / 255f;
            return new Color(r, g, b, 1f);
        }
    }
}
