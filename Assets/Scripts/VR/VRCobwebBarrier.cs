using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical passage barrier (cobwebs under the GPU) blocking movement and locking
    /// post-barrier grapple anchors until every DustPile in the barrier is vacuumed.
    /// </summary>
    public class VRCobwebBarrier : MonoBehaviour
    {
        [Header("Barrier Setup")]
        [SerializeField] private Collider blockingCollider;
        [SerializeField] private GameObject cobwebVisualRoot;
        [SerializeField] private DustPile[] cobwebPiles;
        [SerializeField] private VRGrappleAnchor[] gatedAnchors;

        private bool _isCleared;

        public bool IsCleared => _isCleared;
        public DustPile[] CobwebPiles => cobwebPiles;
        public int RemainingCount
        {
            get
            {
                if (cobwebPiles == null || cobwebPiles.Length == 0) return 0;
                int remaining = 0;
                for (int i = 0; i < cobwebPiles.Length; i++)
                {
                    if (cobwebPiles[i] != null && !cobwebPiles[i].IsCleaned)
                    {
                        remaining++;
                    }
                }
                return remaining;
            }
        }

        private void Start()
        {
            EvaluateState(notifyManager: false);
        }

        private void Update()
        {
            if (_isCleared) return;

            if (RemainingCount == 0)
            {
                EvaluateState(notifyManager: true);
            }
        }

        public void Configure(
            Collider blocker,
            GameObject visualRoot,
            DustPile[] piles,
            VRGrappleAnchor[] anchorsToGate)
        {
            blockingCollider = blocker;
            cobwebVisualRoot = visualRoot;
            cobwebPiles = piles;
            gatedAnchors = anchorsToGate;
            _isCleared = false;
        }

        /// <summary>
        /// Cleans all cobweb piles immediately for automated Play Mode verification.
        /// </summary>
        public void ForceClearForTest()
        {
            if (cobwebPiles != null)
            {
                for (int i = 0; i < cobwebPiles.Length; i++)
                {
                    if (cobwebPiles[i] != null && !cobwebPiles[i].IsCleaned)
                    {
                        cobwebPiles[i].Clean(10f);
                    }
                }
            }

            EvaluateState(notifyManager: true);
        }

        private void EvaluateState(bool notifyManager)
        {
            bool cleared = RemainingCount == 0;
            _isCleared = cleared;

            if (blockingCollider != null)
            {
                blockingCollider.enabled = !cleared;
            }

            if (cobwebVisualRoot != null)
            {
                cobwebVisualRoot.SetActive(!cleared);
            }

            if (gatedAnchors != null)
            {
                for (int i = 0; i < gatedAnchors.Length; i++)
                {
                    if (gatedAnchors[i] != null)
                    {
                        gatedAnchors[i].gameObject.SetActive(cleared);
                    }
                }
            }

            if (cleared && notifyManager)
            {
                VRHaptics.PulseBoth(0.35f, 0.35f, 0.08f);
                PCRepairGameManager.Instance?.NotifyCobwebCleared(this);
            }
        }
    }
}
