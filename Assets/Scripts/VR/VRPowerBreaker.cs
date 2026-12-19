using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical VR power breaker switch on the PSU inside the PC case.
    /// Lever Up = Power ON (live), Lever Down = Power OFF (safe to repair).
    /// </summary>
    public class VRPowerBreaker : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Lever lever;
        [SerializeField] private Renderer indicatorLamp;
        [SerializeField] private Text stateLabel;
        [SerializeField] private float onAngle = 45f;
        [SerializeField] private float offAngle = -45f;

        [Header("Guide Beacon")]
        [SerializeField] private GameObject beaconObject;
        [SerializeField] private Renderer beaconRenderer;
        [SerializeField] private Light beaconLight;

        private bool _isPowerCut = false;

        public bool IsPowerCut => _isPowerCut;

        private void Awake()
        {
            if (lever == null)
            {
                lever = GetComponentInChildren<Lever>();
            }
        }

        private void OnEnable()
        {
            if (lever != null)
            {
                lever.onLeverDown.AddListener(HandleLeverDown);
                lever.onLeverUp.AddListener(HandleLeverUp);
            }
        }

        private void OnDisable()
        {
            if (lever != null)
            {
                lever.onLeverDown.RemoveListener(HandleLeverDown);
                lever.onLeverUp.RemoveListener(HandleLeverUp);
            }
        }

        private void Start()
        {
            if (PCRepairGameManager.Instance != null)
            {
                PCRepairGameManager.Instance.OnStateChanged += SyncFromManager;
                _isPowerCut = PCRepairGameManager.Instance.IsPowerCut;
            }

            if (lever != null)
            {
                // Apply initial ON/OFF angle after PhysX HingeJoint anchors its 0-deg frame
                lever.SetLeverAngle(_isPowerCut ? offAngle : onAngle);
            }
            ApplyVisuals();
        }

        private void OnDestroy()
        {
            if (PCRepairGameManager.Instance != null)
            {
                PCRepairGameManager.Instance.OnStateChanged -= SyncFromManager;
            }
        }

        private void SyncFromManager()
        {
            var mgr = PCRepairGameManager.Instance;
            if (mgr == null || mgr.IsPowerCut == _isPowerCut) return;

            _isPowerCut = mgr.IsPowerCut;
            if (lever != null)
            {
                lever.SetLeverAngle(_isPowerCut ? offAngle : onAngle);
            }
            ApplyVisuals();
        }

        private void Update()
        {
            UpdateGuideBeacon();
        }

        public void Configure(Lever targetLever, Renderer lamp, Text label)
        {
            lever = targetLever;
            indicatorLamp = lamp;
            stateLabel = label;
        }

        public void ConfigureBeacon(GameObject beaconGo, Renderer beaconRend, Light beaconLgt)
        {
            beaconObject = beaconGo;
            beaconRenderer = beaconRend;
            beaconLight = beaconLgt;
        }

        private void UpdateGuideBeacon()
        {
            if (beaconObject == null) return;

            var mgr = PCRepairGameManager.Instance;
            bool showBeacon = !_isPowerCut && (mgr == null || (!mgr.CriticalRepairsComplete && !mgr.IsSystemRunning));
            if (beaconObject.activeSelf != showBeacon)
            {
                beaconObject.SetActive(showBeacon);
            }

            if (!showBeacon) return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4.0f);
            if (beaconRenderer != null && beaconRenderer.material != null)
            {
                Color c = new Color(1.0f, 0.58f, 0.12f);
                beaconRenderer.material.EnableKeyword("_EMISSION");
                beaconRenderer.material.SetColor("_EmissionColor", c * Mathf.Lerp(0.8f, 2.8f, pulse));
            }

            if (beaconLight != null)
            {
                beaconLight.intensity = Mathf.Lerp(2.0f, 7.0f, pulse);
            }
        }

        /// <summary>
        /// Programmatic or physical toggle helper. cutPower=true moves lever down (OFF / Safe).
        /// </summary>
        public void SetBreaker(bool cutPower)
        {
            _isPowerCut = cutPower;
            if (lever != null)
            {
                lever.SetLeverAngle(cutPower ? offAngle : onAngle);
            }

            if (PCRepairGameManager.Instance != null)
            {
                PCRepairGameManager.Instance.SetPowerCut(cutPower);
            }

            ProceduralAudio.Instance.PlayClick();
            ApplyVisuals();
        }

        private void HandleLeverDown()
        {
            if (_isPowerCut) return;
            _isPowerCut = true;
            if (PCRepairGameManager.Instance != null)
            {
                PCRepairGameManager.Instance.SetPowerCut(true);
            }
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.5f, 0.45f, 0.1f);
            ApplyVisuals();
        }

        private void HandleLeverUp()
        {
            if (!_isPowerCut) return;
            _isPowerCut = false;
            if (PCRepairGameManager.Instance != null)
            {
                PCRepairGameManager.Instance.SetPowerCut(false);
            }
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.5f, 0.45f, 0.1f);
            ApplyVisuals();
        }

        private void ApplyVisuals()
        {
            if (indicatorLamp != null && indicatorLamp.material != null)
            {
                Color c = _isPowerCut ? new Color(0.2f, 0.9f, 0.35f) : new Color(1.0f, 0.2f, 0.15f);
                indicatorLamp.material.color = c;
                indicatorLamp.material.EnableKeyword("_EMISSION");
                indicatorLamp.material.SetColor("_EmissionColor", c * 1.5f);
            }

            if (stateLabel != null)
            {
                stateLabel.text = _isPowerCut ? "ВЫКЛ" : "ВКЛ";
                stateLabel.color = _isPowerCut ? new Color(0.3f, 1f, 0.45f) : new Color(1f, 0.35f, 0.25f);
            }
        }
    }
}
