using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Monitors grabbable tools and repair parts so any item dropped out-of-bounds
    /// (below fallThresholdY) is safely returned to its original spawn pose.
    /// </summary>
    public class VRItemSafetyRespawn : MonoBehaviour
    {
        private struct TrackedItem
        {
            public Grabbable grabbable;
            public Rigidbody rigidbody;
            public Vector3 startPos;
            public Quaternion startRot;
            public Transform startParent;
        }

        [SerializeField] private float fallThresholdY = -4.0f;
        [SerializeField] private float checkIntervalSeconds = 0.5f;

        private readonly List<TrackedItem> _tracked = new List<TrackedItem>();
        private float _nextCheckTime;

        public int TrackedCount => _tracked.Count;

        private void Start()
        {
            CacheTrackedItems();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCheckTime) return;
            _nextCheckTime = Time.unscaledTime + checkIntervalSeconds;
            RecoverFallenItems();
        }

        public void CacheTrackedItems()
        {
            _tracked.Clear();
            var all = Resources.FindObjectsOfTypeAll<Grabbable>();
            for (int i = 0; i < all.Length; i++)
            {
                Grabbable g = all[i];
                if (g == null || !g.gameObject.scene.IsValid()) continue;
                if (g.GrabPhysics == GrabPhysics.None) continue;

                string n = g.name;
                if (n.Contains("Holster") || n.Contains("Shoulder") || n.Contains("HeadInventory") ||
                    n.Contains("Hinge") || n.Contains("Crank") || n.Contains("Screw_") ||
                    n.Contains("Old_Fuse_Visual"))
                {
                    continue;
                }

                Rigidbody rb = g.GetComponent<Rigidbody>();
                if (rb == null) continue;

                _tracked.Add(new TrackedItem
                {
                    grabbable = g,
                    rigidbody = rb,
                    startPos = g.transform.position,
                    startRot = g.transform.rotation,
                    startParent = g.transform.parent
                });
            }
        }

        public bool CheckAndRecoverNowForTest()
        {
            return RecoverFallenItems() > 0;
        }

        private int RecoverFallenItems()
        {
            int recovered = 0;
            for (int i = 0; i < _tracked.Count; i++)
            {
                TrackedItem item = _tracked[i];
                Grabbable g = item.grabbable;
                if (g == null || !g.gameObject.activeInHierarchy || g.BeingHeld) continue;

                if (g.transform.position.y >= fallThresholdY) continue;

                if (item.startParent != null && item.startParent.gameObject.activeInHierarchy)
                {
                    g.transform.SetParent(item.startParent, true);
                }
                else
                {
                    g.transform.SetParent(null, true);
                }

                g.transform.SetPositionAndRotation(item.startPos, item.startRot);

                if (item.rigidbody != null && !item.rigidbody.isKinematic)
                {
                    item.rigidbody.linearVelocity = Vector3.zero;
                    item.rigidbody.angularVelocity = Vector3.zero;
                }

                ProceduralAudio.Instance.PlayClick();
                recovered++;
            }

            return recovered;
        }
    }
}
