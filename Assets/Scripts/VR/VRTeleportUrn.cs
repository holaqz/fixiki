using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Workshop desk teleport urn for sending the 1:1 RAM stick into the sealed PC
    /// to the exact coordinates marked by VRTeleportBeaconFlag.
    /// </summary>
    public class VRTeleportUrn : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Grabbable macroRamStick;
        [SerializeField] private Grabbable giantRamStick;
        [SerializeField] private VRTeleportBeaconFlag beaconFlag;
        [SerializeField] private VRRamWinch ramWinch;
        [SerializeField] private Transform urnMouthPoint;
        [SerializeField] private Renderer portalRingRenderer;
        [SerializeField] private Text statusLabel;
        [SerializeField] private ParticleSystem portalParticles;

        [Header("Detection")]
        [SerializeField] private float acceptRadius = 0.068f;

        private float _lastWarningTime = -10f;

        public bool IsRamTeleported { get; private set; }
        public Vector3 MouthPosition => urnMouthPoint != null ? urnMouthPoint.position : transform.position + Vector3.up * 0.08f;

        public void PlayExternalPortalBurst()
        {
            if (portalParticles != null)
            {
                portalParticles.Play();
            }
            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.PlayClick();
            }
            VRHaptics.PulseBoth(0.65f, 0.55f, 0.14f);
        }

        private void Start()
        {
            RefreshVisuals();
        }

        private void Update()
        {
            if (IsRamTeleported || macroRamStick == null || !macroRamStick.gameObject.activeInHierarchy)
            {
                return;
            }

            Vector3 mouthPos = urnMouthPoint != null ? urnMouthPoint.position : transform.position + Vector3.up * 0.08f;
            float dist = Vector3.Distance(macroRamStick.transform.position, mouthPos);
            if (dist <= acceptRadius)
            {
                TryAcceptMacroRam();
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (IsRamTeleported || macroRamStick == null || other == null) return;
            if (other.transform == macroRamStick.transform || other.transform.IsChildOf(macroRamStick.transform))
            {
                TryAcceptMacroRam();
            }
        }

        public void Configure(
            Grabbable macroRam,
            Grabbable giantRam,
            VRTeleportBeaconFlag flag,
            VRRamWinch winch,
            Transform mouth,
            Renderer ringRend,
            Text label,
            ParticleSystem burstVfx)
        {
            macroRamStick = macroRam;
            giantRamStick = giantRam;
            beaconFlag = flag;
            ramWinch = winch;
            urnMouthPoint = mouth;
            portalRingRenderer = ringRend;
            statusLabel = label;
            portalParticles = burstVfx;
            RefreshVisuals();
        }

        public bool ForceTeleportForTest()
        {
            return TryAcceptMacroRam();
        }

        private bool TryAcceptMacroRam()
        {
            if (IsRamTeleported) return true;

            if (beaconFlag == null || !beaconFlag.IsPlanted)
            {
                if (Time.unscaledTime - _lastWarningTime > 1.5f)
                {
                    _lastWarningTime = Time.unscaledTime;
                    ProceduralAudio.Instance.PlayClick();
                    VRHaptics.PulseBoth(0.35f, 0.25f, 0.08f);
                    PCRepairGameManager.Instance?.NotifyRepairProgress(
                        "Сначала поставь флаг-маяк внутри ПК (в свободном месте у ОЗУ)!", true);

                    if (macroRamStick != null && !macroRamStick.BeingHeld)
                    {
                        var rb = macroRamStick.GetComponent<Rigidbody>();
                        if (rb != null && !rb.isKinematic)
                        {
                            rb.AddForce(Vector3.up * 1.4f, ForceMode.VelocityChange);
                        }
                    }
                }
                return false;
            }

            IsRamTeleported = true;
            beaconFlag.LockAfterTeleport();

            if (macroRamStick != null)
            {
                if (macroRamStick.BeingHeld)
                {
                    macroRamStick.DropItem(false, true);
                }
                macroRamStick.CanBeSnappedToSnapZone = false;
                macroRamStick.gameObject.SetActive(false);
            }

            if (giantRamStick != null)
            {
                giantRamStick.enabled = false;
                var rb = giantRamStick.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.useGravity = false;
                }

                Vector3 dropPos = new Vector3(beaconFlag.PlantedPos.x, 1.65f, beaconFlag.PlantedPos.z);
                giantRamStick.transform.position = dropPos;
                giantRamStick.transform.rotation = Quaternion.identity;
                giantRamStick.gameObject.SetActive(true);

                if (ramWinch != null)
                {
                    ramWinch.ActivateForRam(giantRamStick.transform);
                }
            }

            if (portalParticles != null)
            {
                portalParticles.Play();
            }

            RefreshVisuals();
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.75f, 0.65f, 0.16f);
            PCRepairGameManager.Instance?.NotifyRepairProgress(
                "ОЗУ телепортирована в ПК! Зайди внутрь и затяни лебёдкой.");
            return true;
        }

        private void RefreshVisuals()
        {
            if (statusLabel != null)
            {
                Canvas parentCanvas = statusLabel.GetComponentInParent<Canvas>();
                if (parentCanvas != null)
                {
                    parentCanvas.gameObject.SetActive(false);
                }
                else
                {
                    statusLabel.gameObject.SetActive(false);
                }
            }

            if (portalRingRenderer != null)
            {
                Material mat = Application.isPlaying ? portalRingRenderer.material : portalRingRenderer.sharedMaterial;
                if (mat != null)
                {
                    Color c = IsRamTeleported
                        ? new Color(0.15f, 0.95f, 0.45f)
                        : new Color(0.18f, 0.85f, 1.0f);
                    mat.color = c;
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * 2.0f);
                }
            }
        }
    }
}
