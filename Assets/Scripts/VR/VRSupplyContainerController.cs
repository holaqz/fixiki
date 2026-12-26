using System.Collections;
using BNG;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MicroRepair.VR
{
    /// <summary>
    /// Giant ZIP spare-parts container inside the PC case.
    /// Starts hidden until delivered by the Big Human via VRSupplyDropManager.
    /// Opens when both front VRSupplyLatch catches are unlatched, unlocking:
    /// - VR_Spare_Capacitor
    /// - VR_PSU_Supply_Pack (deployed at PSU_Zip_Dock on the PSU central island)
    /// - VR_Teleport_Beacon_Flag (only during Sealed Warranty orders)
    /// </summary>
    public class VRSupplyContainerController : MonoBehaviour
    {
        [Header("Container Mechanics")]
        [SerializeField] private Transform lidPivot;
        [SerializeField] private Collider lidBlockerCollider;
        [SerializeField] private VRSupplyLatch[] latches = new VRSupplyLatch[2];
        [SerializeField] private VRHingedDoor hingedDoor;
        [SerializeField] private ParticleSystem openParticles;
        [SerializeField] private Vector3 openLidLocalEuler = new Vector3(108f, 0f, 0f);

        [Header("Mount Points Inside Container")]
        [SerializeField] private Transform spareCapMountPoint;
        [SerializeField] private Transform psuPackMountPoint;
        [SerializeField] private Transform beaconFlagMountPoint;

        [Header("Cargo & PSU Deployment")]
        [SerializeField] private Grabbable spareCapacitor;
        [SerializeField] private VRTeleportBeaconFlag beaconFlag;
        [SerializeField] private Grabbable psuSupplyPack;
        [SerializeField] private Transform psuDockRoot;
        [SerializeField] private Renderer psuDockRingRenderer;
        [SerializeField] private ParticleSystem psuDockParticles;
        [SerializeField] private VRPsuStabilizerPuzzle psuStabilizer;
        [SerializeField] private VRFuseItem[] psuSpareFuses = new VRFuseItem[0];
        [SerializeField] private VRRamWinch ramWinch;
        [SerializeField] private VRReverseTeleportPortal capsuleDisposalPortal;

        [Header("Interaction Tuning")]
        [SerializeField] private float latchRayDistance = 2.6f;
        [SerializeField] private float psuDockAutoRadius = 0.95f;
        [SerializeField] private float psuDockPcKeyRadius = 2.5f;

        private Quaternion _lidClosedRot = Quaternion.identity;
        private bool _lidRotCached;
        private Coroutine _lidRoutine;
        private Camera _cachedCam;
        private MaterialPropertyBlock _dockMpb;
        private readonly RaycastHit[] _rayHits = new RaycastHit[16];
        private bool _prepared;
        private bool _sealedWinchRevealed;
        private bool _doorWasOpenedForDisposal;
        private bool _everOpened;
        private bool _spareCapInCapsule = true;
        private bool _psuPackInCapsule = true;
        private bool _beaconFlagInCapsule = true;
        private float _doorClosedForRelatchAt = -1f;
        private Coroutine _evacuateRoutine;
        private bool _evacuating;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public bool IsDelivered { get; private set; }
        public bool IsOpened { get; private set; }
        public bool IsPsuPackDeployed { get; private set; }
        public bool CanRelatchToEvacuate =>
            IsDelivered && IsOpened && !_evacuating && IsSealedOrderActive() &&
            (hingedDoor == null || Mathf.Abs(hingedDoor.CurrentAngle) <= 6f) &&
            _doorClosedForRelatchAt >= 0f && Time.unscaledTime >= _doorClosedForRelatchAt;
        public VRHingedDoor HingedDoor => hingedDoor;
        public Grabbable SpareCapacitor => spareCapacitor;
        public Grabbable PsuSupplyPack => psuSupplyPack;
        public VRTeleportBeaconFlag BeaconFlag => beaconFlag;
        public Transform PsuDockRoot => psuDockRoot;
        public int UnlatchedCount
        {
            get
            {
                if (latches == null) return 0;
                int c = 0;
                for (int i = 0; i < latches.Length; i++)
                {
                    if (latches[i] != null && latches[i].IsUnlatched) c++;
                }
                return c;
            }
        }

        private void Awake()
        {
            CacheLidClosedRot();
            _dockMpb = new MaterialPropertyBlock();
            if (capsuleDisposalPortal == null) capsuleDisposalPortal = GetComponent<VRReverseTeleportPortal>();
            if (!IsPsuPackDeployed && psuSpareFuses != null)
            {
                for (int i = 0; i < psuSpareFuses.Length; i++)
                {
                    if (psuSpareFuses[i] != null) psuSpareFuses[i].gameObject.SetActive(false);
                }
            }
        }

        private void OnDisable()
        {
            if (_lidRoutine != null)
            {
                StopCoroutine(_lidRoutine);
                _lidRoutine = null;
            }
            if (_evacuateRoutine != null)
            {
                StopCoroutine(_evacuateRoutine);
                _evacuateRoutine = null;
            }
            _evacuating = false;
        }

        private void Update()
        {
            if (!IsDelivered) return;

            if (!IsOpened)
            {
                if (hingedDoor != null && !hingedDoor.IsLocked && UnlatchedCount >= 2)
                {
                    if (Mathf.Abs(hingedDoor.CurrentAngle) >= 18f)
                    {
                        OpenLid();
                    }
                }
                else
                {
                    UpdatePcLatchInteraction();
                }
            }
            else
            {
                if (!IsPsuPackDeployed && psuSupplyPack != null && psuDockRoot != null)
                {
                    UpdatePsuDockPulse();
                    CheckPsuPackDocking();
                }

                // Close-door disposal: once the door touches its closed stop (no latches needed),
                // eligible scrap & stunned bots inside the capsule teleport out to the Workshop Trash Tray!
                if (hingedDoor != null)
                {
                    float ang = Mathf.Abs(hingedDoor.CurrentAngle);
                    if (ang >= 15f)
                    {
                        _doorWasOpenedForDisposal = true;
                    }
                    else if (_doorWasOpenedForDisposal && ang <= 3.5f)
                    {
                        _doorWasOpenedForDisposal = false;
                        TryDisposeContentsOnClose();
                    }

                    if (ang <= 6f)
                    {
                        if (_doorClosedForRelatchAt < 0f)
                        {
                            _doorClosedForRelatchAt = Time.unscaledTime + 0.35f;
                        }
                    }
                    else
                    {
                        _doorClosedForRelatchAt = -1f;
                        if (ang >= 12f && latches != null)
                        {
                            for (int i = 0; i < latches.Length; i++)
                            {
                                if (latches[i] != null && !latches[i].IsUnlatched)
                                {
                                    latches[i].ForceOpenVisualWithoutNotify();
                                }
                            }
                        }
                    }
                }
                else if (_doorClosedForRelatchAt < 0f)
                {
                    _doorClosedForRelatchAt = Time.unscaledTime + 0.35f;
                }

                if (CanRelatchToEvacuate)
                {
                    UpdatePcLatchInteraction(allowRelatch: true);
                }
            }
        }

        public void Configure(
            Transform lid,
            Collider lidBlocker,
            VRSupplyLatch[] containerLatches,
            ParticleSystem openVfx,
            Transform capMount,
            Transform packMount,
            Transform flagMount,
            Grabbable spareCap,
            VRTeleportBeaconFlag flag,
            Grabbable pack,
            Transform dockRoot,
            Renderer dockRing,
            ParticleSystem dockVfx,
            VRPsuStabilizerPuzzle stabilizer,
            VRFuseItem[] spareFuses,
            VRRamWinch winch)
        {
            lidPivot = lid;
            lidBlockerCollider = lidBlocker;
            latches = containerLatches;
            openParticles = openVfx;
            spareCapMountPoint = capMount;
            psuPackMountPoint = packMount;
            beaconFlagMountPoint = flagMount;
            spareCapacitor = spareCap;
            beaconFlag = flag;
            psuSupplyPack = pack;
            psuDockRoot = dockRoot;
            psuDockRingRenderer = dockRing;
            psuDockParticles = dockVfx;
            psuStabilizer = stabilizer;
            psuSpareFuses = spareFuses ?? new VRFuseItem[0];
            ramWinch = winch;

            _lidRotCached = false;
            CacheLidClosedRot();
            if (_dockMpb == null) _dockMpb = new MaterialPropertyBlock();
        }

        public void SetHingedDoor(VRHingedDoor door)
        {
            hingedDoor = door;
        }

        public void SetOpenLidEuler(Vector3 euler)
        {
            openLidLocalEuler = euler;
        }

        public void SetDisposalPortal(VRReverseTeleportPortal portal)
        {
            capsuleDisposalPortal = portal;
        }

        public int ForceCloseDoorAndDisposeForTest()
        {
            if (hingedDoor != null)
            {
                hingedDoor.SetAngleImmediateForTest(0f);
            }
            _doorWasOpenedForDisposal = false;
            return TryDisposeContentsOnClose();
        }

        private int TryDisposeContentsOnClose()
        {
            if (capsuleDisposalPortal == null) capsuleDisposalPortal = GetComponent<VRReverseTeleportPortal>();
            if (capsuleDisposalPortal == null) return 0;

            int disposed = capsuleDisposalPortal.DisposeAllInsideCapsule(transform);
            if (disposed > 0)
            {
                if (openParticles != null) openParticles.Play();
                VRHaptics.PulseBoth(0.60f, 0.50f, 0.14f);
                PCRepairGameManager.Instance?.NotifyRepairProgress($"Капсула отправила в мастерскую ({disposed}) ✓");
            }
            return disposed;
        }

        public void PrepareUndelivered()
        {
            if (_prepared && IsDelivered) return;
            _prepared = true;
            IsDelivered = false;
            IsOpened = false;
            IsPsuPackDeployed = false;
            _everOpened = false;
            _spareCapInCapsule = true;
            _psuPackInCapsule = true;
            _beaconFlagInCapsule = true;
            _sealedWinchRevealed = false;
            _doorWasOpenedForDisposal = false;
            _doorClosedForRelatchAt = -1f;
            _evacuating = false;

            CacheLidClosedRot();
            if (hingedDoor != null) hingedDoor.SetLockState(true);
            else if (lidPivot != null) lidPivot.localRotation = _lidClosedRot;
            if (lidBlockerCollider != null) lidBlockerCollider.enabled = true;
            if (latches != null)
            {
                for (int i = 0; i < latches.Length; i++)
                {
                    if (latches[i] != null) latches[i].ResetLatch();
                }
            }

            if (spareCapacitor != null)
            {
                SafeRelease(spareCapacitor);
                spareCapacitor.gameObject.SetActive(false);
            }

            if (psuSupplyPack != null)
            {
                SafeRelease(psuSupplyPack);
                psuSupplyPack.gameObject.SetActive(false);
            }

            if (psuSpareFuses != null)
            {
                for (int i = 0; i < psuSpareFuses.Length; i++)
                {
                    if (psuSpareFuses[i] == null) continue;
                    SafeRelease(psuSpareFuses[i].Grabbable);
                    psuSpareFuses[i].gameObject.SetActive(false);
                }
            }

            if (psuStabilizer != null)
            {
                psuStabilizer.SetTrayPartsDelivered(false);
            }

            if (psuDockRoot != null)
            {
                psuDockRoot.gameObject.SetActive(true);
            }

            bool sealedOrder = IsSealedOrderActive();
            SyncSealedCargoState(sealedOrder);

            gameObject.SetActive(false);
        }

        public void SyncSealedCargoState(bool sealedOrder)
        {
            if (beaconFlag != null)
            {
                var fg = beaconFlag.GetComponent<Grabbable>();
                if (!sealedOrder)
                {
                    SafeRelease(fg);
                    beaconFlag.gameObject.SetActive(false);
                }
                else if (!IsDelivered)
                {
                    SafeRelease(fg);
                    beaconFlag.gameObject.SetActive(false);
                }
                else if (!IsOpened)
                {
                    PlaceCargoLocked(fg, beaconFlagMountPoint);
                }
                else if (!beaconFlag.IsPlanted && !beaconFlag.IsLockedByTeleport)
                {
                    UnlockCargo(fg);
                }
            }

            if (ramWinch != null)
            {
                bool showWinch = sealedOrder && (IsOpened || _sealedWinchRevealed || ramWinch.IsActivated || ramWinch.IsCompleted);
                ramWinch.gameObject.SetActive(showWinch);
            }
        }

        public void OnDeliveredToPc()
        {
            _prepared = true;
            IsDelivered = true;
            IsOpened = false;
            _doorWasOpenedForDisposal = false;
            _doorClosedForRelatchAt = -1f;
            _evacuating = false;

            gameObject.SetActive(true);
            CacheLidClosedRot();
            if (hingedDoor != null) hingedDoor.SetLockState(true);
            else if (lidPivot != null) lidPivot.localRotation = _lidClosedRot;
            if (lidBlockerCollider != null) lidBlockerCollider.enabled = true;

            if (latches != null)
            {
                for (int i = 0; i < latches.Length; i++)
                {
                    if (latches[i] != null) latches[i].ResetLatch();
                }
            }

            if (spareCapacitor != null && _spareCapInCapsule)
            {
                PlaceCargoLocked(spareCapacitor, spareCapMountPoint);
                var capStation = FindFirstObjectByType<VRCapacitorRepairStation>(FindObjectsInactive.Include);
                if (capStation != null && spareCapMountPoint != null)
                {
                    capStation.SetSpareOrigin(spareCapMountPoint.position, spareCapMountPoint.rotation, null);
                }
            }

            if (psuSupplyPack != null && !IsPsuPackDeployed && _psuPackInCapsule)
            {
                PlaceCargoLocked(psuSupplyPack, psuPackMountPoint);
            }

            if (IsSealedOrderActive() && beaconFlag != null && _beaconFlagInCapsule)
            {
                PlaceCargoLocked(beaconFlag.GetComponent<Grabbable>(), beaconFlagMountPoint);
            }
            else if (beaconFlag != null && (!_everOpened || !IsSealedOrderActive()))
            {
                beaconFlag.gameObject.SetActive(false);
            }

            if (ramWinch != null)
            {
                bool showWinch = IsSealedOrderActive() && (_sealedWinchRevealed || ramWinch.IsActivated || ramWinch.IsCompleted);
                ramWinch.gameObject.SetActive(showWinch);
            }

            if (openParticles != null)
            {
                openParticles.Play();
            }
        }

        public void OnReturnedToWorkshop(bool disposeClosedInterior)
        {
            if (_evacuateRoutine != null)
            {
                StopCoroutine(_evacuateRoutine);
                _evacuateRoutine = null;
            }
            if (_lidRoutine != null)
            {
                StopCoroutine(_lidRoutine);
                _lidRoutine = null;
            }
            _evacuating = false;

            if (disposeClosedInterior && IsOpened)
            {
                TryDisposeContentsOnClose();
            }

            bool capRepaired = PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.IsCapacitorRepaired;
            _spareCapInCapsule = !capRepaired && IsCargoStillInsideCapsule(spareCapacitor);
            if (_spareCapInCapsule && spareCapacitor != null)
            {
                SafeRelease(spareCapacitor);
                spareCapacitor.gameObject.SetActive(false);
            }

            _psuPackInCapsule = !IsPsuPackDeployed && IsCargoStillInsideCapsule(psuSupplyPack);
            if (_psuPackInCapsule && psuSupplyPack != null)
            {
                SafeRelease(psuSupplyPack);
                psuSupplyPack.gameObject.SetActive(false);
            }

            Grabbable flagGrab = beaconFlag != null ? beaconFlag.GetComponent<Grabbable>() : null;
            _beaconFlagInCapsule = IsSealedOrderActive() && flagGrab != null && IsCargoStillInsideCapsule(flagGrab);
            if (_beaconFlagInCapsule && beaconFlag != null)
            {
                SafeRelease(flagGrab);
                beaconFlag.gameObject.SetActive(false);
            }

            IsDelivered = false;
            IsOpened = false;
            _doorWasOpenedForDisposal = false;
            _doorClosedForRelatchAt = -1f;
            gameObject.SetActive(false);
        }

        private bool IsCargoStillInsideCapsule(Grabbable g)
        {
            if (!_everOpened) return true;
            if (g == null || !g.gameObject.activeInHierarchy || g.BeingHeld) return false;
            Vector3 lp = transform.InverseTransformPoint(g.transform.position);
            float horizR = Mathf.Sqrt(lp.x * lp.x + lp.z * lp.z);
            return horizR <= 1.25f && lp.y >= -0.35f && lp.y <= 2.15f;
        }

        public void NotifyLatchClosed(int index)
        {
            if (!IsDelivered || !IsOpened || _evacuating || !IsSealedOrderActive()) return;

            int totalLatches = latches != null && latches.Length > 0 ? latches.Length : 2;
            int closedCount = totalLatches - UnlatchedCount;
            if (closedCount == 1)
            {
                PCRepairGameManager.Instance?.NotifyRepairProgress("Защёлкни второй замок, чтобы вернуть капсулу в мастерскую");
            }
            else if (closedCount >= totalLatches)
            {
                if (hingedDoor != null) hingedDoor.SetLockState(true);
                _evacuating = true;
                if (_evacuateRoutine != null) StopCoroutine(_evacuateRoutine);
                _evacuateRoutine = StartCoroutine(EvacuateSealedCapsuleRoutine());
            }
        }

        private IEnumerator EvacuateSealedCapsuleRoutine()
        {
            yield return new WaitForSeconds(0.22f);
            _evacuateRoutine = null;
            CompleteSealedEvacuation();
        }

        private void CompleteSealedEvacuation()
        {
            OnReturnedToWorkshop(disposeClosedInterior: true);
            PCRepairGameManager.Instance?.SupplyDropManager?.OnCapsuleReturnedFromSealedPc();
        }

        public bool ForceRelatchForTest(int index)
        {
            if (latches == null || index < 0 || index >= latches.Length || latches[index] == null) return false;
            if (hingedDoor != null) hingedDoor.SetAngleImmediateForTest(0f);
            _doorClosedForRelatchAt = 0f;
            latches[index].Relatch(ControllerHand.None);
            return !latches[index].IsUnlatched;
        }

        public bool ForceEvacuateImmediateForTest()
        {
            if (!IsDelivered) return false;
            if (hingedDoor != null) hingedDoor.SetAngleImmediateForTest(0f);
            _doorClosedForRelatchAt = 0f;
            if (latches != null)
            {
                for (int i = 0; i < latches.Length; i++)
                {
                    if (latches[i] != null && latches[i].IsUnlatched)
                    {
                        latches[i].Relatch(ControllerHand.None);
                    }
                }
            }
            if (_evacuateRoutine != null)
            {
                StopCoroutine(_evacuateRoutine);
                _evacuateRoutine = null;
            }
            CompleteSealedEvacuation();
            return !IsDelivered && !gameObject.activeInHierarchy;
        }

        public void NotifyLatchOpened(int index)
        {
            if (!IsDelivered || IsOpened) return;

            int count = UnlatchedCount;
            if (count == 1 && lidPivot != null)
            {
                if (hingedDoor == null)
                {
                    if (_lidRoutine != null) StopCoroutine(_lidRoutine);
                    _lidRoutine = StartCoroutine(AnimateLidRoutine(_lidClosedRot * Quaternion.Euler(openLidLocalEuler * 0.06f), 0.14f, bounce: false));
                }
                PCRepairGameManager.Instance?.NotifyRepairProgress("Отщёлкни второй замок на капсуле ЗИП");
            }
            else if (count >= 2)
            {
                if (hingedDoor != null)
                {
                    hingedDoor.UnlockDoor();
                    PCRepairGameManager.Instance?.NotifyRepairProgress("Замки сняты — потяни за ручку двери капсулы!");
                }
                else
                {
                    OpenLid();
                }
            }
        }

        public bool ForcePullHandleOpenForTest()
        {
            if (IsOpened) return true;
            if (UnlatchedCount < 2) return false;
            if (hingedDoor != null && !hingedDoor.IsLocked)
            {
                hingedDoor.SetAngleImmediateForTest(110f);
            }
            OpenLid();
            return IsOpened;
        }

        public bool ForceUnlatchForTest(int index)
        {
            if (latches == null || index < 0 || index >= latches.Length || latches[index] == null) return false;
            latches[index].Unlatch(ControllerHand.None);
            return latches[index].IsUnlatched;
        }

        public bool ForceDeployPsuPackForTest()
        {
            if (IsPsuPackDeployed) return true;
            if (!IsOpened)
            {
                ForceUnlatchForTest(0);
                ForceUnlatchForTest(1);
                ForcePullHandleOpenForTest();
            }
            DeployPsuPack();
            return IsPsuPackDeployed;
        }

        private void OpenLid()
        {
            if (IsOpened) return;
            IsOpened = true;
            _everOpened = true;
            _doorClosedForRelatchAt = -1f;

            if (lidBlockerCollider != null) lidBlockerCollider.enabled = false;
            if (hingedDoor == null && lidPivot != null)
            {
                if (_lidRoutine != null) StopCoroutine(_lidRoutine);
                Quaternion openRot = _lidClosedRot * Quaternion.Euler(openLidLocalEuler);
                if (gameObject.activeInHierarchy)
                {
                    _lidRoutine = StartCoroutine(AnimateLidRoutine(openRot, 0.45f, bounce: true));
                }
                else
                {
                    lidPivot.localRotation = openRot;
                }
            }

            if (spareCapacitor != null && _spareCapInCapsule) UnlockCargo(spareCapacitor, allowSnapZone: false);
            if (psuSupplyPack != null && !IsPsuPackDeployed && _psuPackInCapsule) UnlockCargo(psuSupplyPack);

            if (IsSealedOrderActive())
            {
                if (beaconFlag != null && _beaconFlagInCapsule) UnlockCargo(beaconFlag.GetComponent<Grabbable>());
                if (ramWinch != null)
                {
                    _sealedWinchRevealed = true;
                    ramWinch.gameObject.SetActive(true);
                }
            }

            var safety = FindFirstObjectByType<VRItemSafetyRespawn>(FindObjectsInactive.Include);
            if (safety != null)
            {
                if (spareCapacitor != null) safety.RegisterItem(spareCapacitor);
                if (psuSupplyPack != null) safety.RegisterItem(psuSupplyPack);
            }

            if (openParticles != null) openParticles.Play();
            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.65f, 0.55f, 0.14f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Контейнер ЗИП открыт!");
        }

        private void DeployPsuPack()
        {
            if (IsPsuPackDeployed) return;
            IsPsuPackDeployed = true;

            if (psuSupplyPack != null)
            {
                SafeRelease(psuSupplyPack);
                psuSupplyPack.gameObject.SetActive(false);
            }

            if (psuDockParticles != null)
            {
                psuDockParticles.Play();
            }
            if (psuDockRoot != null)
            {
                psuDockRoot.gameObject.SetActive(false);
            }

            if (psuStabilizer != null)
            {
                psuStabilizer.SetTrayPartsDelivered(true);
            }

            if (psuSpareFuses != null)
            {
                for (int i = 0; i < psuSpareFuses.Length; i++)
                {
                    VRFuseItem fuse = psuSpareFuses[i];
                    if (fuse == null) continue;
                    fuse.ResetToTray();
                }
            }

            var fingerMeter = FindFirstObjectByType<VRFingerMultimeter>(FindObjectsInactive.Include);
            fingerMeter?.RefreshTargets();

            var safety = FindFirstObjectByType<VRItemSafetyRespawn>(FindObjectsInactive.Include);
            if (safety != null && psuSpareFuses != null)
            {
                for (int i = 0; i < psuSpareFuses.Length; i++)
                {
                    if (psuSpareFuses[i] != null && psuSpareFuses[i].Grabbable != null)
                    {
                        safety.RegisterItem(psuSpareFuses[i].Grabbable);
                    }
                }
            }

            VRHaptics.PulseBoth(0.75f, 0.65f, 0.16f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("ЗИП БП развёрнут: детали и предохранители готовы ✓");
        }

        private void UpdatePcLatchInteraction(bool allowRelatch = false)
        {
            Camera cam = GetMainCamera();
            if (cam == null) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            int count = Physics.RaycastNonAlloc(ray, _rayHits, latchRayDistance, ~0, QueryTriggerInteraction.Collide);
            VRSupplyLatch bestLatch = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                var latch = _rayHits[i].collider.GetComponent<VRSupplyLatch>();
                if (latch == null) latch = _rayHits[i].collider.GetComponentInParent<VRSupplyLatch>();
                bool validState = latch != null && latch.Owner == this &&
                    (!allowRelatch ? !latch.IsUnlatched : latch.CanRelatchNow);
                if (validState && _rayHits[i].distance < bestDist)
                {
                    bestDist = _rayHits[i].distance;
                    bestLatch = latch;
                }
            }

            if (bestLatch == null) return;
            bestLatch.SetPcHover();

            bool uiBlocked = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (!uiBlocked && WasPcInteractPressed())
            {
                if (!allowRelatch) bestLatch.Unlatch(ControllerHand.None);
                else bestLatch.Relatch(ControllerHand.None);
            }
        }

        private void UpdatePsuDockPulse()
        {
            if (psuDockRingRenderer == null || _dockMpb == null) return;
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * 4.2f);
            Color col = new Color(0.18f, 0.86f, 1.0f);
            psuDockRingRenderer.GetPropertyBlock(_dockMpb);
            _dockMpb.SetColor(BaseColorId, col);
            _dockMpb.SetColor(ColorId, col);
            _dockMpb.SetColor(EmissionColorId, col * (1.25f * pulse));
            psuDockRingRenderer.SetPropertyBlock(_dockMpb);
        }

        private void CheckPsuPackDocking()
        {
            if (!psuSupplyPack.gameObject.activeInHierarchy) return;
            float dist = Vector3.Distance(psuSupplyPack.transform.position, psuDockRoot.position);
            if (dist <= psuDockAutoRadius)
            {
                DeployPsuPack();
            }
            else if (psuSupplyPack.BeingHeld && dist <= psuDockPcKeyRadius && WasEKeyPressed())
            {
                DeployPsuPack();
            }
        }

        private void PlaceCargoLocked(Grabbable g, Transform mountPoint)
        {
            if (g == null) return;
            SafeRelease(g);
            g.transform.SetParent(null, true);
            if (mountPoint != null)
            {
                g.transform.SetPositionAndRotation(mountPoint.position, mountPoint.rotation);
            }
            g.gameObject.SetActive(true);
            g.enabled = false;
            g.CanBeSnappedToSnapZone = false;

            var rb = g.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = true;
                rb.useGravity = true; // ensures BNG Grabbable.Start() caches usedGravity = true
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }
        }

        private static void UnlockCargo(Grabbable g, bool allowSnapZone = true)
        {
            if (g == null) return;
            g.gameObject.SetActive(true);
            g.transform.SetParent(null, true);
            g.UpdateOriginalParent(null);
            g.ForceDisableKinematicOnDrop = true;
            g.CanBeSnappedToSnapZone = allowSnapZone;

            var rb = g.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.constraints = RigidbodyConstraints.None;
                rb.isKinematic = true;   // rock-solid on shelf until grabbed; ForceDisableKinematicOnDrop restores dynamic on drop
                rb.useGravity = true;    // ensures Grabbable.Start() caches usedGravity = true
            }
            g.enabled = true;
        }

        private static void SafeRelease(Grabbable g)
        {
            if (g == null) return;
            if (g.BeingHeld) g.DropItem(false, true);

            Transform cur = g.transform.parent;
            if (cur != null)
            {
                var zone = cur.GetComponentInParent<SnapZone>();
                if (zone != null) zone.ReleaseAll();
            }
        }

        private IEnumerator AnimateLidRoutine(Quaternion targetRot, float duration, bool bounce)
        {
            Quaternion startRot = lidPivot.localRotation;
            if (bounce)
            {
                Quaternion overshoot = targetRot * Quaternion.Euler(openLidLocalEuler * 0.06f);
                float mainDur = duration * 0.78f;
                float elapsed = 0f;
                while (elapsed < mainDur)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / mainDur));
                    lidPivot.localRotation = Quaternion.Slerp(startRot, overshoot, t);
                    yield return null;
                }
                float settleDur = duration * 0.22f;
                elapsed = 0f;
                while (elapsed < settleDur)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / settleDur));
                    lidPivot.localRotation = Quaternion.Slerp(overshoot, targetRot, t);
                    yield return null;
                }
            }
            else
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                    lidPivot.localRotation = Quaternion.Slerp(startRot, targetRot, t);
                    yield return null;
                }
            }

            lidPivot.localRotation = targetRot;
            _lidRoutine = null;
        }

        private void CacheLidClosedRot()
        {
            if (_lidRotCached || lidPivot == null) return;
            _lidClosedRot = lidPivot.localRotation;
            _lidRotCached = true;
        }

        private Camera GetMainCamera()
        {
            if (_cachedCam == null || !_cachedCam.isActiveAndEnabled)
            {
                _cachedCam = Camera.main;
            }
            return _cachedCam;
        }

        private static bool IsSealedOrderActive()
        {
            return PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.IsSealedOrder;
        }

        private static bool WasPcInteractPressed()
        {
            bool pressed = WasEKeyPressed();
#if ENABLE_INPUT_SYSTEM
            if (!pressed && UnityEngine.InputSystem.Mouse.current != null &&
                UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
            {
                pressed = true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!pressed && Input.GetMouseButtonDown(0)) pressed = true;
#endif
            return pressed;
        }

        private static bool WasEKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
            return false;
        }
    }
}
