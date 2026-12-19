using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical VR soldering iron. Heats solder pads when held against a VRSolderZone trigger.
    /// Triggers electric shock feedback if power breaker is still ON.
    /// </summary>
    public class VRSolderingIron : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Renderer tipRenderer;
        [SerializeField] private Transform tipPoint;
        [SerializeField] private Transform gripTransform;
        [SerializeField] private float tipRadius = 0.22f;
        [SerializeField] private float hotTipBurnRadius = 0.10f;
        [SerializeField] private float maxAllowedGrabDistFromGrip = 0.18f;

        private FixableCapacitor _activeCapacitor;
        private bool _isHeating;
        private float _lastBurnTime = -10f;
        private Grabber[] _cachedGrabbers;

        private void Awake()
        {
            if (grabbable == null)
            {
                grabbable = GetComponent<Grabbable>();
            }
            if (gripTransform == null)
            {
                gripTransform = transform.Find("Iron_Grip");
            }
        }

        private void Update()
        {
            bool beingHeld = grabbable != null && grabbable.enabled && grabbable.BeingHeld;
            UpdateTipGlow(beingHeld);

            if (!beingHeld)
            {
                StopHeatingActive();
                return;
            }

            // Enforce safe handle grip: reject holding shaft or hot metal tip
            Grabber primary = grabbable.GetPrimaryGrabber();
            if (primary != null && !IsGrabPositionSafe(primary.transform.position))
            {
                TriggerHotTipBurn(primary.HandSide, primary.transform.position);
                StopHeatingActive();
                grabbable.DropItem(false, true);
                return;
            }

            // Burn the other hand if it touches the hot tip while held/heated
            if (tipPoint != null)
            {
                if (_cachedGrabbers == null || _cachedGrabbers.Length == 0)
                {
                    _cachedGrabbers = FindObjectsByType<Grabber>(FindObjectsSortMode.None);
                }
                for (int i = 0; i < _cachedGrabbers.Length; i++)
                {
                    Grabber g = _cachedGrabbers[i];
                    if (g == null || !g.gameObject.activeInHierarchy || g == primary) continue;
                    if (Vector3.Distance(g.transform.position, tipPoint.position) <= hotTipBurnRadius)
                    {
                        TriggerHotTipBurn(g.HandSide, tipPoint.position);
                        break;
                    }
                }
            }

            if (_activeCapacitor != null)
            {
                ApplyHeatToCapacitor(_activeCapacitor, Time.deltaTime);
            }
        }

        private void OnDisable()
        {
            StopHeatingActive();
        }

        public void Configure(Grabbable grab, Renderer tipRend, Transform tipTransform, Transform grip = null)
        {
            grabbable = grab;
            tipRenderer = tipRend;
            tipPoint = tipTransform;
            if (grip != null)
            {
                gripTransform = grip;
            }
            else if (gripTransform == null)
            {
                gripTransform = transform.Find("Iron_Grip");
            }
        }

        public bool CheckGrabValidityForTest(Vector3 simulatedHandWorldPos)
        {
            return IsGrabPositionSafe(simulatedHandWorldPos);
        }

        private bool IsGrabPositionSafe(Vector3 handPos)
        {
            if (gripTransform == null) gripTransform = transform.Find("Iron_Grip");
            if (gripTransform == null) return true;

            float dGrip = Vector3.Distance(handPos, gripTransform.position);
            if (dGrip > maxAllowedGrabDistFromGrip) return false;
            if (tipPoint != null && Vector3.Distance(handPos, tipPoint.position) < dGrip) return false;
            return true;
        }

        private void TriggerHotTipBurn(ControllerHand hand, Vector3 sparkPos)
        {
            if (Time.unscaledTime - _lastBurnTime < 0.9f) return;
            _lastBurnTime = Time.unscaledTime;

            ProceduralAudio.Instance.PlayElectricShock();
            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, 0.9f, 0.85f, 0.25f);
            }
            else
            {
                VRHaptics.PulseBoth(0.9f, 0.85f, 0.25f);
            }

            PCRepairGameManager.Instance?.NotifyRepairProgress("Горячо! Бери паяльник за ручку!", true);
        }

        /// <summary>
        /// Programmatic heat tick for automated testing when tip is positioned at a capacitor.
        /// </summary>
        public bool HeatNearbyCapacitor(float deltaTime)
        {
            Vector3 center = tipPoint != null ? tipPoint.position : transform.position;
            var hits = Physics.OverlapSphere(center, tipRadius, ~0, QueryTriggerInteraction.Collide);
            foreach (var hit in hits)
            {
                var station = hit.GetComponentInParent<VRCapacitorRepairStation>();
                if (station != null && station.Capacitor != null)
                {
                    ApplyHeatToCapacitor(station.Capacitor, deltaTime);
                    return true;
                }
            }
            return false;
        }

        private void OnTriggerEnter(Collider other)
        {
            var station = other.GetComponentInParent<VRCapacitorRepairStation>();
            if (station != null && station.Capacitor != null)
            {
                _activeCapacitor = station.Capacitor;
            }
        }

        private void OnTriggerExit(Collider other)
        {
            var station = other.GetComponentInParent<VRCapacitorRepairStation>();
            if (station != null && station.Capacitor == _activeCapacitor)
            {
                StopHeatingActive();
            }
        }

        private void ApplyHeatToCapacitor(FixableCapacitor cap, float deltaTime)
        {
            if (cap == null) return;

            var mgr = PCRepairGameManager.Instance;
            Vector3 sparkPos = tipPoint != null ? tipPoint.position : transform.position;
            if (mgr != null && mgr.BlockIfLivePower(grabbable, sparkPos))
            {
                StopHeatingActive();
                return;
            }

            if (cap.State == CapacitorState.BrokenSoldered || cap.State == CapacitorState.NewPlaced)
            {
                _isHeating = true;
                cap.ApplySolderHeat(deltaTime);
                VRHaptics.Pulse(VRHaptics.GetHoldingHand(grabbable), 0.6f, 0.35f, 0.05f);
            }
            else if (cap.State == CapacitorState.Dusty)
            {
                StopHeatingActive();
            }
            else
            {
                StopHeatingActive();
            }
        }

        private void StopHeatingActive()
        {
            if (_isHeating && _activeCapacitor != null)
            {
                _activeCapacitor.StopSolderHeat();
            }
            _isHeating = false;
            _activeCapacitor = null;
        }

        private void UpdateTipGlow(bool active)
        {
            if (tipRenderer == null || tipRenderer.material == null) return;

            if (active)
            {
                tipRenderer.material.EnableKeyword("_EMISSION");
                tipRenderer.material.SetColor("_EmissionColor", new Color(1.0f, 0.38f, 0.05f) * (_isHeating ? 3.2f : 1.5f));
            }
            else
            {
                tipRenderer.material.SetColor("_EmissionColor", Color.black);
            }
        }
    }
}
