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
                string modeTag = _mgr.CurrentScaleMode == PlayerScaleMode.BigHuman ? "[1:1]" : "[ПК]";
                headerText.text = _mgr.IsSystemRunning
                    ? $"СИСТЕМА В НОРМЕ {modeTag}"
                    : $"ДИАГНОСТИКА ПК {modeTag}";
            }

            if (checklistText != null)
            {
                string step1 = _mgr.IsPowerCut
                    ? "<color=#4cd137>[✓] 1. Питание БП: ВЫКЛ</color>"
                    : (_mgr.AllRepairsComplete
                        ? "<color=#4cd137>[✓] 1. Питание БП: ВКЛ</color>"
                        : "[ ] 1. Питание БП: ВКЛ");

                string step2 = _mgr.IsCobwebCleared
                    ? "<color=#4cd137>[✓] 2. Проход под GPU: чист</color>"
                    : "[ ] 2. Паутина под GPU";

                string step3 = _mgr.IsRamLatchCleaned
                    ? "<color=#4cd137>[✓] 3. Защёлка ОЗУ: чиста</color>"
                    : "[ ] 3. Пыль под защёлкой ОЗУ";

                string step4 = BuildCapacitorLine().Replace("2. Конденсатор", "4. Конденсатор");

                string step5 = _mgr.IsGpuPowerPlugged
                    ? "<color=#4cd137>[✓] 5. Питание GPU (8-pin)</color>"
                    : "[ ] 5. Питание GPU (8-pin)";

                bool upperDone = _mgr.IsUpperHeatsinkCleaned && _mgr.IsUpperAuxPlugged;
                string step6 = upperDone
                    ? "<color=#4cd137>[✓] 6. 2-й этаж (Г-плата)</color>"
                    : "[ ] 6. 2-й этаж: пыль и 4-pin";

                string step7 = _mgr.IsRamSeated
                    ? "<color=#4cd137>[✓] 7. ОЗУ (1:1 / A2)</color>"
                    : "[ ] 7. ОЗУ (1:1 / слот A2)";

                string step8 = _mgr.IsSystemRunning
                    ? "<color=#4cd137>[✓] 8. Тест-пуск: норма</color>"
                    : "[ ] 8. Тест-пуск";

                checklistText.text = $"{step1}\n{step2}\n{step3}\n{step4}\n{step5}\n{step6}\n{step7}\n{step8}";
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
                    return $"[ ] 4. Конденсатор: убрать пыль ({tot - rem}/{tot})";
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
