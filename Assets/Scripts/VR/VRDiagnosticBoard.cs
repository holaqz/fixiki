using System.Collections.Generic;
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
        private float _nextRefRetryTime;
        private CapacitorState _lastCapState;
        private int _lastCapDust = -1;
        private int _lastCapSolderPct = -1;
        private int _lastWinchPct = -1;
        private int _lastCoinsCollected = -1;
        private int _lastCableBands = -1;
        private int _lastCleanupRemaining = -1;
        private bool _lastCriticalDone;
        private bool _lastSupplyDelivered;
        private bool _lastPsuCircuitSolved;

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

            int cableBandsNow = _mgr.FrayedCableTask != null ? _mgr.FrayedCableTask.WrappedBands : -1;
            if (cableBandsNow != _lastCableBands) dirty = true;

            int cleanupNow = _mgr.CleanupManager != null ? _mgr.CleanupManager.RemainingCount : -1;
            if (cleanupNow != _lastCleanupRemaining) dirty = true;

            if (_mgr.CriticalRepairsComplete != _lastCriticalDone) dirty = true;
            if (_mgr.IsSupplyDelivered != _lastSupplyDelivered) dirty = true;
            if (_mgr.IsPsuCircuitStabilized != _lastPsuCircuitSolved) dirty = true;

            if (dirty)
            {
                Refresh();
            }
        }

        private void ResolveExtraRefs()
        {
            if (_coinManager != null && _pomogator != null) return;
            if (Time.unscaledTime < _nextRefRetryTime) return;
            _nextRefRetryTime = Time.unscaledTime + 2.0f;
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
                string stepSupply = _mgr.SupplyDropManager != null
                    ? (_mgr.IsSupplyDelivered
                        ? "<color=#4cd137>[✓] 1. Доставить контейнер ЗИП в ПК</color>"
                        : "[ ] 1. Доставить контейнер ЗИП в ПК")
                    : string.Empty;

                bool dustDone = _mgr.IsCobwebCleared && _mgr.IsRamLatchCleaned && _mgr.IsUpperHeatsinkCleaned;
                string stepDust = dustDone
                    ? "<color=#4cd137>[✓] 1. Очистить ПК от пыли</color>"
                    : "[ ] 1. Очистить ПК от пыли";

                string stepCap = BuildCapacitorLine();

                string stepGpu = _mgr.IsGpuPowerPlugged
                    ? "<color=#4cd137>[✓] 3. Подключить питание GPU</color>"
                    : "[ ] 3. Подключить питание GPU";

                string stepUpper = _mgr.IsUpperAuxPlugged
                    ? "<color=#4cd137>[✓] 4. Подключить питание 2-го этажа</color>"
                    : "[ ] 4. Подключить питание 2-го этажа";

                string stepRam = _mgr.IsRamSeated
                    ? "<color=#4cd137>[✓] 4. Установить ОЗУ</color>"
                    : "[ ] 4. Установить ОЗУ";

                string stepPsuCircuit = _mgr.IsPsuCircuitStabilized
                    ? "<color=#4cd137>[✓] 5. Восстановить цепь БП</color>"
                    : "[ ] 5. Восстановить цепь БП";

                string stepPsu = _mgr.IsPsuFuseRepaired
                    ? "<color=#4cd137>[✓] 5. Заменить предохранитель в БП</color>"
                    : "[ ] 5. Заменить предохранитель в БП";

                string stepCable = _mgr.IsCableTaped
                    ? "<color=#4cd137>[✓] 6. Заизолировать провод</color>"
                    : "[ ] 6. Заизолировать провод";

                string stepCleanup = _mgr.CleanupManager != null
                    ? _mgr.CleanupManager.GetChecklistLine()
                    : string.Empty;

                string stepBoot = _mgr.IsSystemRunning
                    ? "<color=#4cd137>[✓] 8. Запустить ПК</color>"
                    : "[ ] 8. Запустить ПК";

                ResolveExtraRefs();
                int coinsNow = _coinManager != null ? _coinManager.CollectedCount : 0;
                int coinsTotal = _coinManager != null ? _coinManager.TotalCount : 0;

                string footer;
                if (_mgr.IsSystemRunning)
                {
                    _mgr.CalculateOrderScore(out int score, out string rank, out int sc, out int st, out int bd, out int bs);
                    footer = bs > 0
                        ? $"<color=#ffd166>Оценка: {rank} ({score}) | Вредители: {bd}/{bs} | Транзисторы: {sc}/{st}</color>"
                        : $"<color=#ffd166>Оценка: {rank} ({score}) | Транзисторы: {sc}/{st}</color>";
                }
                else
                {
                    int bd = _mgr.BotsDisposedCount;
                    int bs = _mgr.BotsSpawnedCount;
                    footer = bs > 0
                        ? $"<color=#9ecae1>Вредители: {bd}/{bs} | Транзисторы: {coinsNow}/{coinsTotal}</color>"
                        : $"<color=#9ecae1>Транзисторы: {coinsNow}/{coinsTotal}</color>";
                }

                var lines = new List<string>(12);
                if (!string.IsNullOrEmpty(stepSupply))
                {
                    lines.Add(stepSupply);
                }
                lines.Add(stepDust);
                lines.Add(stepCap);
                lines.Add(stepGpu);
                if (_mgr.HasUpperFloorTasks)
                {
                    lines.Add(stepUpper);
                }
                lines.Add(stepRam);
                lines.Add(stepPsuCircuit);
                lines.Add(stepPsu);
                lines.Add(stepCable);
                if (!string.IsNullOrEmpty(stepCleanup))
                {
                    lines.Add(stepCleanup);
                }
                lines.Add(stepBoot);

                for (int i = 0; i < lines.Count; i++)
                {
                    lines[i] = RenumberChecklistLine(lines[i], i + 1);
                }
                lines.Add(footer);

                checklistText.text = string.Join("\n", lines);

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
                _lastCableBands = _mgr.FrayedCableTask != null ? _mgr.FrayedCableTask.WrappedBands : -1;
                _lastCleanupRemaining = _mgr.CleanupManager != null ? _mgr.CleanupManager.RemainingCount : -1;
                _lastCriticalDone = _mgr.CriticalRepairsComplete;
                _lastSupplyDelivered = _mgr.IsSupplyDelivered;
                _lastPsuCircuitSolved = _mgr.IsPsuCircuitStabilized;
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
            bool capDone = _mgr.IsCapacitorRepaired &&
                           (_mgr.TargetCapacitor == null || !_mgr.TargetCapacitor.IsPolarityReversed);
            return capDone
                ? "<color=#4cd137>[✓] 2. Заменить конденсатор</color>"
                : "[ ] 2. Заменить конденсатор";
        }

        private static string RenumberChecklistLine(string line, int stepNumber)
        {
            if (string.IsNullOrEmpty(line)) return line;
            int bracketIdx = line.IndexOf("] ");
            if (bracketIdx < 0) return line;
            int numStart = bracketIdx + 2;
            int numEnd = numStart;
            while (numEnd < line.Length && char.IsDigit(line[numEnd]))
            {
                numEnd++;
            }
            if (numEnd > numStart && numEnd < line.Length && line[numEnd] == '.')
            {
                return line.Substring(0, numStart) + stepNumber + line.Substring(numEnd);
            }
            return line;
        }
    }
}
