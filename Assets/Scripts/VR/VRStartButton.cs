using BNG;
using UnityEngine;
using UnityEngine.UI;
using Button = BNG.Button;

namespace MicroRepair.VR
{
    /// <summary>
    /// Physical VR start/test button inside the PC case.
    /// Triggers final system verification and fan spin-up ("Тыдыщ!").
    /// </summary>
    public class VRStartButton : MonoBehaviour
    {
        [SerializeField] private Button physicalButton;
        [SerializeField] private Renderer capRenderer;
        [SerializeField] private Text buttonLabel;

        private PCRepairGameManager _mgr;

        private void Awake()
        {
            if (physicalButton == null)
            {
                physicalButton = GetComponentInChildren<Button>();
            }
        }

        private void OnEnable()
        {
            if (physicalButton != null)
            {
                physicalButton.onButtonDown.AddListener(PressStartButton);
            }
        }

        private void OnDisable()
        {
            if (physicalButton != null)
            {
                physicalButton.onButtonDown.RemoveListener(PressStartButton);
            }
        }

        private void Start()
        {
            _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged += RefreshVisuals;
            }
            RefreshVisuals();
        }

        private void OnDestroy()
        {
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= RefreshVisuals;
            }
        }

        public void Configure(Button btn, Renderer cap, Text label)
        {
            physicalButton = btn;
            capRenderer = cap;
            buttonLabel = label;
        }

        public void PressStartButton()
        {
            if (PCRepairGameManager.Instance == null)
            {
                return;
            }

            PCRepairGameManager.Instance.TryTriggerStartTest(out _);
            RefreshVisuals();
        }

        private void RefreshVisuals()
        {
            if (capRenderer == null || capRenderer.material == null)
            {
                return;
            }

            var mgr = PCRepairGameManager.Instance;
            bool running = mgr != null && mgr.IsSystemRunning;
            bool ready = mgr != null && mgr.CriticalRepairsComplete && mgr.IsCaseCleanedOut && !mgr.IsPowerCut;

            Color c = running
                ? new Color(0.15f, 1.0f, 0.35f)
                : (ready ? new Color(0.2f, 0.8f, 1.0f) : new Color(0.95f, 0.65f, 0.1f));

            capRenderer.material.color = c;
            capRenderer.material.EnableKeyword("_EMISSION");
            capRenderer.material.SetColor("_EmissionColor", c * (running ? 2.0f : 0.8f));

            if (buttonLabel != null)
            {
                buttonLabel.text = running ? "РАБОТА" : "ПУСК";
            }
        }
    }
}
