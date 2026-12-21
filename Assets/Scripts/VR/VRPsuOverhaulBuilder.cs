using System;
using System.Collections.Generic;
using BNG;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Idempotent runtime (and manual Editor menu) builder for the 3-system overhaul:
    /// 1. Multi-plane PSU Stabilizer Puzzle ("Двухшинный Стабилизатор") replacing old wall switch puzzle.
    /// 2. Finger-Probe + Pomogator multimeter (removing old physical multimeter & shelf & Pomogator slot).
    /// 3. Post-Repair Cleanup: Reverse Teleport Portal inside PC + Workshop Trash Tray + FOD manager.
    /// NEVER auto-modifies or auto-saves SampleScene.unity in Editor!
    /// </summary>
    public static class VRPsuOverhaulBuilder
    {
        private static bool _hooked;
        private const string StabilizerRootName = "PSU_Stabilizer_Puzzle_Root";
        private const string ReversePortalName = "VR_Reverse_Teleport_Portal";
        private const string TrashTrayName = "Workshop_Trash_Tray";

        private static readonly List<Material> _runtimeMaterials = new List<Material>();
        private static readonly List<Texture2D> _runtimeTextures = new List<Texture2D>();
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeAfterSceneLoad()
        {
            if (!_hooked)
            {
                _hooked = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            TryBuildIfNeeded();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryBuildIfNeeded();
        }

        public static void TryBuildIfNeeded()
        {
            var mgr = PCRepairGameManager.Instance;
            if (mgr == null) return;
            if (GameObject.Find(StabilizerRootName) != null && mgr.CleanupManager != null) return;
            BuildAll(destroyExistingImmediate: false);
        }

        public static bool BuildAll(bool destroyExistingImmediate)
        {
            var mgr = PCRepairGameManager.Instance ?? UnityEngine.Object.FindFirstObjectByType<PCRepairGameManager>();
            if (mgr == null)
            {
                Debug.LogWarning("[VRPsuOverhaulBuilder] PCRepairGameManager not found in scene.");
                return false;
            }

            // Capture chest references from legacy VRCircuitSwitchPuzzle before disabling it
            Transform chestLidPivot = null;
            Vector3 chestOpenEuler = new Vector3(105f, 0f, 0f);
            Collider chestBlocker = null;
            Grabbable[] unlockOnSolve = new Grabbable[0];
            Renderer lockLed = null;

            var legacyPuzzle = UnityEngine.Object.FindFirstObjectByType<VRCircuitSwitchPuzzle>(FindObjectsInactive.Include);
            if (legacyPuzzle != null)
            {
                chestLidPivot = legacyPuzzle.ChestLidPivot;
                chestOpenEuler = legacyPuzzle.ChestOpenEulerOffset;
                chestBlocker = legacyPuzzle.ChestBlockerCollider;
                unlockOnSolve = legacyPuzzle.UnlockOnSolve ?? new Grabbable[0];
                lockLed = legacyPuzzle.LockLedRenderer;
                legacyPuzzle.enabled = false;
                legacyPuzzle.gameObject.SetActive(false);
            }

            // Remove old physical multimeter & shelf & Pomogator slot
            DisableByName("VR_Tool_Multimeter");
            DisableByName("PSU_Multimeter_Shelf");
            DisableByName("Grapple_Anchor_CPU_Cooler_Top");
            DisableByName("CoinSpawn_5_OnCPUCoolerTop");
            var oldMultimeter = UnityEngine.Object.FindFirstObjectByType<VRMultimeterTool>(FindObjectsInactive.Include);
            if (oldMultimeter != null)
            {
                var g = oldMultimeter.GetComponent<Grabbable>();
                if (g != null && g.BeingHeld) g.DropItem(false, true);
                oldMultimeter.gameObject.SetActive(false);
            }

            var pomogator = UnityEngine.Object.FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
            if (pomogator != null)
            {
                pomogator.RemoveMultimeterSlot();
            }

            // Clean up previous instances & cached runtime materials for idempotency
            DestroyExisting(StabilizerRootName, destroyExistingImmediate);
            DestroyExisting(ReversePortalName, destroyExistingImmediate);
            DestroyExisting(TrashTrayName, destroyExistingImmediate);
            for (int i = 0; i < _runtimeMaterials.Count; i++)
            {
                if (_runtimeMaterials[i] != null) DestroyObj(_runtimeMaterials[i], destroyExistingImmediate);
            }
            _runtimeMaterials.Clear();
            for (int i = 0; i < _runtimeTextures.Count; i++)
            {
                if (_runtimeTextures[i] != null) DestroyObj(_runtimeTextures[i], destroyExistingImmediate);
            }
            _runtimeTextures.Clear();

            // Clean shared materials (zero PointLights added so Sealed Order darkness stays intact!)
            var mSteel = MakeMat("Mat_Stab_Steel", new Color(0.16f, 0.19f, 0.23f), 0.35f, 0.24f);
            var mPanel = MakeMat("Mat_Stab_Panel", new Color(0.11f, 0.14f, 0.18f), 0.18f, 0.18f);
            var mPcb = MakeMat("Mat_Stab_Pcb", new Color(0.06f, 0.28f, 0.24f), 0.08f, 0.20f);
            var mCopper = MakeMat("Mat_Stab_Copper", new Color(0.86f, 0.49f, 0.21f), 0.65f, 0.32f);
            var mGold = MakeMat("Mat_Stab_Gold", new Color(0.98f, 0.80f, 0.22f), 0.60f, 0.36f, new Color(0.98f, 0.76f, 0.16f) * 0.45f);
            var mSilver = MakeMat("Mat_Stab_Silver", new Color(0.82f, 0.86f, 0.92f), 0.65f, 0.38f);
            var mGlass = MakeGlassMat("Mat_Stab_Glass", new Color(0.32f, 0.75f, 0.96f, 0.28f));
            var mBlueBus = MakeMat("Mat_Stab_BlueBus", new Color(0.16f, 0.58f, 0.98f), 0.15f, 0.26f, new Color(0.14f, 0.56f, 1.0f) * 0.55f);
            var mAmberBus = MakeMat("Mat_Stab_AmberBus", new Color(0.98f, 0.64f, 0.12f), 0.15f, 0.26f, new Color(1.0f, 0.60f, 0.10f) * 0.55f);
            var mCeramic = MakeMat("Mat_Stab_ResCeramic", new Color(0.78f, 0.72f, 0.56f), 0.08f, 0.20f);
            var mCapBody = MakeMat("Mat_Stab_CapBody", new Color(0.16f, 0.28f, 0.46f), 0.12f, 0.26f);
            var mResMats = new[]
            {
                MakeMat("Mat_Stab_Res_1V_Green", VRPsuComponentPart.GetNominalColor(PsuPartKind.Resistor, 1), 0.08f, 0.20f),
                MakeMat("Mat_Stab_Res_2V_Yellow", VRPsuComponentPart.GetNominalColor(PsuPartKind.Resistor, 2), 0.08f, 0.20f),
                MakeMat("Mat_Stab_Res_3V_Red", VRPsuComponentPart.GetNominalColor(PsuPartKind.Resistor, 3), 0.08f, 0.20f)
            };
            var mCapMats = new[]
            {
                MakeMat("Mat_Stab_Cap_1R_Cyan", VRPsuComponentPart.GetNominalColor(PsuPartKind.Capacitor, 1), 0.12f, 0.26f),
                MakeMat("Mat_Stab_Cap_2R_Blue", VRPsuComponentPart.GetNominalColor(PsuPartKind.Capacitor, 2), 0.12f, 0.26f),
                MakeMat("Mat_Stab_Cap_3R_Violet", VRPsuComponentPart.GetNominalColor(PsuPartKind.Capacitor, 3), 0.12f, 0.26f)
            };
            var mGreenBtn = MakeMat("Mat_Stab_TestBtn", new Color(0.18f, 0.92f, 0.48f), 0.15f, 0.28f, new Color(0.18f, 0.92f, 0.48f) * 0.75f);
            var mLedOff = MakeMat("Mat_Stab_LedOff", new Color(0.16f, 0.18f, 0.22f), 0.10f, 0.30f);
            var mGhost = MakeGlassMat("Mat_Stab_Ghost", new Color(0.28f, 0.88f, 1.0f, 0.34f));
            var mPortalRing = MakeMat("Mat_RevPortal_Ring", new Color(1.0f, 0.54f, 0.14f), 0.20f, 0.32f, new Color(1.0f, 0.50f, 0.10f) * 1.1f);
            var mOrbMain = MakeMat("Mat_Stab_OrbMain", new Color(0.98f, 0.86f, 0.22f), 0.08f, 0.28f, new Color(1.0f, 0.88f, 0.20f) * 2.2f);
            var mOrbBlue = MakeMat("Mat_Stab_OrbBlue", new Color(0.24f, 0.86f, 1.0f), 0.08f, 0.28f, new Color(0.20f, 0.86f, 1.0f) * 2.4f);
            var mOrbAmber = MakeMat("Mat_Stab_OrbAmber", new Color(1.0f, 0.68f, 0.14f), 0.08f, 0.28f, new Color(1.0f, 0.66f, 0.12f) * 2.4f);

            // ============================================================
            // 1. MULTI-PLANE PSU STABILIZER PUZZLE ("Двухшинный Стабилизатор")
            // ============================================================
            var root = new GameObject(StabilizerRootName);
            var puzzle = root.AddComponent<VRPsuStabilizerPuzzle>();

            // Common fail spark emitter
            var failSparks = CreateSparks(root.transform, "Stabilizer_Fail_Sparks", new Vector3(-13.4f, 1.2f, -30.6f), new Color(1.0f, 0.45f, 0.12f));
            var solderSparks1 = CreateSparks(root.transform, "Solder1_Sparks", new Vector3(-20.4f, 1.45f, -29.2f), new Color(1.0f, 0.72f, 0.20f));
            var solderSparks2 = CreateSparks(root.transform, "Solder2_Sparks", new Vector3(-12.3f, 1.15f, -30.9f), new Color(1.0f, 0.72f, 0.20f));

            // --- PLANE 1: WEST WALL (Primary Rectifier, LEFT-TO-RIGHT when facing -X!) ---
            // Euler(0, 90, 0): local +X = South (Viewer LEFT), local -X = North (Viewer RIGHT), local +Z = East (into room)
            var west = new GameObject("Plane1_West_Rectifier");
            west.transform.SetParent(root.transform, false);
            west.transform.position = new Vector3(-20.52f, 1.40f, -28.60f);
            west.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            CreateBox(west.transform, "West_Backboard", Vector3.zero, new Vector3(3.8f, 1.65f, 0.18f), mPanel, true, destroyExistingImmediate);
            CreateBox(west.transform, "West_Frame_Trim", new Vector3(0f, 0.85f, 0.08f), new Vector3(3.86f, 0.08f, 0.24f), mCopper, false, destroyExistingImmediate);

            // Clean 90°-elbow copper feeder from PSU_Transformer_Core (X=-19.90, Z=-31.70) into Viewer LEFT of West Panel
            CreateBeam(root.transform, "Transformer_Feeder_X", new Vector3(-19.90f, 1.40f, -31.70f), new Vector3(-20.41f, 1.40f, -31.70f), 0.12f, mCopper, destroyExistingImmediate);
            CreateJoint(root.transform, "Transformer_Feeder_Joint", new Vector3(-20.41f, 1.40f, -31.70f), 0.12f, mCopper, destroyExistingImmediate);
            CreateBeam(root.transform, "Transformer_Feeder_Z", new Vector3(-20.41f, 1.40f, -31.70f), new Vector3(-20.41f, 1.40f, -30.18f), 0.12f, mCopper, destroyExistingImmediate);

            // Vertical feeder rail splitting into HI & LO coils on Viewer LEFT (local +X = +1.30)
            CreateBox(west.transform, "West_Trace_InVert", new Vector3(1.58f, 0.01f, 0.11f), new Vector3(0.08f, 0.78f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_InHI", new Vector3(1.44f, 0.36f, 0.11f), new Vector3(0.28f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_InLO", new Vector3(1.44f, -0.34f, 0.11f), new Vector3(0.28f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);

            // HI coil (5 rings) & LO coil (4 rings)
            for (int r = 0; r < 5; r++)
            {
                CreateCyl(west.transform, $"Coil_HI_{r}", new Vector3(1.26f, 0.36f + (r - 2) * 0.07f, 0.20f), new Vector3(0.32f, 0.024f, 0.32f), mCopper, false, destroyExistingImmediate);
            }
            for (int r = 0; r < 4; r++)
            {
                CreateCyl(west.transform, $"Coil_LO_{r}", new Vector3(1.26f, -0.34f + (r - 1.5f) * 0.07f, 0.20f), new Vector3(0.24f, 0.022f, 0.24f), mCopper, false, destroyExistingImmediate);
            }
            CreateBadgeWorld(west.transform, "Sym_HI", "5V ⚡⚡⚡", new Vector3(1.26f, 0.67f, 0.14f), Quaternion.Euler(0f, 180f, 0f), 24, new Color(1.0f, 0.42f, 0.16f));
            CreateBadgeWorld(west.transform, "Sym_LO", "4V ⚡⚡", new Vector3(1.26f, -0.04f, 0.14f), Quaternion.Euler(0f, 180f, 0f), 24, new Color(1.0f, 0.78f, 0.18f));

            // Raised copper split traces leading into & out of Solder_1 pads (Viewer LEFT-MID, local x = +0.58)
            CreateBox(west.transform, "West_Trace_HI_Pre", new Vector3(0.92f, 0.36f, 0.11f), new Vector3(0.46f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_LO_Pre", new Vector3(0.92f, -0.34f, 0.11f), new Vector3(0.46f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_HI_Post", new Vector3(0.32f, 0.36f, 0.11f), new Vector3(0.32f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_LO_Post", new Vector3(0.32f, -0.34f, 0.11f), new Vector3(0.32f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_MergeVert", new Vector3(0.16f, 0.01f, 0.11f), new Vector3(0.08f, 0.77f, 0.04f), mCopper, false, destroyExistingImmediate);
            CreateBox(west.transform, "West_Trace_ToCap", new Vector3(-0.11f, -0.24f, 0.11f), new Vector3(0.54f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);

            var solder1 = BuildSolderRouter(
                west.transform, "Solder_1_Winding", "Solder_1",
                new Vector3(0.58f, 0.36f, 0.16f),
                new Vector3(0.58f, -0.34f, 0.16f),
                mCopper, mSilver, mGold, solderSparks1, destroyExistingImmediate);

            // Cap_1 vertical screw-in shelf bracket (Viewer RIGHT-MID, local x = -0.38)
            CreateBox(west.transform, "Cap1_Bracket", new Vector3(-0.38f, -0.24f, 0.36f), new Vector3(0.66f, 0.12f, 0.62f), mSteel, true, destroyExistingImmediate);
            var cap1Slot = BuildComponentSlot(
                west.transform, "Slot_Cap_1", "Cap_1", PsuSlotKind.ScrewInCapacitor,
                new Vector3(-0.38f, -0.14f, 0.40f), mCopper, mGhost, destroyExistingImmediate);

            // Copper trace from Cap_1 to drop corner (Viewer RIGHT, local x = -1.35, y = -0.24 -> world Y = 1.16)
            CreateBox(west.transform, "West_Trace_FromCap", new Vector3(-0.865f, -0.24f, 0.11f), new Vector3(0.97f, 0.07f, 0.04f), mCopper, false, destroyExistingImmediate);

            // Cap_1 output gauges cleanly ABOVE copper busbar & drop pipe
            var cap1VBars = CreateVoltageBars(west.transform, "Cap1_VBars", new Vector3(-1.35f, -0.02f, 0.14f), mLedOff, destroyExistingImmediate);
            var cap1Rip = CreateRippleIndicator(west.transform, "Cap1_Ripple", new Vector3(-1.35f, 0.60f, 0.14f), mLedOff, destroyExistingImmediate);

            // --- FLOOR CONDUIT 1 (West right edge -> clean 90° bends -> Central Island West edge at Z = -30.86) ---
            CreateJoint(root.transform, "Conduit_West_DropJoint", new Vector3(-20.41f, 1.16f, -27.25f), 0.10f, mCopper, destroyExistingImmediate);
            CreateBeam(root.transform, "Conduit_West_Drop", new Vector3(-20.41f, 1.16f, -27.25f), new Vector3(-20.41f, 0.12f, -27.25f), 0.10f, mCopper, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Conduit_West_J0", new Vector3(-20.41f, 0.12f, -27.25f), 0.22f, mCopper, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Conduit_West_Run1",
                new Vector3(-20.41f, 0.12f, -27.25f), new Vector3(-16.00f, 0.12f, -27.25f), 0.22f, mCopper, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Conduit_West_J1", new Vector3(-16.00f, 0.12f, -27.25f), 0.22f, mCopper, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Conduit_West_Run2",
                new Vector3(-16.00f, 0.12f, -27.25f), new Vector3(-16.00f, 0.12f, -30.86f), 0.22f, mCopper, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Conduit_West_J2", new Vector3(-16.00f, 0.12f, -30.86f), 0.22f, mCopper, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Conduit_West_Run3",
                new Vector3(-16.00f, 0.12f, -30.86f), new Vector3(-14.70f, 0.12f, -30.86f), 0.22f, mCopper, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Conduit_West_J3", new Vector3(-14.70f, 0.12f, -30.86f), 0.22f, mCopper, mGlass, destroyExistingImmediate);

            // --- PLANE 2: CENTRAL TRANSFORMER ISLAND ---
            var center = new GameObject("Plane2_Central_Island");
            center.transform.SetParent(root.transform, false);
            center.transform.position = new Vector3(-13.4f, 0.08f, -30.6f);

            CreateBox(center.transform, "Island_Pedestal", new Vector3(0f, 0.42f, 0f), new Vector3(2.45f, 0.84f, 1.95f), mSteel, true, destroyExistingImmediate);
            CreateBox(center.transform, "Island_Top_Plate", new Vector3(0f, 0.88f, 0f), new Vector3(2.55f, 0.10f, 2.05f), mPcb, true, destroyExistingImmediate);
            CreateBox(center.transform, "Island_Trim_Front", new Vector3(0f, 0.90f, 1.03f), new Vector3(2.55f, 0.06f, 0.05f), mCopper, false, destroyExistingImmediate);

            // Copper entry riser & aligned main bus on one exact Z line (local z = -0.26, world Z = -30.86)
            CreateBeam(root.transform, "Center_Entry_Rise", new Vector3(-14.70f, 0.12f, -30.86f), new Vector3(-14.70f, 1.025f, -30.86f), 0.09f, mCopper, destroyExistingImmediate);
            CreateJoint(root.transform, "Center_Entry_Joint", new Vector3(-14.70f, 1.025f, -30.86f), 0.09f, mCopper, destroyExistingImmediate);
            CreateBox(center.transform, "Center_Trace_In", new Vector3(-1.03f, 0.945f, -0.26f), new Vector3(0.54f, 0.03f, 0.07f), mCopper, false, destroyExistingImmediate);
            CreateBox(center.transform, "Center_Trace_Mid", new Vector3(-0.135f, 0.945f, -0.26f), new Vector3(0.69f, 0.03f, 0.07f), mCopper, false, destroyExistingImmediate);
            CreateBox(center.transform, "Center_Trace_BoostOutA", new Vector3(0.91f, 1.38f, -0.08f), new Vector3(0.34f, 0.06f, 0.06f), mBlueBus, false, destroyExistingImmediate);
            CreateBox(center.transform, "Center_Trace_BoostOutB", new Vector3(0.91f, 1.10f, -0.44f), new Vector3(0.34f, 0.06f, 0.06f), mAmberBus, false, destroyExistingImmediate);

            // 6-slot Diagnostic Parts Tray on the North half (3 healthy resistors + 3 healthy capacitors, color-coded!)
            CreateBox(center.transform, "Diagnostic_Parts_Tray", new Vector3(-0.22f, 0.95f, 0.46f), new Vector3(1.88f, 0.05f, 0.88f), mPanel, true, destroyExistingImmediate);

            // Diegetic Legend Placard beside the parts tray (faces North entrance)
            CreateLegendPlacard(center.transform, new Vector3(1.00f, 1.12f, 0.56f), Quaternion.Euler(28f, 180f, 0f), mPanel, mCopper, destroyExistingImmediate);

            var resistors = new VRPsuComponentPart[3];
            var capacitors = new VRPsuComponentPart[3];
            for (int i = 0; i < 3; i++)
            {
                float x = -0.82f + i * 0.56f;
                Vector3 rPos = new Vector3(-13.4f + x, 1.13f, -30.6f + 0.66f);
                resistors[i] = BuildComponentPart(root.transform, $"PSU_Part_R{i}", PsuPartKind.Resistor, i + 1, false, rPos, mResMats[i] ?? mCeramic, mCopper, destroyExistingImmediate);
                Vector3 cPos = new Vector3(-13.4f + x, 1.21f, -30.6f + 0.26f);
                capacitors[i] = BuildComponentPart(root.transform, $"PSU_Part_C{i}", PsuPartKind.Capacitor, i + 1, false, cPos, mCapMats[i] ?? mCapBody, mCopper, destroyExistingImmediate);
            }

            // Res_Main clip slot (aligned on local z = -0.26)
            var resMainSlot = BuildComponentSlot(
                center.transform, "Slot_Res_Main", "Res_Main", PsuSlotKind.ResistorClips,
                new Vector3(-0.62f, 0.98f, -0.26f), mCopper, mGhost, destroyExistingImmediate);

            // Res_Main gauge backing post & cleanly separated V bars + ripple indicator
            CreateBox(center.transform, "ResMain_Gauge_Post", new Vector3(-0.14f, 1.38f, -0.42f), new Vector3(0.26f, 0.90f, 0.05f), mSteel, false, destroyExistingImmediate);
            var rmVBars = CreateVoltageBars(center.transform, "ResMain_VBars", new Vector3(-0.14f, 1.06f, -0.38f), mLedOff, destroyExistingImmediate);
            var rmRip = CreateRippleIndicator(center.transform, "ResMain_Ripple", new Vector3(-0.14f, 1.68f, -0.38f), mLedOff, destroyExistingImmediate);

            // Booster coil housing (+2V, +1R) on local z = -0.26 with two-sided readable label plate
            CreateBox(center.transform, "Booster_Housing", new Vector3(0.48f, 1.15f, -0.26f), new Vector3(0.54f, 0.44f, 0.54f), mGlass, false, destroyExistingImmediate);
            CreateCyl(center.transform, "Booster_Coil", new Vector3(0.48f, 1.15f, -0.26f), new Vector3(0.28f, 0.16f, 0.28f), mCopper, false, destroyExistingImmediate);
            CreateBox(center.transform, "Sym_Booster_Plate", new Vector3(0.48f, 1.47f, -0.26f), new Vector3(0.44f, 0.11f, 0.025f), mPanel, false, destroyExistingImmediate);
            CreateBadgeWorld(center.transform, "Sym_Booster_S", "+2V  +1R", new Vector3(0.48f, 1.47f, -0.28f), Quaternion.identity, 26, new Color(1.0f, 0.85f, 0.25f));
            CreateBadgeWorld(center.transform, "Sym_Booster_N", "+2V  +1R", new Vector3(0.48f, 1.47f, -0.24f), Quaternion.Euler(0f, 180f, 0f), 26, new Color(1.0f, 0.85f, 0.25f));

            // Solder_2 mounted cleanly on a vertical backboard at East end of South deck (clear of Legend placard)
            var solder2Panel = new GameObject("Solder2_Panel");
            solder2Panel.transform.SetParent(center.transform, false);
            solder2Panel.transform.localPosition = new Vector3(1.12f, 1.24f, -0.26f);
            solder2Panel.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // local +Z = East, +X = South, -X = North
            CreateBox(solder2Panel.transform, "Solder2_Backboard", Vector3.zero, new Vector3(0.76f, 0.62f, 0.10f), mPanel, true, destroyExistingImmediate);

            var solder2 = BuildSolderRouter(
                solder2Panel.transform, "Solder_2_Booster", "Solder_2",
                new Vector3(-0.18f, 0.14f, 0.07f), // PAD_A -> UP (Blue Arch), world (-12.21, 1.46, -30.68)
                new Vector3(0.18f, -0.14f, 0.07f), // PAD_B -> DOWN (Amber Floor), world (-12.21, 1.18, -31.04)
                mCopper, mSilver, mGold, solderSparks2, destroyExistingImmediate);
            CreateBadgeWorld(solder2Panel.transform, "Sym_PadA", "▲", new Vector3(0.0f, 0.14f, 0.075f), Quaternion.Euler(0f, 180f, 0f), 32, new Color(0.25f, 0.82f, 1.0f));
            CreateBadgeWorld(solder2Panel.transform, "Sym_PadB", "▼", new Vector3(0.0f, -0.14f, 0.075f), Quaternion.Euler(0f, 180f, 0f), 32, new Color(1.0f, 0.68f, 0.16f));

            // Center TEST Button (recessed collar + ▶ icon)
            var centerBtn = CreateTestButton(center.transform, "Center_Test_Button", new Vector3(-1.02f, 1.04f, -0.68f), Quaternion.identity, mGreenBtn, mSteel, destroyExistingImmediate);

            // --- OVERHEAD BLUE ARCH (Line A: Pad_0 top -> Y=3.55 -> North Z=-29.30 -> East FAR LEFT) ---
            CreateGlassConduit(root.transform, "Blue_Arch_Rise", new Vector3(-12.21f, 1.56f, -30.68f), new Vector3(-12.21f, 3.55f, -30.68f), 0.18f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Blue_Arch_J0", new Vector3(-12.21f, 3.55f, -30.68f), 0.18f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Blue_Arch_ShiftZ", new Vector3(-12.21f, 3.55f, -30.68f), new Vector3(-12.21f, 3.55f, -29.30f), 0.18f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Blue_Arch_J1", new Vector3(-12.21f, 3.55f, -29.30f), 0.20f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Blue_Arch_Span", new Vector3(-12.21f, 3.55f, -29.30f), new Vector3(-7.05f, 3.55f, -29.30f), 0.20f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Blue_Arch_J2", new Vector3(-7.05f, 3.55f, -29.30f), 0.20f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Blue_Arch_Drop", new Vector3(-7.05f, 3.55f, -29.30f), new Vector3(-7.05f, 1.86f, -29.30f), 0.18f, mBlueBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Blue_Arch_J3", new Vector3(-7.05f, 1.86f, -29.30f), 0.18f, mBlueBus, mGlass, destroyExistingImmediate);

            // --- FLOOR AMBER CHANNEL (Line B: Pad_1 bottom -> Y=0.12 -> North Z=-29.30 -> East FAR LEFT) ---
            CreateBeam(root.transform, "Amber_Drop", new Vector3(-12.21f, 1.08f, -31.04f), new Vector3(-12.21f, 0.12f, -31.04f), 0.10f, mAmberBus, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Amber_Floor_J0", new Vector3(-12.21f, 0.12f, -31.04f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Amber_Floor_Run1", new Vector3(-12.21f, 0.12f, -31.04f), new Vector3(-9.50f, 0.12f, -31.04f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Amber_Floor_J1", new Vector3(-9.50f, 0.12f, -31.04f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Amber_Floor_ShiftZ", new Vector3(-9.50f, 0.12f, -31.04f), new Vector3(-9.50f, 0.12f, -29.30f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Amber_Floor_J2", new Vector3(-9.50f, 0.12f, -29.30f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateGlassConduit(root.transform, "Amber_Floor_Run2", new Vector3(-9.50f, 0.12f, -29.30f), new Vector3(-7.05f, 0.12f, -29.30f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateGlassJoint(root.transform, "Amber_Floor_J3", new Vector3(-7.05f, 0.12f, -29.30f), 0.20f, mAmberBus, mGlass, destroyExistingImmediate);
            CreateBeam(root.transform, "Amber_Rise", new Vector3(-7.05f, 0.12f, -29.30f), new Vector3(-7.05f, 0.98f, -29.30f), 0.10f, mAmberBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Amber_Rise_TopJoint", new Vector3(-7.05f, 0.98f, -29.30f), 0.10f, mAmberBus, destroyExistingImmediate);

            // --- PLANE 3: EAST WALL (Output Stabilizer, LEFT-TO-RIGHT when facing +X!) ---
            // Euler(0, -90, 0): local +X = North (Viewer LEFT), local -X = South (Viewer RIGHT), local +Z = West (into room)
            var east = new GameObject("Plane3_East_Stabilizer");
            east.transform.SetParent(root.transform, false);
            east.transform.position = new Vector3(-6.94f, 1.42f, -31.00f);
            east.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

            CreateBox(east.transform, "East_Backboard", Vector3.zero, new Vector3(4.4f, 2.08f, 0.18f), mPanel, true, destroyExistingImmediate);
            CreateBox(east.transform, "East_Blue_Rail", new Vector3(-0.25f, 0.44f, 0.095f), new Vector3(3.90f, 0.09f, 0.03f), mBlueBus, false, destroyExistingImmediate);
            CreateBox(east.transform, "East_Amber_Rail", new Vector3(-0.25f, -0.44f, 0.095f), new Vector3(3.90f, 0.09f, 0.03f), mAmberBus, false, destroyExistingImmediate);

            // Viewer LEFT-MID (local x = +1.00): Res_A (top Blue) & Cap_B (bottom Amber)
            var resASlot = BuildComponentSlot(
                east.transform, "Slot_Res_A", "Res_A", PsuSlotKind.ResistorClips,
                new Vector3(1.00f, 0.44f, 0.22f), mBlueBus, mGhost, destroyExistingImmediate);
            CreateBox(east.transform, "CapB_Bracket", new Vector3(1.00f, -0.58f, 0.36f), new Vector3(0.66f, 0.12f, 0.62f), mSteel, true, destroyExistingImmediate);
            var capBSlot = BuildComponentSlot(
                east.transform, "Slot_Cap_B", "Cap_B", PsuSlotKind.ScrewInCapacitor,
                new Vector3(1.00f, -0.48f, 0.40f), mAmberBus, mGhost, destroyExistingImmediate);

            // Viewer MID: Target gauges (gold frame ◎) '=' Measured gauges
            CreateTargetFrame(east.transform, "LockA_TgtFrame", new Vector3(-0.05f, 0.50f, 0.11f), mGold, destroyExistingImmediate);
            var laTgtBars = CreateVoltageBars(east.transform, "LockA_TgtBars", new Vector3(-0.05f, 0.24f, 0.14f), mLedOff, destroyExistingImmediate);
            var laTgtRip = CreateRippleIndicator(east.transform, "LockA_TgtRip", new Vector3(-0.05f, 0.80f, 0.14f), mLedOff, destroyExistingImmediate);
            CreateBadgeWorld(east.transform, "LockA_TgtSym", "◎", new Vector3(-0.05f, 0.96f, 0.15f), Quaternion.Euler(0f, 180f, 0f), 22, new Color(1.0f, 0.86f, 0.28f));
            CreateBadgeWorld(east.transform, "LockA_Eq", "=", new Vector3(-0.34f, 0.48f, 0.15f), Quaternion.Euler(0f, 180f, 0f), 36, Color.white);
            var laMeasBars = CreateVoltageBars(east.transform, "LockA_MeasBars", new Vector3(-0.62f, 0.24f, 0.14f), mLedOff, destroyExistingImmediate);
            var laMeasRip = CreateRippleIndicator(east.transform, "LockA_MeasRip", new Vector3(-0.62f, 0.80f, 0.14f), mLedOff, destroyExistingImmediate);
            var laRing = CreateCyl(east.transform, "LockA_Ring", new Vector3(-1.25f, 0.44f, 0.16f), new Vector3(0.32f, 0.06f, 0.32f), mLedOff, false, destroyExistingImmediate).GetComponent<Renderer>();
            laRing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            CreateTargetFrame(east.transform, "LockB_TgtFrame", new Vector3(-0.05f, -0.42f, 0.11f), mGold, destroyExistingImmediate);
            var lbTgtBars = CreateVoltageBars(east.transform, "LockB_TgtBars", new Vector3(-0.05f, -0.68f, 0.14f), mLedOff, destroyExistingImmediate);
            var lbTgtRip = CreateRippleIndicator(east.transform, "LockB_TgtRip", new Vector3(-0.05f, -0.10f, 0.14f), mLedOff, destroyExistingImmediate);
            CreateBadgeWorld(east.transform, "LockB_Eq", "=", new Vector3(-0.34f, -0.44f, 0.15f), Quaternion.Euler(0f, 180f, 0f), 36, Color.white);
            var lbMeasBars = CreateVoltageBars(east.transform, "LockB_MeasBars", new Vector3(-0.62f, -0.68f, 0.14f), mLedOff, destroyExistingImmediate);
            var lbMeasRip = CreateRippleIndicator(east.transform, "LockB_MeasRip", new Vector3(-0.62f, -0.10f, 0.14f), mLedOff, destroyExistingImmediate);
            var lbRing = CreateCyl(east.transform, "LockB_Ring", new Vector3(-1.25f, -0.44f, 0.16f), new Vector3(0.32f, 0.06f, 0.32f), mLedOff, false, destroyExistingImmediate).GetComponent<Renderer>();
            lbRing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // East Test Button (Viewer FAR RIGHT, local x = -1.80, recessed collar + ▶ icon)
            var eastBtn = CreateTestButton(east.transform, "East_Test_Button", new Vector3(-1.80f, 0.0f, 0.22f), Quaternion.Euler(90f, 0f, 0f), mGreenBtn, mSteel, destroyExistingImmediate);

            // Non-crossing 90°-elbow conduits dropping North of the chest (Z > -34.65) and running strictly below lid hinge (Y=0.86)
            CreateBeam(root.transform, "Chest_Amber_Z1", new Vector3(-7.05f, 0.98f, -33.20f), new Vector3(-7.05f, 0.98f, -33.85f), 0.08f, mAmberBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Chest_Amber_J0", new Vector3(-7.05f, 0.98f, -33.85f), 0.08f, mAmberBus, destroyExistingImmediate);
            CreateBeam(root.transform, "Chest_Amber_Y", new Vector3(-7.05f, 0.98f, -33.85f), new Vector3(-7.05f, 0.36f, -33.85f), 0.08f, mAmberBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Chest_Amber_J1", new Vector3(-7.05f, 0.36f, -33.85f), 0.08f, mAmberBus, destroyExistingImmediate);
            CreateBeam(root.transform, "Chest_Amber_Z2", new Vector3(-7.05f, 0.36f, -33.85f), new Vector3(-7.05f, 0.36f, -34.90f), 0.08f, mAmberBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Chest_Amber_J2", new Vector3(-7.05f, 0.36f, -34.90f), 0.08f, mAmberBus, destroyExistingImmediate);
            CreateBeam(root.transform, "Chest_Amber_X", new Vector3(-7.05f, 0.36f, -34.90f), new Vector3(-7.17f, 0.36f, -34.90f), 0.08f, mAmberBus, destroyExistingImmediate);

            CreateBeam(root.transform, "Chest_Blue_Z1", new Vector3(-7.05f, 1.86f, -33.20f), new Vector3(-7.05f, 1.86f, -34.25f), 0.08f, mBlueBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Chest_Blue_J0", new Vector3(-7.05f, 1.86f, -34.25f), 0.08f, mBlueBus, destroyExistingImmediate);
            CreateBeam(root.transform, "Chest_Blue_Y", new Vector3(-7.05f, 1.86f, -34.25f), new Vector3(-7.05f, 0.56f, -34.25f), 0.08f, mBlueBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Chest_Blue_J1", new Vector3(-7.05f, 0.56f, -34.25f), 0.08f, mBlueBus, destroyExistingImmediate);
            CreateBeam(root.transform, "Chest_Blue_Z2", new Vector3(-7.05f, 0.56f, -34.25f), new Vector3(-7.05f, 0.56f, -35.55f), 0.08f, mBlueBus, destroyExistingImmediate);
            CreateJoint(root.transform, "Chest_Blue_J2", new Vector3(-7.05f, 0.56f, -35.55f), 0.08f, mBlueBus, destroyExistingImmediate);
            CreateBeam(root.transform, "Chest_Blue_X", new Vector3(-7.05f, 0.56f, -35.55f), new Vector3(-7.17f, 0.56f, -35.55f), 0.08f, mBlueBus, destroyExistingImmediate);

            // Pulse Orbs & Waypoint Transforms matching exact new 90° conduits
            var mainPts = new[]
            {
                MakeWp(root.transform, "WP_M0", new Vector3(-20.41f, 1.40f, -30.18f)),
                MakeWp(root.transform, "WP_M1", new Vector3(-20.41f, 1.16f, -28.98f)),
                MakeWp(root.transform, "WP_M2", new Vector3(-20.41f, 1.16f, -27.25f)),
                MakeWp(root.transform, "WP_M3", new Vector3(-20.41f, 0.18f, -27.25f)),
                MakeWp(root.transform, "WP_M4", new Vector3(-16.00f, 0.18f, -27.25f)),
                MakeWp(root.transform, "WP_M5", new Vector3(-16.00f, 0.18f, -30.86f)),
                MakeWp(root.transform, "WP_M6", new Vector3(-14.70f, 0.18f, -30.86f)),
                MakeWp(root.transform, "WP_M7", new Vector3(-14.70f, 1.05f, -30.86f)),
                MakeWp(root.transform, "WP_M8", new Vector3(-12.30f, 1.24f, -30.86f))
            };
            var bluePts = new[]
            {
                MakeWp(root.transform, "WP_B0", new Vector3(-12.21f, 1.56f, -30.68f)),
                MakeWp(root.transform, "WP_B1", new Vector3(-12.21f, 3.55f, -30.68f)),
                MakeWp(root.transform, "WP_B2", new Vector3(-12.21f, 3.55f, -29.30f)),
                MakeWp(root.transform, "WP_B3", new Vector3(-7.05f, 3.55f, -29.30f)),
                MakeWp(root.transform, "WP_B4", new Vector3(-7.05f, 1.86f, -29.30f)),
                MakeWp(root.transform, "WP_B5", new Vector3(-7.05f, 1.86f, -32.25f))
            };
            var amberPts = new[]
            {
                MakeWp(root.transform, "WP_A0", new Vector3(-12.21f, 1.08f, -31.04f)),
                MakeWp(root.transform, "WP_A1", new Vector3(-12.21f, 0.18f, -31.04f)),
                MakeWp(root.transform, "WP_A2", new Vector3(-9.50f, 0.18f, -31.04f)),
                MakeWp(root.transform, "WP_A3", new Vector3(-9.50f, 0.18f, -29.30f)),
                MakeWp(root.transform, "WP_A4", new Vector3(-7.05f, 0.18f, -29.30f)),
                MakeWp(root.transform, "WP_A5", new Vector3(-7.05f, 0.98f, -29.30f)),
                MakeWp(root.transform, "WP_A6", new Vector3(-7.05f, 0.98f, -32.25f))
            };

            var orbMain = CreateSphere(root.transform, "PulseOrb_Main", mainPts[0].position, Vector3.one * 0.24f, mOrbMain, destroyExistingImmediate).transform;
            var orbBlue = CreateSphere(root.transform, "PulseOrb_Blue", bluePts[0].position, Vector3.one * 0.26f, mOrbBlue, destroyExistingImmediate).transform;
            var orbAmber = CreateSphere(root.transform, "PulseOrb_Amber", amberPts[0].position, Vector3.one * 0.26f, mOrbAmber, destroyExistingImmediate).transform;
            orbMain.gameObject.SetActive(false);
            orbBlue.gameObject.SetActive(false);
            orbAmber.gameObject.SetActive(false);

            puzzle.ConfigureCircuit(solder1, cap1Slot, resMainSlot, solder2, resASlot, capBSlot, resistors, capacitors);
            puzzle.ConfigureVisuals(
                mainPts, bluePts, amberPts, orbMain, orbBlue, orbAmber,
                cap1VBars, rmVBars, laTgtBars, laMeasBars, lbTgtBars, lbMeasBars,
                cap1Rip, rmRip, laTgtRip, laMeasRip, lbTgtRip, lbMeasRip,
                laRing, lbRing, failSparks, new[] { centerBtn.transform, eastBtn.transform }, null);
            puzzle.ConfigureChest(chestLidPivot, chestOpenEuler, chestBlocker, unlockOnSolve, lockLed);
            if (Application.isPlaying)
            {
                puzzle.ApplySeed(UnityEngine.Random.Range(0, VRPsuStabilizerPuzzle.Seeds.Length), shuffleTray: true);
            }

            if (mgr.PsuQuestManager != null)
            {
                mgr.PsuQuestManager.SetStabilizerPuzzle(puzzle);
            }

            // ============================================================
            // 2. REVERSE TELEPORT PORTAL (PC) + WORKSHOP TRASH TRAY
            // ============================================================
            var workshop = GameObject.Find("Workshop_Room");
            var trashTray = new GameObject(TrashTrayName);
            if (workshop != null)
            {
                trashTray.transform.SetParent(workshop.transform, false);
                trashTray.transform.localPosition = new Vector3(-0.22f, 0.935f, -0.92f);
            }
            else
            {
                trashTray.transform.position = new Vector3(149.78f, 0.935f, -0.92f);
            }
            CreateBox(trashTray.transform, "Tray_Base", Vector3.zero, new Vector3(0.42f, 0.04f, 0.34f), mSteel, true, destroyExistingImmediate);
            CreateBox(trashTray.transform, "Tray_Rim_F", new Vector3(0f, 0.04f, 0.16f), new Vector3(0.42f, 0.06f, 0.02f), mPortalRing, false, destroyExistingImmediate);
            CreateBox(trashTray.transform, "Tray_Rim_B", new Vector3(0f, 0.04f, -0.16f), new Vector3(0.42f, 0.06f, 0.02f), mPortalRing, false, destroyExistingImmediate);
            CreateBox(trashTray.transform, "Tray_Rim_L", new Vector3(-0.20f, 0.04f, 0f), new Vector3(0.02f, 0.06f, 0.34f), mPortalRing, false, destroyExistingImmediate);
            CreateBox(trashTray.transform, "Tray_Rim_R", new Vector3(0.20f, 0.04f, 0f), new Vector3(0.02f, 0.06f, 0.34f), mPortalRing, false, destroyExistingImmediate);
            CreateFlatRecycleIcon(trashTray.transform, new Vector3(0f, 0.022f, 0f), 0.24f, destroyExistingImmediate);

            var portalGo = new GameObject(ReversePortalName);
            portalGo.transform.position = new Vector3(-4.6f, 0.04f, -20.6f);
            CreateCyl(portalGo.transform, "Portal_Base", new Vector3(0f, 0.12f, 0f), new Vector3(1.15f, 0.12f, 1.15f), mSteel, true, destroyExistingImmediate);
            var ringRend = CreateCyl(portalGo.transform, "Portal_Ring", new Vector3(0f, 0.28f, 0f), new Vector3(0.96f, 0.04f, 0.96f), mPortalRing, false, destroyExistingImmediate).GetComponent<Renderer>();
            var mouth = MakeLocalWp(portalGo.transform, "Portal_Mouth", new Vector3(0f, 0.50f, 0f));
            var portalVfx = CreateSparks(portalGo.transform, "Portal_VFX", new Vector3(0f, 0.40f, 0f), new Color(1.0f, 0.62f, 0.18f));
            CreateBadgeWorld(portalGo.transform, "Portal_Icon", "↺", new Vector3(0f, 1.15f, 0f), Quaternion.Euler(0f, 180f, 0f), 56, new Color(1.0f, 0.65f, 0.20f));

            var portal = portalGo.AddComponent<VRReverseTeleportPortal>();
            portal.Configure(mouth, trashTray.transform, ringRend, portalVfx);

            // ============================================================
            // 3. FINGER-PROBE MULTIMETER + POST-REPAIR FOD CLEANUP MANAGER
            // ============================================================
            var fingerMeter = mgr.GetComponent<VRFingerMultimeter>();
            if (fingerMeter == null) fingerMeter = mgr.gameObject.AddComponent<VRFingerMultimeter>();
            fingerMeter.RefreshTargets();

            var cleanupMgr = mgr.GetComponent<VRPostRepairCleanupManager>();
            if (cleanupMgr == null) cleanupMgr = mgr.gameObject.AddComponent<VRPostRepairCleanupManager>();
            mgr.SetCleanupManager(cleanupMgr);

            // Register initial broken capacitor so it can be disposed via Reverse Teleport Portal
            var capStation = UnityEngine.Object.FindFirstObjectByType<VRCapacitorRepairStation>(FindObjectsInactive.Include);
            if (capStation != null && capStation.BrokenCapGrabbable != null)
            {
                cleanupMgr.RegisterDisposable(capStation.BrokenCapGrabbable.gameObject, DisposableCategory.OldCapacitor, "старый конденсатор");
            }

            // Add new removable/disposable names to waist holsters so players can carry them comfortably
            AddToHolsters(
                "VR_Collapsed_Winch_Pack",
                "Broken_Capacitor",
                "Broken_Capacitor_Blown",
                "PSU_Part_R0", "PSU_Part_R1", "PSU_Part_R2",
                "PSU_Part_C0", "PSU_Part_C1", "PSU_Part_C2");

            var safetyRespawn = UnityEngine.Object.FindFirstObjectByType<VRItemSafetyRespawn>();
            safetyRespawn?.CacheTrackedItems();

            mgr.NotifyRepairProgress();

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(mgr);
                if (mgr.PsuQuestManager != null) UnityEditor.EditorUtility.SetDirty(mgr.PsuQuestManager);
                if (pomogator != null) UnityEditor.EditorUtility.SetDirty(pomogator);
                if (legacyPuzzle != null) UnityEditor.EditorUtility.SetDirty(legacyPuzzle.gameObject);
                if (capStation != null && capStation.BrokenCapGrabbable != null) UnityEditor.EditorUtility.SetDirty(capStation.BrokenCapGrabbable.gameObject);
                if (safetyRespawn != null) UnityEditor.EditorUtility.SetDirty(safetyRespawn);
                UnityEditor.EditorUtility.SetDirty(root);
                UnityEditor.EditorUtility.SetDirty(portalGo);
                UnityEditor.EditorUtility.SetDirty(trashTray);
                UnityEditor.AssetDatabase.SaveAssets();
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(mgr.gameObject.scene);
            }
#endif
            return true;
        }

        private static VRPsuComponentPart BuildComponentPart(
            Transform parent,
            string name,
            PsuPartKind kind,
            int rating,
            bool burnt,
            Vector3 worldPos,
            Material bodyMat,
            Material contactMat,
            bool destroyImmediate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            int grabLayer = LayerMask.NameToLayer("Grabbable");
            if (grabLayer >= 0) go.layer = grabLayer;

            Renderer bodyRend;
            Transform cA;
            Transform cB;
            Vector3 colSize;

            if (kind == PsuPartKind.Resistor)
            {
                var body = CreateCyl(go.transform, "Body", Vector3.zero, new Vector3(0.09f, 0.14f, 0.09f), bodyMat, false, destroyImmediate);
                body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                bodyRend = body.GetComponent<Renderer>();
                var capL = CreateCyl(go.transform, "Contact_A", new Vector3(-0.14f, 0f, 0f), new Vector3(0.105f, 0.025f, 0.105f), contactMat, false, destroyImmediate);
                capL.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var capR = CreateCyl(go.transform, "Contact_B", new Vector3(0.14f, 0f, 0f), new Vector3(0.105f, 0.025f, 0.105f), contactMat, false, destroyImmediate);
                capR.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cA = capL.transform;
                cB = capR.transform;
                colSize = new Vector3(0.32f, 0.12f, 0.12f);
            }
            else
            {
                float h = 0.13f;
                var body = CreateCyl(go.transform, "Body", Vector3.zero, new Vector3(0.15f, h, 0.15f), bodyMat, false, destroyImmediate);
                bodyRend = body.GetComponent<Renderer>();
                // Exposed copper finger-probe pads right on top lid!
                var padL = CreateCyl(go.transform, "Contact_A", new Vector3(-0.045f, h + 0.012f, 0f), new Vector3(0.042f, 0.012f, 0.042f), contactMat, false, destroyImmediate);
                var padR = CreateCyl(go.transform, "Contact_B", new Vector3(0.045f, h + 0.012f, 0f), new Vector3(0.042f, 0.012f, 0.042f), contactMat, false, destroyImmediate);
                cA = padL.transform;
                cB = padR.transform;
                colSize = new Vector3(0.18f, h * 2.15f, 0.18f);
            }

            var col = go.AddComponent<BoxCollider>();
            col.size = colSize;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.18f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.useGravity = true;
            rb.isKinematic = false;

            var grab = go.AddComponent<Grabbable>();
            grab.GrabButton = GrabButton.Grip;
            grab.Grabtype = HoldType.HoldDown;
            grab.GrabPhysics = GrabPhysics.Kinematic;
            grab.ParentToHands = false;
            grab.GrabMechanic = GrabType.Precise;
            grab.RemoteGrabbable = true;
            grab.RemoteGrabDistance = 1.6f;
            grab.CanBeSnappedToSnapZone = true;
            grab.ForceDisableKinematicOnDrop = true;

            // Floating diagnosed badge (hidden until finger-probed!)
            var badge = new GameObject("Probe_Badge");
            badge.transform.SetParent(go.transform, false);
            badge.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            badge.transform.localScale = Vector3.one * 0.0018f;
            var canvas = badge.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            badge.GetComponent<RectTransform>().sizeDelta = new Vector2(180f, 64f);
            var txt = CreateUiText(badge.transform, "Text", 40, Color.white, Vector2.zero, new Vector2(180f, 64f), "?");
            badge.SetActive(false);

            var part = go.AddComponent<VRPsuComponentPart>();
            part.Configure(kind, rating, burnt, cA, cB, badge, txt, bodyRend, grab, rb);
            part.ConfigureTrayHome(worldPos, Quaternion.identity, parent);
            return part;
        }

        private static VRPsuComponentSlot BuildComponentSlot(
            Transform parent,
            string name,
            string slotId,
            PsuSlotKind kind,
            Vector3 localPos,
            Material accentMat,
            Material ghostMat,
            bool destroyImmediate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            Renderer ring;
            GameObject ghost;
            Transform seat = MakeLocalWp(go.transform, "Seat_Point", Vector3.zero);

            if (kind == PsuSlotKind.ResistorClips)
            {
                CreateBox(go.transform, "Jaw_L", new Vector3(-0.14f, 0.02f, 0f), new Vector3(0.05f, 0.12f, 0.14f), accentMat, false, destroyImmediate);
                CreateBox(go.transform, "Jaw_R", new Vector3(0.14f, 0.02f, 0f), new Vector3(0.05f, 0.12f, 0.14f), accentMat, false, destroyImmediate);
                ring = CreateBox(go.transform, "Slot_Ring", new Vector3(0f, -0.04f, 0f), new Vector3(0.36f, 0.02f, 0.16f), accentMat, false, destroyImmediate).GetComponent<Renderer>();
                ghost = CreateCyl(go.transform, "Ghost", new Vector3(0f, 0.04f, 0f), new Vector3(0.09f, 0.13f, 0.09f), ghostMat, false, destroyImmediate);
                ghost.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            else
            {
                ring = CreateCyl(go.transform, "Thread_Ring", new Vector3(0f, 0.02f, 0f), new Vector3(0.24f, 0.035f, 0.24f), accentMat, false, destroyImmediate).GetComponent<Renderer>();
                CreateCyl(go.transform, "Thread_Cup", new Vector3(0f, 0.0f, 0f), new Vector3(0.19f, 0.06f, 0.19f), accentMat, false, destroyImmediate);
                ghost = CreateCyl(go.transform, "Ghost", new Vector3(0f, 0.12f, 0f), new Vector3(0.15f, 0.12f, 0.15f), ghostMat, false, destroyImmediate);
                CreateBadgeWorld(go.transform, "Twist_Icon", "↻", new Vector3(0f, 0.10f, 0.16f), Quaternion.Euler(0f, 180f, 0f), 28, new Color(0.85f, 0.95f, 1.0f));
                seat.localPosition = new Vector3(0f, 0.13f, 0f);
            }

            var slot = go.AddComponent<VRPsuComponentSlot>();
            slot.Configure(slotId, kind, seat, ring, ghost);
            return slot;
        }

        private static VRPsuSolderRouter BuildSolderRouter(
            Transform parent,
            string name,
            string routerId,
            Vector3 localPad0,
            Vector3 localPad1,
            Material copperMat,
            Material silverMat,
            Material ringMat,
            ParticleSystem sparks,
            bool destroyImmediate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;

            var p0 = MakeLocalWp(go.transform, "Pad_0", localPad0);
            var p1 = MakeLocalWp(go.transform, "Pad_1", localPad1);

            var r0 = CreateCyl(p0, "Ring_0", Vector3.zero, new Vector3(0.20f, 0.02f, 0.20f), ringMat, false, destroyImmediate).GetComponent<Renderer>();
            var r1 = CreateCyl(p1, "Ring_1", Vector3.zero, new Vector3(0.20f, 0.02f, 0.20f), ringMat, false, destroyImmediate).GetComponent<Renderer>();
            r0.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            r1.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            CreateCyl(p0, "Copper_Pad0", Vector3.zero, new Vector3(0.14f, 0.025f, 0.14f), copperMat, false, destroyImmediate).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreateCyl(p1, "Copper_Pad1", Vector3.zero, new Vector3(0.14f, 0.025f, 0.14f), copperMat, false, destroyImmediate).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var b0 = CreateSphere(p0, "Blob_0", new Vector3(0f, 0f, 0.03f), new Vector3(0.12f, 0.12f, 0.07f), silverMat, destroyImmediate);
            var b1 = CreateSphere(p1, "Blob_1", new Vector3(0f, 0f, 0.03f), new Vector3(0.12f, 0.12f, 0.07f), silverMat, destroyImmediate);
            b0.SetActive(false);
            b1.SetActive(false);

            var router = go.AddComponent<VRPsuSolderRouter>();
            router.Configure(routerId, p0, p1, b0, b1, r0, r1, sparks);
            return router;
        }

        private static GameObject CreateTestButton(Transform parent, string name, Vector3 localPos, Quaternion localRot, Material capMat, Material baseMat, bool destroyImmediate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            CreateCyl(go.transform, "Base", new Vector3(0f, -0.02f, 0f), new Vector3(0.30f, 0.04f, 0.30f), baseMat, true, destroyImmediate);
            // Protective rim collar around the button cap so glancing hand passes don't trigger it
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI * 0.25f;
                var seg = CreateBox(go.transform, $"Bezel_{i}", new Vector3(Mathf.Cos(ang) * 0.135f, 0.032f, Mathf.Sin(ang) * 0.135f), new Vector3(0.035f, 0.068f, 0.105f), baseMat, false, destroyImmediate);
                seg.transform.localRotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 0f);
            }
            var cap = CreateCyl(go.transform, "Cap", new Vector3(0f, 0.032f, 0f), new Vector3(0.20f, 0.038f, 0.20f), capMat, true, destroyImmediate);
            // Bold ▶ icon on cap (unscaled sibling to avoid distortion)
            CreateBadgeWorld(go.transform, "Play_Icon", "▶", new Vector3(0f, 0.076f, 0f), Quaternion.Euler(90f, 0f, 0f), 32, new Color(0.05f, 0.22f, 0.10f));
            // Put VR hand trigger on an unscaled child tightly centered on the cap
            var trigGo = new GameObject("Hand_Trigger");
            trigGo.transform.SetParent(go.transform, false);
            trigGo.transform.localPosition = new Vector3(0f, 0.055f, 0f);
            var trig = trigGo.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 0.065f;
            var btnTrig = trigGo.AddComponent<VRPsuTestButtonTrigger>();
            btnTrig.Init(parent.GetComponentInParent<VRPsuStabilizerPuzzle>());
            return cap;
        }

        private static void CreateTargetFrame(Transform parent, string name, Vector3 localPos, Material frameMat, bool destroyImmediate)
        {
            var grp = new GameObject(name);
            grp.transform.SetParent(parent, false);
            grp.transform.localPosition = localPos;
            const float w = 0.30f;
            const float h = 0.74f;
            const float t = 0.022f;
            CreateBox(grp.transform, "Top", new Vector3(0f, h * 0.5f, 0f), new Vector3(w + t, t, 0.03f), frameMat, false, destroyImmediate);
            CreateBox(grp.transform, "Bot", new Vector3(0f, -h * 0.5f, 0f), new Vector3(w + t, t, 0.03f), frameMat, false, destroyImmediate);
            CreateBox(grp.transform, "Left", new Vector3(-w * 0.5f, 0f, 0f), new Vector3(t, h, 0.03f), frameMat, false, destroyImmediate);
            CreateBox(grp.transform, "Right", new Vector3(w * 0.5f, 0f, 0f), new Vector3(t, h, 0.03f), frameMat, false, destroyImmediate);
        }

        private static void CreateFlatRecycleIcon(Transform parent, Vector3 localPos, float size, bool destroyImmediate)
        {
            const int res = 128;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false)
            {
                name = "Tex_Recycle_Icon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var clear = new Color32(0, 0, 0, 0);
            var pixels = new Color32[res * res];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            Color32 iconCol = new Color32(255, 168, 42, 255);
            Vector2 center = new Vector2(res * 0.5f, res * 0.5f);
            float outerR = res * 0.39f;
            float innerR = res * 0.27f;

            // 3 curved arc segments with clean gaps + triangular arrowheads
            for (int seg = 0; seg < 3; seg++)
            {
                float startDeg = seg * 120f + 16f;
                float endDeg = seg * 120f + 92f;
                float tipDeg = endDeg + 15f;
                float tipRad = tipDeg * Mathf.Deg2Rad;
                Vector2 tip = center + new Vector2(Mathf.Cos(tipRad), Mathf.Sin(tipRad)) * ((outerR + innerR) * 0.5f);
                float endRad = endDeg * Mathf.Deg2Rad;
                Vector2 baseOut = center + new Vector2(Mathf.Cos(endRad), Mathf.Sin(endRad)) * (outerR + 8f);
                Vector2 baseIn = center + new Vector2(Mathf.Cos(endRad), Mathf.Sin(endRad)) * (innerR - 8f);

                for (int y = 0; y < res; y++)
                {
                    for (int x = 0; x < res; x++)
                    {
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        Vector2 d = p - center;
                        float r = d.magnitude;
                        if (r >= innerR && r <= outerR)
                        {
                            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                            if (ang < 0f) ang += 360f;
                            if (ang >= startDeg && ang <= endDeg)
                            {
                                pixels[y * res + x] = iconCol;
                            }
                        }
                        if (PointInTriangle(p, tip, baseOut, baseIn))
                        {
                            pixels[y * res + x] = iconCol;
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();

            Texture2D finalTex = tex;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            Material mat = null;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                EnsureEditorAssetFolder("Assets/Textures");
                EnsureEditorAssetFolder("Assets/Materials/PsuOverhaul");
                const string texPath = "Assets/Textures/Tex_Tray_Recycle_Icon.png";
                System.IO.File.WriteAllBytes(texPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEditor.AssetDatabase.ImportAsset(texPath, UnityEditor.ImportAssetOptions.ForceUpdate);
                var importer = UnityEditor.AssetImporter.GetAtPath(texPath) as UnityEditor.TextureImporter;
                if (importer != null)
                {
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.SaveAndReimport();
                }
                finalTex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

                const string matPath = "Assets/Materials/PsuOverhaul/Mat_Tray_Recycle_Icon.mat";
                mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(unlit) { name = "Mat_Tray_Recycle_Icon" };
                    UnityEditor.AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = unlit;
                }
            }
#endif

            if (mat == null)
            {
                _runtimeTextures.Add(finalTex);
                mat = new Material(unlit) { name = "Mat_Tray_Recycle_Icon" };
                _runtimeMaterials.Add(mat);
            }

            mat.mainTexture = finalTex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", finalTex);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(mat);
#endif

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Tray_Recycle_Icon";
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(size, size, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyObj(quad.GetComponent<Collider>(), destroyImmediate);
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static Renderer[] CreateVoltageBars(Transform parent, string name, Vector3 localBasePos, Material offMat, bool destroyImmediate)
        {
            var grp = new GameObject(name);
            grp.transform.SetParent(parent, false);
            grp.transform.localPosition = localBasePos;
            var bars = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                var b = CreateBox(grp.transform, $"Seg_{i}", new Vector3(0f, i * 0.11f, 0f), new Vector3(0.20f, 0.08f, 0.04f), offMat, false, destroyImmediate);
                bars[i] = b.GetComponent<Renderer>();
            }
            return bars;
        }

        private static Renderer CreateRippleIndicator(Transform parent, string name, Vector3 localPos, Material offMat, bool destroyImmediate)
        {
            var go = CreateSphere(parent, name, localPos, Vector3.one * 0.14f, offMat, destroyImmediate);
            var canvasGo = new GameObject("Ripple_Digit");
            canvasGo.transform.SetParent(go.transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0f, 0.58f);
            canvasGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            canvasGo.transform.localScale = Vector3.one * (0.0022f / 0.14f);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvasGo.GetComponent<RectTransform>().sizeDelta = new Vector2(80f, 80f);
            CreateUiText(canvasGo.transform, "Digit", 56, new Color(0.06f, 0.08f, 0.10f), Vector2.zero, new Vector2(80f, 80f), string.Empty);
            return go.GetComponent<Renderer>();
        }

        private static void CreateGlassConduit(Transform parent, string name, Vector3 a, Vector3 b, float width, Material coreMat, Material glassMat, bool destroyImmediate)
        {
            CreateBeam(parent, $"{name}_Core", a, b, width * 0.36f, coreMat, destroyImmediate);
            CreateBeam(parent, $"{name}_Glass", a, b, width, glassMat, destroyImmediate);
        }

        private static void CreateGlassJoint(Transform parent, string name, Vector3 worldPos, float width, Material coreMat, Material glassMat, bool destroyImmediate)
        {
            CreateJoint(parent, $"{name}_Core", worldPos, width * 0.36f, coreMat, destroyImmediate);
            CreateJoint(parent, $"{name}_Glass", worldPos, width, glassMat, destroyImmediate);
        }

        private static void CreateJoint(Transform parent, string name, Vector3 worldPos, float size, Material mat, bool destroyImmediate)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyObj(go.GetComponent<Collider>(), destroyImmediate);
        }

        private static void CreateBeam(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material mat, bool destroyImmediate)
        {
            Vector3 diff = b - a;
            float len = diff.magnitude;
            if (len < 0.001f) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = (a + b) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(diff.normalized, Vector3.up);
            go.transform.localScale = new Vector3(thickness, thickness, len);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyObj(go.GetComponent<Collider>(), destroyImmediate);
        }

        private static void AddToHolsters(params string[] names)
        {
            var zones = UnityEngine.Object.FindObjectsByType<SnapZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                if (z == null || !z.name.Contains("Holster")) continue;
                if (z.OnlyAllowNames == null) z.OnlyAllowNames = new List<string>();
                for (int j = 0; j < names.Length; j++)
                {
                    if (!z.OnlyAllowNames.Contains(names[j]))
                    {
                        z.OnlyAllowNames.Add(names[j]);
                    }
                }
            }
        }

        private static ParticleSystem CreateSparks(Transform parent, string name, Vector3 worldPos, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startColor = col;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.enabled = false;
            return ps;
        }

        private static void CreateLegendPlacard(Transform parent, Vector3 localPos, Quaternion localRot, Material plateMat, Material borderMat, bool destroyImmediate)
        {
            var root = new GameObject("Probe_Legend_Placard");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = localRot;

            // Stand stem connecting cleanly to Island_Top_Plate
            CreateBox(root.transform, "Plate", Vector3.zero, new Vector3(0.56f, 0.34f, 0.02f), plateMat, true, destroyImmediate);
            CreateBox(root.transform, "Border_Top", new Vector3(0f, 0.175f, 0f), new Vector3(0.58f, 0.015f, 0.026f), borderMat, false, destroyImmediate);
            CreateBox(root.transform, "Border_Bot", new Vector3(0f, -0.175f, 0f), new Vector3(0.58f, 0.015f, 0.026f), borderMat, false, destroyImmediate);

            var canvasGo = new GameObject("Legend_Canvas");
            canvasGo.transform.SetParent(root.transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0f, -0.014f);
            canvasGo.transform.localRotation = Quaternion.identity;
            canvasGo.transform.localScale = Vector3.one * 0.0011f;
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvasGo.GetComponent<RectTransform>().sizeDelta = new Vector2(480f, 290f);

            string legend =
                "ПРОЗВОН\n" +
                "-1V/-2V/-3V  Резистор (Зел/Жёлт/Красн)\n" +
                "-1R/-2R/-3R  Конд-р (Бирюз/Син/Фиол)\n" +
                "5A/10A/16A   Предохранитель\n" +
                "R: Бирюза=0 Жёлт=1 Оранж=2 Красн=3";

            var txt = CreateUiText(canvasGo.transform, "Legend_Text", 22, new Color(0.88f, 0.96f, 1.0f), Vector2.zero, new Vector2(465f, 275f), legend);
            txt.alignment = TextAnchor.MiddleLeft;
            txt.lineSpacing = 1.25f;
        }

        private static void CreateBadgeWorld(Transform parent, string name, string text, Vector3 localPos, Quaternion localRot, int fontSize, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = Vector3.one * 0.0022f;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(220f, 80f);
            CreateUiText(go.transform, "Text", fontSize, col, Vector2.zero, new Vector2(220f, 80f), text);
        }

        private static Text CreateUiText(Transform parent, string name, int fontSize, Color col, Vector2 anchored, Vector2 size, string content)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.fontStyle = FontStyle.Bold;
            t.color = col;
            t.alignment = TextAnchor.MiddleCenter;
            t.text = content;
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchored;
            rt.sizeDelta = size;
            return t;
        }

        private static Transform MakeWp(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = parent.InverseTransformPoint(pos);
            return go.transform;
        }

        private static Transform MakeLocalWp(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCol, bool destroyImmediate)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCol) DestroyObj(go.GetComponent<Collider>(), destroyImmediate);
            return go;
        }

        private static GameObject CreateCyl(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCol, bool destroyImmediate)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCol) DestroyObj(go.GetComponent<Collider>(), destroyImmediate);
            return go;
        }

        private static GameObject CreateSphere(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool destroyImmediate)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            DestroyObj(go.GetComponent<Collider>(), destroyImmediate);
            return go;
        }

        private static Material MakeMat(string name, Color col, float metallic, float smoothness, Color? emission = null)
        {
            Material m = GetOrCreateMaterialAsset(name, out bool isAsset);
            m.color = col;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            m.enableInstancing = true;
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
#if UNITY_EDITOR
            if (isAsset) UnityEditor.EditorUtility.SetDirty(m);
#endif
            return m;
        }

        private static Material MakeGlassMat(string name, Color col)
        {
            Material m = GetOrCreateMaterialAsset(name, out bool isAsset);
            m.color = col;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(col.r, col.g, col.b) * 0.45f);
#if UNITY_EDITOR
            if (isAsset) UnityEditor.EditorUtility.SetDirty(m);
#endif
            return m;
        }

        private static Material GetOrCreateMaterialAsset(string name, out bool isAsset)
        {
            isAsset = false;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                EnsureEditorAssetFolder("Assets/Materials/PsuOverhaul");
                string path = $"Assets/Materials/PsuOverhaul/{name}.mat";
                Material existing = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing == null)
                {
                    existing = new Material(LitShader) { name = name };
                    UnityEditor.AssetDatabase.CreateAsset(existing, path);
                }
                else
                {
                    existing.shader = LitShader;
                }
                isAsset = true;
                return existing;
            }
#endif
            var runtimeMat = new Material(LitShader) { name = name };
            _runtimeMaterials.Add(runtimeMat);
            return runtimeMat;
        }

#if UNITY_EDITOR
        private static void EnsureEditorAssetFolder(string folderPath)
        {
            if (UnityEditor.AssetDatabase.IsValidFolder(folderPath)) return;
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!UnityEditor.AssetDatabase.IsValidFolder(next))
                {
                    UnityEditor.AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
#endif

        private static void DisableByName(string name)
        {
            var go = GameObject.Find(name);
            if (go != null) go.SetActive(false);
        }

        private static void DestroyExisting(string name, bool immediate)
        {
            int guard = 0;
            GameObject go;
            while (guard++ < 8 && (go = GameObject.Find(name)) != null)
            {
                go.SetActive(false);
                go.name = name + "_Destroying";
                DestroyObj(go, immediate);
            }
        }

        private static void DestroyObj(UnityEngine.Object obj, bool immediate)
        {
            if (obj == null) return;
            if (immediate || !Application.isPlaying) UnityEngine.Object.DestroyImmediate(obj);
            else UnityEngine.Object.Destroy(obj);
        }
    }
}
