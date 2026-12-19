using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// VR hand-hover & PC raycast button for VRPomogator's body toggle or radial tool slots.
    /// Radial tool slots require hover + explicit confirm (Trigger/Grip in VR, E/Click on PC)
    /// so brushing a slot when the menu opens never causes a misclick.
    /// </summary>
    public class VRPomogatorSlotButton : MonoBehaviour
    {
        [SerializeField] private VRPomogator ownerPomogator;
        [SerializeField] private bool isMenuToggle;
        [SerializeField] private int slotIndex = -1;

        private float _lastTriggerTime = -10f;

        public VRPomogator OwnerPomogator => ownerPomogator;
        public bool IsMenuToggle => isMenuToggle;
        public int SlotIndex => slotIndex;

        public void Configure(VRPomogator owner, bool menuToggle, int index)
        {
            ownerPomogator = owner;
            isMenuToggle = menuToggle;
            slotIndex = index;
        }

        public void Activate()
        {
            if (ownerPomogator == null) return;
            if (Time.unscaledTime - _lastTriggerTime < 0.28f) return;
            _lastTriggerTime = Time.unscaledTime;

            if (isMenuToggle)
            {
                ownerPomogator.ToggleMenu();
            }
            else
            {
                ownerPomogator.SummonTool(slotIndex);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (ownerPomogator == null || other == null) return;
            if (!IsHandCollider(other, out ControllerHand hand)) return;

            if (isMenuToggle)
            {
                Activate();
            }
            else
            {
                ownerPomogator.SetVrHoveredSlot(slotIndex, hand);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (ownerPomogator == null || other == null || isMenuToggle) return;
            if (!IsHandCollider(other, out _)) return;

            ownerPomogator.ClearVrHoveredSlot(slotIndex);
        }

        private static bool IsHandCollider(Collider other, out ControllerHand hand)
        {
            hand = ControllerHand.None;
            Grabber grabber = other.GetComponent<Grabber>();
            if (grabber == null) grabber = other.GetComponentInParent<Grabber>();
            if (grabber != null)
            {
                hand = grabber.HandSide;
                return true;
            }

            string n = other.name;
            if (n.Contains("Grabber") || n.Contains("Hand") || n.Contains("Finger") || n.Contains("Pointer"))
            {
                return true;
            }
            return false;
        }
    }
}
