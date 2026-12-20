using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Replacement glass fuse cartridge with a specific current rating (5A, 10A, 16A)
    /// and intact/blown visual & electrical state.
    /// </summary>
    public class VRFuseItem : MonoBehaviour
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

        public int NominalAmps => nominalAmps;
        public bool IsBlown => isBlown;
        public Grabbable Grabbable => grabbable;
        public bool IsSeatedInSlot { get; set; }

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
        }

        public void ResetToTray()
        {
            CacheOrigin();
            IsSeatedInSlot = false;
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
