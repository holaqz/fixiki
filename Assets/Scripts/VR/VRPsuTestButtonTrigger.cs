using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Trigger listener attached to physical PSU Stabilizer test button caps so VR hands can press them.
    /// Lives in its own matching .cs file so Unity cleanly serializes it in baked scenes.
    /// </summary>
    public class VRPsuTestButtonTrigger : MonoBehaviour
    {
        [SerializeField] private VRPsuStabilizerPuzzle _owner;
        private float _lastPressTime = -10f;

        private void Awake()
        {
            if (_owner == null)
            {
                _owner = GetComponentInParent<VRPsuStabilizerPuzzle>();
            }
        }

        public void Init(VRPsuStabilizerPuzzle owner)
        {
            _owner = owner;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!UnityEngine.XR.XRSettings.isDeviceActive) return;
            if (_owner == null) _owner = GetComponentInParent<VRPsuStabilizerPuzzle>();
            if (_owner == null || Time.unscaledTime - _lastPressTime < 1.5f) return;
            if (other == null) return;

            if (other.GetComponentInParent<Grabber>() != null ||
                other.name.IndexOf("Hand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                other.name.IndexOf("Finger", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _lastPressTime = Time.unscaledTime;
                _owner.TriggerTestPulse();
            }
        }
    }
}
