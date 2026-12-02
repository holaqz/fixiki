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
    public static class VRRepairSceneBuilder
    {
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        private const float CaseWorldScale = 0.25f;

        [MenuItem("Tools/MicroRepair/🥽 Собрать VR MVP геймплей", false, 5)]
        public static void BuildVrMvpGameplay()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build Scaled VR MVP Gameplay with Grapple Hook");
            int group = Undo.GetCurrentGroup();

            // 0. Ensure physics layers: 9=Player, 10=Grabbable, 11=GrappleAnchor
            ConfigureLayers();

            // 1. Apply 0.25 world scale to PC Case & Motherboard (Capacitor becomes ~1.35m vs 1.65m player; GPU/Cooler ~10-11m high for grapple hook!)
            var mb = GameObject.Find("Motherboard");
            var pcCase = GameObject.Find("Computer_Case");
            if (mb != null)
            {
                Undo.RecordObject(mb.transform, "Scale Motherboard 0.25");
                mb.transform.localScale = Vector3.one * CaseWorldScale;
            }
            if (pcCase != null)
            {
                Undo.RecordObject(pcCase.transform, "Scale Computer Case 0.25");
                pcCase.transform.localScale = Vector3.one * CaseWorldScale;
            }

            var plane = GameObject.Find("Plane");
            if (plane != null)
            {
                Undo.RecordObject(plane.transform, "Align Plane under 0.25 Case");
                plane.transform.position = new Vector3(0.22f, -0.75f, -0.08f);
                plane.transform.localScale = new Vector3(20f, 1f, 20f);
            }

            // 2. Clean up overlapping VRM_Cap_Left_0 under RepairStation_Capacitor
            var overlapCap = GameObject.Find("VRM_Cap_Left_0");
            if (overlapCap != null)
            {
                Undo.DestroyObjectImmediate(overlapCap);
            }

            // 3. Honest Dual Channel RAM: remove pre-installed RAM_Stick_ChannelA2 so player installs 2nd stick into A2 (making 2 sticks total!)
            var existingRamA2 = GameObject.Find("RAM_Stick_ChannelA2");
            if (existingRamA2 != null)
            {
                Undo.DestroyObjectImmediate(existingRamA2);
            }

            // 4. Route existing GPU cables cleanly down toward motherboard tray and make GPU balcony walkable
            PrepareGpuForBalconyAndTopPower();

            // 5. Ensure all 5 FanRotator components start stopped until repaired & started
            var allFans = Object.FindObjectsByType<FanRotator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var fan in allFans)
            {
                var so = new SerializedObject(fan);
                var startProp = so.FindProperty("startActive");
                if (startProp != null) startProp.boolValue = false;
                so.ApplyModifiedProperties();
                fan.isSpinning = false;
                EditorUtility.SetDirty(fan);
            }

            // 6. Remove previous VR gameplay root so rebuild is idempotent
            var oldVrRoot = GameObject.Find("VR_MVP_Gameplay");
            if (oldVrRoot != null)
            {
                Undo.DestroyObjectImmediate(oldVrRoot);
            }

            GameObject vrRoot = new GameObject("VR_MVP_Gameplay");
            Undo.RegisterCreatedObjectUndo(vrRoot, "Create VR MVP Gameplay Root");

            // Load / create materials
            Material darkMetalMat = LoadOrCreateMat("Mat_Dark_Metal", new Color(0.22f, 0.23f, 0.25f), 0.7f, 0.45f);
            Material silverMat = LoadOrCreateMat("Mat_Silver_Metal", new Color(0.82f, 0.84f, 0.86f), 0.9f, 0.7f);
            Material blackMat = LoadOrCreateMat("Mat_Black_Plastic", new Color(0.10f, 0.10f, 0.12f), 0.1f, 0.35f);
            Material goldMat = LoadOrCreateMat("Mat_Gold_Contacts", new Color(0.92f, 0.75f, 0.25f), 0.85f, 0.65f);
            Material copperMat = LoadOrCreateMat("Mat_Copper_Pipes", new Color(0.85f, 0.45f, 0.25f), 0.85f, 0.65f);
            Material cyanAccentMat = LoadOrCreateMat("Mat_VR_Cyan_Accent", new Color(0.1f, 0.75f, 0.95f), 0.2f, 0.7f);
            Material orangeAccentMat = LoadOrCreateMat("Mat_VR_Orange_Accent", new Color(0.95f, 0.45f, 0.1f), 0.1f, 0.5f);
            Material ghostGreenMat = CreateGhostMaterial("Mat_VR_Ghost_Green", new Color(0.15f, 1.0f, 0.45f, 0.40f));
            Material ghostYellowMat = CreateGhostMaterial("Mat_VR_Ghost_Yellow", new Color(1.0f, 0.85f, 0.15f, 0.42f));

            // 7. Build 1:1 Workbench, Tools, Diagnostic Board & Spare Capacitor Pallet
            BuildWorkbenchAndTools(vrRoot.transform, darkMetalMat, silverMat, blackMat, copperMat, cyanAccentMat, orangeAccentMat);

            // 8. Wire Capacitor VR Repair Station on RepairStation_Capacitor (now ~1.35m tall)
            FixableCapacitor fixCap = SetupCapacitorVrStation(vrRoot.transform, darkMetalMat, ghostGreenMat);

            // 9. Build Power Control Console (Breaker Lever + Start Button) in front of PSU
            BuildPowerControlConsole(vrRoot.transform, darkMetalMat, blackMat);

            // 10. Build GPU 8-Pin Power Repair Task ON TOP of GPU Balcony (Y ~ 9.8m)
            VRSnapRepairTask gpuPowerTask = BuildGpuTopPowerTask(vrRoot.transform, blackMat, goldMat, ghostYellowMat);

            // 11. Build Honest Dual-Channel RAM Repair Task (insert 2nd stick into RAM_Slot_ChannelA2)
            VRSnapRepairTask ramTask = BuildRamRepairTask(vrRoot.transform, blackMat, darkMetalMat, goldMat, cyanAccentMat, ghostGreenMat);

            // 12. Build Grapple Anchors (GPU Balcony, Floor/Bench, CPU Cooler Top, PSU Zone)
            BuildGrappleAnchors(vrRoot.transform, darkMetalMat, cyanAccentMat);

            // 13. Setup XR Rig Locomotion & Left Wrist Comfort Grapple Hook (with ScreenFader)
            SetupXrRigAndGrappleHook(blackMat, cyanAccentMat);

            // 14. Setup PCRepairGameManager
            var mgrGo = new GameObject("VR_Repair_Manager");
            mgrGo.transform.SetParent(vrRoot.transform, false);
            var mgr = mgrGo.AddComponent<PCRepairGameManager>();

            var gpuLedObj = GameObject.Find("GPU_RGB_LED_Bar");
            Renderer gpuLedRend = gpuLedObj != null ? gpuLedObj.GetComponent<Renderer>() : null;
            if (gpuLedRend != null && gpuLedRend.sharedMaterial != null)
            {
                gpuLedRend.sharedMaterial.SetColor("_EmissionColor", Color.black);
            }

            Light statusLight = fixCap != null ? fixCap.GetComponentInChildren<Light>(true) : null;
            mgr.Configure(fixCap, gpuPowerTask, ramTask, allFans, gpuLedRend, statusLight);

            // Soft shadowless interior lights so the larger 60m PC hall is evenly illuminated down to the motherboard floor
            CreateFillLight(vrRoot.transform, "Interior_Case_Fill_Light_North", new Vector3(-3.0f, 13.5f, 8.0f), 65f, 45f);
            CreateFillLight(vrRoot.transform, "Interior_Case_Fill_Light_South", new Vector3(-4.0f, 13.5f, -18.0f), 65f, 40f);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            Debug.Log("<color=#00ff88><b>MicroRepair VR MVP:</b></color> Сцена переведена в масштаб 0.25, добавлена комфортная крюк-кошка с затемнением, 8-pin наверху GPU и честный Dual Channel ОЗУ!");
            Undo.CollapseUndoOperations(group);
        }

        private static void ConfigureLayers()
        {
            var tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (tagManagerAssets != null && tagManagerAssets.Length > 0)
            {
                var so = new SerializedObject(tagManagerAssets[0]);
                var layersProp = so.FindProperty("layers");
                if (layersProp != null)
                {
                    layersProp.GetArrayElementAtIndex(9).stringValue = "Player";
                    layersProp.GetArrayElementAtIndex(10).stringValue = "Grabbable";
                    layersProp.GetArrayElementAtIndex(11).stringValue = "GrappleAnchor";
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(tagManagerAssets[0]);
                }
            }

            Physics.IgnoreLayerCollision(9, 9, true);
            Physics.IgnoreLayerCollision(9, 10, true);
            Physics.IgnoreLayerCollision(9, 11, true);
            Physics.IgnoreLayerCollision(10, 11, true);
            var dynAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset");
            if (dynAssets != null && dynAssets.Length > 0)
            {
                EditorUtility.SetDirty(dynAssets[0]);
            }
        }

        private static void PrepareGpuForBalconyAndTopPower()
        {
            var gpu = GameObject.Find("GPU_Graphics_Card");
            if (gpu == null) return;

            // Hide Socket_1 & Cable_1 static prop so our interactive GPU_8Pin_Repair_Task sits cleanly on top of Socket_1
            var sock1 = gpu.transform.Find("PCIe_8Pin_Power_Socket_1");
            if (sock1 != null) sock1.gameObject.SetActive(false);
            var cable1 = gpu.transform.Find("PCIe_8Pin_Braided_Cable_1");
            if (cable1 != null) cable1.gameObject.SetActive(false);

            // Route Cable_2 cleanly down the front edge of the GPU shroud to motherboard level
            var cable2 = gpu.transform.Find("PCIe_8Pin_Braided_Cable_2");
            if (cable2 != null)
            {
                var arc2 = cable2.Find("Cable_Bundle_Arc");
                if (arc2 != null)
                {
                    arc2.localPosition = new Vector3(5f, -20f, -6f);
                    arc2.localRotation = Quaternion.Euler(15f, 0f, -10f);
                    arc2.localScale = new Vector3(3.2f, 22f, 3.2f);
                }
            }

            // Ensure flat walkable balcony collider across the top of GPU_Graphics_Card (local Y ~ 39.2 -> world ~9.8m)
            var oldBalcony = gpu.transform.Find("GPU_Balcony_Walkway");
            if (oldBalcony != null) Object.DestroyImmediate(oldBalcony.gameObject);

            GameObject balcony = new GameObject("GPU_Balcony_Walkway");
            balcony.transform.SetParent(gpu.transform, false);
            balcony.transform.localPosition = new Vector3(9.5f, 38.8f, -10.5f);
            balcony.layer = 0; // Default so BNG CharacterController & PlayerTeleport can stand/walk on top
            var col = balcony.AddComponent<BoxCollider>();
            col.size = new Vector3(114f, 1.5f, 22f);

            // Also ensure CPU_Tower_Cooler top plate is walkable on layer 0
            var cooler = GameObject.Find("CPU_Tower_Cooler");
            if (cooler != null)
            {
                var topPlate = cooler.transform.Find("Heatsink_Top_Fin_Plate");
                if (topPlate != null && topPlate.GetComponent<Collider>() == null)
                {
                    topPlate.gameObject.AddComponent<BoxCollider>();
                }
            }
        }

        private static void BuildWorkbenchAndTools(
            Transform root,
            Material darkMetalMat,
            Material silverMat,
            Material blackMat,
            Material copperMat,
            Material cyanMat,
            Material orangeMat)
        {
            GameObject bench = new GameObject("VR_Repair_Workbench");
            bench.transform.SetParent(root, false);
            bench.transform.position = new Vector3(-11.2f, 0.0f, 6.8f);
            bench.transform.rotation = Quaternion.Euler(0f, 40f, 0f);

            // 1:1 human-ergonomic workbench (top surface Y = 0.85m)
            CreateBox(bench.transform, "Bench_TableTop", new Vector3(0f, 0.80f, 0f), new Vector3(0.90f, 0.08f, 1.95f), darkMetalMat);
            CreateBox(bench.transform, "Bench_Accent_Trim", new Vector3(0.45f, 0.80f, 0f), new Vector3(0.02f, 0.05f, 1.92f), cyanMat);
            CreateBox(bench.transform, "Bench_Leg_FL", new Vector3(0.36f, 0.40f, 0.86f), new Vector3(0.08f, 0.80f, 0.08f), blackMat);
            CreateBox(bench.transform, "Bench_Leg_FR", new Vector3(0.36f, 0.40f, -0.86f), new Vector3(0.08f, 0.80f, 0.08f), blackMat);
            CreateBox(bench.transform, "Bench_Leg_BL", new Vector3(-0.36f, 0.40f, 0.86f), new Vector3(0.08f, 0.80f, 0.08f), blackMat);
            CreateBox(bench.transform, "Bench_Leg_BR", new Vector3(-0.36f, 0.40f, -0.86f), new Vector3(0.08f, 0.80f, 0.08f), blackMat);

            // Tool 1: Vacuum Brush (VR_Tool_VacuumBrush)
            GameObject vac = new GameObject("VR_Tool_VacuumBrush");
            vac.transform.SetParent(bench.transform, false);
            vac.transform.localPosition = new Vector3(0.05f, 0.96f, -0.45f);
            vac.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            SetLayerRecursive(vac, 10);

            var vacRb = vac.AddComponent<Rigidbody>();
            vacRb.useGravity = true;
            vacRb.isKinematic = false;
            vacRb.mass = 0.4f;

            CreateBox(vac.transform, "Vacuum_Handle", Vector3.zero, new Vector3(0.06f, 0.06f, 0.24f), blackMat);
            CreateBox(vac.transform, "Vacuum_Motor", new Vector3(0f, 0.03f, 0.14f), new Vector3(0.11f, 0.11f, 0.14f), cyanMat);
            CreateBox(vac.transform, "Vacuum_Nozzle", new Vector3(0f, 0.01f, 0.28f), new Vector3(0.07f, 0.04f, 0.16f), silverMat);
            CreateBox(vac.transform, "Vacuum_Bristles", new Vector3(0f, -0.02f, 0.35f), new Vector3(0.10f, 0.05f, 0.06f), orangeMat);

            GameObject vacZone = new GameObject("Nozzle_Trigger");
            vacZone.transform.SetParent(vac.transform, false);
            vacZone.transform.localPosition = new Vector3(0f, 0f, 0.36f);
            var vacTrig = vacZone.AddComponent<SphereCollider>();
            vacTrig.isTrigger = true;
            vacTrig.radius = 0.32f;

            var vacGrab = vac.AddComponent<Grabbable>();
            vacGrab.GrabPhysics = GrabPhysics.Kinematic;
            vacGrab.GrabMechanic = GrabType.Precise;
            vacGrab.RemoteGrabbable = true;
            vacGrab.RemoteGrabDistance = 2.0f;
            AttachChildGrabColliders(vacGrab);

            var vacScript = vac.AddComponent<VRVacuumBrush>();
            vacScript.Configure(vacGrab, vacTrig);

            // Tool 2: Soldering Iron (VR_Tool_SolderingIron) - comfortable reach for 1.35m capacitor
            GameObject iron = new GameObject("VR_Tool_SolderingIron");
            iron.transform.SetParent(bench.transform, false);
            iron.transform.localPosition = new Vector3(0.05f, 0.94f, 0.25f);
            iron.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            SetLayerRecursive(iron, 10);

            var ironRb = iron.AddComponent<Rigidbody>();
            ironRb.useGravity = true;
            ironRb.isKinematic = false;
            ironRb.mass = 0.3f;

            CreateBox(iron.transform, "Iron_Grip", Vector3.zero, new Vector3(0.055f, 0.055f, 0.26f), orangeMat);
            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = "Iron_Shaft";
            shaft.transform.SetParent(iron.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 0f, 0.26f);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.028f, 0.14f, 0.028f);
            shaft.GetComponent<Renderer>().sharedMaterial = silverMat;

            var tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tip.name = "Iron_Hot_Tip";
            tip.transform.SetParent(iron.transform, false);
            tip.transform.localPosition = new Vector3(0f, 0f, 0.42f);
            tip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tip.transform.localScale = new Vector3(0.034f, 0.045f, 0.034f);
            var tipMat = new Material(copperMat);
            tipMat.name = "Mat_Soldering_Tip_Inst";
            tip.GetComponent<Renderer>().sharedMaterial = tipMat;

            var tipTrig = tip.AddComponent<SphereCollider>();
            tipTrig.isTrigger = true;
            tipTrig.radius = 4.5f; // ~0.15m world trigger radius
            var capCol = tip.GetComponent<CapsuleCollider>();
            if (capCol != null) Object.DestroyImmediate(capCol);

            var ironGrab = iron.AddComponent<Grabbable>();
            ironGrab.GrabPhysics = GrabPhysics.Kinematic;
            ironGrab.GrabMechanic = GrabType.Precise;
            ironGrab.RemoteGrabbable = true;
            ironGrab.RemoteGrabDistance = 2.0f;
            AttachChildGrabColliders(ironGrab);

            var ironScript = iron.AddComponent<VRSolderingIron>();
            ironScript.Configure(ironGrab, tip.GetComponent<Renderer>(), tip.transform);

            // World-space Diagnostic Board mounted cleanly above workbench
            BuildDiagnosticBoard(bench.transform, darkMetalMat, cyanMat);
        }

        private static VRDiagnosticBoard BuildDiagnosticBoard(Transform bench, Material darkMetalMat, Material cyanMat)
        {
            GameObject boardStand = new GameObject("VR_Diagnostic_Board");
            boardStand.transform.SetParent(bench, false);
            boardStand.transform.localPosition = new Vector3(-0.34f, 1.62f, 0.0f);
            boardStand.transform.localRotation = Quaternion.Euler(0f, -108f, 0f);

            CreateBox(boardStand.transform, "Board_Backing", new Vector3(0f, 0f, 0.025f), new Vector3(1.62f, 1.08f, 0.04f), darkMetalMat);
            CreateBox(boardStand.transform, "Board_Stand_Pole", new Vector3(0f, -0.60f, 0.025f), new Vector3(0.10f, 0.35f, 0.06f), darkMetalMat);
            CreateBox(boardStand.transform, "Board_Top_Accent", new Vector3(0f, 0.56f, 0.025f), new Vector3(1.65f, 0.03f, 0.05f), cyanMat);

            GameObject canvasGo = new GameObject("Diagnostic_Canvas");
            canvasGo.transform.SetParent(boardStand.transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, 0f, -0.002f);
            canvasGo.transform.localScale = new Vector3(0.00185f, 0.00185f, 0.00185f);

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

            Text headerTxt = CreateUiText(canvasGo.transform, "Header_Text", font, 32, FontStyle.Bold, new Color(0.25f, 0.90f, 1.0f),
                new Vector2(0f, 215f), new Vector2(790f, 65f), TextAnchor.MiddleLeft);

            Text checklistTxt = CreateUiText(canvasGo.transform, "Checklist_Text", font, 24, FontStyle.Normal, Color.white,
                new Vector2(0f, 20f), new Vector2(790f, 290f), TextAnchor.UpperLeft);
            checklistTxt.supportRichText = true;
            checklistTxt.lineSpacing = 1.25f;

            GameObject bannerGo = new GameObject("Status_Banner");
            bannerGo.transform.SetParent(canvasGo.transform, false);
            var bannerImg = bannerGo.AddComponent<Image>();
            bannerImg.color = new Color(0.10f, 0.25f, 0.40f, 0.95f);
            var bannerRt = bannerGo.GetComponent<RectTransform>();
            bannerRt.anchoredPosition = new Vector2(0f, -200f);
            bannerRt.sizeDelta = new Vector2(790f, 78f);

            Text bannerTxt = CreateUiText(bannerGo.transform, "Banner_Text", font, 24, FontStyle.Bold, Color.white,
                Vector2.zero, new Vector2(760f, 70f), TextAnchor.MiddleCenter);

            var board = boardStand.AddComponent<VRDiagnosticBoard>();
            board.Configure(headerTxt, checklistTxt, bannerTxt, bannerImg);
            return board;
        }

        private static FixableCapacitor SetupCapacitorVrStation(Transform vrRoot, Material darkMetalMat, Material ghostGreenMat)
        {
            var cap = Object.FindFirstObjectByType<FixableCapacitor>();
            if (cap == null) return null;

            var station = cap.GetComponent<VRCapacitorRepairStation>();
            if (station == null) station = cap.gameObject.AddComponent<VRCapacitorRepairStation>();

            // 1. Setup Grabbable on Broken_Capacitor (~1.0 x 1.35 x 1.0m at 0.25 scale -> slightly shorter than player!)
            Transform brokenT = cap.transform.Find("Broken_Capacitor");
            Grabbable brokenGrab = null;
            if (brokenT != null)
            {
                SetLayerRecursive(brokenT.gameObject, 10);
                foreach (var mc in brokenT.GetComponentsInChildren<MeshCollider>(true))
                {
                    mc.convex = true;
                }
                var rb = brokenT.GetComponent<Rigidbody>();
                if (rb == null) rb = brokenT.gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                if (brokenT.GetComponentInChildren<Collider>() == null)
                {
                    var col = brokenT.gameObject.AddComponent<BoxCollider>();
                    col.size = new Vector3(3.6f, 5.2f, 3.6f);
                }

                brokenGrab = brokenT.GetComponent<Grabbable>();
                if (brokenGrab == null) brokenGrab = brokenT.gameObject.AddComponent<Grabbable>();
                brokenGrab.GrabPhysics = GrabPhysics.Kinematic;
                brokenGrab.GrabMechanic = GrabType.Precise;
                brokenGrab.RemoteGrabbable = true;
                brokenGrab.RemoteGrabDistance = 1.6f;
                AttachChildGrabColliders(brokenGrab);
                brokenGrab.enabled = false;
            }

            // 2. Taller VR Solder Zone so player doesn't have to crouch awkwardly at the floor
            DestroyAllChildrenNamed(cap.transform, "VR_Solder_Zone");

            GameObject solderZone = new GameObject("VR_Solder_Zone");
            solderZone.transform.SetParent(cap.transform, false);
            solderZone.transform.localPosition = new Vector3(0f, 2.2f, -1.6f);
            var szCol = solderZone.AddComponent<BoxCollider>();
            szCol.isTrigger = true;
            szCol.size = new Vector3(5.5f, 5.5f, 5.5f);

            DestroyAllChildrenNamed(cap.transform, "Solder_Heat_Indicator");

            GameObject solderInd = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            solderInd.name = "Solder_Heat_Indicator";
            solderInd.transform.SetParent(cap.transform, false);
            solderInd.transform.localPosition = new Vector3(0f, 0.25f, -2.2f);
            solderInd.transform.localScale = new Vector3(3.8f, 0.12f, 1.8f);
            solderInd.GetComponent<Renderer>().sharedMaterial = CreateGhostMaterial("Mat_VR_Solder_Glow", new Color(1.0f, 0.5f, 0.1f, 0.50f));
            Object.DestroyImmediate(solderInd.GetComponent<Collider>());

            // 3. Dedicated Spare Capacitor Pallet beside Workbench (since 1.0 x 1.25m barrel sits cleanly on floor pallet)
            Transform newCapTemplate = cap.transform.Find("New_Capacitor");
            GameObject spareCap = null;
            Grabbable spareGrab = null;
            if (newCapTemplate != null)
            {
                GameObject pallet = CreateBox(vrRoot, "VR_Spare_Capacitor_Pallet", new Vector3(-11.4f, 0.12f, 9.6f), new Vector3(1.5f, 0.24f, 1.5f), darkMetalMat);

                spareCap = Object.Instantiate(newCapTemplate.gameObject);
                spareCap.name = "VR_Spare_Capacitor";
                spareCap.SetActive(true);
                spareCap.transform.SetParent(vrRoot, false);
                spareCap.transform.position = new Vector3(-11.4f, 0.90f, 9.6f);
                spareCap.transform.localScale = Vector3.one * CaseWorldScale;
                SetLayerRecursive(spareCap, 10);
                foreach (var col in spareCap.GetComponentsInChildren<Collider>(true))
                {
                    if (col is MeshCollider mc) mc.convex = true;
                    col.enabled = true;
                }

                var sRb = spareCap.GetComponent<Rigidbody>();
                if (sRb == null) sRb = spareCap.AddComponent<Rigidbody>();
                sRb.useGravity = true;
                sRb.isKinematic = false;
                sRb.mass = 0.5f;

                if (spareCap.GetComponentInChildren<Collider>() == null)
                {
                    var c = spareCap.AddComponent<BoxCollider>();
                    c.size = new Vector3(3.4f, 4.8f, 3.4f);
                }

                spareGrab = spareCap.GetComponent<Grabbable>();
                if (spareGrab == null) spareGrab = spareCap.AddComponent<Grabbable>();
                spareGrab.GrabPhysics = GrabPhysics.Kinematic;
                spareGrab.GrabMechanic = GrabType.Precise;
                spareGrab.RemoteGrabbable = true;
                spareGrab.RemoteGrabDistance = 2.0f;
                AttachChildGrabColliders(spareGrab);
            }

            // 4. SnapZone + Hologram on EmptySocket
            DestroyAllChildrenNamed(cap.transform, "VR_NewCap_SnapZone");

            GameObject snapGo = new GameObject("VR_NewCap_SnapZone");
            snapGo.transform.SetParent(cap.transform, false);
            snapGo.transform.localPosition = new Vector3(-1.02f, 2.65f, 0f);
            var trig = snapGo.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 4.2f; // ~1.05m world snap radius for 1m capacitor barrel

            snapGo.AddComponent<GrabbablesInTrigger>();
            var sz = snapGo.AddComponent<SnapZone>();
            sz.OnlyAllowNames = new List<string> { "VR_Spare_Capacitor" };
            sz.CanRemoveItem = false;
            sz.MaxDropTime = 0.25f;

            DestroyAllChildrenNamed(cap.transform, "VR_EmptySocket_Hologram");

            GameObject holo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            holo.name = "VR_EmptySocket_Hologram";
            holo.transform.SetParent(cap.transform, false);
            holo.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            holo.transform.localScale = new Vector3(3.6f, 2.4f, 3.6f);
            holo.GetComponent<Renderer>().sharedMaterial = ghostGreenMat;
            Object.DestroyImmediate(holo.GetComponent<Collider>());

            foreach (var dp in cap.GetComponentsInChildren<DustPile>(true))
            {
                var c = dp.GetComponent<Collider>();
                if (c != null) c.isTrigger = true;
            }

            station.Configure(cap, brokenGrab, sz, spareGrab, holo, solderInd);
            return cap;
        }

        private static void BuildPowerControlConsole(Transform root, Material darkMetalMat, Material blackMat)
        {
            // Placed cleanly in front of Power_Supply_Unit at 0.25 scale (PSU front Z ~ -25.5m)
            GameObject console = new GameObject("VR_Power_Control_Panel");
            console.transform.SetParent(root, false);
            console.transform.position = new Vector3(-11.0f, 0.0f, -24.4f);
            console.transform.rotation = Quaternion.identity;

            CreateBox(console.transform, "Console_Base_Pedestal", new Vector3(0f, 0.45f, 0f), new Vector3(2.0f, 0.90f, 0.55f), darkMetalMat);
            CreateBox(console.transform, "Console_Top_Deck", new Vector3(0f, 0.91f, 0f), new Vector3(2.1f, 0.04f, 0.62f), blackMat);
            CreateBox(console.transform, "Console_Backboard", new Vector3(0f, 1.38f, -0.22f), new Vector3(2.0f, 0.95f, 0.08f), darkMetalMat);

            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "Power_Indicator_Lamp";
            lamp.transform.SetParent(console.transform, false);
            lamp.transform.localPosition = new Vector3(-0.82f, 1.60f, -0.16f);
            lamp.transform.localScale = new Vector3(0.16f, 0.16f, 0.16f);
            var lampMat = new Material(LitShader);
            lampMat.name = "Mat_Breaker_Lamp_Inst";
            lamp.GetComponent<Renderer>().sharedMaterial = lampMat;
            Object.DestroyImmediate(lamp.GetComponent<Collider>());

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject labelCanvasGo = new GameObject("Console_Label_Canvas");
            labelCanvasGo.transform.SetParent(console.transform, false);
            labelCanvasGo.transform.localPosition = new Vector3(0f, 1.50f, -0.16f);
            labelCanvasGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            labelCanvasGo.transform.localScale = new Vector3(0.002f, 0.002f, 0.002f);
            var lc = labelCanvasGo.AddComponent<Canvas>();
            lc.renderMode = RenderMode.WorldSpace;
            labelCanvasGo.GetComponent<RectTransform>().sizeDelta = new Vector2(860f, 220f);

            Text stateLbl = CreateUiText(labelCanvasGo.transform, "Breaker_State_Text", font, 34, FontStyle.Bold, Color.red,
                new Vector2(180f, 35f), new Vector2(380f, 70f), TextAnchor.MiddleCenter);
            Text startLbl = CreateUiText(labelCanvasGo.transform, "Start_Button_Text", font, 34, FontStyle.Bold, Color.white,
                new Vector2(-225f, 35f), new Vector2(280f, 70f), TextAnchor.MiddleCenter);

            GameObject leverPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BNG Framework/Prefabs/Lever.prefab");
            if (leverPrefab != null)
            {
                GameObject leverGo = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
                leverGo.name = "VR_Main_Breaker_Lever";
                leverGo.transform.SetParent(console.transform, false);
                leverGo.transform.localPosition = new Vector3(-0.44f, 1.06f, -0.14f);
                leverGo.transform.localRotation = Quaternion.Euler(-50f, 180f, 0f);
                leverGo.transform.localScale = new Vector3(1.6f, 1.6f, 1.6f);

                // Bolt the lever housing permanently to the console (BNG's root Lever prefab comes with its own Grabbable!)
                LockPrefabMountRoot(leverGo);
                HalveAudioVolume(leverGo);

                foreach (Transform child in leverGo.transform)
                {
                    if (child.name.StartsWith("BNG_Buttons")) child.gameObject.SetActive(false);
                }

                var bngLever = leverGo.GetComponentInChildren<Lever>();
                if (bngLever != null)
                {
                    // Keep saved Hinge at 0 deg so HingeJoint anchors its [-45, +45] range around center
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
                    }

                    var hingeRb = bngLever.GetComponent<Rigidbody>();
                    if (hingeRb != null)
                    {
                        hingeRb.constraints = RigidbodyConstraints.FreezePosition;
                    }

                    var hingeGrab = bngLever.GetComponent<Grabbable>();
                    if (hingeGrab != null)
                    {
                        hingeGrab.ParentToHands = false;
                        hingeGrab.SecondaryGrabBehavior = OtherGrabBehavior.None;
                        hingeGrab.BreakDistance = 2.0f;
                        AttachChildGrabColliders(hingeGrab);
                    }
                }

                var breaker = console.AddComponent<VRPowerBreaker>();
                breaker.Configure(bngLever, lamp.GetComponent<Renderer>(), stateLbl);

                // Pulsing beacon above the console while live power is ON so player spots Step 1 immediately
                GameObject beaconGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beaconGo.name = "Power_Console_Beacon";
                beaconGo.transform.SetParent(console.transform, false);
                beaconGo.transform.localPosition = new Vector3(0f, 2.35f, -0.15f);
                beaconGo.transform.localScale = new Vector3(0.42f, 0.08f, 0.42f);
                Object.DestroyImmediate(beaconGo.GetComponent<Collider>());

                var beaconMat = new Material(LitShader);
                beaconMat.name = "Mat_Power_Beacon_Inst";
                beaconMat.color = new Color(1.0f, 0.58f, 0.12f);
                beaconMat.EnableKeyword("_EMISSION");
                beaconMat.SetColor("_EmissionColor", new Color(1.0f, 0.58f, 0.12f) * 2.0f);
                var beaconRend = beaconGo.GetComponent<Renderer>();
                beaconRend.sharedMaterial = beaconMat;

                var beaconLight = beaconGo.AddComponent<Light>();
                beaconLight.type = LightType.Point;
                beaconLight.range = 8f;
                beaconLight.color = new Color(1.0f, 0.58f, 0.12f);
                beaconLight.intensity = 5f;
                beaconLight.shadows = LightShadows.None;

                breaker.ConfigureBeacon(beaconGo, beaconRend, beaconLight);
            }

            GameObject btnPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BNG Framework/Prefabs/Button.prefab");
            if (btnPrefab != null)
            {
                GameObject btnGo = (GameObject)PrefabUtility.InstantiatePrefab(btnPrefab);
                btnGo.name = "VR_Start_Test_Button";
                btnGo.transform.SetParent(console.transform, false);
                btnGo.transform.localPosition = new Vector3(0.45f, 0.961f, 0.08f);
                btnGo.transform.localRotation = Quaternion.identity;
                btnGo.transform.localScale = new Vector3(1.4f, 1.4f, 1.4f);

                // Bolt the button housing permanently to the console so hands can only press InnerButton
                LockPrefabMountRoot(btnGo);
                HalveAudioVolume(btnGo);

                var bngBtn = btnGo.GetComponentInChildren<Button>();
                Renderer capRend = null;
                if (bngBtn != null)
                {
                    bngBtn.AllowPhysicsForces = false;
                    capRend = bngBtn.GetComponent<Renderer>();
                    if (capRend != null)
                    {
                        var capMat = new Material(LitShader);
                        capMat.name = "Mat_Start_Button_Cap_Inst";
                        capRend.sharedMaterial = capMat;
                    }
                }

                var startBtn = console.AddComponent<VRStartButton>();
                startBtn.Configure(bngBtn, capRend, startLbl);
            }
        }

        private static VRSnapRepairTask BuildGpuTopPowerTask(Transform root, Material blackMat, Material goldMat, Material ghostYellowMat)
        {
            // Authentic GPU 8-pin power connector ON TOP of GPU Balcony (balcony top Y ~ 9.89m)
            GameObject taskGo = new GameObject("GPU_8Pin_Repair_Task");
            taskGo.transform.SetParent(root, false);
            taskGo.transform.position = new Vector3(5.50f, 9.92f, -1.00f);

            // Top Socket Housing on GPU edge
            var socket = CreateBox(taskGo.transform, "GPU_Top_8Pin_Socket", Vector3.zero, new Vector3(1.1f, 0.45f, 0.65f), blackMat);
            CreateBox(socket.transform, "Socket_Pins", new Vector3(0f, 0.35f, 0f), new Vector3(0.85f, 0.2f, 0.8f), goldMat);

            // Ghost hologram directly above the 8-pin socket
            GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ghost.name = "GPU_8Pin_Ghost";
            ghost.transform.SetParent(taskGo.transform, false);
            ghost.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            ghost.transform.localScale = new Vector3(0.95f, 0.50f, 0.58f);
            ghost.GetComponent<Renderer>().sharedMaterial = ghostYellowMat;
            Object.DestroyImmediate(ghost.GetComponent<Collider>());

            // SnapZone on top of socket
            GameObject snapGo = new GameObject("GPU_8Pin_SnapZone");
            snapGo.transform.SetParent(taskGo.transform, false);
            snapGo.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            var trig = snapGo.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 0.90f;
            snapGo.AddComponent<GrabbablesInTrigger>();
            var sz = snapGo.AddComponent<SnapZone>();
            sz.OnlyAllowNames = new List<string> { "VR_GPU_8Pin_Plug" };
            sz.CanRemoveItem = false;
            sz.MaxDropTime = 0.6f;

            // Unplugged 8-pin Cable Plug resting cleanly on the GPU Balcony walkway right beside the socket
            GameObject plug = new GameObject("VR_GPU_8Pin_Plug");
            plug.transform.SetParent(taskGo.transform, false);
            plug.transform.localPosition = new Vector3(0.4f, 0.35f, -1.6f);
            plug.transform.localRotation = Quaternion.identity;
            SetLayerRecursive(plug, 10);

            var rb = plug.AddComponent<Rigidbody>();
            rb.useGravity = true;
            rb.isKinematic = false;
            rb.mass = 0.4f;

            CreateBox(plug.transform, "Plug_Body", Vector3.zero, new Vector3(0.85f, 0.45f, 0.55f), blackMat);
            CreateBox(plug.transform, "Plug_Latch", new Vector3(0f, 0.26f, 0f), new Vector3(0.32f, 0.12f, 0.40f), goldMat);

            // Braided cable tail trailing over the GPU edge
            var tail = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tail.name = "Cable_Tail";
            tail.transform.SetParent(plug.transform, false);
            tail.transform.localPosition = new Vector3(0f, 0.22f, -0.45f);
            tail.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);
            tail.transform.localScale = new Vector3(0.24f, 0.45f, 0.24f);
            tail.GetComponent<Renderer>().sharedMaterial = blackMat;
            Object.DestroyImmediate(tail.GetComponent<Collider>());

            var grab = plug.AddComponent<Grabbable>();
            grab.GrabPhysics = GrabPhysics.Kinematic;
            grab.GrabMechanic = GrabType.Precise;
            grab.RemoteGrabbable = true;
            grab.RemoteGrabDistance = 2.5f;
            AttachChildGrabColliders(grab);

            var task = taskGo.AddComponent<VRSnapRepairTask>();
            task.Configure("Питание GPU 8-pin (наверху)", sz, grab, ghost, true, true);
            return task;
        }

        private static VRSnapRepairTask BuildRamRepairTask(Transform root, Material blackMat, Material darkMetalMat, Material goldMat, Material cyanMat, Material ghostGreenMat)
        {
            // Honest Dual Channel: RAM_Stick_ChannelA1 is at X = 7.75, paired slot RAM_Slot_ChannelA2 is at X = 10.75, Z = 12.00!
            GameObject taskGo = new GameObject("RAM_Seat_Repair_Task");
            taskGo.transform.SetParent(root, false);
            taskGo.transform.position = new Vector3(10.75f, 1.85f, 12.00f);

            // Ghost silhouette inside RAM_Slot_ChannelA2 (~19m long at 0.25 scale, matching RAM_Stick_ChannelA1 size)
            GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ghost.name = "RAM_Stick_Ghost";
            ghost.transform.SetParent(taskGo.transform, false);
            ghost.transform.localPosition = Vector3.zero;
            ghost.transform.localScale = new Vector3(0.22f, 3.15f, 19.0f);
            ghost.GetComponent<Renderer>().sharedMaterial = ghostGreenMat;
            Object.DestroyImmediate(ghost.GetComponent<Collider>());

            // SnapZone covering the full RAM_Slot_ChannelA2 length so releasing any part of the stick over the green hologram snaps cleanly
            GameObject snapGo = new GameObject("RAM_Slot_SnapZone");
            snapGo.transform.SetParent(taskGo.transform, false);
            snapGo.transform.localPosition = Vector3.zero;
            var trig = snapGo.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0.20f, -0.20f, 0f);
            trig.size = new Vector3(3.10f, 4.00f, 20.50f);
            snapGo.AddComponent<GrabbablesInTrigger>();
            var sz = snapGo.AddComponent<SnapZone>();
            sz.OnlyAllowNames = new List<string> { "VR_RAM_Stick_Repair" };
            sz.CanRemoveItem = false;
            sz.MaxDropTime = 0.75f;

            // Low cradles in the clear aisle right of RAM_Slot_ChannelB2 (world X = 14.15, well outside SnapZone & B2)
            CreateBox(taskGo.transform, "RAM_Cradle_South", new Vector3(3.40f, -1.77f, -6.5f), new Vector3(0.80f, 0.16f, 1.20f), darkMetalMat);
            CreateBox(taskGo.transform, "RAM_Cradle_North", new Vector3(3.40f, -1.77f, 6.5f), new Vector3(0.80f, 0.16f, 1.20f), darkMetalMat);

            // Unseated 2nd RAM Stick resting on cradles beside slot B2 with chest-height grab grips along its length
            GameObject ram = new GameObject("VR_RAM_Stick_Repair");
            ram.transform.SetParent(taskGo.transform, false);
            ram.transform.localPosition = new Vector3(3.40f, 0.0f, 0f);
            ram.transform.localRotation = Quaternion.Euler(0f, 0f, -10f);
            SetLayerRecursive(ram, 10);

            // Keep kinematic so the 19m RAM module never tips/collides wildly until snapped cleanly into A2
            var rb = ram.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;

            CreateBox(ram.transform, "RAM_Heatsink_Body", Vector3.zero, new Vector3(0.22f, 3.15f, 19.0f), darkMetalMat);
            CreateBox(ram.transform, "RAM_Gold_Contacts", new Vector3(0f, -1.62f, 0f), new Vector3(0.14f, 0.25f, 18.2f), goldMat);
            CreateBox(ram.transform, "RAM_Top_Spine", new Vector3(0f, 1.62f, 0f), new Vector3(0.30f, 0.22f, 19.1f), blackMat);

            // Prominent chest-height VR Grab Handles at South, Center, and North ends (world Y ~ 1.35m)
            CreateBox(ram.transform, "RAM_South_Grab_Grip", new Vector3(0.18f, -0.50f, -6.8f), new Vector3(0.22f, 0.60f, 0.70f), cyanMat);
            CreateBox(ram.transform, "RAM_Center_Grab_Grip", new Vector3(0.18f, -0.50f, 0f), new Vector3(0.22f, 0.60f, 0.70f), cyanMat);
            CreateBox(ram.transform, "RAM_North_Grab_Grip", new Vector3(0.18f, -0.50f, 6.8f), new Vector3(0.22f, 0.60f, 0.70f), cyanMat);

            var grab = ram.AddComponent<Grabbable>();
            grab.GrabPhysics = GrabPhysics.Kinematic;
            grab.GrabMechanic = GrabType.Precise;
            grab.RemoteGrabbable = true;
            grab.RemoteGrabDistance = 12.0f;
            AttachChildGrabColliders(grab);

            var task = taskGo.AddComponent<VRSnapRepairTask>();
            task.Configure("2-я планка ОЗУ (слот A2)", sz, grab, ghost, true, false);
            return task;
        }

        private static void BuildGrappleAnchors(Transform root, Material darkMetalMat, Material cyanMat)
        {
            GameObject anchorsGroup = new GameObject("VR_Grapple_Anchors");
            anchorsGroup.transform.SetParent(root, false);

            // 1. GPU Balcony Grapple Anchor (climb UP to top of GPU where 8-pin power sits!)
            CreateGrappleAnchor(
                anchorsGroup.transform,
                "Grapple_Anchor_GPU_Balcony",
                "Балкон видеокарты (8-pin)",
                hookPos: new Vector3(3.8f, 10.25f, -3.5f),
                landingPos: new Vector3(4.2f, 9.95f, -2.0f),
                darkMetalMat, cyanMat);

            // 2. Floor / Workbench Return Anchor (climb DOWN cleanly from GPU or CPU back to motherboard floor!)
            CreateGrappleAnchor(
                anchorsGroup.transform,
                "Grapple_Anchor_Workbench_Floor",
                "Площадка верстака",
                hookPos: new Vector3(-7.5f, 2.2f, 4.5f),
                landingPos: new Vector3(-6.8f, 0.05f, 5.5f),
                darkMetalMat, cyanMat, addPylon: true);

            // 3. CPU Tower Cooler Roof Anchor
            CreateGrappleAnchor(
                anchorsGroup.transform,
                "Grapple_Anchor_CPU_Cooler_Top",
                "Вершина кулера CPU",
                hookPos: new Vector3(-3.75f, 10.35f, 10.2f),
                landingPos: new Vector3(-3.75f, 10.05f, 13.0f),
                darkMetalMat, cyanMat);

            // 4. PSU / Power Console Quick Anchor
            CreateGrappleAnchor(
                anchorsGroup.transform,
                "Grapple_Anchor_PSU_Console",
                "Пульт питания БП",
                hookPos: new Vector3(-11.0f, 3.2f, -22.5f),
                landingPos: new Vector3(-11.0f, 0.05f, -21.5f),
                darkMetalMat, cyanMat, addPylon: true);

            // 5. RAM Aisle Quick Anchor (drops right beside spare RAM stick & slot A2)
            CreateGrappleAnchor(
                anchorsGroup.transform,
                "Grapple_Anchor_RAM_Zone",
                "Слоты ОЗУ (слот A2)",
                hookPos: new Vector3(14.3f, 2.2f, 15.0f),
                landingPos: new Vector3(14.3f, 0.05f, 16.5f),
                darkMetalMat, cyanMat, addPylon: true);
        }

        private static VRGrappleAnchor CreateGrappleAnchor(
            Transform parent,
            string name,
            string label,
            Vector3 hookPos,
            Vector3 landingPos,
            Material darkMetalMat,
            Material cyanMat,
            bool addPylon = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = hookPos;
            go.layer = 11; // GrappleAnchor

            if (addPylon)
            {
                // Grounded support post down to Y = 0 so floor anchors don't float in midair
                float height = Mathf.Max(0.5f, hookPos.y);
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Anchor_Pylon";
                post.transform.SetParent(go.transform, false);
                post.transform.localPosition = new Vector3(0f, -height * 0.5f, 0f);
                post.transform.localScale = new Vector3(0.18f, height * 0.5f, 0.18f);
                post.GetComponent<Renderer>().sharedMaterial = darkMetalMat;
                post.layer = 0;
            }

            // Visible glowing Grapple Ring (скоба-кольцо)
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Grapple_Ring_Visual";
            ring.transform.SetParent(go.transform, false);
            ring.transform.localPosition = Vector3.zero;
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = new Vector3(0.85f, 0.14f, 0.85f);
            var ringMat = new Material(cyanMat);
            ringMat.name = $"Mat_{name}_Ring";
            ringMat.EnableKeyword("_EMISSION");
            ringMat.SetColor("_EmissionColor", new Color(0.15f, 0.78f, 1.0f) * 1.1f);
            ring.GetComponent<Renderer>().sharedMaterial = ringMat;
            ring.layer = 11;
            Object.DestroyImmediate(ring.GetComponent<Collider>());

            // Generous raycastable trigger sphere on GrappleAnchor layer
            var hitTrig = go.AddComponent<SphereCollider>();
            hitTrig.isTrigger = true;
            hitTrig.radius = 0.95f;

            // Landing transform at exact floor/balcony height
            GameObject landGo = new GameObject("Landing_Point");
            landGo.transform.SetParent(go.transform, false);
            landGo.transform.position = landingPos;

            var anchor = go.AddComponent<VRGrappleAnchor>();
            anchor.Configure(label, go.transform, landGo.transform, ring.GetComponent<Renderer>(), false);
            return anchor;
        }

        private static void SetupXrRigAndGrappleHook(Material blackMat, Material cyanMat)
        {
            var rig = GameObject.Find("XR_Rig_Fixiki");
            if (rig == null) return;

            Undo.RecordObject(rig.transform, "Position XR Rig for 0.25 Scale");
            rig.transform.position = new Vector3(-6.8f, 0.05f, 5.5f);
            rig.transform.rotation = Quaternion.Euler(0f, -25f, 0f);

            var sl = rig.GetComponentInChildren<SmoothLocomotion>(true);
            if (sl != null)
            {
                sl.MovementSpeed = 4.5f;
                sl.SprintSpeed = 7.0f;
                sl.StrafeSpeed = 4.5f;
                sl.StrafeSprintSpeed = 7.0f;
                EditorUtility.SetDirty(sl);
            }

            var pt = rig.GetComponentInChildren<PlayerTeleport>(true);
            if (pt != null)
            {
                pt.MaxRange = 22f;
                pt.ValidLayers = LayerMask.GetMask("Default");
                pt.CollisionLayers = LayerMask.GetMask("Default", "Grabbable");
                EditorUtility.SetDirty(pt);
            }

            // Disable default BNG body holsters so giant 0.25x parts cannot snap onto the player
            DisableUnusedBodyHolsters(rig);

            // Find active LeftController & Left Grabber
            Grabber leftGrabber = null;
            Transform leftControllerT = null;
            foreach (var g in rig.GetComponentsInChildren<Grabber>(true))
            {
                if (g.HandSide == ControllerHand.Left && g.gameObject.activeInHierarchy)
                {
                    leftGrabber = g;
                    leftControllerT = g.transform.parent != null ? g.transform.parent : g.transform;
                    break;
                }
            }

            if (leftControllerT == null) return;

            // Remove old wrist pod if rebuilding
            var oldPod = leftControllerT.Find("VR_Wrist_Grapple_Pod");
            if (oldPod != null) Object.DestroyImmediate(oldPod.gameObject);

            GameObject pod = new GameObject("VR_Wrist_Grapple_Pod");
            pod.transform.SetParent(leftControllerT, false);
            pod.transform.localPosition = new Vector3(0f, 0.02f, 0.06f);
            pod.transform.localRotation = Quaternion.identity;

            var cuff = CreateBox(pod.transform, "Wrist_Grapple_Cuff", Vector3.zero, new Vector3(0.045f, 0.045f, 0.10f), blackMat);
            Object.DestroyImmediate(cuff.GetComponent<Collider>());
            var nozzle = CreateBox(pod.transform, "Wrist_Grapple_Nozzle", new Vector3(0f, 0.01f, 0.06f), new Vector3(0.028f, 0.028f, 0.04f), cyanMat);
            Object.DestroyImmediate(nozzle.GetComponent<Collider>());

            // Aim LineRenderer
            GameObject aimGo = new GameObject("Grapple_Aim_Line");
            aimGo.transform.SetParent(pod.transform, false);
            var aimLine = aimGo.AddComponent<LineRenderer>();
            aimLine.positionCount = 2;
            aimLine.startWidth = 0.008f;
            aimLine.endWidth = 0.005f;
            aimLine.useWorldSpace = true;
            aimLine.material = new Material(Shader.Find("Sprites/Default"));
            aimLine.enabled = false;

            // Fired Cable LineRenderer
            GameObject ropeGo = new GameObject("Grapple_Rope_Line");
            ropeGo.transform.SetParent(pod.transform, false);
            var ropeLine = ropeGo.AddComponent<LineRenderer>();
            ropeLine.positionCount = 2;
            ropeLine.startWidth = 0.03f;
            ropeLine.endWidth = 0.025f;
            ropeLine.useWorldSpace = true;
            ropeLine.material = new Material(Shader.Find("Sprites/Default"));
            ropeLine.startColor = new Color(0.2f, 0.9f, 1.0f);
            ropeLine.endColor = new Color(0.85f, 0.95f, 1.0f);
            ropeLine.enabled = false;

            var hook = rig.GetComponent<VRGrappleHook>();
            if (hook == null) hook = rig.AddComponent<VRGrappleHook>();

            var bpc = rig.GetComponentInChildren<BNGPlayerController>(true);
            var cc = bpc != null ? bpc.GetComponent<CharacterController>() : null;
            var fader = rig.GetComponentInChildren<ScreenFader>(true);
            if (fader != null)
            {
                fader.SceneFadeInDelay = 0.05f;
                EditorUtility.SetDirty(fader);
            }
            LayerMask anchorMask = LayerMask.GetMask("GrappleAnchor");

            hook.Configure(nozzle.transform, leftGrabber, bpc, cc, fader, aimLine, ropeLine, anchorMask);
        }

        private static void CreateFillLight(Transform parent, string name, Vector3 pos, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = intensity;
            l.color = new Color(0.95f, 0.97f, 1.0f);
            l.shadows = LightShadows.None;
        }

        private static Text CreateUiText(Transform parent, string name, Font font, int fontSize, FontStyle style, Color color, Vector2 pos, Vector2 size, TextAnchor align)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return txt;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            return box;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform)
            {
                SetLayerRecursive(t.gameObject, layer);
            }
        }

        /// <summary>
        /// Unpacks a mounted BNG control prefab (Lever/Button), removes any root Grabbable on its housing,
        /// and freezes the base Rigidbody on Layer 0 so players can never rip the base off the console.
        /// </summary>
        private static void LockPrefabMountRoot(GameObject mountGo)
        {
            if (mountGo == null) return;

            if (PrefabUtility.IsPartOfPrefabInstance(mountGo))
            {
                PrefabUtility.UnpackPrefabInstance(mountGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            SetLayerRecursive(mountGo, 0);

            var rootGrab = mountGo.GetComponent<Grabbable>();
            if (rootGrab != null)
            {
                Object.DestroyImmediate(rootGrab);
            }

            var rootRb = mountGo.GetComponent<Rigidbody>();
            if (rootRb != null)
            {
                rootRb.useGravity = false;
                rootRb.isKinematic = true;
                rootRb.constraints = RigidbodyConstraints.FreezeAll;
            }
        }

        private static void HalveAudioVolume(GameObject go)
        {
            if (go == null) return;

            foreach (var src in go.GetComponentsInChildren<AudioSource>(true))
            {
                if (src == null) continue;
                Undo.RecordObject(src, "Halve Control Audio Volume");
                src.volume *= 0.5f;
                EditorUtility.SetDirty(src);
            }
        }

        private static void DestroyAllChildrenNamed(Transform parent, string childName)
        {
            if (parent == null) return;

            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child != null && child.name == childName)
                {
                    Undo.DestroyObjectImmediate(child.gameObject);
                }
            }
        }

        private static void DisableUnusedBodyHolsters(GameObject rig)
        {
            if (rig == null) return;

            foreach (var sz in rig.GetComponentsInChildren<SnapZone>(true))
            {
                if (sz == null) continue;
                string n = sz.name;
                bool isBodySlot = n.IndexOf("Holster", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Shoulder", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Inventory", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isBodySlot) continue;

                Undo.RecordObject(sz, "Disable Unused Player Holster");
                Undo.RecordObject(sz.gameObject, "Disable Unused Player Holster GO");
                sz.CanDropItem = false;
                sz.enabled = false;
                sz.gameObject.SetActive(false);
                EditorUtility.SetDirty(sz);
                EditorUtility.SetDirty(sz.gameObject);
            }
        }

        /// <summary>
        /// Ensures the Grabbable hierarchy uses Layer 10 (Grabbable) and binds solid child colliders
        /// via GrabbableChild so BNG Grabber, RemoteGrabber, and SnapZone detect multi-part objects.
        /// </summary>
        private static void AttachChildGrabColliders(Grabbable grab)
        {
            if (grab == null) return;

            SetLayerRecursive(grab.gameObject, 10);

            bool hasTriggerChild = false;
            Collider[] cols = grab.GetComponentsInChildren<Collider>(true);
            foreach (var col in cols)
            {
                if (col == null) continue;
                if (col.isTrigger)
                {
                    hasTriggerChild = true;
                    continue;
                }

                if (col.GetComponent<Grabbable>() == null)
                {
                    var gc = col.GetComponent<GrabbableChild>();
                    if (gc == null) gc = col.gameObject.AddComponent<GrabbableChild>();
                    gc.ParentGrabbable = grab;
                }
            }

            grab.MakeChildCollidersGrabbable = !hasTriggerChild;
        }

        private static Material LoadOrCreateMat(string name, Color color, float metallic, float smoothness)
        {
            string path = $"Assets/Materials/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            mat = new Material(LitShader);
            mat.name = name;
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Material CreateGhostMaterial(string name, Color color)
        {
            string path = $"Assets/Materials/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            mat = new Material(LitShader);
            mat.name = name;
            mat.color = color;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * 0.8f);
            mat.renderQueue = 3000;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
