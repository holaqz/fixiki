using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// VR hand-touch & PC raycast hitbox for an individual circuit switch or the Ток pulse button.
    /// Kept in its own file matching the class name so Unity serializes MonoScript references reliably.
    /// </summary>
    public class VRCircuitSwitchHitbox : MonoBehaviour
    {
        [SerializeField] private VRCircuitSwitchPuzzle ownerPuzzle;
        [SerializeField] private bool isPulseButton;
        [SerializeField] private int switchIndex;

        private float _lastTriggerTime = -10f;

        public VRCircuitSwitchPuzzle OwnerPuzzle => ownerPuzzle;

        public void Configure(VRCircuitSwitchPuzzle puzzle, bool pulseBtn, int idx)
        {
            ownerPuzzle = puzzle;
            isPulseButton = pulseBtn;
            switchIndex = idx;
        }

        public void Activate()
        {
            if (ownerPuzzle == null) return;
            if (Time.unscaledTime - _lastTriggerTime < 0.30f) return;
            _lastTriggerTime = Time.unscaledTime;

            if (isPulseButton)
            {
                ownerPuzzle.TriggerCurrentPulse();
            }
            else
            {
                ownerPuzzle.ToggleSwitch(switchIndex);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null) return;
            if (other.GetComponent<Grabber>() != null ||
                other.GetComponentInParent<Grabber>() != null ||
                other.name.Contains("Grabber") ||
                other.name.Contains("Hand") ||
                other.name.Contains("Finger") ||
                other.name.Contains("Pointer"))
            {
                Activate();
            }
        }
    }
}
