using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Target grapple bracket/ring inside the PC case with a safe landing point for the player.
    /// </summary>
    public class VRGrappleAnchor : MonoBehaviour
    {
        [Header("Grapple Anchor")]
        [SerializeField] private string anchorLabel = "Точка зацепа";
        [SerializeField] private Transform hookPoint;
        [SerializeField] private Transform landingPoint;
        [SerializeField] private Renderer ringRenderer;
        [SerializeField] private bool rotatePlayerOnLand = false;

        private bool _isHighlighted;

        public string AnchorLabel => anchorLabel;
        public Vector3 HookPosition => hookPoint != null ? hookPoint.position : transform.position;
        public Vector3 LandingPosition => landingPoint != null ? landingPoint.position : transform.position;
        public Quaternion LandingRotation => landingPoint != null ? landingPoint.rotation : transform.rotation;
        public bool RotatePlayerOnLand => rotatePlayerOnLand;

        public void Configure(string label, Transform hook, Transform landing, Renderer ring, bool rotateOnLand = false)
        {
            anchorLabel = label;
            hookPoint = hook;
            landingPoint = landing;
            ringRenderer = ring;
            rotatePlayerOnLand = rotateOnLand;
        }

        public void SetHighlighted(bool highlighted)
        {
            if (_isHighlighted == highlighted) return;
            _isHighlighted = highlighted;

            if (ringRenderer != null && ringRenderer.material != null)
            {
                Color c = highlighted ? new Color(0.2f, 1.0f, 0.45f) : new Color(0.15f, 0.78f, 1.0f);
                ringRenderer.material.color = c;
                ringRenderer.material.EnableKeyword("_EMISSION");
                ringRenderer.material.SetColor("_EmissionColor", c * (highlighted ? 2.6f : 1.0f));
            }
        }

        public void SetLatchedVisual(bool latched)
        {
            if (ringRenderer == null || ringRenderer.material == null) return;
            if (latched)
            {
                Color c = new Color(1.0f, 0.85f, 0.25f);
                ringRenderer.material.color = c;
                ringRenderer.material.EnableKeyword("_EMISSION");
                ringRenderer.material.SetColor("_EmissionColor", c * 3.8f);
            }
            else
            {
                Color c = _isHighlighted ? new Color(0.2f, 1.0f, 0.45f) : new Color(0.15f, 0.78f, 1.0f);
                ringRenderer.material.color = c;
                ringRenderer.material.EnableKeyword("_EMISSION");
                ringRenderer.material.SetColor("_EmissionColor", c * (_isHighlighted ? 2.6f : 1.0f));
            }
        }
    }
}
