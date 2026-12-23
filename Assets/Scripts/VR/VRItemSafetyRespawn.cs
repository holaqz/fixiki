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
        private VRPomogator _pomogator;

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
            var all = FindObjectsByType<Grabbable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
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

        public void RegisterItem(Grabbable g)
        {
            if (g == null || !g.gameObject.scene.IsValid()) return;
            Rigidbody rb = g.GetComponent<Rigidbody>();
            if (rb == null) return;
            for (int i = 0; i < _tracked.Count; i++)
            {
                if (_tracked[i].grabbable == g)
                {
                    TrackedItem updated = _tracked[i];
                    updated.rigidbody = rb;
                    updated.startPos = g.transform.position;
                    updated.startRot = g.transform.rotation;
                    updated.startParent = g.transform.parent;
                    _tracked[i] = updated;
                    return;
                }
            }
            _tracked.Add(new TrackedItem
            {
                grabbable = g,
                rigidbody = rb,
                startPos = g.transform.position,
                startRot = g.transform.rotation,
                startParent = g.transform.parent
            });
        }

        private int RecoverFallenItems()
        {
            int recovered = 0;
            for (int i = 0; i < _tracked.Count; i++)
            {
                TrackedItem item = _tracked[i];
                Grabbable g = item.grabbable;
                if (g == null || !g.gameObject.activeInHierarchy || !g.enabled || g.BeingHeld) continue;

                Vector3 p = g.transform.position;
                bool fellBelow = p.y < fallThresholdY;
                bool inGiantBounds = p.x >= -30f && p.x <= 48f && p.z >= -48f && p.z <= 38f;
                bool inWorkshopBounds = p.x >= 134f && p.x <= 166f && p.z >= -18f && p.z <= 18f;
                if (!fellBelow && (inGiantBounds || inWorkshopBounds)) continue;

                var fuse = g.GetComponent<VRFuseItem>();
                if (fuse != null && fuse.IsSeatedInSlot) continue;

                var flag = g.GetComponent<VRTeleportBeaconFlag>();
                if (flag != null && (flag.IsPlanted || flag.IsLockedByTeleport)) continue;

                var disposable = g.GetComponent<VRDisposableItemTag>();
                if (disposable != null && disposable.isDisposed) continue;

                var psuPart = g.GetComponent<VRPsuComponentPart>();
                if (psuPart != null && psuPart.SeatedSlot != null) continue;

                if (_pomogator == null) _pomogator = FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
                if (_pomogator != null && _pomogator.IsManagedTool(g))
                {
                    _pomogator.StowToolSilently(g);
                    PCRepairGameManager.Instance?.NotifyRepairProgress("Инструмент возвращён в Помогатор");
                    recovered++;
                    continue;
                }

                if (fuse != null)
                {
                    bool wasBlown = fuse.IsBlown;
                    fuse.ResetToTray();
                    if (wasBlown) fuse.SetBlownState(true);
                    recovered++;
                    continue;
                }

                if (psuPart != null)
                {
                    psuPart.ReturnToTray();
                    recovered++;
                    continue;
                }

                Transform targetParent = (item.startParent != null && item.startParent.gameObject.activeInHierarchy)
                    ? item.startParent
                    : null;

                g.transform.SetParent(targetParent, true);
                g.UpdateOriginalParent(targetParent);
                g.transform.SetPositionAndRotation(item.startPos, item.startRot);

                if (item.rigidbody != null)
                {
                    if (!item.rigidbody.isKinematic)
                    {
                        item.rigidbody.linearVelocity = Vector3.zero;
                        item.rigidbody.angularVelocity = Vector3.zero;
                    }
                    item.rigidbody.constraints = RigidbodyConstraints.None;
                    item.rigidbody.isKinematic = false;
                    item.rigidbody.useGravity = true;
                }

                if (ProceduralAudio.HasInstance)
                {
                    ProceduralAudio.Instance.PlayClick();
                }
                recovered++;
            }

            return recovered;
        }
    }
}
