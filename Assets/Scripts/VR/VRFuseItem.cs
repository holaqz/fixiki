using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Replacement glass fuse cartridge with a specific current rating (5A, 10A, 16A)
    /// and intact/blown visual & electrical state.
    /// </summary>
    public class VRFuseItem : MonoBehaviour, IFingerProbeTarget
    {
        [SerializeField] private int nominalAmps = 10;
        [SerializeField] private bool isBlown;
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Rigidbody rb;

        private Vector3 _trayOriginPos;
        private Quaternion _trayOriginRot;
        private Transform _trayParent;
        private bool _originCached;
        private Renderer _glassRenderer;
        private Color _intactGlassColor;
        private bool _glassColorCached;
        private float _capHalfSpan;
        private bool _capHalfSpanCached;
        private GameObject _probeBadgeRoot;
        private Text _probeBadgeText;

        public int NominalAmps => nominalAmps;
        public bool IsBlown => isBlown;
        public Grabbable Grabbable => grabbable;
        public bool IsSeatedInSlot { get; set; }

        // IFingerProbeTarget
        public bool CanBeFingerProbed => enabled && !IsSeatedInSlot && gameObject.activeInHierarchy;
        public bool RequiresPowerOffToProbe => false;
        public Vector3 ProbeContactA => transform.position + transform.up * CapHalfSpan;
        public Vector3 ProbeContactB => transform.position - transform.up * CapHalfSpan;
        public float FingerProbeRadius => 0.14f;

        public void OnFingerProbeComplete(out string pomagatorFace, out Color feedbackColor, out bool isFaulty, out string statusMessage)
        {
            isFaulty = isBlown;
            if (isBlown)
            {
                pomagatorFace = "OL ✕";
                feedbackColor = new Color(1.0f, 0.25f, 0.20f);
                statusMessage = "Предохранитель: ОБРЫВ ✕";
            }
            else
            {
                pomagatorFace = $"{nominalAmps}A ✓";
                feedbackColor = new Color(0.20f, 0.96f, 0.45f);
                statusMessage = $"Предохранитель: {nominalAmps}A ✓";
            }
        }

        public float CapHalfSpan
        {
            get
            {
                if (!_capHalfSpanCached)
                {
                    Transform top = transform.Find("Cap_Top");
                    if (top != null && Mathf.Abs(top.localPosition.y) > 0.01f)
                    {
                        _capHalfSpan = Mathf.Abs(top.localPosition.y);
                    }
                    else if (nominalAmps <= 5) _capHalfSpan = 0.15f;
                    else if (nominalAmps >= 16) _capHalfSpan = 0.35f;
                    else _capHalfSpan = 0.24f;
                    _capHalfSpanCached = true;
                }
                return _capHalfSpan;
            }
        }

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (rb == null) rb = GetComponent<Rigidbody>();
            Transform lbl = transform.Find("Fuse_Nominal_Label");
            if (lbl != null) lbl.gameObject.SetActive(false);
            CacheGlass();
            CacheOrigin();
            ApplyBlownVisual();
        }

        public void Configure(int amps, Grabbable grab, Rigidbody body)
        {
            nominalAmps = amps;
            grabbable = grab;
            rb = body;
            IsSeatedInSlot = false;
            _originCached = false;
            CacheGlass();
            CacheOrigin();
            ApplyBlownVisual();
        }

        public void ConfigureOrigin(Vector3 pos, Quaternion rot, Transform parent)
        {
            _trayOriginPos = pos;
            _trayOriginRot = rot;
            _trayParent = parent;
            _originCached = true;
        }

        public void SetBlownState(bool blown)
        {
            isBlown = blown;
            ApplyBlownVisual();
            if (_probeBadgeRoot != null) _probeBadgeRoot.SetActive(false);
            if (!blown)
            {
                var tag = GetComponent<VRDisposableItemTag>();
                if (tag != null) tag.isDisposed = false;
            }
        }

        public void ResetToTray()
        {
            CacheOrigin();
            IsSeatedInSlot = false;
            if (_probeBadgeRoot != null) _probeBadgeRoot.SetActive(false);
            SetBlownState(false);
            if (grabbable != null)
            {
                if (grabbable.BeingHeld) grabbable.DropItem(false, true);
                grabbable.UpdateOriginalParent(_trayParent);
                grabbable.enabled = true;
                grabbable.CanBeSnappedToSnapZone = true;
            }

            transform.SetParent(_trayParent, true);
            transform.position = _trayOriginPos;
            transform.rotation = _trayOriginRot;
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
        }

        private void CacheGlass()
        {
            if (_glassRenderer == null)
            {
                Transform g = transform.Find("Fuse_Glass");
                if (g != null) _glassRenderer = g.GetComponent<Renderer>();
            }
            if (_glassRenderer != null && !_glassColorCached && _glassRenderer.sharedMaterial != null)
            {
                _intactGlassColor = _glassRenderer.sharedMaterial.color;
                _glassColorCached = true;
            }
        }

        private void ApplyBlownVisual()
        {
            Transform heroVis = transform.Find("Blender_Hero_Visual");
            Transform blownVis = transform.Find("Blender_Blown_Visual");
            if (heroVis != null && blownVis != null)
            {
                heroVis.gameObject.SetActive(!isBlown);
                blownVis.gameObject.SetActive(isBlown);
                Transform origGlass = transform.Find("Fuse_Glass");
                if (origGlass != null)
                {
                    var omr = origGlass.GetComponent<MeshRenderer>();
                    if (omr != null) omr.enabled = !isBlown;
                }
                return;
            }

            CacheGlass();
            if (_glassRenderer == null) return;
            Material mat = Application.isPlaying ? _glassRenderer.material : _glassRenderer.sharedMaterial;
            if (mat == null) return;

            Color c = isBlown
                ? new Color(0.12f, 0.10f, 0.10f, 0.94f)
                : (_glassColorCached ? _intactGlassColor : new Color(0.75f, 0.90f, 0.96f, 0.55f));
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }

        private void LateUpdate()
        {
            if (_probeBadgeRoot != null && _probeBadgeRoot.activeSelf && Camera.main != null)
            {
                Vector3 away = _probeBadgeRoot.transform.position - Camera.main.transform.position;
                if (away.sqrMagnitude > 0.0001f)
                {
                    _probeBadgeRoot.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
                }
            }
        }

        private void ShowProbeBadge(string label, Color color)
        {
            if (_probeBadgeRoot == null)
            {
                _probeBadgeRoot = new GameObject("Fuse_Probe_Badge");
                _probeBadgeRoot.transform.SetParent(transform, false);
                _probeBadgeRoot.transform.localPosition = new Vector3(0f, 0.16f, 0.16f);
                _probeBadgeRoot.transform.localScale = new Vector3(0.0018f, 0.0018f, 0.0018f);
                var canvas = _probeBadgeRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var crt = _probeBadgeRoot.GetComponent<RectTransform>();
                crt.sizeDelta = new Vector2(180f, 64f);

                var txtGo = new GameObject("Badge_Text");
                txtGo.transform.SetParent(_probeBadgeRoot.transform, false);
                _probeBadgeText = txtGo.AddComponent<Text>();
                _probeBadgeText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _probeBadgeText.fontSize = 36;
                _probeBadgeText.fontStyle = FontStyle.Bold;
                _probeBadgeText.alignment = TextAnchor.MiddleCenter;
                var trt = txtGo.GetComponent<RectTransform>();
                trt.anchoredPosition = Vector2.zero;
                trt.sizeDelta = new Vector2(180f, 64f);
            }
            _probeBadgeText.text = label;
            _probeBadgeText.color = color;
            _probeBadgeRoot.SetActive(true);
        }

        private void CacheOrigin()
        {
            if (_originCached) return;
            _trayOriginPos = transform.position;
            _trayOriginRot = transform.rotation;
            _trayParent = transform.parent;
            _originCached = true;
        }
    }
}
