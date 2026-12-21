using System.Collections.Generic;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Spawns 3 optional golden transistor collectibles at 3 distinct random spots
    /// chosen from 8 configured spawn points inside the giant PC.
    /// </summary>
    public class VRTransistorCoinManager : MonoBehaviour
    {
        [Header("Coins & Spawn Locations")]
        [SerializeField] private VRCollectibleTransistor[] coins;
        [SerializeField] private Transform[] spawnPoints;

        private readonly List<int> _chosenSpawnIndices = new List<int>();

        public int CollectedCount { get; private set; }
        public int TotalCount => coins != null ? coins.Length : 0;
        public IReadOnlyList<int> ChosenSpawnIndices => _chosenSpawnIndices;

        private void Start()
        {
            SpawnRandomCoins();
        }

        public void Configure(VRCollectibleTransistor[] coinList, Transform[] spots)
        {
            coins = coinList;
            spawnPoints = spots;
        }

        public void SpawnRandomCoins()
        {
            _chosenSpawnIndices.Clear();
            CollectedCount = 0;

            if (coins == null || coins.Length == 0 || spawnPoints == null || spawnPoints.Length == 0)
            {
                return;
            }

            var activeIndices = new List<int>(spawnPoints.Length);
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (spawnPoints[i] != null && spawnPoints[i].gameObject.activeInHierarchy)
                {
                    activeIndices.Add(i);
                }
            }
            if (activeIndices.Count == 0)
            {
                return;
            }

            int[] shuffled = activeIndices.ToArray();

            // Fisher-Yates shuffle ensures no two coins occupy the same spot
            for (int i = shuffled.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = shuffled[i];
                shuffled[i] = shuffled[j];
                shuffled[j] = tmp;
            }

            int spawnCount = Mathf.Min(coins.Length, shuffled.Length);
            for (int i = 0; i < coins.Length; i++)
            {
                if (coins[i] == null) continue;
                if (i < spawnCount)
                {
                    int idx = shuffled[i];
                    _chosenSpawnIndices.Add(idx);
                    coins[i].PlaceAtSpawn(this, idx, spawnPoints[idx]);
                }
                else
                {
                    coins[i].gameObject.SetActive(false);
                }
            }
        }

        public void NotifyCollected(VRCollectibleTransistor coin)
        {
            CollectedCount++;
            PCRepairGameManager.Instance?.NotifyRepairProgress(
                $"Золотой транзистор ({CollectedCount}/{TotalCount})");
        }
    }
}
