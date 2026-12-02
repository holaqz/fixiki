using UnityEditor;
using UnityEngine;

namespace MicroRepair.Editor
{
    public static class PCComponentsBuilder
    {
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        private static Material GetOrCreateMaterial(string name, Color color, float metallic = 0.1f, float smoothness = 0.4f, Color? emission = null)
        {
            string path = $"Assets/Materials/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            mat = new Material(LitShader);
            mat.name = name;
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && emission.Value != Color.black)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        [MenuItem("Tools/MicroRepair/🎮 Построить CPU, Кулер и Видеокарту", false, 1)]
        public static void BuildAllMissingComponents()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build Wide GPU, CPU and Case Fan Coolers");
            int group = Undo.GetCurrentGroup();

            // Load case fan prefab
            GameObject fanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ComputerCase/Case_Fan_120mm.prefab");
            if (fanPrefab == null)
            {
                Debug.LogError("Не найден префаб 'Assets/Prefabs/ComputerCase/Case_Fan_120mm.prefab'!");
                return;
            }

            // Materials
            Material silverMetalMat = GetOrCreateMaterial("Mat_Silver_Metal", new Color(0.85f, 0.86f, 0.88f), 0.9f, 0.7f);
            Material darkMetalMat = GetOrCreateMaterial("Mat_Dark_Metal", new Color(0.25f, 0.26f, 0.28f), 0.8f, 0.5f);
            Material goldMat = GetOrCreateMaterial("Mat_Gold_Contacts", new Color(0.92f, 0.75f, 0.25f), 0.85f, 0.65f);
            Material blackPlasticMat = GetOrCreateMaterial("Mat_Black_Plastic", new Color(0.12f, 0.12f, 0.12f), 0.05f, 0.3f);
            Material fanBladeMat = GetOrCreateMaterial("Mat_Fan_Blades_Black", new Color(0.10f, 0.10f, 0.11f), 0.2f, 0.5f);
            Material copperMat = GetOrCreateMaterial("Mat_Copper_Pipes", new Color(0.85f, 0.45f, 0.25f), 0.85f, 0.65f);
            Material pcbGreenMat = GetOrCreateMaterial("Mat_CPU_PCB_Green", new Color(0.12f, 0.42f, 0.20f), 0.05f, 0.35f);
            Material gpuPcbBlackMat = GetOrCreateMaterial("Mat_GPU_PCB_Black", new Color(0.08f, 0.08f, 0.09f), 0.05f, 0.25f);
            Material gpuBackplateMat = GetOrCreateMaterial("Mat_Case_Dark_Steel", new Color(0.22f, 0.23f, 0.25f), 0.75f, 0.5f);
            Material wireMat = GetOrCreateMaterial("Mat_Chrome_Wire_Grill", new Color(0.90f, 0.92f, 0.95f), 0.98f, 0.9f);
            Material cableBraidedMat = GetOrCreateMaterial("Mat_Cable_Braided_Black", new Color(0.08f, 0.08f, 0.09f), 0.1f, 0.25f);
            Material ledCyanMat = GetOrCreateMaterial("Mat_GPU_LED_Cyan", new Color(0.1f, 0.85f, 1.0f), 0.2f, 0.9f, new Color(0.1f, 0.85f, 1.0f) * 2f);

            // 1. Build CPU inside CPU_Socket_Area
            BuildCpu(silverMetalMat, darkMetalMat, goldMat, pcbGreenMat);

            // 2. Build CPU Tower Cooler with Case_Fan_120mm prefab
            BuildCpuCoolerWithCaseFan(silverMetalMat, darkMetalMat, copperMat, blackPlasticMat, wireMat, fanPrefab);

            // 3. Build Wide Heavy-Duty GPU with 2x Case_Fan_120mm prefabs
            BuildWideGpuWithCaseFans(gpuPcbBlackMat, gpuBackplateMat, silverMetalMat, darkMetalMat, copperMat, blackPlasticMat, goldMat, cableBraidedMat, ledCyanMat, fanPrefab);

            Undo.CollapseUndoOperations(group);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            Debug.Log("<color=#00ff88><b>MicroRepair:</b></color> Успешно обновлена широкая видеокарта (GPU) и кулеры с использованием корпусных вентиляторов 120мм!");
        }

        private static void BuildCpu(Material silverMat, Material darkMetalMat, Material goldMat, Material pcbGreenMat)
        {
            GameObject socketArea = GameObject.Find("CPU_Socket_Area");
            if (socketArea == null)
            {
                Debug.LogWarning("CPU_Socket_Area not found!");
                return;
            }

            var existingCpu = socketArea.transform.Find("CPU_Processor_Chip");
            if (existingCpu != null)
            {
                Undo.DestroyObjectImmediate(existingCpu.gameObject);
            }

            GameObject cpuRoot = new GameObject("CPU_Processor_Chip");
            cpuRoot.transform.SetParent(socketArea.transform, false);
            cpuRoot.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            cpuRoot.transform.localRotation = Quaternion.identity;
            Undo.RegisterCreatedObjectUndo(cpuRoot, "Create CPU");

            // Substrate (Green fiberglass PCB)
            CreateBox(cpuRoot.transform, "CPU_Substrate_PCB", Vector3.zero, new Vector3(27f, 0.5f, 27f), pcbGreenMat);

            // Gold triangle pin-1 marker at corner
            CreateBox(cpuRoot.transform, "Pin1_Gold_Marker", new Vector3(-12f, 0.28f, -12f), new Vector3(2f, 0.1f, 2f), goldMat);

            // Nickel-plated copper IHS base
            CreateBox(cpuRoot.transform, "IHS_HeatSpreader_Base", new Vector3(0f, 0.55f, 0f), new Vector3(23f, 0.6f, 23f), silverMat);

            // IHS Center Raised Cap
            CreateBox(cpuRoot.transform, "IHS_HeatSpreader_Top", new Vector3(0f, 0.95f, 0f), new Vector3(19f, 0.25f, 19f), silverMat);

            // Laser etching branding plate
            CreateBox(cpuRoot.transform, "CPU_Laser_Etching_Badge", new Vector3(0f, 1.10f, 0f), new Vector3(14f, 0.08f, 14f), darkMetalMat);

            // Metal retention pressure clamp frame
            GameObject clamp = new GameObject("Socket_Retention_Clamp");
            clamp.transform.SetParent(cpuRoot.transform, false);
            clamp.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            CreateBox(clamp.transform, "Clamp_Top", new Vector3(0f, 0f, 12f), new Vector3(26f, 0.5f, 3f), silverMat);
            CreateBox(clamp.transform, "Clamp_Bottom", new Vector3(0f, 0f, -12f), new Vector3(26f, 0.5f, 3f), silverMat);
            CreateBox(clamp.transform, "Clamp_Left", new Vector3(-12f, 0f, 0f), new Vector3(3f, 0.5f, 21f), silverMat);
            CreateBox(clamp.transform, "Clamp_Right", new Vector3(12f, 0f, 0f), new Vector3(3f, 0.5f, 21f), silverMat);

            // Metadata info component
            var info = cpuRoot.AddComponent<PCComponentInfo>();
            info.componentName = "Процессор (CPU x86-64)";
            info.category = ComponentCategory.Motherboard;
            info.specification = "Многоядерный процессор в сокете LGA с никелированной теплораспределительной крышкой (IHS).";
            info.status = "Исправен";
            info.gizmoColor = new Color(0.2f, 0.9f, 0.3f, 0.8f);
        }

        private static void BuildCpuCoolerWithCaseFan(Material silverMat, Material darkMetalMat, Material copperMat, Material blackPlasticMat, Material wireMat, GameObject fanPrefab)
        {
            GameObject mbRoot = GameObject.Find("Motherboard");
            if (mbRoot == null) return;

            var existingCooler = mbRoot.transform.Find("CPU_Tower_Cooler");
            if (existingCooler != null)
            {
                Undo.DestroyObjectImmediate(existingCooler.gameObject);
            }

            GameObject cooler = new GameObject("CPU_Tower_Cooler");
            cooler.transform.SetParent(mbRoot.transform, false);
            cooler.transform.localPosition = new Vector3(-15f, 0f, 52f);
            cooler.transform.localRotation = Quaternion.identity;
            Undo.RegisterCreatedObjectUndo(cooler, "Create CPU Cooler");

            // 1. Solid Copper Cold Plate directly touching CPU
            CreateBox(cooler.transform, "Copper_Cold_Plate", new Vector3(0f, 2.3f, 0f), new Vector3(26f, 1.4f, 26f), copperMat);

            // 2. 4-Corner Spring Screws to Motherboard Mounting Holes (+/-22, +/-22)
            Vector2[] holeOffsets = new Vector2[]
            {
                new Vector2(-22f, -22f),
                new Vector2(-22f, 22f),
                new Vector2(22f, -22f),
                new Vector2(22f, 22f)
            };
            for (int i = 0; i < holeOffsets.Length; i++)
            {
                Vector3 hPos = new Vector3(holeOffsets[i].x, 0.8f, holeOffsets[i].y);
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = $"Mounting_Screw_Pillar_{i}";
                pillar.transform.SetParent(cooler.transform, false);
                pillar.transform.localPosition = hPos;
                pillar.transform.localScale = new Vector3(3.2f, 0.8f, 3.2f);
                pillar.GetComponent<Renderer>().sharedMaterial = silverMat;

                Vector3 armCenter = (hPos + new Vector3(0f, 2.3f, 0f)) * 0.5f;
                CreateBox(cooler.transform, $"Cross_Bracket_Arm_{i}", armCenter, new Vector3(2.5f, 0.6f, 2.5f), darkMetalMat);
            }

            // 3. Copper Heatpipes (4 U-shaped heatpipes rising vertically into the tower)
            float[] pipeZ = new float[] { -8f, -2.5f, 2.5f, 8f };
            for (int p = 0; p < pipeZ.Length; p++)
            {
                float z = pipeZ[p];
                var pLeft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pLeft.name = $"Heatpipe_Left_{p}";
                pLeft.transform.SetParent(cooler.transform, false);
                pLeft.transform.localPosition = new Vector3(-8f, 21f, z);
                pLeft.transform.localScale = new Vector3(2.4f, 18.5f, 2.4f);
                pLeft.GetComponent<Renderer>().sharedMaterial = copperMat;

                var pRight = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pRight.name = $"Heatpipe_Right_{p}";
                pRight.transform.SetParent(cooler.transform, false);
                pRight.transform.localPosition = new Vector3(8f, 21f, z);
                pRight.transform.localScale = new Vector3(2.4f, 18.5f, 2.4f);
                pRight.GetComponent<Renderer>().sharedMaterial = copperMat;

                // Sealed tip caps on top
                var tipL = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tipL.name = $"Heatpipe_Tip_Left_{p}";
                tipL.transform.SetParent(cooler.transform, false);
                tipL.transform.localPosition = new Vector3(-8f, 40.2f, z);
                tipL.transform.localScale = new Vector3(2.5f, 0.6f, 2.5f);
                tipL.GetComponent<Renderer>().sharedMaterial = copperMat;

                var tipR = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tipR.name = $"Heatpipe_Tip_Right_{p}";
                tipR.transform.SetParent(cooler.transform, false);
                tipR.transform.localPosition = new Vector3(8f, 40.2f, z);
                tipR.transform.localScale = new Vector3(2.5f, 0.6f, 2.5f);
                tipR.GetComponent<Renderer>().sharedMaterial = copperMat;
            }

            // 4. Aluminum Fin Stack (Tower of 22 fins dimensioned to match the 32x32 case fan)
            GameObject finGroup = new GameObject("Heatsink_Fin_Stack");
            finGroup.transform.SetParent(cooler.transform, false);
            finGroup.transform.localPosition = Vector3.zero;

            int finCount = 22;
            float startY = 6.5f;
            float finSpacing = 1.5f;
            for (int f = 0; f < finCount; f++)
            {
                float fy = startY + (f * finSpacing);
                CreateBox(finGroup.transform, $"Cooling_Fin_{f}", new Vector3(0f, fy, 0f), new Vector3(24f, 0.35f, 32f), silverMat);
            }

            // Top decorative embossed fin cap plate
            CreateBox(cooler.transform, "Heatsink_Top_Fin_Plate", new Vector3(0f, startY + (finCount * finSpacing), 0f), new Vector3(24.5f, 0.8f, 32.5f), darkMetalMat);

            // 5. Case Fan 120mm Prefab (Mounted on front face at +X, blowing through heatsink towards rear exhaust -X)
            GameObject fanInstance = (GameObject)PrefabUtility.InstantiatePrefab(fanPrefab);
            fanInstance.name = "CPU_Attached_Case_Fan_120mm";
            fanInstance.transform.SetParent(cooler.transform, false);
            // Rotated to face airflow along X axis towards -X
            fanInstance.transform.localPosition = new Vector3(14.5f, 22.5f, 0f);
            fanInstance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            fanInstance.transform.localScale = Vector3.one;

            // Wire clips holding fan to the fin edges
            CreateBox(cooler.transform, "Fan_Wire_Clip_Top_Left", new Vector3(7f, 34f, -16.2f), new Vector3(15f, 0.4f, 0.4f), wireMat);
            CreateBox(cooler.transform, "Fan_Wire_Clip_Top_Right", new Vector3(7f, 34f, 16.2f), new Vector3(15f, 0.4f, 0.4f), wireMat);
            CreateBox(cooler.transform, "Fan_Wire_Clip_Bottom_Left", new Vector3(7f, 11f, -16.2f), new Vector3(15f, 0.4f, 0.4f), wireMat);
            CreateBox(cooler.transform, "Fan_Wire_Clip_Bottom_Right", new Vector3(7f, 11f, 16.2f), new Vector3(15f, 0.4f, 0.4f), wireMat);

            // Component metadata
            var info = cooler.AddComponent<PCComponentInfo>();
            info.componentName = "Башенный кулер процессора (CPU Tower Cooler)";
            info.category = ComponentCategory.Cooling;
            info.specification = "Башенный радиатор с 4 медными тепловыми трубками, 22 алюминиевыми ребрами и установленным корпусным 120-мм вентилятором.";
            info.status = "Исправен";
            info.gizmoColor = new Color(0.1f, 0.7f, 1.0f, 0.8f);
        }

        private static void BuildWideGpuWithCaseFans(Material pcbMat, Material backplateMat, Material silverMat, Material darkMetalMat, Material copperMat, Material blackPlasticMat, Material goldMat, Material cableMat, Material ledMat, GameObject fanPrefab)
        {
            GameObject mbRoot = GameObject.Find("Motherboard");
            if (mbRoot == null) return;

            var existingGpu = mbRoot.transform.Find("GPU_Graphics_Card");
            if (existingGpu != null)
            {
                Undo.DestroyObjectImmediate(existingGpu.gameObject);
            }

            GameObject gpu = new GameObject("GPU_Graphics_Card");
            gpu.transform.SetParent(mbRoot.transform, false);
            // Sits in PCIe x16 Slot (-32, 0, -4)
            gpu.transform.localPosition = new Vector3(-32f, 0f, -4f);
            gpu.transform.localRotation = Quaternion.identity;
            Undo.RegisterCreatedObjectUndo(gpu, "Create Wide GPU");

            // 1. PCIe Gold Contact Fingers (Plugged into Slot_PCIe_x16_GPU at Y = 3.5)
            CreateBox(gpu.transform, "PCIe_Gold_Contact_Fingers", new Vector3(0f, 2.2f, 0f), new Vector3(72f, 3.2f, 1.1f), goldMat);

            // 2. Main Wide GPU PCB (Higher & Longer for 120mm Fans):
            // Width along X: -52.5 to +72 (Length = 124.5 units), Height Y: 4 to 38 (Height = 34 units)
            CreateBox(gpu.transform, "GPU_PCB_Board", new Vector3(9.5f, 21f, 0f), new Vector3(124f, 34f, 1.6f), pcbMat);

            // 3. Sturdy Metal Backplate (CPU-facing side: Z = +1.2)
            CreateBox(gpu.transform, "GPU_Metal_Backplate", new Vector3(9.5f, 21f, 1.2f), new Vector3(123f, 33.5f, 0.8f), backplateMat);

            // Backplate geometric vents and strengthening ridges
            for (int v = 0; v < 6; v++)
            {
                CreateBox(gpu.transform, $"Backplate_Vent_Slot_{v}", new Vector3(42f + (v * 4.5f), 21f, 1.5f), new Vector3(2.5f, 22f, 0.2f), darkMetalMat);
            }
            CreateBox(gpu.transform, "Backplate_Reinforcement_Ridge_Top", new Vector3(9.5f, 37.5f, 1.5f), new Vector3(120f, 1.2f, 0.3f), silverMat);

            // 4. Heavy Triple-Slot Rear Bracket (Wider dual/triple slot at X = -52.5 matching case rear opening)
            // Depth along Z: from +1 to -26 (Width = 27 units wide!)
            GameObject rearBracket = new GameObject("GPU_Rear_PCI_Bracket_TripleSlot");
            rearBracket.transform.SetParent(gpu.transform, false);
            rearBracket.transform.localPosition = new Vector3(-52.5f, 21f, -12.5f);

            // Wide multi-slot steel faceplate
            CreateBox(rearBracket.transform, "Bracket_FacePlate", Vector3.zero, new Vector3(1.2f, 36f, 27f), silverMat);
            // Top mounting tab to case frame
            CreateBox(rearBracket.transform, "Bracket_Top_Screw_Tab", new Vector3(0f, 18.5f, 8f), new Vector3(1.5f, 1.5f, 10f), silverMat);
            // Video outputs
            CreateBox(rearBracket.transform, "Port_DP_0", new Vector3(-0.7f, -8f, -7f), new Vector3(0.5f, 4.5f, 2.5f), darkMetalMat);
            CreateBox(rearBracket.transform, "Port_DP_1", new Vector3(-0.7f, -8f, -2f), new Vector3(0.5f, 4.5f, 2.5f), darkMetalMat);
            CreateBox(rearBracket.transform, "Port_DP_2", new Vector3(-0.7f, -8f, 3f), new Vector3(0.5f, 4.5f, 2.5f), darkMetalMat);
            CreateBox(rearBracket.transform, "Port_HDMI_0", new Vector3(-0.7f, 5f, -5f), new Vector3(0.5f, 3.5f, 4f), goldMat);
            CreateBox(rearBracket.transform, "Port_HDMI_1", new Vector3(-0.7f, 5f, 1f), new Vector3(0.5f, 3.5f, 4f), goldMat);

            // 5. Massive Wide GPU Cooler Body (Deep heatsink extending from Z = -2 to Z = -22, total depth 20 units!)
            GameObject coolerRoot = new GameObject("GPU_Cooling_System_Wide");
            coolerRoot.transform.SetParent(gpu.transform, false);
            coolerRoot.transform.localPosition = new Vector3(9.5f, 21f, -11f);

            // Dual massive aluminum radiator blocks
            CreateBox(coolerRoot.transform, "Heatsink_Fin_Block_Left", new Vector3(-20f, 0f, 0f), new Vector3(48f, 32f, 18f), silverMat);
            CreateBox(coolerRoot.transform, "Heatsink_Fin_Block_Right", new Vector3(24f, 0f, 0f), new Vector3(48f, 32f, 18f), silverMat);

            // 5 Heavy Copper Heatpipes running through the heatsink
            for (int hp = 0; hp < 5; hp++)
            {
                float py = -10f + (hp * 5f);
                var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pipe.name = $"GPU_Heatpipe_{hp}";
                pipe.transform.SetParent(coolerRoot.transform, false);
                pipe.transform.localPosition = new Vector3(2f, py, 2f);
                pipe.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                pipe.transform.localScale = new Vector3(2.6f, 58f, 2.6f);
                pipe.GetComponent<Renderer>().sharedMaterial = copperMat;
            }

            // Outer Wide Gaming Shroud Framing
            CreateBox(coolerRoot.transform, "Shroud_Top_Wall", new Vector3(2f, 16.5f, -1f), new Vector3(112f, 2.5f, 20f), blackPlasticMat);
            CreateBox(coolerRoot.transform, "Shroud_Bottom_Wall", new Vector3(2f, -16.5f, -1f), new Vector3(112f, 2.5f, 20f), blackPlasticMat);
            CreateBox(coolerRoot.transform, "Shroud_Right_Cap", new Vector3(56f, 0f, -1f), new Vector3(2f, 35f, 20f), darkMetalMat);
            CreateBox(coolerRoot.transform, "Shroud_Left_Cap", new Vector3(-50f, 0f, -1f), new Vector3(2f, 35f, 20f), darkMetalMat);

            // RGB Illuminated Side Logo Bar on the top edge
            CreateBox(coolerRoot.transform, "GPU_RGB_LED_Bar", new Vector3(0f, 18.2f, -3f), new Vector3(55f, 0.5f, 4.5f), ledMat);

            // 6. TWO 120mm Case Fan Prefabs mounted directly on the GPU shroud face!
            // Fan 1 (Left): local X = -18, Y = 21, Z = -22.5
            // Fan 2 (Right): local X = 24, Y = 21, Z = -22.5
            // The fans face outwards towards the open case side (-Z), so rotation is (0, 180, 0)!
            float[] gpuFanX = new float[] { -18f, 24f };
            for (int i = 0; i < gpuFanX.Length; i++)
            {
                float fx = gpuFanX[i];
                GameObject gFan = (GameObject)PrefabUtility.InstantiatePrefab(fanPrefab);
                gFan.name = $"GPU_Attached_Case_Fan_120mm_{i}";
                gFan.transform.SetParent(gpu.transform, false);
                gFan.transform.localPosition = new Vector3(fx, 21f, -22.5f);
                gFan.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                gFan.transform.localScale = Vector3.one;
            }

            // 7. Dual 8-Pin PCIe Power Connectors (At top edge: X = 54 & 64, Y = 38.5, Z = 0)
            GameObject psuPower1 = CreateBox(gpu.transform, "PCIe_8Pin_Power_Socket_1", new Vector3(54f, 38.8f, 0f), new Vector3(8.5f, 3.8f, 4.5f), blackPlasticMat);
            CreateBox(psuPower1.transform, "Gold_Pins", new Vector3(0f, 0.35f, 0f), new Vector3(0.85f, 0.2f, 0.85f), goldMat);

            GameObject psuPower2 = CreateBox(gpu.transform, "PCIe_8Pin_Power_Socket_2", new Vector3(64f, 38.8f, 0f), new Vector3(8.5f, 3.8f, 4.5f), blackPlasticMat);
            CreateBox(psuPower2.transform, "Gold_Pins", new Vector3(0f, 0.35f, 0f), new Vector3(0.85f, 0.2f, 0.85f), goldMat);

            // Dual Braided Power Cables
            GameObject cable1 = new GameObject("PCIe_8Pin_Braided_Cable_1");
            cable1.transform.SetParent(gpu.transform, false);
            cable1.transform.localPosition = new Vector3(54f, 41f, 0f);
            CreateBox(cable1.transform, "Plug_Head", Vector3.zero, new Vector3(8f, 3.5f, 4.2f), blackPlasticMat);
            var arc1 = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arc1.name = "Cable_Bundle_Arc";
            arc1.transform.SetParent(cable1.transform, false);
            arc1.transform.localPosition = new Vector3(0f, -15f, 8.5f);
            arc1.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            arc1.transform.localScale = new Vector3(3.2f, 20f, 3.2f);
            arc1.GetComponent<Renderer>().sharedMaterial = cableMat;

            GameObject cable2 = new GameObject("PCIe_8Pin_Braided_Cable_2");
            cable2.transform.SetParent(gpu.transform, false);
            cable2.transform.localPosition = new Vector3(64f, 41f, 0f);
            CreateBox(cable2.transform, "Plug_Head", Vector3.zero, new Vector3(8f, 3.5f, 4.2f), blackPlasticMat);
            var arc2 = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arc2.name = "Cable_Bundle_Arc";
            arc2.transform.SetParent(cable2.transform, false);
            arc2.transform.localPosition = new Vector3(0f, -15f, 8.5f);
            arc2.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            arc2.transform.localScale = new Vector3(3.2f, 20f, 3.2f);
            arc2.GetComponent<Renderer>().sharedMaterial = cableMat;

            // Metadata info component
            var info = gpu.AddComponent<PCComponentInfo>();
            info.componentName = "Широкая видеокарта (GPU High-End Gaming)";
            info.category = ComponentCategory.Expansion;
            info.specification = "Массивная трехслотовая видеокарта PCIe 4.0 x16 с двумя полноразмерными корпусными 120-мм вентиляторами, радиатором на 5 тепловых трубок и двойным питанием 8-Pin.";
            info.status = "Исправен";
            info.gizmoColor = new Color(0.9f, 0.2f, 0.4f, 0.8f);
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
    }
}
