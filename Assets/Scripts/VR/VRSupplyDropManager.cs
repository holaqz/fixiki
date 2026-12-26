using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Attached to VR_Repair_Manager. Tracks the 1:1 Macro_Supply_Container in the Workshop
    /// and delivers it into the Giant PC (either dropped directly into the open PC case or
    /// through Macro_Teleport_Urn on sealed warranty orders).
    /// </summary>
    public class VRSupplyDropManager : MonoBehaviour
    {
        [Header("Workshop 1:1 Capsule & Dock")]
        [SerializeField] private Grabbable macroContainer;
        [SerializeField] private Transform openPcDropZoneCenter;
        [SerializeField] private float macroDockAcceptRadius = 0.095f;
        [SerializeField] private float macroUndockPullRadius = 0.13f;
        [SerializeField] private Vector3 openPcDropHalfExtents = new Vector3(0.28f, 0.22f, 0.30f);
        [SerializeField] private GameObject openPcDropGlow;
        [SerializeField] private VRTeleportUrn teleportUrn;
        [SerializeField] private ParticleSystem macroDropParticles;

        [Header("Giant PC Container")]
        [SerializeField] private VRSupplyContainerController giantContainer;

        private float _lastWarningTime = -10f;
        private float _redockBlockedUntil = -1f;
        private bool _dockedInOpenPc;
        private Vector3 _macroDeskPos;
        private Quaternion _macroDeskRot;
        private bool _macroDeskCached;
        private MaterialPropertyBlock _glowMpb;
        private Renderer _glowRenderer;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public bool IsDelivered { get; private set; }
        public bool HasBeenDelivered { get; private set; }
        public bool IsOpened => giantContainer != null && giantContainer.IsOpened;
        public bool IsPsuPackDeployed => giantContainer != null && giantContainer.IsPsuPackDeployed;
        public Grabbable MacroContainer => macroContainer;
        public VRSupplyContainerController GiantContainer => giantContainer;

        private void Awake()
        {
            _glowMpb = new MaterialPropertyBlock();
            CacheMacroDeskPose();
            if (openPcDropGlow != null)
            {
                _glowRenderer = openPcDropGlow.GetComponentInChildren<Renderer>(true);
                openPcDropGlow.SetActive(false);
            }
        }

        private void CacheMacroDeskPose()
        {
            if (_macroDeskCached || macroContainer == null) return;
            _macroDeskPos = macroContainer.transform.position;
            _macroDeskRot = macroContainer.transform.rotation;
            _macroDeskCached = true;
        }

        private void Start()
        {
            if (giantContainer != null)
            {
                giantContainer.PrepareUndelivered();
            }

            var safety = FindFirstObjectByType<VRItemSafetyRespawn>(FindObjectsInactive.Include);
            if (safety != null && macroContainer != null)
            {
                safety.RegisterItem(macroContainer);
            }
        }

        private Rigidbody _cachedMacroRb;

        private void Update()
        {
            if (IsDelivered)
            {
                if (openPcDropGlow != null && openPcDropGlow.activeSelf) openPcDropGlow.SetActive(false);
                if (_dockedInOpenPc && macroContainer != null && macroContainer.gameObject.activeInHierarchy && openPcDropZoneCenter != null)
                {
                    float dist = Vector3.Distance(macroContainer.transform.position, openPcDropZoneCenter.position);
                    if (dist > macroUndockPullRadius)
                    {
                        UndockFromOpenPc();
                    }
                    else if (!macroContainer.BeingHeld)
                    {
                        if (_cachedMacroRb == null) _cachedMacroRb = macroContainer.GetComponent<Rigidbody>();
                        if ((macroContainer.transform.position - openPcDropZoneCenter.position).sqrMagnitude > 0.0001f ||
                            Quaternion.Angle(macroContainer.transform.rotation, openPcDropZoneCenter.rotation) > 0.5f)
                        {
                            macroContainer.transform.SetPositionAndRotation(openPcDropZoneCenter.position, openPcDropZoneCenter.rotation);
                        }
                        if (_cachedMacroRb != null && !_cachedMacroRb.isKinematic)
                        {
                            _cachedMacroRb.linearVelocity = Vector3.zero;
                            _cachedMacroRb.angularVelocity = Vector3.zero;
                            _cachedMacroRb.constraints = RigidbodyConstraints.None;
                            _cachedMacroRb.isKinematic = true;
                            _cachedMacroRb.useGravity = true;
                        }
                    }
                }
                return;
            }

            if (macroContainer == null || !macroContainer.gameObject.activeInHierarchy)
            {
                if (openPcDropGlow != null && openPcDropGlow.activeSelf) openPcDropGlow.SetActive(false);
                return;
            }

            if (Time.unscaledTime < _redockBlockedUntil)
            {
                return;
            }

            bool sealedOrder = PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.IsSealedOrder;
            bool showGlow = !sealedOrder && macroContainer.BeingHeld;
            if (openPcDropGlow != null)
            {
                if (openPcDropGlow.activeSelf != showGlow) openPcDropGlow.SetActive(showGlow);
                if (showGlow && _glowRenderer != null && _glowMpb != null)
                {
                    float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 4.5f);
                    Color c = new Color(0.18f, 0.86f, 1.0f, 0.32f * pulse);
                    _glowRenderer.GetPropertyBlock(_glowMpb);
                    _glowMpb.SetColor(BaseColorId, c);
                    _glowMpb.SetColor(ColorId, c);
                    _glowMpb.SetColor(EmissionColorId, new Color(0.18f, 0.86f, 1.0f) * (1.2f * pulse));
                    _glowRenderer.SetPropertyBlock(_glowMpb);
                }
            }

            Vector3 boxPos = macroContainer.transform.position;
            bool ePressed = WasEKeyPressed();

            if (!sealedOrder)
            {
                if (openPcDropZoneCenter != null)
                {
                    float dist = Vector3.Distance(boxPos, openPcDropZoneCenter.position);
                    if (dist <= macroDockAcceptRadius || (macroContainer.BeingHeld && ePressed && dist <= 0.55f))
                    {
                        DeliverContainer(dockPhysicallyInOpenPc: true);
                    }
                }
            }
            else
            {
                if (teleportUrn != null && teleportUrn.gameObject.activeInHierarchy)
                {
                    float urnDist = Vector3.Distance(boxPos, teleportUrn.MouthPosition);
                    if (urnDist <= 0.16f || (macroContainer.BeingHeld && ePressed && urnDist <= 0.65f))
                    {
                        teleportUrn.PlayExternalPortalBurst();
                        DeliverContainer(dockPhysicallyInOpenPc: false);
                        return;
                    }
                }

                if (openPcDropZoneCenter != null)
                {
                    Vector3 local = openPcDropZoneCenter.InverseTransformPoint(boxPos);
                    bool nearLid = Mathf.Abs(local.x) <= openPcDropHalfExtents.x &&
                                   Mathf.Abs(local.y) <= openPcDropHalfExtents.y &&
                                   Mathf.Abs(local.z) <= openPcDropHalfExtents.z;
                    if (nearLid && Time.unscaledTime - _lastWarningTime > 2.0f)
                    {
                        _lastWarningTime = Time.unscaledTime;
                        if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
                        VRHaptics.PulseBoth(0.35f, 0.25f, 0.08f);
                        PCRepairGameManager.Instance?.NotifyRepairProgress(
                            "Крышка опломбирована — брось капсулу ЗИП в шлюз-телепорт!", true);
                    }
                }
            }
        }

        public void Configure(
            Grabbable macroBox,
            Transform dropZone,
            GameObject dropGlow,
            VRTeleportUrn urn,
            ParticleSystem dropVfx,
            VRSupplyContainerController giantBox)
        {
            macroContainer = macroBox;
            openPcDropZoneCenter = dropZone;
            openPcDropGlow = dropGlow;
            teleportUrn = urn;
            macroDropParticles = dropVfx;
            giantContainer = giantBox;
            CacheMacroDeskPose();

            if (openPcDropGlow != null)
            {
                _glowRenderer = openPcDropGlow.GetComponentInChildren<Renderer>(true);
                openPcDropGlow.SetActive(false);
            }
        }

        public void SyncSealedOrderState(bool sealedOrder)
        {
            if (giantContainer != null)
            {
                giantContainer.SyncSealedCargoState(sealedOrder);
            }
        }

        public bool ForceDeliverForTest()
        {
            bool sealedOrder = PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.IsSealedOrder;
            DeliverContainer(dockPhysicallyInOpenPc: !sealedOrder);
            return IsDelivered;
        }

        public bool ForceUndockOpenPcForTest()
        {
            if (!IsDelivered || !_dockedInOpenPc) return false;
            CacheMacroDeskPose();
            if (macroContainer != null)
            {
                macroContainer.transform.SetPositionAndRotation(_macroDeskPos, _macroDeskRot);
            }
            UndockFromOpenPc();
            return !IsDelivered && (giantContainer == null || !giantContainer.gameObject.activeInHierarchy);
        }

        public void OnCapsuleReturnedFromSealedPc()
        {
            IsDelivered = false;
            _dockedInOpenPc = false;
            _redockBlockedUntil = Time.unscaledTime + 1.0f;
            CacheMacroDeskPose();

            if (macroContainer != null)
            {
                macroContainer.transform.SetParent(null, true);
                macroContainer.UpdateOriginalParent(null);
                macroContainer.transform.SetPositionAndRotation(_macroDeskPos, _macroDeskRot);
                var rb = macroContainer.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.constraints = RigidbodyConstraints.None;
                    rb.isKinematic = false;
                    rb.useGravity = true;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                macroContainer.ForceDisableKinematicOnDrop = true;
                macroContainer.CanBeSnappedToSnapZone = false;
                macroContainer.enabled = true;
                macroContainer.gameObject.SetActive(true);
            }

            if (macroDropParticles != null) macroDropParticles.Play();
            VRHaptics.PulseBoth(0.65f, 0.55f, 0.14f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Капсула ЗИП вернулась на верстак в мастерской ✓");
        }

        private void UndockFromOpenPc()
        {
            IsDelivered = false;
            _dockedInOpenPc = false;
            _redockBlockedUntil = Time.unscaledTime + 1.0f;
            giantContainer?.OnReturnedToWorkshop(disposeClosedInterior: true);

            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.55f, 0.45f, 0.10f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Капсула ЗИП извлечена из ПК ✓");
        }

        private void DeliverContainer(bool dockPhysicallyInOpenPc)
        {
            if (IsDelivered) return;
            IsDelivered = true;
            HasBeenDelivered = true;
            CacheMacroDeskPose();

            if (macroContainer != null)
            {
                if (macroContainer.BeingHeld) macroContainer.DropItem(false, true);
                macroContainer.CanBeSnappedToSnapZone = false;

                if (dockPhysicallyInOpenPc && openPcDropZoneCenter != null)
                {
                    // Dock 1:1 capsule physically inside the open PC case; keep grabbable so Big Human can pull it back out!
                    _dockedInOpenPc = true;
                    macroContainer.transform.SetParent(null, true);
                    macroContainer.UpdateOriginalParent(null);
                    macroContainer.transform.SetPositionAndRotation(openPcDropZoneCenter.position, openPcDropZoneCenter.rotation);
                    macroContainer.ForceDisableKinematicOnDrop = true;
                    var rb = macroContainer.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        if (!rb.isKinematic)
                        {
                            rb.linearVelocity = Vector3.zero;
                            rb.angularVelocity = Vector3.zero;
                        }
                        rb.constraints = RigidbodyConstraints.None;
                        rb.isKinematic = true;
                        rb.useGravity = true;
                    }
                    macroContainer.enabled = true;
                    macroContainer.gameObject.SetActive(true);
                }
                else
                {
                    _dockedInOpenPc = false;
                    macroContainer.gameObject.SetActive(false);
                }
            }

            if (openPcDropGlow != null) openPcDropGlow.SetActive(false);
            if (macroDropParticles != null) macroDropParticles.Play();

            if (giantContainer != null)
            {
                giantContainer.OnDeliveredToPc();
            }

            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.75f, 0.65f, 0.16f);
            PCRepairGameManager.Instance?.NotifyRepairProgress("Капсула ЗИП установлена в ПК! ✓");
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
