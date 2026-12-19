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
        private VRTransistorCoinManager _coinManager;
        private VRPomogator _pomogator;
        private float _nextLivePollTime;
        private CapacitorState _lastCapState;
        private int _lastCapDust = -1;
        private int _lastCapSolderPct = -1;
        private int _lastWinchPct = -1;
        private int _lastCoinsCollected = -1;
        private int _lastPomogatorUnlocked = -1;

        private void Start()
        {
            _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged += Refresh;
            }
            ResolveExtraRefs();
            Refresh();
        }

        private void Update()
        {
            if (_mgr == null || Time.unscaledTime < _nextLivePollTime) return;
            _nextLivePollTime = Time.unscaledTime + 0.15f;

            ResolveExtraRefs();
            bool dirty = false;

            var cap = _mgr.TargetCapacitor;
            if (cap != null)
            {
                int dust = cap.RemainingDustCount;
                int solderPct = Mathf.RoundToInt(cap.SolderProgress * 100f);
                if (cap.State != _lastCapState || dust != _lastCapDust || solderPct != _lastCapSolderPct)
                {
                    dirty = true;
                }
            }

            if (_mgr.SealedOrderManager != null && _mgr.SealedOrderManager.RamWinch != null)
            {
                int winchPct = Mathf.RoundToInt(_mgr.SealedOrderManager.RamWinch.Progress * 100f);
                if (winchPct != _lastWinchPct) dirty = true;
            }

            int coinsNow = _coinManager != null ? _coinManager.CollectedCount : 0;
            if (coinsNow != _lastCoinsCollected) dirty = true;

            int unlockedNow = _pomogator != null ? _pomogator.UnlockedCount : 0;
            if (unlockedNow != _lastPomogatorUnlocked) dirty = true;

            if (dirty)
            {
                Refresh();
            }
        }

        private void ResolveExtraRefs()
        {
            if (_coinManager == null) _coinManager = FindFirstObjectByType<VRTransistorCoinManager>();
            if (_pomogator == null) _pomogator = FindFirstObjectByType<VRPomogator>();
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
                string sealedTag = _mgr.IsSealedOrder ? " [ПЛОМБЫ]" : string.Empty;
                headerText.text = _mgr.IsSystemRunning
                    ? $"СИСТЕМА В НОРМЕ{sealedTag}"
                    : $"ДИАГНОСТИКА ПК{sealedTag}";
            }

            if (checklistText != null)
            {
                string step1 = _mgr.IsPowerCut
                    ? "<color=#4cd137>[✓] 1. Питание БП: ВЫКЛ</color>"
                    : (_mgr.CriticalRepairsComplete
                        ? "<color=#4cd137>[✓] 1. Питание БП: ВКЛ</color>"
                        : "[ ] 1. Питание БП: ВКЛ");

                string step2 = _mgr.IsCobwebCleared
                    ? "<color=#4cd137>[✓] 2. Проход под GPU: чист</color>"
                    : "[ ] 2. Паутина под GPU";

                string step3 = _mgr.IsRamLatchCleaned
                    ? "<color=#4cd137>[✓] 3. Защёлка ОЗУ: чиста</color>"
                    : "[ ] 3. Пыль под защёлкой ОЗУ";

                string step4 = BuildCapacitorLine();

                string step5 = _mgr.IsGpuPowerPlugged
                    ? "<color=#4cd137>[✓] 5. Питание GPU</color>"
                    : "[ ] 5. Питание GPU";

                bool upperDone = _mgr.IsUpperHeatsinkCleaned && _mgr.IsUpperAuxPlugged;
                string step6 = upperDone
                    ? "<color=#4cd137>[✓] 6. 2-й этаж (Г-плата)</color>"
                    : "[ ] 6. 2-й этаж: пыль и 4-pin";

                string step7 = _mgr.SealedOrderManager != null
                    ? _mgr.SealedOrderManager.GetRamStatusLine()
                    : (_mgr.IsRamSeated
                        ? "<color=#4cd137>[✓] 7. ОЗУ (A2)</color>"
                        : "[ ] 7. ОЗУ (слот A2)");

                string step8 = _mgr.PsuQuestManager != null
                    ? _mgr.PsuQuestManager.GetChecklistLine()
                    : "<color=#4cd137>[✓] 8. БП: норма</color>";

                string step9 = _mgr.IsSystemRunning
                    ? "<color=#4cd137>[✓] 9. Тест-пуск: норма</color>"
                    : "[ ] 9. Тест-пуск";

                ResolveExtraRefs();
                int coinsNow = _coinManager != null ? _coinManager.CollectedCount : 0;
                int coinsTotal = _coinManager != null ? _coinManager.TotalCount : 0;
                int unlockedNow = _pomogator != null ? _pomogator.UnlockedCount : 0;
                int slotTotal = _pomogator != null ? _pomogator.SlotCount : 0;

                string footer;
                if (_mgr.IsSystemRunning)
                {
                    _mgr.CalculateOrderScore(out int score, out string rank, out int sc, out int st);
                    footer = $"<color=#ffd166>Оценка: {rank} ({score}) | Транзисторы: {sc}/{st}</color>";
                }
                else
                {
                    footer = $"<color=#9ecae1>Транзисторы: {coinsNow}/{coinsTotal}  |  Помогатор: {unlockedNow}/{slotTotal}</color>";
                }

                checklistText.text = $"{step1}\n{step2}\n{step3}\n{step4}\n{step5}\n{step6}\n{step7}\n{step8}\n{step9}\n{footer}";

                var cap = _mgr.TargetCapacitor;
                if (cap != null)
                {
                    _lastCapState = cap.State;
                    _lastCapDust = cap.RemainingDustCount;
                    _lastCapSolderPct = Mathf.RoundToInt(cap.SolderProgress * 100f);
                }
                if (_mgr.SealedOrderManager != null && _mgr.SealedOrderManager.RamWinch != null)
                {
                    _lastWinchPct = Mathf.RoundToInt(_mgr.SealedOrderManager.RamWinch.Progress * 100f);
                }
                _lastCoinsCollected = coinsNow;
                _lastPomogatorUnlocked = unlockedNow;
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
                else if (!_mgr.IsPowerCut && !_mgr.CriticalRepairsComplete)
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
            if (cap == null) return "<color=#4cd137>[✓] 4. Конденсатор исправен</color>";

            switch (cap.State)
            {
                case CapacitorState.Dusty:
                    return "[ ] 4. Конденсатор: убрать пыль";
                case CapacitorState.BrokenSoldered:
                    return $"[ ] 4. Конденсатор: выпайка ({Mathf.RoundToInt(cap.SolderProgress * 100)}%)";
                case CapacitorState.BrokenLoose:
                    return "[ ] 4. Конденсатор: демонтаж";
                case CapacitorState.EmptySocket:
                    return "[ ] 4. Конденсатор: сокет пуст";
                case CapacitorState.NewPlaced:
                    return $"[ ] 4. Конденсатор: пайка ({Mathf.RoundToInt(cap.SolderProgress * 100)}%)";
                case CapacitorState.Repaired:
                    return "<color=#4cd137>[✓] 4. Конденсатор заменён</color>";
                default:
                    return "[ ] 4. Конденсатор";
            }
        }
    }
}
