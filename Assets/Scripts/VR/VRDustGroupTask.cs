using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Tracks completion of a localized group of micro-dust piles (e.g. under RAM latch or 2nd-floor heatsink).
    /// </summary>
    public class VRDustGroupTask : MonoBehaviour
    {
        [Header("Dust Group")]
        [SerializeField] private string taskTitle = "Очистка пыли";
        [SerializeField] private DustPile[] dustPiles;
        [SerializeField] private bool notifyGameManager = true;

        private bool _isCompleted;

        public string TaskTitle => taskTitle;
        public DustPile[] DustPiles => dustPiles;
        public bool IsCompleted => _isCompleted || RemainingCount == 0;
        public bool CanBeSabotaged => IsCompleted && dustPiles != null && dustPiles.Length > 0 && gameObject.activeInHierarchy;
        public int TotalCount => dustPiles != null ? dustPiles.Length : 0;

        public int CleanedCount
        {
            get
            {
                if (dustPiles == null) return 0;
                int cleaned = 0;
                for (int i = 0; i < dustPiles.Length; i++)
                {
                    if (dustPiles[i] == null || dustPiles[i].IsCleaned)
                    {
                        cleaned++;
                    }
                }
                return cleaned;
            }
        }

        public int RemainingCount => TotalCount - CleanedCount;

        private void Start()
        {
            _isCompleted = RemainingCount == 0;
        }

        private void Update()
        {
            if (_isCompleted) return;

            if (RemainingCount == 0)
            {
                MarkCompleted(notify: true);
            }
        }

        public void Configure(string title, DustPile[] piles, bool notifyManager = true)
        {
            taskTitle = title;
            dustPiles = piles;
            notifyGameManager = notifyManager;
            _isCompleted = false;
        }

        /// <summary>
        /// Immediately cleans all piles in this group for automated Play Mode verification.
        /// </summary>
        public bool SabotageReDirty()
        {
            if (!CanBeSabotaged) return false;
            _isCompleted = false;
            for (int i = 0; i < dustPiles.Length; i++)
            {
                if (dustPiles[i] != null)
                {
                    dustPiles[i].RestoreDust();
                }
            }
            PCRepairGameManager.Instance?.NotifyRepairProgress($"Саботажник разбросал пыль: {taskTitle}!", true);
            return true;
        }

        public void ForceCleanForTest()
        {
            if (dustPiles != null)
            {
                for (int i = 0; i < dustPiles.Length; i++)
                {
                    if (dustPiles[i] != null && !dustPiles[i].IsCleaned)
                    {
                        dustPiles[i].Clean(10f);
                    }
                }
            }

            if (!_isCompleted)
            {
                MarkCompleted(notify: true);
            }
        }

        private void MarkCompleted(bool notify)
        {
            _isCompleted = true;
            if (notify && notifyGameManager)
            {
                VRHaptics.PulseBoth(0.3f, 0.3f, 0.06f);
                PCRepairGameManager.Instance?.NotifyDustGroupCompleted(this);
            }
        }
    }
}
