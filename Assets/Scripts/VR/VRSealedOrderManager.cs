using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Controls the randomized/toggleable "Sealed Warranty PC" order modifier:
    /// sealed warranty lids (1:1 & giant), darkened interior lighting, flashlight,
    /// RAM beacon flag + teleport urn + heavy RAM winch, and blocking direct 1:1 RAM insertion.
    /// </summary>
    public class VRSealedOrderManager : MonoBehaviour
    {
        [Header("Order Mode Settings")]
        [SerializeField] private bool randomizeOnStart = true;
        [SerializeField, Range(0f, 1f)] private float sealedChance = 0.5f;
        [SerializeField] private bool defaultSealedIfNotRandom = true;
        [SerializeField] private bool isSealedOrder = true;

        [Header("Sealed Mode Objects")]
        [SerializeField] private GameObject macroWarrantyLid;
        [SerializeField] private GameObject giantWarrantyLid;
        [SerializeField] private VRTeleportUrn macroTeleportUrn;
        [SerializeField] private VRTeleportBeaconFlag beaconFlag;
        [SerializeField] private VRRamWinch ramWinch;
        [SerializeField] private VRFlashlightTool flashlight;

        [Header("Linked RAM Tasks")]
        [SerializeField] private VRMacroRamSlot macroRamSlot;
        [SerializeField] private VRSnapRepairTask smallRamTask;

        [Header("Workshop Toggle UI")]
        [SerializeField] private BNG.Button toggleOrderButton;
        [SerializeField] private Text toggleOrderLabel;

        [Header("Interior & Scene Lighting")]
        [SerializeField] private Light[] interiorLights;
        [SerializeField] private Light[] directionalLights;
        [SerializeField] private float darkAmbientIntensity = 0.12f;

        private float[] _origInteriorIntensities;
        private bool[] _origInteriorEnabled;
        private float[] _origDirectionalIntensities;
        private bool[] _origDirectionalEnabled;
        private UnityEngine.Rendering.AmbientMode _origAmbientMode = UnityEngine.Rendering.AmbientMode.Skybox;
        private Color _origAmbientLight = Color.gray;
        private float _origAmbientIntensity = 1f;
        private float _origReflectionIntensity = 1f;
        private bool _lightsCached;
        private bool _buttonBound;

        public bool IsSealedOrder => isSealedOrder;
        public VRTeleportUrn MacroTeleportUrn => macroTeleportUrn;
        public VRTeleportBeaconFlag BeaconFlag => beaconFlag;
        public VRRamWinch RamWinch => ramWinch;
        public VRFlashlightTool Flashlight => flashlight;

        private void Awake()
        {
            CacheLightingDefaults();
        }

        private void OnEnable()
        {
            BindToggleButton();
        }

        private void Start()
        {
            CacheLightingDefaults();
            BindToggleButton();

            bool initial;
            if (VRGameSession.HasInstance && VRGameSession.Instance.HasExplicitOrderSelection)
            {
                switch (VRGameSession.Instance.SelectedPreset)
                {
                    case OrderPreset.StandardOpen:
                        initial = false;
                        break;
                    case OrderPreset.SealedWarranty:
                        initial = true;
                        break;
                    default:
                        initial = Random.value < sealedChance;
                        break;
                }
            }
            else
            {
                initial = randomizeOnStart
                    ? (Random.value < sealedChance)
                    : defaultSealedIfNotRandom;
            }

            ApplySealedOrderInternal(initial, announce: false);
        }

        private void OnDisable()
        {
            UnbindToggleButton();
        }

        private void Update()
        {
            if (WasToggleKeyPressed())
            {
                var mgr = PCRepairGameManager.Instance;
                bool canToggleShortcut = mgr == null
                    || mgr.CurrentScaleMode == PlayerScaleMode.BigHuman
                    || (!IsRamLockedInside() && !mgr.IsSystemRunning && (mgr.SupplyDropManager == null || !mgr.SupplyDropManager.HasBeenDelivered));
                if (canToggleShortcut)
                {
                    ToggleSealedOrder();
                }
            }
        }

        public void Configure(
            GameObject macroLid,
            GameObject giantLid,
            VRTeleportUrn urn,
            VRTeleportBeaconFlag flag,
            VRRamWinch winch,
            VRFlashlightTool lamp,
            VRMacroRamSlot macroSlot,
            VRSnapRepairTask smallRam,
            BNG.Button toggleBtn,
            Text toggleLabel,
            Light[] interior,
            Light[] directional)
        {
            UnbindToggleButton();
            macroWarrantyLid = macroLid;
            giantWarrantyLid = giantLid;
            macroTeleportUrn = urn;
            beaconFlag = flag;
            ramWinch = winch;
            flashlight = lamp;
            macroRamSlot = macroSlot;
            smallRamTask = smallRam;
            toggleOrderButton = toggleBtn;
            toggleOrderLabel = toggleLabel;
            interiorLights = interior;
            directionalLights = directional;

            _lightsCached = false;
            CacheLightingDefaults();
            BindToggleButton();
        }

        public void ToggleSealedOrder()
        {
            SetSealedOrder(!isSealedOrder);
        }

        public void SetSealedOrder(bool sealedOrder)
        {
            if (sealedOrder == isSealedOrder) return;

            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && mgr.SupplyDropManager != null && mgr.SupplyDropManager.HasBeenDelivered)
            {
                mgr.NotifyRepairProgress(
                    "Капсула ЗИП уже доставлена — режим заказа зафиксирован!", true);
                if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayErrorBuzz();
                return;
            }

            if (IsRamLockedInside())
            {
                PCRepairGameManager.Instance?.NotifyRepairProgress(
                    "ОЗУ уже установлена — режим заказа зафиксирован!", true);
                if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
                return;
            }

            ApplySealedOrderInternal(sealedOrder, announce: true);
        }

        public void ApplyLightingForScale(PlayerScaleMode mode)
        {
            CacheLightingDefaults();
            bool darkInterior = isSealedOrder && mode == PlayerScaleMode.SmallFixik;

            if (interiorLights != null)
            {
                for (int i = 0; i < interiorLights.Length; i++)
                {
                    if (interiorLights[i] == null) continue;
                    interiorLights[i].enabled = darkInterior ? false : _origInteriorEnabled[i];
                    interiorLights[i].intensity = darkInterior ? 0f : _origInteriorIntensities[i];
                }
            }

            if (directionalLights != null)
            {
                for (int i = 0; i < directionalLights.Length; i++)
                {
                    if (directionalLights[i] == null) continue;
                    directionalLights[i].enabled = darkInterior ? false : _origDirectionalEnabled[i];
                    directionalLights[i].intensity = darkInterior ? 0f : _origDirectionalIntensities[i];
                }
            }

            if (darkInterior)
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.055f, 0.065f, 0.085f);
                RenderSettings.ambientIntensity = darkAmbientIntensity;
                RenderSettings.reflectionIntensity = 0.06f;
            }
            else
            {
                RenderSettings.ambientMode = _origAmbientMode;
                RenderSettings.ambientLight = _origAmbientLight;
                RenderSettings.ambientIntensity = _origAmbientIntensity;
                RenderSettings.reflectionIntensity = _origReflectionIntensity;
            }

            if (flashlight != null)
            {
                flashlight.NotifyScaleModeChanged(mode, isSealedOrder);
            }
        }

        public string GetRamStatusLine()
        {
            bool seated = (smallRamTask != null && smallRamTask.IsCompleted) ||
                          (PCRepairGameManager.Instance != null && PCRepairGameManager.Instance.IsRamSeated);
            return seated
                ? "<color=#4cd137>[✓] 4. Установить ОЗУ</color>"
                : "[ ] 4. Установить ОЗУ";
        }

        private bool IsRamLockedInside()
        {
            bool teleported = macroTeleportUrn != null && macroTeleportUrn.IsRamTeleported;
            bool seated = smallRamTask != null && smallRamTask.IsCompleted;
            return teleported || seated;
        }

        private void ApplySealedOrderInternal(bool sealedOrder, bool announce)
        {
            isSealedOrder = sealedOrder;

            if (macroWarrantyLid != null) macroWarrantyLid.SetActive(sealedOrder);
            if (giantWarrantyLid != null) giantWarrantyLid.SetActive(sealedOrder);
            if (macroTeleportUrn != null) macroTeleportUrn.gameObject.SetActive(sealedOrder);
            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && mgr.SupplyDropManager != null)
            {
                mgr.SupplyDropManager.SyncSealedOrderState(sealedOrder);
            }
            else
            {
                if (beaconFlag != null)
                {
                    if (!sealedOrder) SafeDeactivateGrabbable(beaconFlag.GetComponent<Grabbable>());
                    else beaconFlag.gameObject.SetActive(true);
                }
                if (ramWinch != null) ramWinch.gameObject.SetActive(sealedOrder);
            }

            if (macroRamSlot != null)
            {
                macroRamSlot.SetSealedBlocked(sealedOrder);
            }

            if (smallRamTask != null)
            {
                smallRamTask.SetExternalWinchMode(sealedOrder);
                if (sealedOrder && !IsRamLockedInside() && smallRamTask.TargetPart != null)
                {
                    SafeDeactivateGrabbable(smallRamTask.TargetPart);
                }
            }

            if (sealedOrder && !IsRamLockedInside() && macroRamSlot != null && macroRamSlot.MacroRamStick != null)
            {
                macroRamSlot.MacroRamStick.gameObject.SetActive(true);
            }

            PlayerScaleMode mode = mgr != null ? mgr.CurrentScaleMode : PlayerScaleMode.BigHuman;
            ApplyLightingForScale(mode);
            RefreshButtonLabel();

            if (announce && mgr != null)
            {
                ProceduralAudio.Instance.PlayClick();
                VRHaptics.PulseBoth(0.3f, 0.25f, 0.05f);
                mgr.NotifyRepairProgress(sealedOrder
                    ? "Заказ: ПК на гарантии (пломбы, внутри темно!)"
                    : "Заказ: обычный ПК (крышка открыта)");
            }
            else
            {
                mgr?.NotifyRepairProgress();
            }
        }

        private static void SafeDeactivateGrabbable(Grabbable g)
        {
            if (g == null) return;
            if (g.BeingHeld)
            {
                g.DropItem(false, true);
            }
            SnapZone[] zones = FindObjectsByType<SnapZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && zones[i].HeldItem == g)
                {
                    zones[i].ReleaseAll();
                }
            }
            g.gameObject.SetActive(false);
        }

        private void RefreshButtonLabel()
        {
            if (toggleOrderLabel == null) return;
            toggleOrderLabel.text = isSealedOrder ? "С пломбами" : "Без пломб";
        }

        private void CacheLightingDefaults()
        {
            if (_lightsCached) return;

            _origAmbientMode = RenderSettings.ambientMode;
            _origAmbientLight = RenderSettings.ambientLight;
            _origAmbientIntensity = RenderSettings.ambientIntensity;
            _origReflectionIntensity = RenderSettings.reflectionIntensity;

            if (interiorLights != null)
            {
                _origInteriorIntensities = new float[interiorLights.Length];
                _origInteriorEnabled = new bool[interiorLights.Length];
                for (int i = 0; i < interiorLights.Length; i++)
                {
                    _origInteriorIntensities[i] = interiorLights[i] != null ? interiorLights[i].intensity : 0f;
                    _origInteriorEnabled[i] = interiorLights[i] != null && interiorLights[i].enabled;
                }
            }
            else
            {
                _origInteriorIntensities = new float[0];
                _origInteriorEnabled = new bool[0];
            }

            if (directionalLights != null)
            {
                _origDirectionalIntensities = new float[directionalLights.Length];
                _origDirectionalEnabled = new bool[directionalLights.Length];
                for (int i = 0; i < directionalLights.Length; i++)
                {
                    _origDirectionalIntensities[i] = directionalLights[i] != null ? directionalLights[i].intensity : 0f;
                    _origDirectionalEnabled[i] = directionalLights[i] != null && directionalLights[i].enabled;
                }
            }
            else
            {
                _origDirectionalIntensities = new float[0];
                _origDirectionalEnabled = new bool[0];
            }

            _lightsCached = true;
        }

        private void BindToggleButton()
        {
            if (_buttonBound || toggleOrderButton == null) return;
            toggleOrderButton.onButtonDown.AddListener(ToggleSealedOrder);
            _buttonBound = true;
        }

        private void UnbindToggleButton()
        {
            if (!_buttonBound || toggleOrderButton == null) return;
            toggleOrderButton.onButtonDown.RemoveListener(ToggleSealedOrder);
            _buttonBound = false;
        }

        private static bool WasToggleKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.oKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.O))
            {
                return true;
            }
#endif
            return false;
        }
    }
}
