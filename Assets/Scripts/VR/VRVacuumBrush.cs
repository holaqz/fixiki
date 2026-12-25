using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical VR brush-vacuum tool. Cleans DustPile triggers when held and swept over dust
    /// (holding Trigger boosts suction speed and haptics).
    /// </summary>
    public class VRVacuumBrush : MonoBehaviour
    {
        [Header("Tool Settings")]
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private SphereCollider nozzleTrigger;
        [SerializeField] private float cleanRate = 1.2f;
        [SerializeField] private float triggerBoostMultiplier = 1.6f;
        [SerializeField] private float nozzleRadius = 0.28f;

        private readonly List<DustPile> _dustInZone = new List<DustPile>();
        private readonly List<DustPile> _scratchDust = new List<DustPile>(8);
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private bool _isSuckingNow;

        private void Awake()
        {
            if (grabbable == null)
            {
                grabbable = GetComponent<Grabbable>();
            }
        }

        private void Update()
        {
            bool beingHeld = grabbable != null && grabbable.enabled && grabbable.BeingHeld;
            if (!beingHeld)
            {
                if (_dustInZone.Count > 0) _dustInZone.Clear();
                StopLoopingAudio();
                return;
            }

            PruneDustList();
            if (_dustInZone.Count == 0)
            {
                StopLoopingAudio();
                return;
            }

            Vector3 nozzlePos = nozzleTrigger != null ? nozzleTrigger.transform.TransformPoint(nozzleTrigger.center) : transform.position;
            if (PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.BlockIfLivePower(grabbable, nozzlePos))
            {
                StopLoopingAudio();
                return;
            }

            float trigger = ReadHandTrigger();
            float speed = cleanRate * (trigger > 0.15f ? triggerBoostMultiplier : 1.0f);
            bool cleanedAny = CleanDustList(speed * Time.deltaTime);

            if (cleanedAny)
            {
                if (!_isSuckingNow)
                {
                    _isSuckingNow = true;
                    ProceduralAudio.Instance.SetLoopingSound(true, true);
                }

                var hand = VRHaptics.GetHoldingHand(grabbable);
                VRHaptics.Pulse(hand, 0.35f, trigger > 0.15f ? 0.35f : 0.2f, 0.04f);
            }
            else
            {
                StopLoopingAudio();
            }
        }

        private void OnDisable()
        {
            StopLoopingAudio();
        }

        public void Configure(Grabbable grab, SphereCollider triggerCol)
        {
            grabbable = grab;
            nozzleTrigger = triggerCol;
        }

        /// <summary>
        /// Cleans all DustPile instances within nozzle radius (also usable for automated verification).
        /// </summary>
        public bool CleanNearbyDust(float deltaTime)
        {
            Vector3 center = nozzleTrigger != null ? nozzleTrigger.transform.TransformPoint(nozzleTrigger.center) : transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(center, nozzleRadius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            _scratchDust.Clear();
            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = _overlapBuffer[i];
                if (hit == null) continue;
                var dust = hit.GetComponentInParent<DustPile>();
                if (dust != null && !dust.IsCleaned && !_scratchDust.Contains(dust))
                {
                    _scratchDust.Add(dust);
                }
            }

            if (_scratchDust.Count == 0) return false;

            if (PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.BlockIfLivePower(grabbable, center))
            {
                StopLoopingAudio();
                return false;
            }

            for (int i = 0; i < _scratchDust.Count; i++)
            {
                _scratchDust[i].Clean(cleanRate * deltaTime);
            }
            return true;
        }

        private void OnTriggerEnter(Collider other)
        {
            var dust = other.GetComponentInParent<DustPile>();
            if (dust != null && !_dustInZone.Contains(dust))
            {
                _dustInZone.Add(dust);
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (grabbable == null || !grabbable.BeingHeld) return;
            var dust = other.GetComponentInParent<DustPile>();
            if (dust != null && !dust.IsCleaned && !_dustInZone.Contains(dust))
            {
                _dustInZone.Add(dust);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            var dust = other.GetComponentInParent<DustPile>();
            if (dust != null)
            {
                _dustInZone.Remove(dust);
            }
        }

        private bool CleanDustList(float amount)
        {
            bool any = false;
            for (int i = _dustInZone.Count - 1; i >= 0; i--)
            {
                var dust = _dustInZone[i];
                if (dust == null || dust.IsCleaned)
                {
                    _dustInZone.RemoveAt(i);
                    continue;
                }

                dust.Clean(amount);
                any = true;
            }
            return any;
        }

        private void PruneDustList()
        {
            Vector3 nozzlePos = nozzleTrigger != null ? nozzleTrigger.transform.TransformPoint(nozzleTrigger.center) : transform.position;
            float maxDist = nozzleRadius + 0.18f;

            for (int i = _dustInZone.Count - 1; i >= 0; i--)
            {
                var d = _dustInZone[i];
                if (d == null || d.IsCleaned || !d.gameObject.activeInHierarchy)
                {
                    _dustInZone.RemoveAt(i);
                    continue;
                }

                var col = d.GetComponent<Collider>();
                if (col != null && !col.enabled)
                {
                    _dustInZone.RemoveAt(i);
                    continue;
                }

                bool canClosest = col != null &&
                    (col is BoxCollider || col is SphereCollider || col is CapsuleCollider ||
                    (col is MeshCollider mc && mc.convex));
                Vector3 nearest = canClosest ? col.ClosestPoint(nozzlePos) : d.transform.position;
                if (Vector3.Distance(nozzlePos, nearest) > maxDist)
                {
                    _dustInZone.RemoveAt(i);
                }
            }
        }

        private float ReadHandTrigger()
        {
            if (InputBridge.Instance == null || grabbable == null) return 0f;
            var hand = VRHaptics.GetHoldingHand(grabbable);
            if (hand == ControllerHand.Left) return InputBridge.Instance.LeftTrigger;
            if (hand == ControllerHand.Right) return InputBridge.Instance.RightTrigger;
            return 0f;
        }

        private void StopLoopingAudio()
        {
            if (!_isSuckingNow) return;
            _isSuckingNow = false;
            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.SetLoopingSound(false, true);
            }
        }
    }
}
