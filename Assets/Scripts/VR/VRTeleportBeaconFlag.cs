using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Beacon flag carried by Small Fixik inside the sealed PC to mark a spacious drop zone for the giant RAM stick.
    /// Shows a green/red 3D footprint volume preview matching the RAM stick and plants cleanly when clear.
    /// </summary>
    public class VRTeleportBeaconFlag : MonoBehaviour
    {
        [Header("Components")]
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Rigidbody rb;
        [SerializeField] private Transform ramSlotTarget;
        [SerializeField] private GameObject footprintPreview;
        [SerializeField] private Renderer footprintRenderer;
        [SerializeField] private GameObject beaconBeam;
        [SerializeField] private Renderer bannerRenderer;

        [Header("Clearance Rules")]
        [SerializeField] private float maxFloorHeight = 1.2f;
        [SerializeField] private float maxDistanceFromSlot = 14.0f;
        [SerializeField] private Vector3 ramFootprintHalfExtents = new Vector3(0.45f, 1.35f, 9.2f);
        [SerializeField] private float ramCenterHeight = 1.65f;

        private bool _wasHeld;
        private bool _readyForCleanup;
        private Material _footprintMat;
        private readonly Collider[] _overlapBuffer = new Collider[24];

        public bool IsPlanted { get; private set; }
        public bool IsLockedByTeleport { get; private set; }
        public bool IsReadyForCleanup => _readyForCleanup;
        public Vector3 PlantedPos { get; private set; }

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
            if (rb == null) rb = GetComponent<Rigidbody>();
        }

        private void Start()
        {
            if (footprintPreview != null) footprintPreview.SetActive(false);
            if (beaconBeam != null) beaconBeam.SetActive(false);
            if (footprintRenderer != null)
            {
                _footprintMat = footprintRenderer.material;
            }
        }

        private void Update()
        {
            if (IsLockedByTeleport)
            {
                if (footprintPreview != null && footprintPreview.activeSelf) footprintPreview.SetActive(false);
                return;
            }

            if (_readyForCleanup)
            {
                if (footprintPreview != null && footprintPreview.activeSelf) footprintPreview.SetActive(false);
                if (beaconBeam != null && beaconBeam.activeSelf) beaconBeam.SetActive(false);
                return;
            }

            if (IsInHolster())
            {
                bool wasPlanted = IsPlanted;
                IsPlanted = false;
                _wasHeld = false;
                if (footprintPreview != null && footprintPreview.activeSelf) footprintPreview.SetActive(false);
                if (beaconBeam != null && beaconBeam.activeSelf) beaconBeam.SetActive(false);
                SetBannerColor(new Color(0.98f, 0.52f, 0.10f));
                if (grabbable != null) grabbable.CanBeSnappedToSnapZone = true;
                if (wasPlanted) PCRepairGameManager.Instance?.NotifyRepairProgress();
                return;
            }

            bool held = grabbable != null && grabbable.BeingHeld;
            if (held && !_wasHeld)
            {
                OnPickedUp();
            }

            if (held)
            {
                UpdatePreview();
                if (WasPlantKeyPressed())
                {
                    TryPlantAtCurrentPosition(dropFromHand: true);
                }
            }
            else if (_wasHeld && !IsPlanted && !IsInHolster())
            {
                // Released from hand outside holster: plant automatically if clearance is valid
                TryPlantAtCurrentPosition(dropFromHand: false);
                if (footprintPreview != null) footprintPreview.SetActive(false);
            }

            _wasHeld = held;
        }

        public void Configure(
            Grabbable grab,
            Rigidbody body,
            Transform slotTarget,
            GameObject previewObj,
            Renderer previewRend,
            GameObject beamObj,
            Renderer flagRend)
        {
            grabbable = grab;
            rb = body;
            ramSlotTarget = slotTarget;
            footprintPreview = previewObj;
            footprintRenderer = previewRend;
            beaconBeam = beamObj;
            bannerRenderer = flagRend;
        }

        public void LockAfterTeleport()
        {
            IsLockedByTeleport = true;
            if (footprintPreview != null) footprintPreview.SetActive(false);
            if (grabbable != null)
            {
                if (grabbable.BeingHeld) grabbable.DropItem(false, true);
                grabbable.enabled = false;
            }
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }

        public void UnlockForCleanup()
        {
            IsLockedByTeleport = false;
            IsPlanted = false;
            _readyForCleanup = true;
            _wasHeld = false;
            if (footprintPreview != null) footprintPreview.SetActive(false);
            if (beaconBeam != null) beaconBeam.SetActive(false);
            if (grabbable != null)
            {
                grabbable.enabled = true;
                grabbable.CanBeSnappedToSnapZone = true;
                grabbable.ForceDisableKinematicOnDrop = true;
            }
            if (rb != null)
            {
                rb.constraints = RigidbodyConstraints.None;
                rb.isKinematic = false;
                rb.useGravity = true;
            }
            SetBannerColor(new Color(1.0f, 0.72f, 0.14f));
            var cleanup = PCRepairGameManager.Instance != null ? PCRepairGameManager.Instance.CleanupManager : null;
            cleanup?.RegisterDisposable(gameObject, DisposableCategory.BeaconFlag, "флаг-маяк");
            PCRepairGameManager.Instance?.NotifyRepairProgress();
        }

        public bool EvaluatePlacement(Vector3 pos, out string reason)
        {
            if (Mathf.Abs(pos.y) > maxFloorHeight)
            {
                reason = "Флаг-маяк нужно ставить на пол материнской платы (1-й этаж)!";
                return false;
            }

            if (ramSlotTarget != null)
            {
                Vector2 flatPos = new Vector2(pos.x, pos.z);
                Vector2 flatSlot = new Vector2(ramSlotTarget.position.x, ramSlotTarget.position.z);
                if (Vector2.Distance(flatPos, flatSlot) > maxDistanceFromSlot)
                {
                    reason = "Слишком далеко от слота ОЗУ — трос лебёдки не дотянется!";
                    return false;
                }
            }

            Vector3 boxCenter = new Vector3(pos.x, ramCenterHeight, pos.z);
            int hitCount = Physics.OverlapBoxNonAlloc(
                boxCenter,
                ramFootprintHalfExtents,
                _overlapBuffer,
                Quaternion.identity,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;
                if (ShouldIgnoreCollider(col)) continue;

                reason = $"Недостаточно места для ОЗУ (мешает: {col.gameObject.name})";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        public bool ForcePlantForTest(Vector3 worldPos)
        {
            if (IsLockedByTeleport) return IsPlanted;
            transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            transform.rotation = Quaternion.identity;
            return TryPlantAtCurrentPosition(dropFromHand: true);
        }

        private void OnPickedUp()
        {
            IsPlanted = false;
            if (grabbable != null) grabbable.CanBeSnappedToSnapZone = true;
            if (beaconBeam != null) beaconBeam.SetActive(false);
            SetBannerColor(new Color(0.98f, 0.52f, 0.10f));
            if (rb != null && (grabbable == null || grabbable.GrabPhysics != GrabPhysics.Kinematic))
            {
                rb.isKinematic = false;
                rb.useGravity = true;
            }
            PCRepairGameManager.Instance?.NotifyRepairProgress();
        }

        private bool IsInHolster()
        {
            return transform.parent != null && transform.parent.GetComponentInParent<SnapZone>() != null;
        }

        private void UpdatePreview()
        {
            Vector3 p = transform.position;
            bool valid = EvaluatePlacement(p, out _);

            if (footprintPreview != null)
            {
                if (!footprintPreview.activeSelf) footprintPreview.SetActive(true);
                footprintPreview.transform.position = new Vector3(p.x, ramCenterHeight, p.z);
                footprintPreview.transform.rotation = Quaternion.identity;
            }

            Color c = valid ? new Color(0.15f, 0.95f, 0.45f, 0.36f) : new Color(0.95f, 0.22f, 0.18f, 0.38f);
            SetPreviewColor(c, valid ? new Color(0.1f, 0.9f, 0.35f) : new Color(0.95f, 0.18f, 0.15f));
        }

        private bool TryPlantAtCurrentPosition(bool dropFromHand)
        {
            Vector3 pos = transform.position;
            if (!EvaluatePlacement(pos, out string reason))
            {
                if (rb != null && (grabbable == null || !grabbable.BeingHeld))
                {
                    rb.isKinematic = false;
                    rb.useGravity = true;
                }
                PCRepairGameManager.Instance?.NotifyRepairProgress(reason, true);
                ProceduralAudio.Instance.PlayClick();
                return false;
            }

            if (dropFromHand && grabbable != null && grabbable.BeingHeld)
            {
                grabbable.DropItem(false, true);
            }

            Vector3 planted = new Vector3(pos.x, 0f, pos.z);
            transform.position = planted;
            transform.rotation = Quaternion.identity;
            PlantedPos = planted;
            IsPlanted = true;

            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            if (footprintPreview != null) footprintPreview.SetActive(false);
            if (beaconBeam != null) beaconBeam.SetActive(true);
            if (grabbable != null) grabbable.CanBeSnappedToSnapZone = false;

            SetBannerColor(new Color(0.15f, 0.95f, 0.55f));
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.45f, 0.4f, 0.08f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Флаг-маяк установлен! Брось ОЗУ в урну в Мастерской.");
            return true;
        }

        private bool ShouldIgnoreCollider(Collider col)
        {
            Transform tr = col.transform;
            if (tr == transform || tr.IsChildOf(transform)) return true;

            string n = tr.name;
            string rootName = tr.root != null ? tr.root.name : string.Empty;
            if (rootName == "XR_Rig_Fixiki") return true;
            if (n == "VR_RAM_Stick_Repair" || (ramSlotTarget != null && tr.IsChildOf(ramSlotTarget))) return true;
            if (n == "Motherboard_PCB" || n == "Chassis_Floor_And_Tray" || n == "Giant_Warranty_Lid") return true;
            if (n.StartsWith("Puff") || col.GetComponentInParent<DustPile>() != null) return true;
            if (col.GetComponentInParent<VRCollectibleTransistor>() != null) return true;

            return false;
        }

        private Material _bannerMat;
        private bool _hasBannerColor;
        private Color _lastBannerColor;
        private bool _hasPreviewColor;
        private Color _lastPreviewAlbedo;

        private void SetPreviewColor(Color albedo, Color emission)
        {
            if (_hasPreviewColor && _lastPreviewAlbedo == albedo) return;
            if (_footprintMat == null && footprintRenderer != null)
            {
                _footprintMat = footprintRenderer.material;
            }
            if (_footprintMat == null) return;

            _hasPreviewColor = true;
            _lastPreviewAlbedo = albedo;
            _footprintMat.color = albedo;
            _footprintMat.EnableKeyword("_EMISSION");
            _footprintMat.SetColor("_EmissionColor", emission * 0.8f);
        }

        private void SetBannerColor(Color c)
        {
            if (_hasBannerColor && _lastBannerColor == c) return;
            if (bannerRenderer == null) return;
            if (_bannerMat == null)
            {
                _bannerMat = Application.isPlaying ? bannerRenderer.material : bannerRenderer.sharedMaterial;
            }
            if (_bannerMat == null) return;
            _hasBannerColor = true;
            _lastBannerColor = c;
            _bannerMat.color = c;
            _bannerMat.EnableKeyword("_EMISSION");
            _bannerMat.SetColor("_EmissionColor", c * 1.6f);
        }

        private static bool WasPlantKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E))
            {
                return true;
            }
#endif
            return false;
        }
    }
}
