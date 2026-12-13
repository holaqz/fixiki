using System.Collections.Generic;
using BNG;
using MicroRepair.VR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Button = BNG.Button;

namespace MicroRepair.Editor
{
    /// <summary>
    /// Builds the 2-scale gameplay expansion:
    /// 1) 1:1 Workshop Room (150, 0, 0) with open Desktop PC, Macro RAM slot, PSU breaker, Start button, 3 mini fans & Diagnostic Board
    /// 2) South/North GPU zoning + under-GPU Cobweb Barrier locking North & 2nd-floor grapple anchors until vacuumed
    /// 3) Relocated Vacuum Brush onto South_Vacuum_Shelf in South Zone
    /// 4) Micro-dust under RAM Latch Clip + 2nd-floor L-shaped ("Г") daughterboard with under-heatsink dust & 4-pin plug
    /// </summary>
    public static class VRScaleAndLevelExpansionBuilder
    {
        private const string CobwebMatPath = "Assets/Materials/Mat_VR_Cobweb.mat";
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        [MenuItem("Tools/MicroRepair/🏗️ Собрать 2 масштаба, паутину под GPU и 2-й этаж")]
        public static void BuildExpansionWorld()
        {
            var mgr = Object.FindFirstObjectByType<PCRepairGameManager>();
            if (mgr == null)
            {
                Debug.LogError("[VRScaleAndLevelExpansionBuilder] PCRepairGameManager не найден в сцене.");
                return;
            }

            // Rescue VR_Tool_VacuumBrush before destroying old VR_Expansion_World
            var existingVac = GameObject.Find("VR_Tool_VacuumBrush");
            var mvpRoot = GameObject.Find("VR_MVP_Gameplay");
            var oldRoot = GameObject.Find("VR_Expansion_World");
            if (existingVac != null && oldRoot != null && existingVac.transform.IsChildOf(oldRoot.transform))
            {
                Undo.SetTransformParent(existingVac.transform, mvpRoot != null ? mvpRoot.transform : null, true, "Preserve Vacuum Brush");
            }

            // Cleanup previous expansion builds for idempotency
            if (oldRoot != null)
            {
                Undo.DestroyObjectImmediate(oldRoot);
            }

            var smallConsole = GameObject.Find("VR_Power_Control_Panel");
            if (smallConsole != null)
            {
                DestroyChildIfExists(smallConsole.transform, "Small_Scale_Button");
                var lc = smallConsole.transform.Find("Console_Label_Canvas");
                if (lc != null)
                {
                    DestroyChildIfExists(lc, "Small_Scale_Button_Text");
                }
            }

            GameObject root = new GameObject("VR_Expansion_World");
            Undo.RegisterCreatedObjectUndo(root, "Build Expansion World");

            // Shared materials for expansion construction (subsequently baked into gradient palette by SceneMeshAndAtlasOptimizer)
            var wallMat = MakeColorMat("Mat_Exp_Wall", new Color(0.14f, 0.16f, 0.20f));
            var floorMat = MakeColorMat("Mat_Exp_Floor", new Color(0.18f, 0.20f, 0.23f));
            var deskMat = MakeColorMat("Mat_Exp_Desk", new Color(0.32f, 0.23f, 0.16f));
            var blackMat = MakeColorMat("Mat_Exp_Black", new Color(0.10f, 0.11f, 0.13f));
            var darkMetalMat = MakeColorMat("Mat_Exp_DarkMetal", new Color(0.22f, 0.24f, 0.28f));
            var silverMat = MakeColorMat("Mat_Exp_Silver", new Color(0.72f, 0.75f, 0.79f));
            var pcbGreenMat = MakeColorMat("Mat_Exp_PCB_Green", new Color(0.08f, 0.34f, 0.20f));
            var pcbDarkMat = MakeColorMat("Mat_Exp_PCB_Dark", new Color(0.07f, 0.12f, 0.18f));
            var goldMat = MakeColorMat("Mat_Exp_Gold", new Color(0.88f, 0.72f, 0.22f));
            var cyanMat = MakeColorMat("Mat_Exp_Cyan", new Color(0.15f, 0.75f, 0.95f));
            var yellowMat = MakeColorMat("Mat_Exp_Yellow", new Color(0.95f, 0.78f, 0.12f));
            var dustMat = MakeColorMat("Mat_Exp_MicroDust", new Color(0.62f, 0.60f, 0.56f));
            var ghostCyanMat = MakeGhostMat("Mat_Exp_Ghost_Cyan", new Color(0.15f, 0.78f, 1.0f, 0.32f));
            var ghostYellowMat = MakeGhostMat("Mat_Exp_Ghost_Yellow", new Color(1.0f, 0.82f, 0.15f, 0.35f));
            var cobwebMat = EnsureCobwebMaterialAsset();

            // 1. Spawn Anchors
            GameObject bigSpawnGo = new GameObject("Big_Spawn_Point");
            bigSpawnGo.transform.SetParent(root.transform, false);
            bigSpawnGo.transform.position = new Vector3(147.6f, 0.05f, 0.0f);
            bigSpawnGo.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            GameObject smallSpawnGo = new GameObject("Small_Spawn_Point");
            smallSpawnGo.transform.SetParent(root.transform, false);
            smallSpawnGo.transform.position = new Vector3(-8.5f, 0.05f, -16.0f);
            smallSpawnGo.transform.rotation = Quaternion.Euler(0f, 22f, 0f);

            // 2. Build 1:1 Workshop + Desktop PC + Macro RAM
            Button workshopToSmallBtn;
            var macroFans = new List<FanRotator>();
            Renderer macroGpuLed;
            VRMacroRamSlot macroRamSlot = BuildWorkshopAndMacroPc(
                root.transform,
                mgr,
                wallMat,
                floorMat,
                deskMat,
                blackMat,
                darkMetalMat,
                silverMat,
                pcbDarkMat,
                goldMat,
                cyanMat,
                ghostCyanMat,
                out workshopToSmallBtn,
                macroFans,
                out macroGpuLed);

            // 3. Add Small_Scale_Button to giant PC console & fix giant board line sizing
            Button pcToBigBtn = AddScaleButtonToSmallConsole(smallConsole, blackMat);
            ResizeGiantBoardForEightSteps();

            // 4. Relocate Vacuum Brush to independent South_Vacuum_Shelf & Build GPU Divider + Cobwebs + Case Perimeter Seals
            VRDustGroupTask ramLatchDust = BuildRamLatchMicroDust(root.transform, darkMetalMat, dustMat);
            VRCobwebBarrier cobwebBarrier = BuildGpuDividerAndCobwebs(root.transform, darkMetalMat, cyanMat, cobwebMat);
            BuildSouthVacuumShelf(root.transform, darkMetalMat, cyanMat, silverMat);
            MoveVacuumToSouthShelf(blackMat, cyanMat, silverMat, yellowMat);
            BuildCasePerimeterSeals(root.transform, blackMat);

            // 5. Build 2nd Floor L-Shaped ("Г") Daughterboard + Under-heatsink Dust + 4-pin Task
            VRDustGroupTask upperHeatsinkDust;
            VRSnapRepairTask upperAuxTask = BuildUpperLBoard(
                root.transform,
                pcbGreenMat,
                darkMetalMat,
                silverMat,
                blackMat,
                yellowMat,
                goldMat,
                cyanMat,
                dustMat,
                ghostYellowMat,
                cobwebBarrier,
                out upperHeatsinkDust);

            // 6. Setup VRScaleModeController on XR_Rig_Fixiki
            var rig = GameObject.Find("XR_Rig_Fixiki");
            VRScaleModeController scaleCtrl = null;
            if (rig != null)
            {
                scaleCtrl = rig.GetComponent<VRScaleModeController>();
                if (scaleCtrl == null) scaleCtrl = rig.AddComponent<VRScaleModeController>();
                scaleCtrl.Configure(bigSpawnGo.transform, smallSpawnGo.transform, workshopToSmallBtn, pcToBigBtn, startBig: true);
                EditorUtility.SetDirty(scaleCtrl);
            }

            // 7. Wire small RAM task prerequisites + Macro RAM slot + PCRepairGameManager
            var smallRamTask = mgr.RamSeatTask;
            if (smallRamTask != null)
            {
                smallRamTask.ConfigureExpansionPrerequisites(ramLatchDust, macroRamSlot);
                EditorUtility.SetDirty(smallRamTask);
            }

            if (macroRamSlot != null)
            {
                SetMacroSlotSmallRef(macroRamSlot, smallRamTask, ramLatchDust);
                EditorUtility.SetDirty(macroRamSlot);
            }

            // Collect ALL FanRotator instances (5 existing giant + 3 mini workshop fans = 8)
            var allFans = Object.FindObjectsByType<FanRotator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            mgr.ConfigureExpansion(
                cobwebBarrier,
                ramLatchDust,
                upperHeatsinkDust,
                upperAuxTask,
                scaleCtrl,
                allFans,
                macroGpuLed);
            EditorUtility.SetDirty(mgr);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[VRScaleAndLevelExpansionBuilder] Сборка 2-х масштабов, паутины и 2-го этажа завершена. Вентиляторов: {allFans.Length}.");
        }

        private static VRMacroRamSlot BuildWorkshopAndMacroPc(
            Transform parent,
            PCRepairGameManager mgr,
            Material wallMat,
            Material floorMat,
            Material deskMat,
            Material blackMat,
            Material darkMetalMat,
            Material silverMat,
            Material pcbDarkMat,
            Material goldMat,
            Material cyanMat,
            Material ghostCyanMat,
            out Button scaleButton,
            List<FanRotator> macroFansOut,
            out Renderer macroGpuLedOut)
        {
            GameObject workshop = new GameObject("Workshop_Room");
            workshop.transform.SetParent(parent, false);
            workshop.transform.position = new Vector3(150f, 0f, 0f);

            // Static combinable geometry for Workshop_Room
            GameObject roomStatic = new GameObject("Workshop_Room_Static");
            roomStatic.transform.SetParent(workshop.transform, false);

            // Walkable floor (10m x 10m) at Y = 0
            CreateBox(roomStatic.transform, "Workshop_Floor", new Vector3(0f, -0.10f, 0f), new Vector3(10f, 0.20f, 10f), floorMat, true);
            CreateBox(roomStatic.transform, "Workshop_Wall_East", new Vector3(4.9f, 1.8f, 0f), new Vector3(0.20f, 3.6f, 10f), wallMat, true);
            CreateBox(roomStatic.transform, "Workshop_Wall_North", new Vector3(0f, 1.8f, 4.9f), new Vector3(10f, 3.6f, 0.20f), wallMat, true);
            CreateBox(roomStatic.transform, "Workshop_Wall_South", new Vector3(0f, 1.8f, -4.9f), new Vector3(10f, 3.6f, 0.20f), wallMat, true);

            // Workbench desk (top surface at Y = 0.85)
            CreateBox(roomStatic.transform, "Workshop_Desk_Top", new Vector3(0.25f, 0.80f, 0f), new Vector3(1.15f, 0.10f, 2.50f), deskMat, true);
            CreateBox(roomStatic.transform, "Workshop_Desk_Leg_1", new Vector3(-0.22f, 0.375f, -1.10f), new Vector3(0.08f, 0.75f, 0.08f), blackMat, true);
            CreateBox(roomStatic.transform, "Workshop_Desk_Leg_2", new Vector3(0.72f, 0.375f, -1.10f), new Vector3(0.08f, 0.75f, 0.08f), blackMat, true);
            CreateBox(roomStatic.transform, "Workshop_Desk_Leg_3", new Vector3(-0.22f, 0.375f, 1.10f), new Vector3(0.08f, 0.75f, 0.08f), blackMat, true);
            CreateBox(roomStatic.transform, "Workshop_Desk_Leg_4", new Vector3(0.72f, 0.375f, 1.10f), new Vector3(0.08f, 0.75f, 0.08f), blackMat, true);

            // Pedestal for Scale Button
            CreateBox(roomStatic.transform, "Workshop_Scale_Pedestal", new Vector3(-0.85f, 0.45f, -1.35f), new Vector3(0.38f, 0.90f, 0.38f), darkMetalMat, true);

            // Workshop Overhead Point Light (No shadows for fast performance)
            GameObject lightGo = new GameObject("Workshop_Ceiling_Light");
            lightGo.transform.SetParent(workshop.transform, false);
            lightGo.transform.localPosition = new Vector3(-0.4f, 3.1f, 0f);
            var ptLight = lightGo.AddComponent<Light>();
            ptLight.type = LightType.Point;
            ptLight.range = 14f;
            ptLight.intensity = 2.6f;
            ptLight.color = new Color(0.95f, 0.97f, 1.0f);
            ptLight.shadows = LightShadows.None;

            // Workshop Button ("ВНУТРЬ ПК")
            scaleButton = SpawnLockedButton(
                workshop.transform,
                "Big_Scale_Button",
                new Vector3(-0.85f, 0.91f, -1.35f),
                Quaternion.Euler(0f, 90f, 0f),
                new Vector3(1.1f, 1.1f, 1.1f),
                new Color(0.15f, 0.78f, 1.0f),
                "ВНУТРЬ ПК (Tab)",
                new Vector3(-0.85f, 1.06f, -1.35f),
                Quaternion.Euler(35f, 90f, 0f));

            // 1:1 Diagnostic Board on far side of desk facing -X
            BuildWorkshopDiagnosticBoard(workshop.transform, darkMetalMat, cyanMat);

            // 1:1 Macro Desktop PC on desk (open side facing -X toward player)
            GameObject macroPc = new GameObject("Macro_Desktop_PC");
            macroPc.transform.SetParent(workshop.transform, false);
            macroPc.transform.localPosition = new Vector3(0.28f, 0.85f, 0.35f);

            GameObject macroStatic = new GameObject("Macro_Desktop_PC_Static");
            macroStatic.transform.SetParent(macroPc.transform, false);

            // Chassis shell (0.28 wide in X, 0.50 tall in Y, 0.52 deep in Z, open on -X)
            CreateBox(macroStatic.transform, "Macro_Case_Bottom", new Vector3(0f, 0.015f, 0f), new Vector3(0.28f, 0.03f, 0.52f), blackMat, true);
            CreateBox(macroStatic.transform, "Macro_Case_Top", new Vector3(0f, 0.485f, 0f), new Vector3(0.28f, 0.03f, 0.52f), blackMat, true);
            CreateBox(macroStatic.transform, "Macro_Case_RightPlate", new Vector3(0.125f, 0.25f, 0f), new Vector3(0.03f, 0.46f, 0.52f), darkMetalMat, true);
            CreateBox(macroStatic.transform, "Macro_Case_Rear", new Vector3(0f, 0.25f, -0.245f), new Vector3(0.28f, 0.46f, 0.03f), blackMat, true);
            CreateBox(macroStatic.transform, "Macro_Case_Front", new Vector3(0f, 0.25f, 0.245f), new Vector3(0.28f, 0.46f, 0.03f), blackMat, true);
            CreateBox(macroStatic.transform, "Macro_PSU_Shroud", new Vector3(-0.01f, 0.075f, -0.05f), new Vector3(0.23f, 0.11f, 0.36f), darkMetalMat, true);
            CreateBox(macroStatic.transform, "Macro_Motherboard_PCB", new Vector3(0.095f, 0.29f, 0.01f), new Vector3(0.02f, 0.32f, 0.34f), pcbDarkMat, true);
            CreateBox(macroStatic.transform, "Macro_CPU_Heatsink", new Vector3(0.03f, 0.34f, -0.04f), new Vector3(0.09f, 0.10f, 0.10f), silverMat, true);
            CreateBox(macroStatic.transform, "Macro_GPU_Card", new Vector3(0.01f, 0.22f, -0.02f), new Vector3(0.15f, 0.045f, 0.26f), darkMetalMat, true);

            // Macro GPU RGB Strip (driven by PCRepairGameManager)
            var gpuLed = CreateBox(macroPc.transform, "Macro_GPU_LED_Bar", new Vector3(-0.068f, 0.22f, -0.02f), new Vector3(0.008f, 0.014f, 0.22f), cyanMat, false);
            var ledMat = new Material(LitShader);
            ledMat.name = "Mat_Macro_GPU_LED";
            ledMat.color = new Color(0.05f, 0.25f, 0.35f);
            gpuLed.GetComponent<Renderer>().sharedMaterial = ledMat;
            macroGpuLedOut = gpuLed.GetComponent<Renderer>();

            // 3 Mini 1:1 Spinning Fans (Macro_Fan_0..2)
            macroFansOut.Add(CreateMiniFan(macroPc.transform, "Macro_Fan_0_Rear", new Vector3(0.01f, 0.38f, -0.22f), Quaternion.identity, Vector3.forward, darkMetalMat, silverMat));
            macroFansOut.Add(CreateMiniFan(macroPc.transform, "Macro_Fan_1_CPU", new Vector3(-0.02f, 0.34f, -0.04f), Quaternion.Euler(0f, 90f, 0f), Vector3.forward, blackMat, cyanMat));
            macroFansOut.Add(CreateMiniFan(macroPc.transform, "Macro_Fan_2_Front", new Vector3(0.01f, 0.26f, 0.22f), Quaternion.identity, Vector3.forward, darkMetalMat, silverMat));

            // Macro PSU Breaker Lever mounted on -X side of PSU shroud
            BuildMacroPsuBreaker(macroPc.transform, darkMetalMat);

            // Macro Start Button on top front bezel
            BuildMacroStartButton(macroPc.transform);

            // Static neighboring RAM stick + empty Macro_RAM_Slot + loose Macro_RAM_Stick on desk
            CreateBox(macroStatic.transform, "Macro_RAM_Existing", new Vector3(0.065f, 0.33f, 0.105f), new Vector3(0.042f, 0.14f, 0.010f), cyanMat, false);

            GameObject macroSlotGo = new GameObject("Macro_RAM_Slot");
            macroSlotGo.transform.SetParent(macroPc.transform, false);
            macroSlotGo.transform.localPosition = new Vector3(0.065f, 0.33f, 0.132f);

            CreateBox(macroSlotGo.transform, "Macro_Slot_Rails", Vector3.zero, new Vector3(0.025f, 0.15f, 0.016f), blackMat, false);

            GameObject macroGhost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            macroGhost.name = "Macro_RAM_Ghost";
            macroGhost.transform.SetParent(macroSlotGo.transform, false);
            macroGhost.transform.localPosition = new Vector3(-0.01f, 0f, 0f);
            macroGhost.transform.localScale = new Vector3(0.040f, 0.14f, 0.011f);
            macroGhost.GetComponent<Renderer>().sharedMaterial = ghostCyanMat;
            Object.DestroyImmediate(macroGhost.GetComponent<Collider>());

            var macroLamp = CreateBox(macroSlotGo.transform, "Macro_RAM_Status_Lamp", new Vector3(-0.02f, 0.09f, 0f), new Vector3(0.016f, 0.016f, 0.016f), cyanMat, false);
            var lampMat = new Material(LitShader);
            lampMat.name = "Mat_Macro_RAM_Lamp";
            macroLamp.GetComponent<Renderer>().sharedMaterial = lampMat;

            GameObject snapGo = new GameObject("Macro_RAM_SnapZone");
            snapGo.transform.SetParent(macroSlotGo.transform, false);
            snapGo.transform.localPosition = new Vector3(-0.01f, 0f, 0f);
            var trig = snapGo.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 0.13f;
            snapGo.AddComponent<GrabbablesInTrigger>();
            var macroSnap = snapGo.AddComponent<SnapZone>();
            macroSnap.OnlyAllowNames = new List<string> { "Macro_RAM_Stick" };
            macroSnap.CanRemoveItem = false;
            macroSnap.MaxDropTime = 0.6f;

            // Loose grabbable Macro_RAM_Stick resting on desk in front of player
            GameObject stickGo = new GameObject("Macro_RAM_Stick");
            stickGo.transform.SetParent(workshop.transform, false);
            stickGo.transform.localPosition = new Vector3(-0.08f, 0.872f, -0.35f);
            stickGo.transform.localRotation = Quaternion.Euler(0f, 18f, 90f);
            stickGo.layer = LayerMask.NameToLayer("Grabbable") >= 0 ? LayerMask.NameToLayer("Grabbable") : 0;

            CreateBox(stickGo.transform, "Macro_Stick_Body", Vector3.zero, new Vector3(0.042f, 0.145f, 0.012f), pcbDarkMat, false);
            CreateBox(stickGo.transform, "Macro_Stick_Pins", new Vector3(0.022f, 0f, 0f), new Vector3(0.008f, 0.135f, 0.006f), goldMat, false);
            CreateBox(stickGo.transform, "Macro_Stick_Accent", new Vector3(-0.020f, 0f, 0f), new Vector3(0.008f, 0.140f, 0.014f), cyanMat, false);

            var stickCol = stickGo.AddComponent<BoxCollider>();
            stickCol.size = new Vector3(0.055f, 0.155f, 0.024f);
            var stickRb = stickGo.AddComponent<Rigidbody>();
            stickRb.mass = 0.25f;
            stickRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var stickGrab = stickGo.AddComponent<Grabbable>();
            stickGrab.GrabButton = GrabButton.Grip;
            stickGrab.Grabtype = HoldType.HoldDown;
            stickGrab.GrabPhysics = GrabPhysics.Kinematic;
            stickGrab.GrabMechanic = GrabType.Precise;
            stickGrab.RemoteGrabbable = true;
            stickGrab.RemoteGrabDistance = 1.6f;
            stickGrab.CanBeSnappedToSnapZone = true;
            AttachChildGrabColliders(stickGrab);

            var macroSlot = macroSlotGo.AddComponent<VRMacroRamSlot>();
            macroSlot.Configure(macroSnap, stickGrab, macroGhost, macroLamp.GetComponent<Renderer>(), mgr.RamSeatTask, null);
            return macroSlot;
        }

        private static FanRotator CreateMiniFan(Transform parent, string name, Vector3 localPos, Quaternion localRot, Vector3 axis, Material frameMat, Material bladeMat)
        {
            GameObject fanGo = new GameObject(name);
            fanGo.transform.SetParent(parent, false);
            fanGo.transform.localPosition = localPos;
            fanGo.transform.localRotation = localRot;

            CreateBox(fanGo.transform, "Hub", Vector3.zero, new Vector3(0.032f, 0.032f, 0.016f), frameMat, false);
            for (int i = 0; i < 6; i++)
            {
                GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = $"Blade_{i}";
                blade.transform.SetParent(fanGo.transform, false);
                float angle = i * 60f;
                blade.transform.localRotation = Quaternion.Euler(0f, 0f, angle) * Quaternion.Euler(22f, 0f, 0f);
                blade.transform.localPosition = Quaternion.Euler(0f, 0f, angle) * new Vector3(0f, 0.034f, 0f);
                blade.transform.localScale = new Vector3(0.014f, 0.042f, 0.004f);
                blade.GetComponent<Renderer>().sharedMaterial = bladeMat;
                Object.DestroyImmediate(blade.GetComponent<Collider>());
            }

            var rot = fanGo.AddComponent<FanRotator>();
            var so = new SerializedObject(rot);
            so.FindProperty("rotationAxis").vector3Value = axis;
            so.FindProperty("maxSpeed").floatValue = 720f;
            so.ApplyModifiedPropertiesWithoutUndo();
            rot.isSpinning = false;
            return rot;
        }

        private static void BuildMacroPsuBreaker(Transform macroPc, Material darkMetalMat)
        {
            GameObject holder = new GameObject("Macro_PSU_Breaker");
            holder.transform.SetParent(macroPc, false);
            holder.transform.localPosition = new Vector3(-0.145f, 0.08f, -0.05f);
            holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var lamp = CreateBox(holder.transform, "Power_Indicator_Lamp", new Vector3(0f, 0.05f, 0f), new Vector3(0.025f, 0.016f, 0.02f), darkMetalMat, false);
            var lampMat = new Material(LitShader);
            lampMat.name = "Mat_Macro_Breaker_Lamp";
            lamp.GetComponent<Renderer>().sharedMaterial = lampMat;

            Text stateLbl = CreateWorldLabel(holder.transform, "Macro_Breaker_Label", "ВКЛ", new Vector3(0f, 0.08f, -0.01f), Quaternion.identity, 26, Color.red);

            GameObject leverPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BNG Framework/Prefabs/Lever.prefab");
            Lever bngLever = null;
            if (leverPrefab != null)
            {
                GameObject leverGo = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
                leverGo.name = "Macro_Breaker_Lever_Prefab";
                leverGo.transform.SetParent(holder.transform, false);
                leverGo.transform.localPosition = new Vector3(0f, 0f, -0.02f);
                leverGo.transform.localRotation = Quaternion.identity;
                leverGo.transform.localScale = new Vector3(0.28f, 0.28f, 0.28f);

                LockPrefabMountRoot(leverGo);
                HalveAudioVolume(leverGo);
                foreach (Transform c in leverGo.transform)
                {
                    if (c.name.StartsWith("BNG_Buttons")) c.gameObject.SetActive(false);
                }

                bngLever = leverGo.GetComponentInChildren<Lever>();
                if (bngLever != null)
                {
                    bngLever.InitialXRotation = 0f;
                    bngLever.MinimumXRotation = -45f;
                    bngLever.MaximumXRotation = 45f;
                    bngLever.SwitchTolerance = 22f;
                    bngLever.ReturnToCenter = false;
                    bngLever.AllowPhysicsForces = false;
                    bngLever.UseSmoothLook = true;
                    bngLever.SmoothLookSpeed = 18f;
                    bngLever.DropLeverOnActivation = false;
                    bngLever.SetLeverAngle(0f);

                    var hj = bngLever.GetComponent<HingeJoint>();
                    if (hj != null)
                    {
                        hj.enableCollision = false;
                        var limits = hj.limits;
                        limits.min = -45f;
                        limits.max = 45f;
                        hj.limits = limits;
                    }
                    var rb = bngLever.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        rb.constraints = RigidbodyConstraints.FreezePosition;
                    }
                    var grab = bngLever.GetComponent<Grabbable>();
                    if (grab != null)
                    {
                        grab.ParentToHands = false;
                        grab.SecondaryGrabBehavior = OtherGrabBehavior.None;
                        grab.BreakDistance = 0.6f;
                        AttachChildGrabColliders(grab);
                    }
                }
            }

            var breaker = holder.AddComponent<VRPowerBreaker>();
            breaker.Configure(bngLever, lamp.GetComponent<Renderer>(), stateLbl);
        }

        private static void BuildMacroStartButton(Transform macroPc)
        {
            GameObject holder = new GameObject("Macro_Start_Button_Holder");
            holder.transform.SetParent(macroPc, false);
            holder.transform.localPosition = new Vector3(-0.08f, 0.502f, 0.20f);

            Text startLbl = CreateWorldLabel(holder.transform, "Macro_Start_Label", "ПУСК ПК", new Vector3(0f, 0.08f, 0f), Quaternion.Euler(0f, 90f, 0f), 26, Color.white);

            Button bngBtn = SpawnLockedButton(
                holder.transform,
                "Macro_Start_Button",
                Vector3.zero,
                Quaternion.identity,
                new Vector3(0.55f, 0.55f, 0.55f),
                new Color(0.95f, 0.78f, 0.15f),
                null,
                Vector3.zero,
                Quaternion.identity);

            Renderer capRend = bngBtn != null ? bngBtn.GetComponent<Renderer>() : null;
            var startBtn = holder.AddComponent<VRStartButton>();
            startBtn.Configure(bngBtn, capRend, startLbl);
        }

        private static void BuildWorkshopDiagnosticBoard(Transform workshop, Material darkMetalMat, Material cyanMat)
        {
            GameObject boardStand = new GameObject("Workshop_Diagnostic_Board");
            boardStand.transform.SetParent(workshop, false);
            boardStand.transform.localPosition = new Vector3(0.85f, 1.50f, -0.75f);
            boardStand.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);

            CreateBox(boardStand.transform, "Board_Backing", new Vector3(0f, 0f, 0.025f), new Vector3(1.15f, 0.76f, 0.03f), darkMetalMat, false);
            CreateBox(boardStand.transform, "Board_Top_Accent", new Vector3(0f, 0.39f, 0.025f), new Vector3(1.18f, 0.025f, 0.04f), cyanMat, false);

            GameObject canvasGo = new GameObject("Diagnostic_Canvas");
            canvasGo.transform.SetParent(boardStand.transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0f, -0.002f);
            canvasGo.transform.localScale = new Vector3(0.0013f, 0.0013f, 0.0013f);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(850f, 560f);
            canvasGo.AddComponent<CanvasScaler>();

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject bgGo = new GameObject("Panel_BG");
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0.05f, 0.08f, 0.12f, 0.96f);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            Text headerTxt = CreateUiText(canvasGo.transform, "Header_Text", font, 30, FontStyle.Bold, new Color(0.25f, 0.90f, 1.0f),
                new Vector2(0f, 222f), new Vector2(790f, 56f), TextAnchor.MiddleLeft);

            Text checklistTxt = CreateUiText(canvasGo.transform, "Checklist_Text", font, 20, FontStyle.Normal, Color.white,
                new Vector2(0f, 20f), new Vector2(790f, 320f), TextAnchor.UpperLeft);
            checklistTxt.supportRichText = true;
            checklistTxt.lineSpacing = 1.15f;

            GameObject bannerGo = new GameObject("Status_Banner");
            bannerGo.transform.SetParent(canvasGo.transform, false);
            var bannerImg = bannerGo.AddComponent<Image>();
            bannerImg.color = new Color(0.10f, 0.25f, 0.40f, 0.95f);
            var bannerRt = bannerGo.GetComponent<RectTransform>();
            bannerRt.anchoredPosition = new Vector2(0f, -205f);
            bannerRt.sizeDelta = new Vector2(790f, 72f);

            Text bannerTxt = CreateUiText(bannerGo.transform, "Banner_Text", font, 22, FontStyle.Bold, Color.white,
                Vector2.zero, new Vector2(760f, 64f), TextAnchor.MiddleCenter);

            var board = boardStand.AddComponent<VRDiagnosticBoard>();
            board.Configure(headerTxt, checklistTxt, bannerTxt, bannerImg);
        }

        private static Button AddScaleButtonToSmallConsole(GameObject smallConsole, Material darkMetalMat)
        {
            if (smallConsole == null) return null;

            Button bngBtn = SpawnLockedButton(
                smallConsole.transform,
                "Small_Scale_Button",
                new Vector3(0.04f, 0.961f, 0.14f),
                Quaternion.identity,
                new Vector3(1.35f, 1.35f, 1.35f),
                new Color(0.15f, 0.78f, 1.0f),
                null,
                Vector3.zero,
                Quaternion.identity);

            var lc = smallConsole.transform.Find("Console_Label_Canvas");
            if (lc != null)
            {
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                CreateUiText(lc, "Small_Scale_Button_Text", font, 28, FontStyle.Bold, new Color(0.25f, 0.90f, 1.0f),
                    new Vector2(0f, -55f), new Vector2(260f, 65f), TextAnchor.MiddleCenter, "МАСШТАБ 1:1");
            }

            return bngBtn;
        }

        private static void ResizeGiantBoardForEightSteps()
        {
            var giantBoard = GameObject.Find("VR_Diagnostic_Board");
            if (giantBoard == null) return;

            var checklistTr = giantBoard.transform.Find("Diagnostic_Canvas/Checklist_Text");
            if (checklistTr != null)
            {
                var txt = checklistTr.GetComponent<Text>();
                if (txt != null)
                {
                    txt.fontSize = 20;
                    txt.lineSpacing = 1.15f;
                    var rt = txt.GetComponent<RectTransform>();
                    if (rt != null)
                    {
                        rt.anchoredPosition = new Vector2(0f, 22f);
                        rt.sizeDelta = new Vector2(790f, 320f);
                    }
                    EditorUtility.SetDirty(txt);
                }
            }
        }

        private static VRDustGroupTask BuildRamLatchMicroDust(Transform parent, Material darkMetalMat, Material dustMat)
        {
            GameObject groupGo = new GameObject("RAM_Latch_Dust_Task");
            groupGo.transform.SetParent(parent, false);
            groupGo.transform.position = new Vector3(12.60f, 0f, 2.15f);

            // Latch overhang housing creating a low gap (Y = 0..1.45m) at South end of RAM slot
            CreateBox(groupGo.transform, "RAM_Latch_Clip_Overhang", new Vector3(0f, 1.75f, 0.25f), new Vector3(2.4f, 0.55f, 1.25f), darkMetalMat, false);

            var piles = new List<DustPile>();
            piles.Add(CreateDustCluster(groupGo.transform, "RAM_Latch_Dust_0", new Vector3(-0.55f, 0.42f, 0.05f), 0.48f, dustMat));
            piles.Add(CreateDustCluster(groupGo.transform, "RAM_Latch_Dust_1", new Vector3(0.55f, 0.42f, 0.05f), 0.48f, dustMat));

            var task = groupGo.AddComponent<VRDustGroupTask>();
            task.Configure("Защёлка ОЗУ (пыль)", piles.ToArray(), notifyManager: true);
            return task;
        }

        private static VRCobwebBarrier BuildGpuDividerAndCobwebs(
            Transform parent,
            Material darkMetalMat,
            Material cyanMat,
            Material cobwebMat)
        {
            GameObject divRoot = new GameObject("GPU_Zone_Divider");
            divRoot.transform.SetParent(parent, false);

            GameObject divStatic = new GameObject("GPU_Divider_Static");
            divStatic.transform.SetParent(divRoot.transform, false);

            // Seal West tiny gap beyond GPU edge (X <= -20.5)
            CreateBox(divStatic.transform, "GPU_Divider_West_Wall", new Vector3(-21.3f, 9.5f, -3.9f), new Vector3(2.0f, 19.0f, 6.4f), darkMetalMat, true);

            // Walkable 4.0m x 3.2m tunnel at X ∈ [10.6..14.6], Y ∈ [0..3.2]
            // Arch top stops at Y = 9.80 to keep Upper_L_Bridge (Y >= 9.82) completely clear
            CreateBox(divStatic.transform, "GPU_Divider_Arch_Top", new Vector3(12.6f, 6.50f, -3.9f), new Vector3(4.0f, 6.60f, 5.8f), darkMetalMat, true);

            // East section X ∈ [14.6..26.0], Y ∈ [0..10.0] stops before Hard_Drive_3_5 (minX=26.44) & below Upper_L_PCB_East (Y=10.0)
            CreateBox(divStatic.transform, "GPU_Divider_East_Left", new Vector3(20.3f, 5.00f, -3.9f), new Vector3(11.4f, 10.00f, 5.8f), darkMetalMat, true);

            // Rectangular cutout around Hard_Drive_3_5 (X ∈ [26.44..34.56], Y ∈ [5.08..7.50]):
            // Leave Y ∈ [4.90..7.70] clear visually so wall never slices the HDD
            CreateBox(divStatic.transform, "GPU_Divider_East_UnderHDD", new Vector3(30.5f, 2.45f, -3.9f), new Vector3(9.0f, 4.90f, 5.8f), darkMetalMat, true);
            CreateBox(divStatic.transform, "GPU_Divider_East_OverHDD", new Vector3(30.5f, 13.35f, -3.9f), new Vector3(9.0f, 11.30f, 5.8f), darkMetalMat, true);
            CreateBox(divStatic.transform, "GPU_Divider_East_Right", new Vector3(36.55f, 9.50f, -3.9f), new Vector3(3.1f, 19.0f, 5.8f), darkMetalMat, true);

            CreateBox(divStatic.transform, "GPU_Tunnel_Trim", new Vector3(12.6f, 3.28f, -6.78f), new Vector3(4.2f, 0.18f, 0.16f), cyanMat, false);

            // Invisible thin collider inside HDD cutout center so player cannot squeeze through 0.18m margin around HDD
            GameObject seamBlocker = new GameObject("HDD_Cutout_Seam_Blocker");
            seamBlocker.transform.SetParent(divRoot.transform, false);
            seamBlocker.transform.position = new Vector3(30.5f, 6.30f, -3.9f);
            seamBlocker.layer = 0;
            var seamCol = seamBlocker.AddComponent<BoxCollider>();
            seamCol.size = new Vector3(9.0f, 2.80f, 0.50f);
            seamCol.isTrigger = false;

            // Cobweb Barrier inside under-GPU tunnel (X = 12.6, Z = -3.9)
            GameObject cobwebRoot = new GameObject("Under_GPU_Cobweb_Barrier");
            cobwebRoot.transform.SetParent(divRoot.transform, false);
            cobwebRoot.transform.position = new Vector3(12.6f, 0f, -3.9f);

            GameObject blockerGo = new GameObject("GPU_Cobweb_Blocker_Col");
            blockerGo.transform.SetParent(cobwebRoot.transform, false);
            blockerGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var blockerCol = blockerGo.AddComponent<BoxCollider>();
            blockerCol.size = new Vector3(4.0f, 3.2f, 1.8f);
            blockerCol.isTrigger = false;

            GameObject visualRoot = new GameObject("Cobweb_Visual_Root");
            visualRoot.transform.SetParent(cobwebRoot.transform, false);

            for (int i = 0; i < 6; i++)
            {
                var strand = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strand.name = $"Cobweb_Strand_{i}";
                strand.transform.SetParent(visualRoot.transform, false);
                float xOff = -1.4f + i * 0.56f;
                float tilt = (i % 2 == 0) ? 28f : -32f;
                strand.transform.localPosition = new Vector3(xOff, 1.55f + (i % 3) * 0.25f, -0.35f + (i % 2) * 0.55f);
                strand.transform.localRotation = Quaternion.Euler(0f, (i % 2 == 0) ? 8f : -8f, tilt);
                strand.transform.localScale = new Vector3(0.08f, 3.6f, 0.04f);
                strand.GetComponent<Renderer>().sharedMaterial = cobwebMat;
                Object.DestroyImmediate(strand.GetComponent<Collider>());
            }

            // 3 Cobweb DustPiles positioned at South entrance face of tunnel so brush reaches them effortlessly
            var webPiles = new[]
            {
                CreateCobwebPile(cobwebRoot.transform, "Cobweb_Pile_0", new Vector3(-1.15f, 1.15f, -1.35f), 0.92f, cobwebMat),
                CreateCobwebPile(cobwebRoot.transform, "Cobweb_Pile_1", new Vector3(0.00f, 1.35f, -1.35f), 0.95f, cobwebMat),
                CreateCobwebPile(cobwebRoot.transform, "Cobweb_Pile_2", new Vector3(1.15f, 1.15f, -1.35f), 0.92f, cobwebMat)
            };

            // Collect North-side existing Grapple Anchors to gate behind cobwebs
            var gatedList = new List<VRGrappleAnchor>();
            foreach (var anchor in Object.FindObjectsByType<VRGrappleAnchor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (anchor != null && anchor.name != "Grapple_Anchor_PSU_Console")
                {
                    gatedList.Add(anchor);
                }
            }

            var barrier = cobwebRoot.AddComponent<VRCobwebBarrier>();
            barrier.Configure(blockerCol, visualRoot, webPiles, gatedList.ToArray());
            return barrier;
        }

        private static void BuildSouthVacuumShelf(Transform expansionRoot, Material darkMetalMat, Material cyanMat, Material silverMat)
        {
            GameObject shelf = new GameObject("South_Vacuum_Shelf");
            shelf.transform.SetParent(expansionRoot, false);
            shelf.transform.position = new Vector3(22.0f, 0f, -18.5f);

            CreateBox(shelf.transform, "South_Vacuum_Shelf_Top", new Vector3(0f, 0.90f, 0f), new Vector3(2.4f, 0.22f, 1.5f), darkMetalMat, true);
            CreateBox(shelf.transform, "South_Vacuum_Shelf_Trim", new Vector3(0f, 0.98f, -0.72f), new Vector3(2.4f, 0.08f, 0.08f), cyanMat, false);
            CreateBox(shelf.transform, "South_Vacuum_Shelf_Leg_L", new Vector3(-1.0f, 0.40f, 0f), new Vector3(0.25f, 0.80f, 1.2f), silverMat, true);
            CreateBox(shelf.transform, "South_Vacuum_Shelf_Leg_R", new Vector3(1.0f, 0.40f, 0f), new Vector3(0.25f, 0.80f, 1.2f), silverMat, true);
        }

        private static void MoveVacuumToSouthShelf(Material blackMat, Material cyanMat, Material silverMat, Material orangeMat)
        {
            var mvpRoot = GameObject.Find("VR_MVP_Gameplay");
            var vacGo = GameObject.Find("VR_Tool_VacuumBrush");
            if (vacGo == null)
            {
                vacGo = new GameObject("VR_Tool_VacuumBrush");
                int grabLayer = LayerMask.NameToLayer("Grabbable") >= 0 ? LayerMask.NameToLayer("Grabbable") : 10;

                var rbNew = vacGo.AddComponent<Rigidbody>();
                rbNew.useGravity = true;
                rbNew.isKinematic = false;
                rbNew.mass = 0.4f;

                CreateBox(vacGo.transform, "Vacuum_Handle", Vector3.zero, new Vector3(0.06f, 0.06f, 0.24f), blackMat, true);
                CreateBox(vacGo.transform, "Vacuum_Motor", new Vector3(0f, 0.03f, 0.14f), new Vector3(0.11f, 0.11f, 0.14f), cyanMat, true);
                CreateBox(vacGo.transform, "Vacuum_Nozzle", new Vector3(0f, 0.01f, 0.28f), new Vector3(0.07f, 0.04f, 0.16f), silverMat, true);
                CreateBox(vacGo.transform, "Vacuum_Bristles", new Vector3(0f, -0.02f, 0.35f), new Vector3(0.10f, 0.05f, 0.06f), orangeMat, true);

                foreach (Transform ch in vacGo.GetComponentsInChildren<Transform>(true))
                {
                    ch.gameObject.layer = grabLayer;
                }

                GameObject vacZone = new GameObject("Nozzle_Trigger");
                vacZone.transform.SetParent(vacGo.transform, false);
                vacZone.transform.localPosition = new Vector3(0f, 0f, 0.36f);
                var vacTrig = vacZone.AddComponent<SphereCollider>();
                vacTrig.isTrigger = true;
                vacTrig.radius = 0.32f;

                var vacGrab = vacGo.AddComponent<Grabbable>();
                vacGrab.GrabPhysics = GrabPhysics.Kinematic;
                vacGrab.GrabMechanic = GrabType.Precise;
                vacGrab.RemoteGrabbable = true;
                vacGrab.RemoteGrabDistance = 2.0f;
                AttachChildGrabColliders(vacGrab);

                var vacScript = vacGo.AddComponent<VRVacuumBrush>();
                vacScript.Configure(vacGrab, vacTrig);
            }

            if (mvpRoot != null)
            {
                Undo.SetTransformParent(vacGo.transform, mvpRoot.transform, true, "Keep Vacuum in VR_MVP_Gameplay");
            }

            vacGo.transform.position = new Vector3(22.0f, 1.10f, -18.5f);
            vacGo.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

            var rb = vacGo.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            EditorUtility.SetDirty(vacGo);
        }

        private static void BuildCasePerimeterSeals(Transform expansionRoot, Material blackMat)
        {
            GameObject sealsRoot = new GameObject("Case_Perimeter_Seals");
            sealsRoot.transform.SetParent(expansionRoot, false);

            GameObject collidersRoot = new GameObject("Case_Boundary_Colliders");
            collidersRoot.transform.SetParent(sealsRoot.transform, false);

            AddBoundaryBox(collidersRoot.transform, "Case_Boundary_West", new Vector3(-22.35f, 9.5f, -6.0f), new Vector3(0.8f, 21.0f, 70.0f));
            AddBoundaryBox(collidersRoot.transform, "Case_Boundary_East", new Vector3(38.35f, 9.5f, -6.0f), new Vector3(0.8f, 21.0f, 70.0f));
            AddBoundaryBox(collidersRoot.transform, "Case_Boundary_South", new Vector3(8.0f, 9.5f, -40.65f), new Vector3(62.0f, 21.0f, 0.8f));
            AddBoundaryBox(collidersRoot.transform, "Case_Boundary_North", new Vector3(8.0f, 9.5f, 28.55f), new Vector3(62.0f, 21.0f, 0.8f));
            AddBoundaryBox(collidersRoot.transform, "Case_Boundary_Ceiling", new Vector3(8.0f, 19.35f, -6.0f), new Vector3(62.0f, 0.8f, 70.0f));
            AddBoundaryBox(collidersRoot.transform, "PSU_Rear_Corridor_Blocker", new Vector3(-13.8f, 4.2f, -39.4f), new Vector3(16.5f, 8.6f, 1.8f));

            GameObject sealsStatic = new GameObject("Case_Seals_Static");
            sealsStatic.transform.SetParent(sealsRoot.transform, false);

            CreateBox(sealsStatic.transform, "West_Exterior_Backplate", new Vector3(-22.25f, 9.5f, -6.0f), new Vector3(0.20f, 19.2f, 68.8f), blackMat, false);
            CreateBox(sealsStatic.transform, "East_Exterior_Backplate", new Vector3(38.25f, 9.5f, -6.0f), new Vector3(0.20f, 19.2f, 68.8f), blackMat, false);
            CreateBox(sealsStatic.transform, "South_Exterior_Backplate", new Vector3(8.0f, 9.5f, -40.48f), new Vector3(60.6f, 19.2f, 0.20f), blackMat, false);
            CreateBox(sealsStatic.transform, "North_Exterior_Backplate", new Vector3(8.0f, 9.5f, 28.38f), new Vector3(60.6f, 19.2f, 0.20f), blackMat, false);
        }

        private static void AddBoundaryBox(Transform parent, string name, Vector3 pos, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.layer = 0;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            bc.isTrigger = false;
        }

        private static VRSnapRepairTask BuildUpperLBoard(
            Transform parent,
            Material pcbGreenMat,
            Material darkMetalMat,
            Material silverMat,
            Material blackMat,
            Material yellowMat,
            Material goldMat,
            Material cyanMat,
            Material dustMat,
            Material ghostYellowMat,
            VRCobwebBarrier cobwebBarrier,
            out VRDustGroupTask upperDustOut)
        {
            GameObject upperRoot = new GameObject("Upper_L_Daughterboard");
            upperRoot.transform.SetParent(parent, false);

            GameObject upperStatic = new GameObject("Upper_L_Board_Static");
            upperStatic.transform.SetParent(upperRoot.transform, false);

            // Step ramp connecting GPU_Balcony_Walkway (X=8.63, Y=9.89, Z=-3.5) -> Upper East wing (X=15.5, Y=10.30, Z=-3.5)
            for (int s = 0; s < 5; s++)
            {
                float t = (s + 0.5f) / 5f;
                float x = Mathf.Lerp(8.6f, 15.5f, t);
                float y = Mathf.Lerp(9.82f, 10.15f, t);
                CreateBox(upperStatic.transform, $"Upper_L_Bridge_Step_{s}", new Vector3(x, y, -3.5f), new Vector3(1.45f, 0.25f, 3.2f), darkMetalMat, true);
            }

            // East wing of "Г": X ∈ [15.5..23.5], Z ∈ [-9.0..26.0], top surface Y = 10.30
            CreateBox(upperStatic.transform, "Upper_L_PCB_East", new Vector3(19.5f, 10.15f, 8.5f), new Vector3(8.0f, 0.30f, 35.0f), pcbGreenMat, true);

            // North wing of "Г": X ∈ [-12.5..15.5], Z ∈ [19.0..26.0], minZ=19.0 clears CPU_Tower_Cooler (maxZ=18.90)
            CreateBox(upperStatic.transform, "Upper_L_PCB_North", new Vector3(1.5f, 10.15f, 22.5f), new Vector3(28.0f, 0.30f, 7.0f), pcbGreenMat, true);

            // Support columns on East edge down to case floor
            CreateBox(upperStatic.transform, "Upper_L_Pillar_SE", new Vector3(23.0f, 5.0f, -8.2f), new Vector3(0.75f, 10.0f, 0.75f), darkMetalMat, true);
            CreateBox(upperStatic.transform, "Upper_L_Pillar_NE", new Vector3(23.0f, 5.0f, 25.2f), new Vector3(0.75f, 10.0f, 0.75f), darkMetalMat, true);
            CreateBox(upperStatic.transform, "Upper_L_Pillar_NW", new Vector3(-11.8f, 5.0f, 25.2f), new Vector3(0.75f, 10.0f, 0.75f), darkMetalMat, true);

            // VRM Heatsink Arch over micro-dust on North Wing (center X=1.5, Z=22.5, arch gap Y=10.30..11.20)
            CreateBox(upperStatic.transform, "Upper_Heatsink_Top", new Vector3(1.5f, 11.45f, 22.5f), new Vector3(5.6f, 0.45f, 3.0f), silverMat, true);
            CreateBox(upperStatic.transform, "Upper_Heatsink_Foot_L", new Vector3(-1.1f, 10.75f, 22.5f), new Vector3(0.45f, 0.90f, 2.8f), darkMetalMat, true);
            CreateBox(upperStatic.transform, "Upper_Heatsink_Foot_R", new Vector3(4.1f, 10.75f, 22.5f), new Vector3(0.45f, 0.90f, 2.8f), darkMetalMat, true);

            // Micro-dust cluster underneath Upper Heatsink
            GameObject upperDustGo = new GameObject("Upper_Heatsink_Dust_Task");
            upperDustGo.transform.SetParent(upperRoot.transform, false);
            upperDustGo.transform.position = new Vector3(1.5f, 10.30f, 22.5f);

            var upperPiles = new[]
            {
                CreateDustCluster(upperDustGo.transform, "Upper_Dust_0", new Vector3(-1.1f, 0.35f, 0f), 0.55f, dustMat),
                CreateDustCluster(upperDustGo.transform, "Upper_Dust_1", new Vector3(0.0f, 0.35f, 0.3f), 0.55f, dustMat),
                CreateDustCluster(upperDustGo.transform, "Upper_Dust_2", new Vector3(1.1f, 0.35f, -0.2f), 0.55f, dustMat)
            };
            upperDustOut = upperDustGo.AddComponent<VRDustGroupTask>();
            upperDustOut.Configure("2-й этаж: радиатор (пыль)", upperPiles, notifyManager: true);

            // 4-pin Auxiliary Power Socket + Loose Plug on East-North corner
            GameObject auxTaskGo = new GameObject("Upper_Board_Aux_Task");
            auxTaskGo.transform.SetParent(upperRoot.transform, false);
            auxTaskGo.transform.position = new Vector3(18.5f, 10.30f, 22.5f);

            var sock = CreateBox(auxTaskGo.transform, "Upper_Aux_4Pin_Socket", new Vector3(0f, 0.22f, 0f), new Vector3(0.85f, 0.44f, 0.85f), blackMat, true);
            CreateBox(sock.transform, "Aux_Socket_Pins", new Vector3(0f, 0.25f, 0f), new Vector3(0.60f, 0.20f, 0.60f), goldMat, false);

            GameObject auxGhost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            auxGhost.name = "Upper_Aux_Ghost";
            auxGhost.transform.SetParent(auxTaskGo.transform, false);
            auxGhost.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            auxGhost.transform.localScale = new Vector3(0.75f, 0.52f, 0.75f);
            auxGhost.GetComponent<Renderer>().sharedMaterial = ghostYellowMat;
            Object.DestroyImmediate(auxGhost.GetComponent<Collider>());

            GameObject auxSnapGo = new GameObject("Upper_Aux_SnapZone");
            auxSnapGo.transform.SetParent(auxTaskGo.transform, false);
            auxSnapGo.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            var trig = auxSnapGo.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 0.95f;
            auxSnapGo.AddComponent<GrabbablesInTrigger>();
            var auxSnap = auxSnapGo.AddComponent<SnapZone>();
            auxSnap.OnlyAllowNames = new List<string> { "VR_Upper_4Pin_Plug" };
            auxSnap.CanRemoveItem = false;
            auxSnap.MaxDropTime = 0.6f;

            // Loose grabbable VR_Upper_4Pin_Plug resting on East wing
            GameObject plugGo = new GameObject("VR_Upper_4Pin_Plug");
            plugGo.transform.SetParent(upperRoot.transform, false);
            plugGo.transform.position = new Vector3(19.5f, 10.58f, 14.0f);
            plugGo.layer = LayerMask.NameToLayer("Grabbable") >= 0 ? LayerMask.NameToLayer("Grabbable") : 0;

            CreateBox(plugGo.transform, "Aux_Plug_Body", Vector3.zero, new Vector3(0.72f, 0.48f, 0.72f), yellowMat, false);
            CreateBox(plugGo.transform, "Aux_Plug_Latch", new Vector3(0f, 0.12f, -0.38f), new Vector3(0.28f, 0.28f, 0.14f), blackMat, false);

            var plugCol = plugGo.AddComponent<BoxCollider>();
            plugCol.size = new Vector3(0.80f, 0.54f, 0.80f);
            var plugRb = plugGo.AddComponent<Rigidbody>();
            plugRb.mass = 0.4f;
            plugRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var plugGrab = plugGo.AddComponent<Grabbable>();
            plugGrab.GrabButton = GrabButton.Grip;
            plugGrab.Grabtype = HoldType.HoldDown;
            plugGrab.GrabPhysics = GrabPhysics.Kinematic;
            plugGrab.GrabMechanic = GrabType.Precise;
            plugGrab.RemoteGrabbable = true;
            plugGrab.RemoteGrabDistance = 2.0f;
            plugGrab.CanBeSnappedToSnapZone = true;
            AttachChildGrabColliders(plugGrab);

            var auxTask = auxTaskGo.AddComponent<VRSnapRepairTask>();
            auxTask.Configure("Питание 2-го этажа (4-pin)", auxSnap, plugGrab, auxGhost, powerOffRequired: true, shockOnGrab: true);

            // Grapple Anchor on East Wing (gated by cobweb barrier!)
            GameObject anchorGo = new GameObject("Grapple_Anchor_Upper_LBoard");
            anchorGo.transform.SetParent(upperRoot.transform, false);
            anchorGo.transform.position = new Vector3(19.5f, 11.6f, -5.8f);

            var ringMesh = CreateBox(anchorGo.transform, "Anchor_Ring", Vector3.zero, new Vector3(0.85f, 0.85f, 0.20f), cyanMat, false);
            var ringMat = new Material(LitShader);
            ringMat.name = "Mat_Upper_Grapple_Ring";
            ringMat.color = new Color(0.15f, 0.78f, 1.0f);
            ringMesh.GetComponent<Renderer>().sharedMaterial = ringMat;

            GameObject landGo = new GameObject("Landing_Point");
            landGo.transform.SetParent(anchorGo.transform, false);
            landGo.transform.position = new Vector3(19.5f, 10.35f, -5.0f);
            landGo.transform.rotation = Quaternion.identity;

            var anchorComp = anchorGo.AddComponent<VRGrappleAnchor>();
            anchorComp.Configure("2-й этаж: Г-плата", anchorGo.transform, landGo.transform, ringMesh.GetComponent<Renderer>(), rotateOnLand: false);

            // Also include this new upper grapple anchor in cobwebBarrier's gatedAnchors
            if (cobwebBarrier != null)
            {
                var so = new SerializedObject(cobwebBarrier);
                var prop = so.FindProperty("gatedAnchors");
                if (prop != null && prop.isArray)
                {
                    int idx = prop.arraySize;
                    prop.InsertArrayElementAtIndex(idx);
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = anchorComp;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            return auxTask;
        }

        private static DustPile CreateDustCluster(Transform parent, string name, Vector3 localPos, float radius, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var trig = go.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = radius;

            for (int i = 0; i < 3; i++)
            {
                var puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = $"Puff_{i}";
                puff.transform.SetParent(go.transform, false);
                puff.transform.localPosition = new Vector3((i - 1) * radius * 0.35f, (i % 2) * 0.08f, 0f);
                puff.transform.localScale = Vector3.one * (radius * 0.65f);
                puff.GetComponent<Renderer>().sharedMaterial = mat;
                Object.DestroyImmediate(puff.GetComponent<Collider>());
            }

            return go.AddComponent<DustPile>();
        }

        private static DustPile CreateCobwebPile(Transform parent, string name, Vector3 localPos, float radius, Material cobwebMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var trig = go.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = radius;

            var knot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            knot.name = "Web_Knot";
            knot.transform.SetParent(go.transform, false);
            knot.transform.localScale = new Vector3(radius * 0.9f, radius * 0.9f, radius * 0.35f);
            knot.GetComponent<Renderer>().sharedMaterial = cobwebMat;
            Object.DestroyImmediate(knot.GetComponent<Collider>());

            return go.AddComponent<DustPile>();
        }

        private static Button SpawnLockedButton(
            Transform parent,
            string name,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Color capColor,
            string optionalLabel,
            Vector3 labelLocalPos,
            Quaternion labelLocalRot)
        {
            GameObject btnPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BNG Framework/Prefabs/Button.prefab");
            if (btnPrefab == null) return null;

            GameObject btnGo = (GameObject)PrefabUtility.InstantiatePrefab(btnPrefab);
            btnGo.name = name;
            btnGo.transform.SetParent(parent, false);
            btnGo.transform.localPosition = localPos;
            btnGo.transform.localRotation = localRot;
            btnGo.transform.localScale = localScale;

            LockPrefabMountRoot(btnGo);
            HalveAudioVolume(btnGo);

            var bngBtn = btnGo.GetComponentInChildren<Button>();
            if (bngBtn != null)
            {
                bngBtn.AllowPhysicsForces = false;
                var capRend = bngBtn.GetComponent<Renderer>();
                if (capRend != null)
                {
                    var capMat = new Material(LitShader);
                    capMat.name = $"Mat_{name}_Cap";
                    capMat.color = capColor;
                    capMat.EnableKeyword("_EMISSION");
                    capMat.SetColor("_EmissionColor", capColor * 0.7f);
                    capRend.sharedMaterial = capMat;
                }
            }

            if (!string.IsNullOrEmpty(optionalLabel))
            {
                CreateWorldLabel(parent, $"{name}_Label", optionalLabel, labelLocalPos, labelLocalRot, 26, Color.white);
            }

            return bngBtn;
        }

        private static Text CreateWorldLabel(Transform parent, string name, string text, Vector3 localPos, Quaternion localRot, int fontSize, Color color)
        {
            GameObject cGo = new GameObject(name + "_Canvas");
            cGo.transform.SetParent(parent, false);
            cGo.transform.localPosition = localPos;
            cGo.transform.localRotation = localRot;
            cGo.transform.localScale = new Vector3(0.0014f, 0.0014f, 0.0014f);

            var canvas = cGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            cGo.GetComponent<RectTransform>().sizeDelta = new Vector2(360f, 80f);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return CreateUiText(cGo.transform, name, font, fontSize, FontStyle.Bold, color, Vector2.zero, new Vector2(350f, 75f), TextAnchor.MiddleCenter, text);
        }

        private static Text CreateUiText(Transform parent, string name, Font font, int fontSize, FontStyle style, Color color, Vector2 anchoredPos, Vector2 sizeDelta, TextAnchor alignment, string content = "")
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = alignment;
            txt.text = content;
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return txt;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool keepCollider)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = localScale;
            box.layer = 0;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                var col = box.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            return box;
        }

        private static void LockPrefabMountRoot(GameObject root)
        {
            var rootGrab = root.GetComponent<Grabbable>();
            if (rootGrab != null) Object.DestroyImmediate(rootGrab);

            var rootRb = root.GetComponent<Rigidbody>();
            if (rootRb != null)
            {
                rootRb.isKinematic = true;
                rootRb.useGravity = false;
            }
        }

        private static void HalveAudioVolume(GameObject root)
        {
            foreach (var src in root.GetComponentsInChildren<AudioSource>(true))
            {
                if (src != null)
                {
                    src.volume *= 0.5f;
                }
            }
        }

        private static void AttachChildGrabColliders(Grabbable grab)
        {
            if (grab == null) return;
            var col = grab.GetComponent<Collider>() ?? grab.GetComponentInChildren<Collider>();
            if (col != null)
            {
                grab.GrabPoints = new List<Transform> { col.transform };
            }
        }

        private static Material MakeColorMat(string name, Color col)
        {
            var m = new Material(LitShader);
            m.name = name;
            m.color = col;
            return m;
        }

        private static Material MakeGhostMat(string name, Color col)
        {
            var m = new Material(LitShader);
            m.name = name;
            m.color = col;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(col.r, col.g, col.b) * 0.6f);
            return m;
        }

        private static Material EnsureCobwebMaterialAsset()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }

            var existing = AssetDatabase.LoadAssetAtPath<Material>(CobwebMatPath);
            if (existing != null) return existing;

            var m = new Material(LitShader);
            m.name = "Mat_VR_Cobweb";
            Color c = new Color(0.88f, 0.90f, 0.94f, 0.42f);
            m.color = c;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
            AssetDatabase.CreateAsset(m, CobwebMatPath);
            AssetDatabase.SaveAssets();
            return m;
        }

        private static void SetMacroSlotSmallRef(VRMacroRamSlot macroSlot, VRSnapRepairTask smallTask, VRDustGroupTask latchDust)
        {
            var so = new SerializedObject(macroSlot);
            var pTask = so.FindProperty("smallRamSeatTask");
            if (pTask != null) pTask.objectReferenceValue = smallTask;
            var pDust = so.FindProperty("ramLatchDustTask");
            if (pDust != null) pDust.objectReferenceValue = latchDust;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void DestroyChildIfExists(Transform parent, string childName)
        {
            var tr = parent.Find(childName);
            if (tr != null)
            {
                Undo.DestroyObjectImmediate(tr.gameObject);
            }
        }
    }
}
