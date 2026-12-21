using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Coordinates the Block 2 PSU Metroidvania quest chain:
    /// Cross Screwdriver -> PSU Service Door (+) -> Wall Circuit Switch Puzzle ->
    /// PSU_Star_Chest -> Star Screwdriver (★) -> Fuse Shield Panel (★) ->
    /// Multimeter Fault Diagnosis -> Wiggle Extraction & Nominal Fuse Replacement.
    /// </summary>
    public class VRPSUQuestManager : MonoBehaviour
    {
        [Header("Quest Chain References")]
        [SerializeField] private VRScrewPanel psuDoorPanel;
        [SerializeField] private VRCircuitSwitchPuzzle circuitPuzzle;
        [SerializeField] private VRPsuStabilizerPuzzle stabilizerPuzzle;
        [SerializeField] private VRScrewPanel fuseShieldPanel;
        [SerializeField] private VRMultimeterTool multimeter;
        [SerializeField] private VRFuseSlot[] fuseSlots = new VRFuseSlot[3];
        [SerializeField] private VRFuseItem[] spareFuses = new VRFuseItem[3];

        [Header("Fault Selection")]
        [SerializeField] private bool randomizeBlownSlot = true;
        [SerializeField] private int defaultBlownSlotIndex = 1;

        public VRScrewPanel PsuDoorPanel => psuDoorPanel;
        public VRCircuitSwitchPuzzle CircuitPuzzle => circuitPuzzle;
        public VRPsuStabilizerPuzzle StabilizerPuzzle => stabilizerPuzzle;
        public VRScrewPanel FuseShieldPanel => fuseShieldPanel;
        public VRMultimeterTool Multimeter => multimeter;
        public VRFuseSlot[] FuseSlots => fuseSlots;
        public VRFuseItem[] SpareFuses => spareFuses;
        public VRFuseSlot BlownSlot { get; private set; }

        public bool IsPsuDoorOpened => psuDoorPanel == null || psuDoorPanel.IsOpened;
        public bool IsCircuitSolved => stabilizerPuzzle != null ? stabilizerPuzzle.IsSolved : (circuitPuzzle == null || circuitPuzzle.IsSolved);
        public bool IsFuseShieldOpened => fuseShieldPanel == null || fuseShieldPanel.IsOpened;
        public bool IsFaultDiagnosed => BlownSlot != null && BlownSlot.IsDiagnosed;
        public bool IsFuseRepaired
        {
            get
            {
                if (fuseSlots == null || fuseSlots.Length == 0) return true;
                for (int i = 0; i < fuseSlots.Length; i++)
                {
                    if (fuseSlots[i] != null && !fuseSlots[i].IsRepaired) return false;
                }
                return true;
            }
        }

        private void Start()
        {
            AssignBlownSlotOnStart();
        }

        public void Configure(
            VRScrewPanel door,
            VRCircuitSwitchPuzzle puzzle,
            VRScrewPanel shield,
            VRMultimeterTool meter,
            VRFuseSlot[] slots,
            VRFuseItem[] spares)
        {
            psuDoorPanel = door;
            circuitPuzzle = puzzle;
            fuseShieldPanel = shield;
            multimeter = meter;
            fuseSlots = slots;
            spareFuses = spares;
        }

        public void SetStabilizerPuzzle(VRPsuStabilizerPuzzle puzzle)
        {
            stabilizerPuzzle = puzzle;
        }

        public void SelectBlownSlotIndexForTest(int index)
        {
            if (fuseSlots == null || fuseSlots.Length == 0) return;
            int clamped = Mathf.Clamp(index, 0, fuseSlots.Length - 1);
            for (int i = 0; i < fuseSlots.Length; i++)
            {
                if (fuseSlots[i] == null) continue;
                bool blown = (i == clamped);
                fuseSlots[i].SetBlown(blown);
                if (blown) BlownSlot = fuseSlots[i];
            }
            PCRepairGameManager.Instance?.NotifyRepairProgress();
        }

        public bool HasUnderRatedFuseInstalled()
        {
            if (fuseSlots == null) return false;
            for (int i = 0; i < fuseSlots.Length; i++)
            {
                VRFuseSlot s = fuseSlots[i];
                if (s != null && s.State == FuseSlotState.ReplacedWrong && s.InstalledWrongAmps > 0 && s.InstalledWrongAmps < s.RequiredAmps)
                {
                    return true;
                }
            }
            return false;
        }

        public bool HasOverRatedFuseInstalled()
        {
            if (fuseSlots == null) return false;
            for (int i = 0; i < fuseSlots.Length; i++)
            {
                VRFuseSlot s = fuseSlots[i];
                if (s != null && s.State == FuseSlotState.ReplacedWrong && s.InstalledWrongAmps > s.RequiredAmps)
                {
                    return true;
                }
            }
            return false;
        }

        public void BlowUnderRatedFuse()
        {
            if (fuseSlots == null) return;
            for (int i = 0; i < fuseSlots.Length; i++)
            {
                VRFuseSlot s = fuseSlots[i];
                if (s != null && s.State == FuseSlotState.ReplacedWrong && s.InstalledWrongAmps > 0 && s.InstalledWrongAmps < s.RequiredAmps)
                {
                    s.BlowUnderRatedFuse();
                }
            }
        }

        public VRFuseItem FindSpareFuse(int amps)
        {
            if (spareFuses == null) return null;
            for (int i = 0; i < spareFuses.Length; i++)
            {
                if (spareFuses[i] != null && spareFuses[i].NominalAmps == amps)
                {
                    return spareFuses[i];
                }
            }
            return null;
        }

        public string GetChecklistLine()
        {
            return IsFuseRepaired
                ? "<color=#4cd137>[✓] 5. Заменить предохранитель в БП</color>"
                : "[ ] 5. Заменить предохранитель в БП";
        }

        private VRFuseSlot FindFirstUnrepairedSlot()
        {
            if (fuseSlots == null) return BlownSlot;
            for (int i = 0; i < fuseSlots.Length; i++)
            {
                if (fuseSlots[i] != null && !fuseSlots[i].IsRepaired) return fuseSlots[i];
            }
            return BlownSlot;
        }

        private void AssignBlownSlotOnStart()
        {
            if (fuseSlots == null || fuseSlots.Length == 0) return;
            int chosen = randomizeBlownSlot
                ? Random.Range(0, fuseSlots.Length)
                : Mathf.Clamp(defaultBlownSlotIndex, 0, fuseSlots.Length - 1);

            for (int i = 0; i < fuseSlots.Length; i++)
            {
                if (fuseSlots[i] == null) continue;
                bool blown = (i == chosen);
                fuseSlots[i].SetBlown(blown);
                if (blown) BlownSlot = fuseSlots[i];
            }
        }
    }
}
