using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Diegetic world-space VR diagnostic tablet mounted inside the PC case.
    /// Replaces flat OnGUI with readable 3D stereo UI using Unity's built-in Cyrillic font.
    /// </summary>
    public class VRDiagnosticBoard : MonoBehaviour
    {
        [SerializeField] private Text headerText;
        [SerializeField] private Text checklistText;
        [SerializeField] private Text statusBannerText;
        [SerializeField] private Image bannerBackground;

        private PCRepairGameManager _mgr;

        private void Start()
        {
            _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged += Refresh;
            }
            Refresh();
        }

        private void Update()
        {
            // Keep capacitor dust / solder progress updated smoothly
            if (_mgr != null && _mgr.TargetCapacitor != null && _mgr.TargetCapacitor.State != CapacitorState.Repaired)
            {
                Refresh();
            }
        }

        private void OnDestroy()
        {
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= Refresh;
            }
        }

        public void Configure(Text header, Text checklist, Text banner, Image bannerBg)
        {
            headerText = header;
            checklistText = checklist;
            statusBannerText = banner;
            bannerBackground = bannerBg;
        }

        public void Refresh()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr == null) return;

            if (headerText != null)
            {
                headerText.text = _mgr.IsSystemRunning
                    ? "СИСТЕМА В НОРМЕ"
                    : "ДИАГНОСТИКА ПК";
            }

            if (checklistText != null)
            {
                string step1 = _mgr.IsPowerCut
                    ? "<color=#4cd137>[✓] 1. Питание БП: ВЫКЛ</color>"
                    : (_mgr.AllRepairsComplete
                        ? "<color=#4cd137>[✓] 1. Питание БП: ВКЛ</color>"
                        : "[ ] 1. Питание БП: ВКЛ");

                string step2 = BuildCapacitorLine();

                string step3 = _mgr.IsGpuPowerPlugged
                    ? "<color=#4cd137>[✓] 3. Питание GPU (8-pin)</color>"
                    : "[ ] 3. Питание GPU (8-pin)";

                string step4 = _mgr.IsRamSeated
                    ? "<color=#4cd137>[✓] 4. ОЗУ (слот A2)</color>"
                    : "[ ] 4. ОЗУ (слот A2)";

                string step5 = _mgr.IsSystemRunning
                    ? "<color=#4cd137>[✓] 5. Тест-пуск: норма</color>"
                    : "[ ] 5. Тест-пуск";

                checklistText.text = $"{step1}\n{step2}\n{step3}\n{step4}\n{step5}";
            }

            if (statusBannerText != null)
            {
                statusBannerText.text = _mgr.LastFeedbackMessage;
            }

            if (bannerBackground != null)
            {
                if (_mgr.IsSystemRunning)
                {
                    bannerBackground.color = new Color(0.10f, 0.48f, 0.20f, 0.95f);
                }
                else if (!_mgr.IsPowerCut && !_mgr.AllRepairsComplete)
                {
                    bannerBackground.color = new Color(0.55f, 0.14f, 0.12f, 0.95f);
                }
                else
                {
                    bannerBackground.color = new Color(0.10f, 0.25f, 0.40f, 0.95f);
                }
            }
        }

        private string BuildCapacitorLine()
        {
            var cap = _mgr.TargetCapacitor;
            if (cap == null) return "<color=#4cd137>[✓] 2. Конденсатор исправен</color>";

            switch (cap.State)
            {
                case CapacitorState.Dusty:
                    int rem = cap.RemainingDustCount;
                    int tot = cap.TotalDustCount;
                    return $"[ ] 2. Конденсатор: пыль ({tot - rem}/{tot})";
                case CapacitorState.BrokenSoldered:
                    return $"[ ] 2. Конденсатор: выпайка ({Mathf.RoundToInt(cap.SolderProgress * 100)}%)";
                case CapacitorState.BrokenLoose:
                    return "[ ] 2. Конденсатор: демонтаж";
                case CapacitorState.EmptySocket:
                    return "[ ] 2. Конденсатор: сокет пуст";
                case CapacitorState.NewPlaced:
                    return $"[ ] 2. Конденсатор: пайка ({Mathf.RoundToInt(cap.SolderProgress * 100)}%)";
                case CapacitorState.Repaired:
                    return "<color=#4cd137>[✓] 2. Конденсатор заменён</color>";
                default:
                    return "[ ] 2. Конденсатор";
            }
        }
    }
}
