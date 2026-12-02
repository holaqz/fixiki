using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Bridges FixableCapacitor state transitions to BNG VR interactions:
    /// broken capacitor physical pull-out + SnapZone insertion for the new capacitor.
    /// </summary>
    [RequireComponent(typeof(FixableCapacitor))]
    public class VRCapacitorRepairStation : MonoBehaviour
    {
        [Header("VR Components")]
        [SerializeField] private FixableCapacitor capacitor;
        [SerializeField] private Grabbable brokenCapGrabbable;
        [SerializeField] private SnapZone newCapSnapZone;
        [SerializeField] private Grabbable newCapGrabbable;
        [SerializeField] private GameObject emptySocketHologram;
        [SerializeField] private GameObject solderZoneIndicator;

        [Header("Extraction Settings")]
        [SerializeField] private float pullOutDistance = 0.22f;

        private Vector3 _brokenStartLocalPos;
        private bool _brokenStartCaptured;
        private PCRepairGameManager _mgr;

        public FixableCapacitor Capacitor => capacitor;
        private bool IsPowerSafe => _mgr == null || _mgr.IsPowerCut;

        private void Awake()
        {
            if (capacitor == null)
            {
                capacitor = GetComponent<FixableCapacitor>();
            }
        }

        private void OnEnable()
        {
            if (capacitor != null)
            {
                capacitor.OnStateChanged += HandleCapacitorStateChanged;
            }
            if (newCapSnapZone != null)
            {
                newCapSnapZone.OnSnapEvent.AddListener(HandleNewCapSnapped);
            }
        }

        private void OnDisable()
        {
            if (capacitor != null)
            {
                capacitor.OnStateChanged -= HandleCapacitorStateChanged;
            }
            if (newCapSnapZone != null)
            {
                newCapSnapZone.OnSnapEvent.RemoveListener(HandleNewCapSnapped);
            }
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= HandleGameStateChanged;
            }
        }

        private void Start()
        {
            if (brokenCapGrabbable != null && !_brokenStartCaptured)
            {
                _brokenStartLocalPos = brokenCapGrabbable.transform.localPosition;
                _brokenStartCaptured = true;
            }

            _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= HandleGameStateChanged;
                _mgr.OnStateChanged += HandleGameStateChanged;
            }

            if (capacitor != null)
            {
                HandleCapacitorStateChanged(capacitor.State);
            }
        }

        private void Update()
        {
            if (capacitor == null) return;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (!IsPowerSafe && _mgr != null)
            {
                if (capacitor.State == CapacitorState.BrokenLoose && brokenCapGrabbable != null && brokenCapGrabbable.BeingHeld)
                {
                    _mgr.BlockIfLivePower(brokenCapGrabbable, brokenCapGrabbable.transform.position);
                    return;
                }

                if (capacitor.State == CapacitorState.EmptySocket && newCapGrabbable != null && newCapGrabbable.BeingHeld
                    && PCRepairGameManager.IsGrabbableInSnapZone(newCapSnapZone, newCapGrabbable))
                {
                    Vector3 shockPos = newCapSnapZone != null ? newCapSnapZone.transform.position : capacitor.transform.position;
                    _mgr.BlockIfLivePower(newCapGrabbable, shockPos);
                    return;
                }
            }

            if (brokenCapGrabbable == null) return;

            if (capacitor.State == CapacitorState.BrokenLoose && brokenCapGrabbable.BeingHeld)
            {
                float dist = Vector3.Distance(brokenCapGrabbable.transform.localPosition, _brokenStartLocalPos);
                if (dist >= pullOutDistance)
                {
                    ExtractBrokenCapacitor();
                }
            }
        }

        public void Configure(
            FixableCapacitor cap,
            Grabbable brokenGrab,
            SnapZone snapZone,
            Grabbable newGrab,
            GameObject hologram,
            GameObject solderIndicator)
        {
            capacitor = cap;
            brokenCapGrabbable = brokenGrab;
            newCapSnapZone = snapZone;
            newCapGrabbable = newGrab;
            emptySocketHologram = hologram;
            solderZoneIndicator = solderIndicator;
        }

        /// <summary>
        /// Safely drops the old capacitor from the player's hand and transitions FixableCapacitor to EmptySocket.
        /// </summary>
        public bool ExtractBrokenCapacitor()
        {
            if (capacitor == null || capacitor.State != CapacitorState.BrokenLoose) return false;
            if (_mgr != null && _mgr.BlockIfLivePower(brokenCapGrabbable, brokenCapGrabbable != null ? brokenCapGrabbable.transform.position : capacitor.transform.position))
            {
                return false;
            }

            var hand = VRHaptics.GetHoldingHand(brokenCapGrabbable);
            if (brokenCapGrabbable != null && brokenCapGrabbable.BeingHeld)
            {
                brokenCapGrabbable.DropItem(false, true);
            }

            if (brokenCapGrabbable != null)
            {
                brokenCapGrabbable.enabled = false;
            }

            bool ok = capacitor.TryRemoveBrokenCapacitor();
            if (ok)
            {
                VRHaptics.Pulse(hand, 0.7f, 0.65f, 0.14f);
                PCRepairGameManager.Instance?.NotifyRepairProgress("Старый конденсатор извлечён");
            }
            return ok;
        }

        /// <summary>
        /// Snaps the spare capacitor into the socket (usable by automated test or SnapZone).
        /// </summary>
        public bool InsertNewCapacitorViaSnap()
        {
            if (capacitor == null || capacitor.State != CapacitorState.EmptySocket) return false;
            if (_mgr != null && _mgr.BlockIfLivePower(newCapGrabbable, newCapSnapZone != null ? newCapSnapZone.transform.position : capacitor.transform.position))
            {
                return false;
            }

            if (newCapSnapZone != null && newCapGrabbable != null)
            {
                newCapSnapZone.gameObject.SetActive(true);
                newCapSnapZone.enabled = true;
                newCapSnapZone.GrabGrabbable(newCapGrabbable);
                return true;
            }

            return capacitor.TryInsertNewCapacitor();
        }

        private void HandleNewCapSnapped(Grabbable snapped)
        {
            if (capacitor == null || capacitor.State != CapacitorState.EmptySocket) return;
            if (_mgr != null && !IsPowerSafe)
            {
                if (newCapSnapZone != null) newCapSnapZone.ReleaseAll();
                _mgr.BlockIfLivePower(snapped, newCapSnapZone != null ? newCapSnapZone.transform.position : capacitor.transform.position);
                return;
            }

            var hand = VRHaptics.GetHoldingHand(snapped);
            if (newCapSnapZone != null)
            {
                newCapSnapZone.CanRemoveItem = false;
                newCapSnapZone.gameObject.SetActive(false);
            }

            // Hide the separate spare grabbable so FixableCapacitor's seated New_Capacitor mesh takes over cleanly
            if (snapped != null)
            {
                snapped.gameObject.SetActive(false);
            }

            if (capacitor.TryInsertNewCapacitor())
            {
                VRHaptics.Pulse(hand, 0.8f, 0.6f, 0.12f);
                PCRepairGameManager.Instance?.NotifyRepairProgress("Новый конденсатор установлен");
            }
        }

        private void HandleGameStateChanged()
        {
            if (capacitor != null)
            {
                HandleCapacitorStateChanged(capacitor.State);
            }
        }

        private void HandleCapacitorStateChanged(CapacitorState state)
        {
            bool powerSafe = IsPowerSafe;

            if (brokenCapGrabbable != null)
            {
                bool canGrabOld = state == CapacitorState.BrokenLoose;
                brokenCapGrabbable.enabled = canGrabOld;
                var rb = brokenCapGrabbable.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                }
            }

            if (newCapSnapZone != null)
            {
                bool isEmpty = state == CapacitorState.EmptySocket;
                newCapSnapZone.gameObject.SetActive(isEmpty);
                newCapSnapZone.enabled = isEmpty && powerSafe;
            }

            if (emptySocketHologram != null)
            {
                emptySocketHologram.SetActive(state == CapacitorState.EmptySocket && powerSafe);
            }

            if (solderZoneIndicator != null)
            {
                solderZoneIndicator.SetActive((state == CapacitorState.BrokenSoldered || state == CapacitorState.NewPlaced) && powerSafe);
            }
        }
    }
}
