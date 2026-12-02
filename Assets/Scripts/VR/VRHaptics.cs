using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Shared controller haptics helper for VR tools and repair interactions.
    /// </summary>
    public static class VRHaptics
    {
        public static void Pulse(ControllerHand hand, float frequency = 0.5f, float amplitude = 0.4f, float duration = 0.08f)
        {
            if (hand == ControllerHand.None || InputBridge.Instance == null)
            {
                return;
            }

            InputBridge.Instance.VibrateController(frequency, amplitude, duration, hand);
        }

        public static void PulseBoth(float frequency = 0.7f, float amplitude = 0.7f, float duration = 0.2f)
        {
            if (InputBridge.Instance == null)
            {
                return;
            }

            InputBridge.Instance.VibrateController(frequency, amplitude, duration, ControllerHand.Left);
            InputBridge.Instance.VibrateController(frequency, amplitude, duration, ControllerHand.Right);
        }

        public static ControllerHand GetHoldingHand(Grabbable grabbable)
        {
            if (grabbable == null || !grabbable.BeingHeld)
            {
                return ControllerHand.None;
            }

            var grabber = grabbable.GetPrimaryGrabber();
            return grabber != null ? grabber.HandSide : ControllerHand.None;
        }
    }
}
