using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical roll of blue electrical tape used to insulate exposed frayed cables
    /// inside the giant PC (3 full wraps around the wire).
    /// </summary>
    public class VRTapeRollTool : MonoBehaviour
    {
        [Header("Tool References")]
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Transform tapeCenter;

        public Grabbable Grabbable => grabbable;
        public bool IsBeingHeld => grabbable != null && grabbable.enabled && grabbable.BeingHeld;
        public Vector3 TapeWorldPos => tapeCenter != null ? tapeCenter.position : transform.position;

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (tapeCenter == null) tapeCenter = transform;
            ConfigureSmoothHold();
        }

        private void Start()
        {
            ConfigureSmoothHold();
        }

        public void Configure(Grabbable grab, Transform center)
        {
            grabbable = grab;
            tapeCenter = center != null ? center : transform;
            ConfigureSmoothHold();
        }

        private void ConfigureSmoothHold()
        {
            if (grabbable != null)
            {
                grabbable.GrabPhysics = GrabPhysics.Kinematic;
                grabbable.ParentToHands = false;
                grabbable.ForceDisableKinematicOnDrop = true;
            }

            var rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.interpolation = RigidbodyInterpolation.None;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            }
        }
    }
}
