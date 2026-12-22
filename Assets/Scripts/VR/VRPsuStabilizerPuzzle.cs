using System.Collections;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    public struct SignalState
    {
        public int Voltage;
        public int Ripple;
        public bool Alive;

        public SignalState(int voltage, int ripple, bool alive)
        {
            Voltage = voltage;
            Ripple = ripple;
            Alive = alive;
        }
    }

    public struct PsuPartInfo
    {
        public bool Present;
        public int Rating;
        public bool IsBurnt;

        public PsuPartInfo(bool present, int rating, bool isBurnt)
        {
            Present = present;
            Rating = rating;
            IsBurnt = isBurnt;
        }
    }

    public struct CircuitEvalResult
    {
        public SignalState AfterSolder1;
        public SignalState AfterCap1;
        public SignalState AfterResMain;
        public SignalState BlueIn;
        public SignalState AmberIn;
        public SignalState BlueOut;
        public SignalState AmberOut;
        public bool ShortAtCap1;
        public bool ShortAtCapB;
        public bool OverloadBlue;
        public bool OverloadAmber;
        public bool OpenAtSolder1;
        public bool OpenAtResMain;
        public bool OpenAtSolder2;
        public bool OpenAtResA;
        public bool LockAOk;
        public bool LockBOk;
        public bool Solved;
    }

    public struct SeedDef
    {
        public int[] ResistorRatings;
        public bool[] ResistorBurnt;
        public int[] CapacitorRatings;
        public bool[] CapacitorBurnt;
        public int TargetVA;
        public int MaxRA;
        public int TargetVB;
        public int MaxRB;
    }

    /// <summary>
    /// Trigger listener attached to physical test button caps so VR hands can press them.
    /// </summary>
    public class VRPsuTestButtonTrigger : MonoBehaviour
    {
        private VRPsuStabilizerPuzzle _owner;
        private float _lastPressTime = -10f;

        public void Init(VRPsuStabilizerPuzzle owner)
        {
            _owner = owner;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!UnityEngine.XR.XRSettings.isDeviceActive) return;
            if (_owner == null || Time.unscaledTime - _lastPressTime < 1.5f) return;
            if (other == null) return;

            if (other.GetComponentInParent<Grabber>() != null ||
                other.name.IndexOf("Hand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                other.name.IndexOf("Finger", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _lastPressTime = Time.unscaledTime;
                _owner.TriggerTestPulse();
            }
        }
    }

    /// <summary>
    /// Multi-plane PSU Stabilizer Puzzle ("Двухшинный Стабилизатор").
    /// Combines finger-probe component diagnostics, push-in resistors, 270° screw-in capacitors,
    /// anti-short solder bridge routing, dual-branch signal math, and reward chest unlocking.
    /// </summary>
    public class VRPsuStabilizerPuzzle : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color BarOffColor = new Color(0.14f, 0.17f, 0.21f, 1f);
        private static readonly Color BarVoltageColor = new Color(0.98f, 0.72f, 0.16f, 1f);
        private static readonly Color BarBlueColor = new Color(0.22f, 0.72f, 1.00f, 1f);
        private static readonly Color BarOkColor = new Color(0.18f, 0.92f, 0.52f, 1f);
        private static readonly Color BarFailColor = new Color(0.98f, 0.22f, 0.18f, 1f);
        private static readonly Color Ripple0Color = new Color(0.14f, 0.94f, 0.72f, 1f); // Бирюза = 0
        private static readonly Color Ripple1Color = new Color(1.00f, 0.94f, 0.16f, 1f); // Ярко-жёлтый = 1
        private static readonly Color Ripple2Color = new Color(1.00f, 0.42f, 0.04f, 1f); // Оранжевый = 2
        private static readonly Color Ripple3Color = new Color(0.98f, 0.14f, 0.14f, 1f); // Красный = 3

        /// <summary>
        /// Five mathematically verified seeds using ONLY 6 healthy color-coded parts
        /// (R: -1V Green, -2V Yellow, -3V Red; C: -1R Cyan, -2R Blue, -3R Violet).
        /// Every seed has exactly 1 unique voltage/solder/resistor path and zero burnt decoys.
        /// </summary>
        public static readonly SeedDef[] Seeds = new[]
        {
            // Seed 0: vPath = HI(0), PAD_B(1), R2, R1 | C1=3, CB=1|2
            new SeedDef
            {
                ResistorRatings = new[] { 1, 2, 3 },
                ResistorBurnt = new[] { false, false, false },
                CapacitorRatings = new[] { 1, 2, 3 },
                CapacitorBurnt = new[] { false, false, false },
                TargetVA = 2, MaxRA = 0, TargetVB = 5, MaxRB = 0
            },
            // Seed 1: vPath = HI(0), PAD_A(0), R2, R1 | C1=3, CB=1|2
            new SeedDef
            {
                ResistorRatings = new[] { 1, 2, 3 },
                ResistorBurnt = new[] { false, false, false },
                CapacitorRatings = new[] { 1, 2, 3 },
                CapacitorBurnt = new[] { false, false, false },
                TargetVA = 4, MaxRA = 1, TargetVB = 3, MaxRB = 0
            },
            // Seed 2: vPath = HI(0), PAD_A(0), R3, R2 | C1=3, CB=1|2
            new SeedDef
            {
                ResistorRatings = new[] { 1, 2, 3 },
                ResistorBurnt = new[] { false, false, false },
                CapacitorRatings = new[] { 1, 2, 3 },
                CapacitorBurnt = new[] { false, false, false },
                TargetVA = 2, MaxRA = 1, TargetVB = 2, MaxRB = 0
            },
            // Seed 3: vPath = LO(1), PAD_B(1), R1, R2 | C1=2|3, CB=any
            new SeedDef
            {
                ResistorRatings = new[] { 1, 2, 3 },
                ResistorBurnt = new[] { false, false, false },
                CapacitorRatings = new[] { 1, 2, 3 },
                CapacitorBurnt = new[] { false, false, false },
                TargetVA = 1, MaxRA = 0, TargetVB = 5, MaxRB = 0
            },
            // Seed 4: vPath = LO(1), PAD_A(0), R1, R2 | C1=2|3, CB=any
            new SeedDef
            {
                ResistorRatings = new[] { 1, 2, 3 },
                ResistorBurnt = new[] { false, false, false },
                CapacitorRatings = new[] { 1, 2, 3 },
                CapacitorBurnt = new[] { false, false, false },
                TargetVA = 3, MaxRA = 1, TargetVB = 3, MaxRB = 0
            }
        };

        [Header("Circuit Nodes")]
        [SerializeField] private VRPsuSolderRouter solder1;
        [SerializeField] private VRPsuComponentSlot slotCap1;
        [SerializeField] private VRPsuComponentSlot slotResMain;
        [SerializeField] private VRPsuSolderRouter solder2;
        [SerializeField] private VRPsuComponentSlot slotResA;
        [SerializeField] private VRPsuComponentSlot slotCapB;

        [Header("Tray Components")]
        [SerializeField] private VRPsuComponentPart[] resistorParts = new VRPsuComponentPart[3];
        [SerializeField] private VRPsuComponentPart[] capacitorParts = new VRPsuComponentPart[3];

        [Header("Pulse Path Waypoints & Orbs")]
        [SerializeField] private Transform[] mainPathPoints;
        [SerializeField] private Transform[] blueArchPoints;
        [SerializeField] private Transform[] amberFloorPoints;
        [SerializeField] private Transform pulseOrbMain;
        [SerializeField] private Transform pulseOrbBlue;
        [SerializeField] private Transform pulseOrbAmber;

        [Header("Gauges & Indicators")]
        [SerializeField] private Renderer[] cap1VoltageBars = new Renderer[5];
        [SerializeField] private Renderer[] resMainVoltageBars = new Renderer[5];
        [SerializeField] private Renderer[] lockATargetBars = new Renderer[5];
        [SerializeField] private Renderer[] lockAMeasuredBars = new Renderer[5];
        [SerializeField] private Renderer[] lockBTargetBars = new Renderer[5];
        [SerializeField] private Renderer[] lockBMeasuredBars = new Renderer[5];
        [SerializeField] private Renderer cap1RippleRenderer;
        [SerializeField] private Renderer resMainRippleRenderer;
        [SerializeField] private Renderer lockATargetRipple;
        [SerializeField] private Renderer lockAMeasuredRipple;
        [SerializeField] private Renderer lockBTargetRipple;
        [SerializeField] private Renderer lockBMeasuredRipple;
        [SerializeField] private Renderer lockARingRenderer;
        [SerializeField] private Renderer lockBRingRenderer;
        [SerializeField] private ParticleSystem failSparks;
        [SerializeField] private Transform[] testButtonCaps;
        [SerializeField] private Text statusText;

        [Header("Reward Chest")]
        [SerializeField] private Transform chestLidPivot;
        [SerializeField] private Vector3 chestOpenEulerOffset = new Vector3(-105f, 0f, 0f);
        [SerializeField] private Collider chestBlockerCollider;
        [SerializeField] private Grabbable[] unlockOnSolve;
        [SerializeField] private Renderer lockLedRenderer;

        [Header("Settings")]
        [SerializeField] private bool randomizeSeedOnStart = true;
        [SerializeField] private int initialSeedIndex;
        [SerializeField] private float pcInteractRadius = 2.1f;

        private int _activeSeedIndex;
        private bool _isPulsing;
        private Quaternion _chestClosedRot = Quaternion.identity;
        private Quaternion _chestOpenRot = Quaternion.identity;
        [SerializeField] private VRScrewPanel targetElectroLockedPanel;
        private bool _trayPartsDelivered = true;
        private Coroutine _pulseRoutine;
        private Coroutine _chestRoutine;
        private MaterialPropertyBlock _mpb;

        private Vector3[] _resTrayPos;
        private Quaternion[] _resTrayRot;
        private Transform[] _resTrayParent;
        private Vector3[] _capTrayPos;
        private Quaternion[] _capTrayRot;
        private Transform[] _capTrayParent;
        private bool _trayHomesCached;

        public bool IsSolved { get; private set; }
        public int GetActiveSeedIndex() => _activeSeedIndex;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (chestLidPivot != null)
            {
                _chestClosedRot = chestLidPivot.localRotation;
                _chestOpenRot = _chestClosedRot * Quaternion.Euler(chestOpenEulerOffset);
            }
            AttachButtonTriggers();
            CacheTrayHomes();
            LockRewards(true);
            int startSeed;
            if (Application.isPlaying && VRGameSession.HasInstance && VRGameSession.Instance.HasExplicitOrderSelection && VRGameSession.Instance.ForcedPsuSeed >= 0)
            {
                startSeed = Mathf.Clamp(VRGameSession.Instance.ForcedPsuSeed, 0, Seeds.Length - 1);
            }
            else
            {
                startSeed = (Application.isPlaying && randomizeSeedOnStart)
                    ? Random.Range(0, Seeds.Length)
                    : Mathf.Clamp(initialSeedIndex, 0, Seeds.Length - 1);
            }
            ApplySeed(startSeed, shuffleTray: Application.isPlaying && randomizeSeedOnStart);
        }

        private void OnEnable()
        {
            SubscribeSlotsAndRouters(true);
        }

        private void OnDisable()
        {
            SubscribeSlotsAndRouters(false);
            if (_pulseRoutine != null)
            {
                StopCoroutine(_pulseRoutine);
                _pulseRoutine = null;
            }
            if (_chestRoutine != null)
            {
                StopCoroutine(_chestRoutine);
                _chestRoutine = null;
            }
            _isPulsing = false;
            HidePulseOrbs();
        }

        private void Update()
        {
            HandlePcButtonInput();
        }

        public void ConfigureCircuit(
            VRPsuSolderRouter s1,
            VRPsuComponentSlot cap1,
            VRPsuComponentSlot resMain,
            VRPsuSolderRouter s2,
            VRPsuComponentSlot resA,
            VRPsuComponentSlot capB,
            VRPsuComponentPart[] resistors,
            VRPsuComponentPart[] capacitors)
        {
            SubscribeSlotsAndRouters(false);
            solder1 = s1;
            slotCap1 = cap1;
            slotResMain = resMain;
            solder2 = s2;
            slotResA = resA;
            slotCapB = capB;
            resistorParts = resistors;
            capacitorParts = capacitors;
            _trayHomesCached = false;
            CacheTrayHomes();
            SubscribeSlotsAndRouters(true);
        }

        public void ConfigureVisuals(
            Transform[] mainPts,
            Transform[] bluePts,
            Transform[] amberPts,
            Transform orbMain,
            Transform orbBlue,
            Transform orbAmber,
            Renderer[] c1VBars,
            Renderer[] rmVBars,
            Renderer[] laTgtBars,
            Renderer[] laMeasBars,
            Renderer[] lbTgtBars,
            Renderer[] lbMeasBars,
            Renderer c1Rip,
            Renderer rmRip,
            Renderer laTgtRip,
            Renderer laMeasRip,
            Renderer lbTgtRip,
            Renderer lbMeasRip,
            Renderer laRing,
            Renderer lbRing,
            ParticleSystem sparks,
            Transform[] buttons,
            Text status = null)
        {
            mainPathPoints = mainPts;
            blueArchPoints = bluePts;
            amberFloorPoints = amberPts;
            pulseOrbMain = orbMain;
            pulseOrbBlue = orbBlue;
            pulseOrbAmber = orbAmber;
            cap1VoltageBars = c1VBars;
            resMainVoltageBars = rmVBars;
            lockATargetBars = laTgtBars;
            lockAMeasuredBars = laMeasBars;
            lockBTargetBars = lbTgtBars;
            lockBMeasuredBars = lbMeasBars;
            cap1RippleRenderer = c1Rip;
            resMainRippleRenderer = rmRip;
            lockATargetRipple = laTgtRip;
            lockAMeasuredRipple = laMeasRip;
            lockBTargetRipple = lbTgtRip;
            lockBMeasuredRipple = lbMeasRip;
            lockARingRenderer = laRing;
            lockBRingRenderer = lbRing;
            failSparks = sparks;
            testButtonCaps = buttons;
            statusText = status;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            AttachButtonTriggers();
            RefreshTargetGauges();
        }

        public void ConfigureChest(
            Transform lidPivot,
            Vector3 openEulerOffset,
            Collider blocker,
            Grabbable[] unlockables,
            Renderer ledRend)
        {
            chestLidPivot = lidPivot;
            chestOpenEulerOffset = openEulerOffset;
            chestBlockerCollider = blocker;
            unlockOnSolve = unlockables;
            lockLedRenderer = ledRend;

            if (chestLidPivot != null)
            {
                _chestClosedRot = chestLidPivot.localRotation;
                _chestOpenRot = _chestClosedRot * Quaternion.Euler(chestOpenEulerOffset);
            }
            LockRewards(!IsSolved);
            UpdateChestLed();
        }

        public void ConfigureElectroLock(VRScrewPanel panel, Renderer ledRend)
        {
            targetElectroLockedPanel = panel;
            lockLedRenderer = ledRend;
            if (targetElectroLockedPanel != null)
            {
                targetElectroLockedPanel.SetElectromagneticLock(!IsSolved, playFeedback: false);
            }
            UpdateChestLed();
        }

        public void SetTrayPartsDelivered(bool delivered)
        {
            _trayPartsDelivered = delivered;
            SetPartGroupDelivered(resistorParts, delivered);
            SetPartGroupDelivered(capacitorParts, delivered);
        }

        private void SetPartGroupDelivered(VRPsuComponentPart[] parts, bool delivered)
        {
            if (parts == null) return;
            for (int i = 0; i < parts.Length; i++)
            {
                VRPsuComponentPart p = parts[i];
                if (p == null) continue;
                if (!delivered)
                {
                    if (p.Grabbable != null && p.Grabbable.BeingHeld) p.Grabbable.DropItem(false, true);
                    if (p.SeatedSlot != null) p.SeatedSlot.EjectPart(false);
                    p.gameObject.SetActive(false);
                }
                else
                {
                    p.gameObject.SetActive(true);
                    p.ReturnToTray();
                    p.ApplyNominalBodyColor();
                }
            }
        }

        public void ApplySeed(int seedIndex, bool shuffleTray = true)
        {
            _activeSeedIndex = Mathf.Clamp(seedIndex, 0, Seeds.Length - 1);
            SeedDef seed = Seeds[_activeSeedIndex];
            IsSolved = false;

            if (slotCap1 != null) slotCap1.EjectPart(false);
            if (slotResMain != null) slotResMain.EjectPart(false);
            if (slotResA != null) slotResA.EjectPart(false);
            if (slotCapB != null) slotCapB.EjectPart(false);

            if (solder1 != null) solder1.ForceSetPadForTest(-1);
            if (solder2 != null) solder2.ForceSetPadForTest(-1);

            CacheTrayHomes();

            ApplyPartGroupSeed(resistorParts, seed.ResistorRatings, seed.ResistorBurnt, _resTrayPos, _resTrayRot, _resTrayParent, shuffleTray);
            ApplyPartGroupSeed(capacitorParts, seed.CapacitorRatings, seed.CapacitorBurnt, _capTrayPos, _capTrayRot, _capTrayParent, shuffleTray);

            if (!_trayPartsDelivered)
            {
                SetPartGroupDelivered(resistorParts, false);
                SetPartGroupDelivered(capacitorParts, false);
            }

            if (targetElectroLockedPanel != null)
            {
                targetElectroLockedPanel.SetElectromagneticLock(true, playFeedback: false);
            }

            LockRewards(true);
            UpdateChestLed();
            RefreshTargetGauges();
            ClearMeasuredGauges();
            HidePulseOrbs();

            if (statusText != null)
            {
                statusText.text = "Двухшинный Стабилизатор\nПрозвони детали и собери цепь";
            }
        }

        public void TriggerTestPulse()
        {
            if (_isPulsing || IsSolved) return;
            if (_pulseRoutine != null) StopCoroutine(_pulseRoutine);
            _pulseRoutine = StartCoroutine(RunTestPulseRoutine());
        }

        public CircuitEvalResult EvaluateCurrentState()
        {
            SeedDef seed = Seeds[_activeSeedIndex];
            int s1 = solder1 != null ? solder1.ActivePadIndex : -1;
            int s2 = solder2 != null ? solder2.ActivePadIndex : -1;

            PsuPartInfo c1 = ReadSlotPart(slotCap1);
            bool c1Locked = slotCap1 != null && slotCap1.IsLocked;
            PsuPartInfo rm = ReadSlotPart(slotResMain);
            PsuPartInfo ra = ReadSlotPart(slotResA);
            PsuPartInfo cb = ReadSlotPart(slotCapB);
            bool cbLocked = slotCapB != null && slotCapB.IsLocked;

            return EvaluateCircuit(
                s1, c1, c1Locked, rm, s2, ra, cb, cbLocked,
                seed.TargetVA, seed.MaxRA, seed.TargetVB, seed.MaxRB);
        }

        public bool ForceSolveForTest()
        {
            if (!_trayPartsDelivered)
            {
                SetTrayPartsDelivered(true);
            }
            SeedDef seed = Seeds[_activeSeedIndex];
            bool found = FindSolutionIndices(
                seed, out int solS1, out int solC1, out int solRM,
                out int solS2, out int solRA, out int solCB);

            if (!found) return false;

            if (solder1 != null) solder1.ForceSetPadForTest(solS1);
            if (solder2 != null) solder2.ForceSetPadForTest(solS2);
            if (slotCap1 != null && solC1 >= 0 && capacitorParts != null && solC1 < capacitorParts.Length)
            {
                slotCap1.ForceSeatAndLockForTest(capacitorParts[solC1]);
            }
            if (slotResMain != null && solRM >= 0 && resistorParts != null && solRM < resistorParts.Length)
            {
                slotResMain.ForceSeatAndLockForTest(resistorParts[solRM]);
            }
            if (slotResA != null && solRA >= 0 && resistorParts != null && solRA < resistorParts.Length)
            {
                slotResA.ForceSeatAndLockForTest(resistorParts[solRA]);
            }
            if (slotCapB != null && solCB >= 0 && capacitorParts != null && solCB < capacitorParts.Length)
            {
                slotCapB.ForceSeatAndLockForTest(capacitorParts[solCB]);
            }

            CircuitEvalResult eval = EvaluateCurrentState();
            ApplyMeasuredVisuals(eval);
            if (eval.Solved)
            {
                SolveAndOpenChest();
            }
            return eval.Solved;
        }

        public static CircuitEvalResult EvaluateCircuit(
            int s1Pad,
            PsuPartInfo cap1,
            bool cap1Locked,
            PsuPartInfo resMain,
            int s2Pad,
            PsuPartInfo resA,
            PsuPartInfo capB,
            bool capBLocked,
            int targetVA,
            int maxRA,
            int targetVB,
            int maxRB)
        {
            CircuitEvalResult res = default;

            if (s1Pad == -1)
            {
                res.OpenAtSolder1 = true;
                return res;
            }

            int v = s1Pad == 0 ? 5 : 4;
            int r = s1Pad == 0 ? 3 : 2;
            res.AfterSolder1 = new SignalState(v, r, true);

            if (cap1.Present && cap1Locked)
            {
                if (cap1.IsBurnt)
                {
                    res.ShortAtCap1 = true;
                    res.AfterCap1 = new SignalState(0, 0, false);
                    return res;
                }
                r = Mathf.Max(0, r - cap1.Rating);
            }
            res.AfterCap1 = new SignalState(v, r, true);

            if (!resMain.Present || resMain.IsBurnt)
            {
                res.OpenAtResMain = true;
                res.AfterResMain = new SignalState(0, 0, false);
                return res;
            }

            v -= resMain.Rating;
            if (v <= 0)
            {
                res.AfterResMain = new SignalState(0, r, false);
                return res;
            }
            res.AfterResMain = new SignalState(v, r, true);

            if (s2Pad == -1)
            {
                res.OpenAtSolder2 = true;
                return res;
            }

            if (s2Pad == 0)
            {
                res.BlueIn = new SignalState(v + 2, r + 1, true);
                res.AmberIn = new SignalState(v, r, true);
                if (res.BlueIn.Voltage > 5)
                {
                    res.OverloadBlue = true;
                    res.BlueIn.Alive = false;
                }
            }
            else
            {
                res.BlueIn = new SignalState(v, r, true);
                res.AmberIn = new SignalState(v + 2, r + 1, true);
                if (res.AmberIn.Voltage > 5)
                {
                    res.OverloadAmber = true;
                    res.AmberIn.Alive = false;
                }
            }

            // Blue branch (ResA)
            if (res.BlueIn.Alive)
            {
                if (!resA.Present || resA.IsBurnt)
                {
                    res.OpenAtResA = true;
                    res.BlueOut = new SignalState(0, 0, false);
                }
                else
                {
                    int outV = res.BlueIn.Voltage - resA.Rating;
                    res.BlueOut = new SignalState(Mathf.Max(0, outV), res.BlueIn.Ripple, outV > 0);
                }
            }

            // Amber branch (CapB)
            if (res.AmberIn.Alive)
            {
                if (capB.Present && capBLocked && capB.IsBurnt)
                {
                    res.ShortAtCapB = true;
                    res.AmberOut = new SignalState(0, 0, false);
                }
                else if (capB.Present && capBLocked)
                {
                    int outR = Mathf.Max(0, res.AmberIn.Ripple - capB.Rating);
                    res.AmberOut = new SignalState(res.AmberIn.Voltage, outR, true);
                }
                else
                {
                    res.AmberOut = res.AmberIn;
                }
            }

            res.LockAOk = res.BlueOut.Alive && res.BlueOut.Voltage == targetVA && res.BlueOut.Ripple <= maxRA;
            res.LockBOk = res.AmberOut.Alive && res.AmberOut.Voltage == targetVB && res.AmberOut.Ripple <= maxRB;
            res.Solved = res.LockAOk && res.LockBOk;
            return res;
        }

        public static int CountValidSolutions(int seedIdx)
        {
            if (seedIdx < 0 || seedIdx >= Seeds.Length) return 0;
            return CountValidSolutions(Seeds[seedIdx]);
        }

        public static int CountValidSolutions(SeedDef seed)
        {
            int count = 0;
            int rLen = seed.ResistorRatings.Length;
            int cLen = seed.CapacitorRatings.Length;

            for (int s1 = 0; s1 <= 1; s1++)
            {
                for (int s2 = 0; s2 <= 1; s2++)
                {
                    for (int rm = 0; rm < rLen; rm++)
                    {
                        for (int ra = 0; ra < rLen; ra++)
                        {
                            if (ra == rm) continue;
                            PsuPartInfo rmInfo = new PsuPartInfo(true, seed.ResistorRatings[rm], seed.ResistorBurnt[rm]);
                            PsuPartInfo raInfo = new PsuPartInfo(true, seed.ResistorRatings[ra], seed.ResistorBurnt[ra]);

                            for (int c1 = 0; c1 < cLen; c1++)
                            {
                                for (int cb = 0; cb < cLen; cb++)
                                {
                                    if (cb == c1) continue;
                                    PsuPartInfo c1Info = new PsuPartInfo(true, seed.CapacitorRatings[c1], seed.CapacitorBurnt[c1]);
                                    PsuPartInfo cbInfo = new PsuPartInfo(true, seed.CapacitorRatings[cb], seed.CapacitorBurnt[cb]);

                                    CircuitEvalResult eval = EvaluateCircuit(
                                        s1, c1Info, true, rmInfo, s2, raInfo, cbInfo, true,
                                        seed.TargetVA, seed.MaxRA, seed.TargetVB, seed.MaxRB);

                                    if (eval.Solved) count++;
                                }
                            }
                        }
                    }
                }
            }
            return count;
        }

        public static int CountUniqueVoltagePaths(int seedIdx)
        {
            if (seedIdx < 0 || seedIdx >= Seeds.Length) return 0;
            SeedDef seed = Seeds[seedIdx];
            var paths = new System.Collections.Generic.HashSet<string>();
            int rLen = seed.ResistorRatings.Length;
            int cLen = seed.CapacitorRatings.Length;

            for (int s1 = 0; s1 <= 1; s1++)
            {
                for (int s2 = 0; s2 <= 1; s2++)
                {
                    for (int rm = 0; rm < rLen; rm++)
                    {
                        for (int ra = 0; ra < rLen; ra++)
                        {
                            if (ra == rm) continue;
                            PsuPartInfo rmInfo = new PsuPartInfo(true, seed.ResistorRatings[rm], seed.ResistorBurnt[rm]);
                            PsuPartInfo raInfo = new PsuPartInfo(true, seed.ResistorRatings[ra], seed.ResistorBurnt[ra]);

                            for (int c1 = 0; c1 < cLen; c1++)
                            {
                                for (int cb = 0; cb < cLen; cb++)
                                {
                                    if (cb == c1) continue;
                                    PsuPartInfo c1Info = new PsuPartInfo(true, seed.CapacitorRatings[c1], seed.CapacitorBurnt[c1]);
                                    PsuPartInfo cbInfo = new PsuPartInfo(true, seed.CapacitorRatings[cb], seed.CapacitorBurnt[cb]);

                                    CircuitEvalResult eval = EvaluateCircuit(
                                        s1, c1Info, true, rmInfo, s2, raInfo, cbInfo, true,
                                        seed.TargetVA, seed.MaxRA, seed.TargetVB, seed.MaxRB);
                                    if (eval.Solved)
                                    {
                                        paths.Add($"{s1}_{s2}_{rm}_{ra}");
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return paths.Count;
        }

        private static bool FindSolutionIndices(
            SeedDef seed,
            out int solS1,
            out int solC1,
            out int solRM,
            out int solS2,
            out int solRA,
            out int solCB)
        {
            solS1 = solC1 = solRM = solS2 = solRA = solCB = -1;
            int rLen = seed.ResistorRatings.Length;
            int cLen = seed.CapacitorRatings.Length;

            for (int s1 = 0; s1 <= 1; s1++)
            {
                for (int s2 = 0; s2 <= 1; s2++)
                {
                    for (int rm = 0; rm < rLen; rm++)
                    {
                        for (int ra = 0; ra < rLen; ra++)
                        {
                            if (ra == rm) continue;
                            PsuPartInfo rmInfo = new PsuPartInfo(true, seed.ResistorRatings[rm], seed.ResistorBurnt[rm]);
                            PsuPartInfo raInfo = new PsuPartInfo(true, seed.ResistorRatings[ra], seed.ResistorBurnt[ra]);

                            for (int c1 = 0; c1 < cLen; c1++)
                            {
                                for (int cb = 0; cb < cLen; cb++)
                                {
                                    if (cb == c1) continue;
                                    PsuPartInfo c1Info = new PsuPartInfo(true, seed.CapacitorRatings[c1], seed.CapacitorBurnt[c1]);
                                    PsuPartInfo cbInfo = new PsuPartInfo(true, seed.CapacitorRatings[cb], seed.CapacitorBurnt[cb]);

                                    CircuitEvalResult eval = EvaluateCircuit(
                                        s1, c1Info, true, rmInfo, s2, raInfo, cbInfo, true,
                                        seed.TargetVA, seed.MaxRA, seed.TargetVB, seed.MaxRB);
                                    if (eval.Solved)
                                    {
                                        solS1 = s1;
                                        solC1 = c1;
                                        solRM = rm;
                                        solS2 = s2;
                                        solRA = ra;
                                        solCB = cb;
                                        return true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return false;
        }

        private IEnumerator RunTestPulseRoutine()
        {
            _isPulsing = true;
            ProceduralAudio.Instance.PlayClick();
            HidePulseOrbs();
            ClearMeasuredGauges();

            CircuitEvalResult eval = EvaluateCurrentState();
            bool stoppedMain = eval.OpenAtSolder1 || eval.ShortAtCap1 || eval.OpenAtResMain || !eval.AfterResMain.Alive || eval.OpenAtSolder2;

            if (mainPathPoints != null && mainPathPoints.Length > 1 && pulseOrbMain != null)
            {
                int stopIdx = mainPathPoints.Length - 1;
                if (eval.OpenAtSolder1) stopIdx = Mathf.Min(1, mainPathPoints.Length - 1);
                else if (eval.ShortAtCap1) stopIdx = Mathf.Min(2, mainPathPoints.Length - 1);
                else if (eval.OpenAtResMain || !eval.AfterResMain.Alive) stopIdx = Mathf.Min(3, mainPathPoints.Length - 1);

                pulseOrbMain.gameObject.SetActive(true);
                for (int i = 0; i < stopIdx; i++)
                {
                    yield return MoveOrbSegment(pulseOrbMain, mainPathPoints[i], mainPathPoints[i + 1], 0.16f);
                }
                pulseOrbMain.gameObject.SetActive(false);

                if (stoppedMain)
                {
                    EmitSparksAt(mainPathPoints[stopIdx]);
                }
            }

            SetVoltageBars(cap1VoltageBars, eval.AfterCap1.Alive ? eval.AfterCap1.Voltage : 0, BarVoltageColor);
            SetRippleIndicator(cap1RippleRenderer, eval.AfterCap1.Alive ? eval.AfterCap1.Ripple : 3);
            SetVoltageBars(resMainVoltageBars, eval.AfterResMain.Alive ? eval.AfterResMain.Voltage : 0, BarVoltageColor);
            SetRippleIndicator(resMainRippleRenderer, eval.AfterResMain.Alive ? eval.AfterResMain.Ripple : 3);

            if (!stoppedMain)
            {
                bool runBlue = blueArchPoints != null && blueArchPoints.Length > 1 && pulseOrbBlue != null;
                bool runAmber = amberFloorPoints != null && amberFloorPoints.Length > 1 && pulseOrbAmber != null;

                float maxBranchDur = 0.52f;
                float elapsed = 0f;
                if (runBlue) pulseOrbBlue.gameObject.SetActive(true);
                if (runAmber) pulseOrbAmber.gameObject.SetActive(true);

                float blueStopT = (eval.OverloadBlue || eval.OpenAtResA) ? 0.55f : 1f;
                float amberStopT = (eval.OverloadAmber || eval.ShortAtCapB) ? 0.55f : 1f;

                while (elapsed < maxBranchDur)
                {
                    elapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(elapsed / maxBranchDur);
                    if (runBlue) pulseOrbBlue.position = SamplePolyline(blueArchPoints, Mathf.Min(u, blueStopT));
                    if (runAmber) pulseOrbAmber.position = SamplePolyline(amberFloorPoints, Mathf.Min(u, amberStopT));
                    yield return null;
                }

                if (runBlue) pulseOrbBlue.gameObject.SetActive(false);
                if (runAmber) pulseOrbAmber.gameObject.SetActive(false);

                if (eval.OverloadBlue || eval.OpenAtResA) EmitSparksAt(SamplePolyline(blueArchPoints, blueStopT));
                if (eval.OverloadAmber || eval.ShortAtCapB) EmitSparksAt(SamplePolyline(amberFloorPoints, amberStopT));
            }

            ApplyMeasuredVisuals(eval);

            if (eval.Solved)
            {
                SolveAndOpenChest();
            }
            else
            {
                bool isShortOrOverload = eval.ShortAtCap1 || eval.ShortAtCapB || eval.OverloadBlue || eval.OverloadAmber;
                if (isShortOrOverload) ProceduralAudio.Instance.PlayCapacitorPop();
                else ProceduralAudio.Instance.PlayErrorBuzz();

                VRHaptics.PulseBoth(isShortOrOverload ? 0.8f : 0.55f, 0.55f, 0.14f);
                string msg = BuildFailureMessage(eval);
                if (statusText != null) statusText.text = msg;
                PCRepairGameManager.Instance?.NotifyRepairProgress(msg, isWarning: true);
            }

            _isPulsing = false;
            _pulseRoutine = null;
        }

        private void SolveAndOpenChest()
        {
            if (IsSolved) return;
            IsSolved = true;

            if (chestBlockerCollider != null) chestBlockerCollider.enabled = false;
            if (targetElectroLockedPanel != null)
            {
                targetElectroLockedPanel.SetElectromagneticLock(false, playFeedback: true);
            }
            LockRewards(false);
            UpdateChestLed();

            ProceduralAudio.Instance.PlaySuccess();
            VRHaptics.PulseBoth(0.85f, 0.7f, 0.18f);

            const string msg = "Цепь БП восстановлена — электрозамок щитка снят! ✓";
            if (statusText != null) statusText.text = msg;
            PCRepairGameManager.Instance?.NotifyRepairProgress(msg);

            if (chestLidPivot != null)
            {
                if (_chestRoutine != null) StopCoroutine(_chestRoutine);
                _chestRoutine = StartCoroutine(OpenChestRoutine());
            }
        }

        private IEnumerator OpenChestRoutine()
        {
            Quaternion start = chestLidPivot.localRotation;
            float elapsed = 0f;
            const float dur = 0.6f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, elapsed / dur);
                chestLidPivot.localRotation = Quaternion.Slerp(start, _chestOpenRot, t);
                yield return null;
            }
            chestLidPivot.localRotation = _chestOpenRot;
            _chestRoutine = null;
        }

        private void LockRewards(bool locked)
        {
            if (unlockOnSolve == null) return;
            for (int i = 0; i < unlockOnSolve.Length; i++)
            {
                Grabbable g = unlockOnSolve[i];
                if (g == null) continue;

                Rigidbody body = g.GetComponent<Rigidbody>();
                if (locked)
                {
                    g.enabled = false;
                    if (body != null)
                    {
                        if (!body.isKinematic)
                        {
                            body.linearVelocity = Vector3.zero;
                            body.angularVelocity = Vector3.zero;
                        }
                        body.isKinematic = false;
                        body.useGravity = false;
                        body.constraints = RigidbodyConstraints.FreezeAll;
                    }
                }
                else
                {
                    if (body != null)
                    {
                        body.isKinematic = false;
                        body.constraints = RigidbodyConstraints.None;
                        body.useGravity = true;
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                    }
                    g.ForceDisableKinematicOnDrop = true;
                    g.enabled = true;
                }
            }
        }

        private void RefreshTargetGauges()
        {
            SeedDef seed = Seeds[_activeSeedIndex];
            SetVoltageBars(lockATargetBars, seed.TargetVA, BarBlueColor);
            SetRippleIndicator(lockATargetRipple, seed.MaxRA);
            SetVoltageBars(lockBTargetBars, seed.TargetVB, BarVoltageColor);
            SetRippleIndicator(lockBTargetRipple, seed.MaxRB);
        }

        private void ClearMeasuredGauges()
        {
            SetVoltageBars(cap1VoltageBars, 0, BarVoltageColor);
            SetVoltageBars(resMainVoltageBars, 0, BarVoltageColor);
            SetVoltageBars(lockAMeasuredBars, 0, BarBlueColor);
            SetVoltageBars(lockBMeasuredBars, 0, BarVoltageColor);
            SetRippleIndicator(cap1RippleRenderer, -1);
            SetRippleIndicator(resMainRippleRenderer, -1);
            SetRippleIndicator(lockAMeasuredRipple, -1);
            SetRippleIndicator(lockBMeasuredRipple, -1);
            ApplyRendererColor(lockARingRenderer, BarOffColor, 0.1f);
            ApplyRendererColor(lockBRingRenderer, BarOffColor, 0.1f);
        }

        private void ApplyMeasuredVisuals(CircuitEvalResult eval)
        {
            SetVoltageBars(cap1VoltageBars, eval.AfterCap1.Alive ? eval.AfterCap1.Voltage : 0, BarVoltageColor);
            SetRippleIndicator(cap1RippleRenderer, eval.AfterCap1.Alive ? eval.AfterCap1.Ripple : 3);
            SetVoltageBars(resMainVoltageBars, eval.AfterResMain.Alive ? eval.AfterResMain.Voltage : 0, BarVoltageColor);
            SetRippleIndicator(resMainRippleRenderer, eval.AfterResMain.Alive ? eval.AfterResMain.Ripple : 3);

            SetVoltageBars(lockAMeasuredBars, eval.BlueOut.Alive ? eval.BlueOut.Voltage : 0, eval.LockAOk ? BarOkColor : BarFailColor);
            SetRippleIndicator(lockAMeasuredRipple, eval.BlueOut.Alive ? eval.BlueOut.Ripple : 3);
            ApplyRendererColor(lockARingRenderer, eval.LockAOk ? BarOkColor : BarFailColor, eval.LockAOk ? 1.6f : 1.0f);

            SetVoltageBars(lockBMeasuredBars, eval.AmberOut.Alive ? eval.AmberOut.Voltage : 0, eval.LockBOk ? BarOkColor : BarFailColor);
            SetRippleIndicator(lockBMeasuredRipple, eval.AmberOut.Alive ? eval.AmberOut.Ripple : 3);
            ApplyRendererColor(lockBRingRenderer, eval.LockBOk ? BarOkColor : BarFailColor, eval.LockBOk ? 1.6f : 1.0f);
        }

        private void UpdateChestLed()
        {
            Color col = IsSolved ? BarOkColor : new Color(0.95f, 0.30f, 0.20f, 1f);
            ApplyRendererColor(lockLedRenderer, col, IsSolved ? 2.0f : 0.8f);
        }

        private void SetVoltageBars(Renderer[] bars, int count, Color activeColor)
        {
            if (bars == null) return;
            int clamped = Mathf.Clamp(count, 0, bars.Length);
            for (int i = 0; i < bars.Length; i++)
            {
                bool lit = i < clamped;
                ApplyRendererColor(bars[i], lit ? activeColor : BarOffColor, lit ? 1.35f : 0f);
            }
        }

        private void SetRippleIndicator(Renderer rend, int ripple)
        {
            if (rend == null) return;
            Text digitTxt = rend.GetComponentInChildren<Text>(true);
            if (ripple < 0)
            {
                ApplyRendererColor(rend, BarOffColor, 0f);
                if (digitTxt != null) digitTxt.text = string.Empty;
                return;
            }
            int clamped = Mathf.Clamp(ripple, 0, 3);
            Color c;
            switch (clamped)
            {
                case 0: c = Ripple0Color; break;
                case 1: c = Ripple1Color; break;
                case 2: c = Ripple2Color; break;
                default: c = Ripple3Color; break;
            }
            ApplyRendererColor(rend, c, 1.25f);
            if (digitTxt != null)
            {
                digitTxt.text = clamped.ToString();
                digitTxt.color = clamped <= 1 ? new Color(0.06f, 0.08f, 0.10f) : Color.white;
            }
        }

        private void ApplyRendererColor(Renderer r, Color c, float emissionBoost)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            _mpb.SetColor(EmissionColorId, c * emissionBoost);
            r.SetPropertyBlock(_mpb);
        }

        private void EmitSparksAt(Transform t)
        {
            if (t == null) return;
            EmitSparksAt(t.position);
        }

        private void EmitSparksAt(Vector3 pos)
        {
            if (failSparks == null) return;
            failSparks.transform.position = pos;
            failSparks.Emit(18);
        }

        private void HidePulseOrbs()
        {
            if (pulseOrbMain != null) pulseOrbMain.gameObject.SetActive(false);
            if (pulseOrbBlue != null) pulseOrbBlue.gameObject.SetActive(false);
            if (pulseOrbAmber != null) pulseOrbAmber.gameObject.SetActive(false);
        }

        private void AttachButtonTriggers()
        {
            if (testButtonCaps == null) return;
            for (int i = 0; i < testButtonCaps.Length; i++)
            {
                Transform cap = testButtonCaps[i];
                if (cap == null) continue;
                Transform parent = cap.parent;
                VRPsuTestButtonTrigger existing = parent != null
                    ? parent.GetComponentInChildren<VRPsuTestButtonTrigger>(true)
                    : cap.GetComponent<VRPsuTestButtonTrigger>();
                if (existing != null)
                {
                    existing.Init(this);
                }
                else
                {
                    VRPsuTestButtonTrigger trig = cap.gameObject.AddComponent<VRPsuTestButtonTrigger>();
                    trig.Init(this);
                }
            }
        }

        private void HandlePcButtonInput()
        {
            if (_isPulsing || IsSolved || testButtonCaps == null || testButtonCaps.Length == 0) return;
            if (!WasButtonInteractPressed()) return;

            Camera cam = Camera.main;
            if (cam == null) return;
            Ray ray = new Ray(cam.transform.position, cam.transform.forward);

            for (int i = 0; i < testButtonCaps.Length; i++)
            {
                Transform cap = testButtonCaps[i];
                if (cap == null) continue;
                float dist = Vector3.Distance(cam.transform.position, cap.position);
                if (dist > pcInteractRadius) continue;

                float proj = Vector3.Dot(cap.position - ray.origin, ray.direction);
                if (proj < 0f || proj > pcInteractRadius) continue;

                Vector3 closest = ray.origin + ray.direction * proj;
                if (Vector3.Distance(closest, cap.position) <= 0.11f)
                {
                    TriggerTestPulse();
                    return;
                }
            }
        }

        private void CacheTrayHomes()
        {
            if (_trayHomesCached) return;
            CacheGroupHomes(resistorParts, out _resTrayPos, out _resTrayRot, out _resTrayParent);
            CacheGroupHomes(capacitorParts, out _capTrayPos, out _capTrayRot, out _capTrayParent);
            _trayHomesCached = true;
        }

        private static void CacheGroupHomes(
            VRPsuComponentPart[] parts,
            out Vector3[] pos,
            out Quaternion[] rot,
            out Transform[] parents)
        {
            int len = parts != null ? parts.Length : 0;
            pos = new Vector3[len];
            rot = new Quaternion[len];
            parents = new Transform[len];
            for (int i = 0; i < len; i++)
            {
                if (parts[i] == null) continue;
                pos[i] = parts[i].transform.position;
                rot[i] = parts[i].transform.rotation;
                parents[i] = parts[i].transform.parent;
            }
        }

        private static void ApplyPartGroupSeed(
            VRPsuComponentPart[] parts,
            int[] ratings,
            bool[] burnt,
            Vector3[] homePos,
            Quaternion[] homeRot,
            Transform[] homeParents,
            bool shuffle)
        {
            if (parts == null || parts.Length == 0) return;
            int n = parts.Length;
            int[] slotOrder = new int[n];
            for (int i = 0; i < n; i++) slotOrder[i] = i;

            if (shuffle && n > 1)
            {
                for (int i = n - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    int tmp = slotOrder[i];
                    slotOrder[i] = slotOrder[j];
                    slotOrder[j] = tmp;
                }
            }

            for (int i = 0; i < n; i++)
            {
                VRPsuComponentPart p = parts[i];
                if (p == null) continue;

                int r = (ratings != null && i < ratings.Length) ? ratings[i] : 1;
                bool b = burnt != null && i < burnt.Length && burnt[i];
                p.ApplySeedSpec(r, b);

                int homeIdx = slotOrder[i];
                if (homePos != null && homeIdx < homePos.Length)
                {
                    p.ConfigureTrayHome(homePos[homeIdx], homeRot[homeIdx], homeParents[homeIdx]);
                    p.ReturnToTray();
                }
            }
        }

        private void SubscribeSlotsAndRouters(bool subscribe)
        {
            if (subscribe)
            {
                if (solder1 != null) solder1.OnRouterChanged += OnCircuitChanged;
                if (solder2 != null) solder2.OnRouterChanged += OnCircuitChanged;
                if (slotCap1 != null) slotCap1.OnSlotStateChanged += OnSlotChanged;
                if (slotResMain != null) slotResMain.OnSlotStateChanged += OnSlotChanged;
                if (slotResA != null) slotResA.OnSlotStateChanged += OnSlotChanged;
                if (slotCapB != null) slotCapB.OnSlotStateChanged += OnSlotChanged;
            }
            else
            {
                if (solder1 != null) solder1.OnRouterChanged -= OnCircuitChanged;
                if (solder2 != null) solder2.OnRouterChanged -= OnCircuitChanged;
                if (slotCap1 != null) slotCap1.OnSlotStateChanged -= OnSlotChanged;
                if (slotResMain != null) slotResMain.OnSlotStateChanged -= OnSlotChanged;
                if (slotResA != null) slotResA.OnSlotStateChanged -= OnSlotChanged;
                if (slotCapB != null) slotCapB.OnSlotStateChanged -= OnSlotChanged;
            }
        }

        private void OnCircuitChanged(VRPsuSolderRouter router)
        {
            if (!IsSolved) ClearMeasuredGauges();
        }

        private void OnSlotChanged(VRPsuComponentSlot slot)
        {
            if (!IsSolved) ClearMeasuredGauges();
        }

        private static PsuPartInfo ReadSlotPart(VRPsuComponentSlot slot)
        {
            if (slot == null || !slot.IsOccupied) return default;
            VRPsuComponentPart p = slot.SeatedPart;
            return new PsuPartInfo(true, p.RatingValue, p.IsBurnt);
        }

        private static IEnumerator MoveOrbSegment(Transform orb, Transform a, Transform b, float dur)
        {
            if (a == null || b == null) yield break;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                orb.position = Vector3.Lerp(a.position, b.position, Mathf.Clamp01(t / dur));
                yield return null;
            }
            orb.position = b.position;
        }

        private static Vector3 SamplePolyline(Transform[] pts, float u)
        {
            if (pts == null || pts.Length == 0) return Vector3.zero;
            if (pts.Length == 1) return pts[0] != null ? pts[0].position : Vector3.zero;

            float scaled = Mathf.Clamp01(u) * (pts.Length - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), pts.Length - 2);
            float localT = scaled - idx;
            Vector3 p0 = pts[idx] != null ? pts[idx].position : Vector3.zero;
            Vector3 p1 = pts[idx + 1] != null ? pts[idx + 1].position : p0;
            return Vector3.Lerp(p0, p1, localT);
        }

        private static string BuildFailureMessage(CircuitEvalResult eval)
        {
            if (eval.OpenAtSolder1) return "Обрыв: не припаян входной мост (S1)!";
            if (eval.ShortAtCap1) return "КЗ на конденсаторе C1! Замени деталь.";
            if (eval.OpenAtResMain) return "Обрыв на главном резисторе!";
            if (!eval.AfterResMain.Alive) return "Просадка до 0V на главном резисторе!";
            if (eval.OpenAtSolder2) return "Обрыв: не припаян распределитель (S2)!";
            if (eval.OverloadBlue) return "Перегрузка (>5V) на синей ветке (A)!";
            if (eval.OverloadAmber) return "Перегрузка (>5V) на янтарной ветке (B)!";
            if (eval.OpenAtResA) return "Обрыв на резисторе ветки A!";
            if (eval.ShortAtCapB) return "КЗ на конденсаторе ветки B!";
            if (!eval.LockAOk && !eval.LockBOk) return "Несовпадение на обоих замках (A и B).";
            if (!eval.LockAOk) return "Замок A: проверь напряжение или пульсации.";
            if (!eval.LockBOk) return "Замок B: проверь напряжение или пульсации.";
            return "Цепь не прошла тест.";
        }

        private static bool WasButtonInteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
            return false;
        }
    }
}
