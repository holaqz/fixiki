using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Contract implemented by repair components and fuse holders that can be diagnosed
    /// with the player's two index fingers (acting as multimeter probes) + Pomogator companion.
    /// </summary>
    public interface IFingerProbeTarget
    {
        bool CanBeFingerProbed { get; }
        bool RequiresPowerOffToProbe { get; }
        Vector3 ProbeContactA { get; }
        Vector3 ProbeContactB { get; }
        float FingerProbeRadius { get; }

        void OnFingerProbeComplete(
            out string pomagatorFace,
            out Color feedbackColor,
            out bool isFaulty,
            out string statusMessage);
    }

    public static class FingerProbeTargetExtensions
    {
        /// <summary>
        /// Safely checks that an interface reference is neither C# null nor a destroyed UnityEngine.Object.
        /// </summary>
        public static bool IsAlive(this IFingerProbeTarget target)
        {
            if (target == null) return false;
            if (target is UnityEngine.Object uo && uo == null) return false;
            return true;
        }
    }
}
