using System.IO;
using UnityEditor;
using UnityEngine;

namespace MicroRepair.Editor
{
    public static class PrefabSystemBuilder
    {
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        private static void EnsureFolder(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string parent = Path.GetDirectoryName(path).Replace("\\", "/");
                string folder = Path.GetFileName(path);
                if (!AssetDatabase.IsValidFolder(parent))
                {
                    EnsureFolder(parent);
                }
                AssetDatabase.CreateFolder(parent, folder);
            }
        }

        private static Material GetOrCreateMaterial(string name, Color color, float metallic = 0.1f, float smoothness = 0.4f, Color? emission = null)
        {
            EnsureFolder("Assets/Materials");
            string path = $"Assets/Materials/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.color = color;
                existing.SetFloat("_Metallic", metallic);
                existing.SetFloat("_Smoothness", smoothness);
                if (emission.HasValue && emission.Value != Color.black)
                {
                    existing.EnableKeyword("_EMISSION");
                    existing.SetColor("_EmissionColor", emission.Value);
                }
                EditorUtility.SetDirty(existing);
                return existing;
            }

            var mat = new Material(LitShader);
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

        [MenuItem("Tools/MicroRepair/📦 Создать префабы и материалы", false, 4)]
        public static void BuildAllPrefabsAndLinkScene()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build Prefabs and Link Scene");
            int group = Undo.GetCurrentGroup();

            // Clean up loose debris
            ComputerCaseBuilder.CleanOrphanSceneObjects();

            // 1. Ensure Folder Structure
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Prefabs/Motherboard");
            EnsureFolder("Assets/Prefabs/ComputerCase");
            EnsureFolder("Assets/Prefabs/Components");

            // 2. Create Material Palette
            var pcbMat = GetOrCreateMaterial("Mat_PCB_DarkViolet", new Color(0.36f, 0.30f, 0.39f), 0.05f, 0.3f);
            var silverMat = GetOrCreateMaterial("Mat_Silver_Metal", new Color(0.85f, 0.86f, 0.88f), 0.9f, 0.7f);
            var darkMetalMat = GetOrCreateMaterial("Mat_Dark_Metal", new Color(0.24f, 0.25f, 0.27f), 0.8f, 0.5f);
            var goldMat = GetOrCreateMaterial("Mat_Gold_Contacts", new Color(0.92f, 0.75f, 0.25f), 0.85f, 0.65f);
            var yellowMat = GetOrCreateMaterial("Mat_Yellow_Plastic", new Color(0.88f, 0.75f, 0.12f), 0.0f, 0.35f);
            var whiteMat = GetOrCreateMaterial("Mat_White_Plastic", new Color(0.92f, 0.92f, 0.92f), 0.0f, 0.3f);
            var blackMat = GetOrCreateMaterial("Mat_Black_Plastic", new Color(0.12f, 0.12f, 0.12f), 0.05f, 0.3f);
            var redSataMat = GetOrCreateMaterial("Mat_Red_SATA", new Color(0.82f, 0.15f, 0.12f), 0.05f, 0.4f);
            var bluePcieMat = GetOrCreateMaterial("Mat_Blue_PCIE", new Color(0.12f, 0.38f, 0.78f), 0.05f, 0.4f);
            var icMat = GetOrCreateMaterial("Mat_IC_Epoxy", new Color(0.08f, 0.08f, 0.09f), 0.1f, 0.5f);
            var caseBlackMat = GetOrCreateMaterial("Mat_Case_Black_Metal", new Color(0.12f, 0.12f, 0.14f), 0.35f, 0.4f);
            var caseSeccMat = GetOrCreateMaterial("Mat_Case_SECC_Steel", new Color(0.72f, 0.74f, 0.76f), 0.85f, 0.65f);
            var caseDarkSteelMat = GetOrCreateMaterial("Mat_Case_Dark_Steel", new Color(0.22f, 0.23f, 0.25f), 0.75f, 0.5f);
            var hddSilverMat = GetOrCreateMaterial("Mat_HDD_Silver_Cover", new Color(0.92f, 0.93f, 0.95f), 0.95f, 0.85f);
            var hddCastDarkMat = GetOrCreateMaterial("Mat_HDD_Cast_Dark", new Color(0.24f, 0.25f, 0.27f), 0.45f, 0.35f);
            var hddLabelWhiteMat = GetOrCreateMaterial("Mat_HDD_Label_White", new Color(0.95f, 0.96f, 0.97f), 0.05f, 0.6f);
            var hddLabelBlueMat = GetOrCreateMaterial("Mat_HDD_Label_Blue", new Color(0.10f, 0.45f, 0.85f), 0.1f, 0.5f);
            var hddPcbGreenMat = GetOrCreateMaterial("Mat_HDD_PCB_Green", new Color(0.12f, 0.44f, 0.22f), 0.05f, 0.35f);
            var psuGoldMat = GetOrCreateMaterial("Mat_PSU_Gold_Badge", new Color(0.95f, 0.78f, 0.22f), 0.9f, 0.8f);
            var psuLabelMat = GetOrCreateMaterial("Mat_PSU_Spec_Label", new Color(0.14f, 0.14f, 0.15f), 0.05f, 0.5f);
            var redRockerMat = GetOrCreateMaterial("Mat_Rocker_Red", new Color(0.85f, 0.15f, 0.12f), 0.1f, 0.55f);
            var cableBraidedMat = GetOrCreateMaterial("Mat_Cable_Braided_Black", new Color(0.08f, 0.08f, 0.09f), 0.1f, 0.25f);
            var cableRedMat = GetOrCreateMaterial("Mat_SATA_Red_Cable", new Color(0.85f, 0.18f, 0.14f), 0.05f, 0.4f);
            var brassMat = GetOrCreateMaterial("Mat_Brass_Standoff", new Color(0.88f, 0.72f, 0.26f), 0.88f, 0.7f);
            var rubberGrommetMat = GetOrCreateMaterial("Mat_Rubber_Grommet", new Color(0.06f, 0.06f, 0.07f), 0.0f, 0.15f);
            var fanBladeMat = GetOrCreateMaterial("Mat_Fan_Blades_Black", new Color(0.10f, 0.10f, 0.11f), 0.2f, 0.5f);
            var chromeWireMat = GetOrCreateMaterial("Mat_Chrome_Wire_Grill", new Color(0.90f, 0.92f, 0.95f), 0.98f, 0.9f);
            var ledWhiteMat = GetOrCreateMaterial("Mat_Case_LED_White", Color.white, 0.1f, 0.9f, Color.white * 1.5f);

            AssetDatabase.SaveAssets();

            // 3. Create Prefab Assets
            // A. VRM Choke
            var vrmChokePrefab = CreatePrefabVRMChoke(darkMetalMat, silverMat);

            // B. PCI Slot White
            var pciSlotPrefab = CreatePrefabPCISlot(whiteMat, goldMat);

            // C. SATA Port
            var sataPortPrefab = CreatePrefabSATAPort(redSataMat, darkMetalMat);

            // D. PCB Mounting Hole
            var mountingHolePrefab = CreatePrefabMountingHole(silverMat, darkMetalMat);

            // E. RAM Slot Yellow & Black
            var ramSlotYellowPrefab = CreatePrefabRAMSlot("RAM_Slot_Yellow", yellowMat, darkMetalMat);
            var ramSlotBlackPrefab = CreatePrefabRAMSlot("RAM_Slot_Black", blackMat, yellowMat);

            // F. 120mm Case Fan (White Edition with FanRotator)
            var fanWhiteMat = GetOrCreateMaterial("Mat_Fan_White", new Color(0.96f, 0.96f, 0.98f), 0.05f, 0.6f);
            var caseFanPrefab = CreatePrefabCaseFan(fanWhiteMat, caseBlackMat, rubberGrommetMat);

            // G. PCI Bracket Cover
            var pciBracketPrefab = CreatePrefabPCIBracket(caseSeccMat, caseDarkSteelMat);

            // H. Drive Shelf Slot
            var driveShelfPrefab = CreatePrefabDriveShelf(caseSeccMat, caseBlackMat);

            // I. Brass Standoff
            var standoffPrefab = CreatePrefabStandoff(brassMat);

            // J. Cable Grommet
            var grommetPrefab = CreatePrefabGrommet(rubberGrommetMat, caseBlackMat);

            // K. Case Foot
            var footPrefab = CreatePrefabFoot(rubberGrommetMat);

            // L. Cable Comb
            var combPrefab = CreatePrefabCableComb(caseBlackMat);

            // M. Hard Drive 3.5"
            var hddPrefab = CreatePrefabHardDrive(hddCastDarkMat, hddSilverMat, hddLabelWhiteMat, hddLabelBlueMat, hddPcbGreenMat, caseBlackMat);

            // N. Power Supply Unit (PSU)
            var psuPrefab = CreatePrefabPSU(caseBlackMat, caseDarkSteelMat, psuGoldMat, psuLabelMat, redRockerMat, fanBladeMat, chromeWireMat);

            AssetDatabase.SaveAssets();

            // 4. Link & Swap Repeated Objects in Scene
            LinkSceneObjects(
                vrmChokePrefab,
                pciSlotPrefab,
                sataPortPrefab,
                mountingHolePrefab,
                ramSlotYellowPrefab,
                ramSlotBlackPrefab,
                caseFanPrefab,
                pciBracketPrefab,
                driveShelfPrefab,
                standoffPrefab,
                grommetPrefab,
                footPrefab,
                combPrefab,
                hddPrefab,
                psuPrefab
            );

            Undo.CollapseUndoOperations(group);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        }

        private static GameObject CreatePrefabVRMChoke(Material darkMat, Material silverMat)
        {
            string path = "Assets/Prefabs/Motherboard/VRM_Choke.prefab";
            var go = new GameObject("VRM_Choke");
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Дроссель питания VRM";
            info.category = ComponentCategory.Motherboard;
            info.specification = "Индуктивность цепи питания процессора (SFC Choke)";

            var body = CreateChildBox(go.transform, "Choke_Body", Vector3.zero, new Vector3(6f, 5f, 6f), darkMat);
            CreateChildBox(body.transform, "Core_Top_Cap", new Vector3(0f, 0.52f, 0f), new Vector3(0.75f, 0.05f, 0.75f), silverMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabPCISlot(Material whiteMat, Material goldMat)
        {
            string path = "Assets/Prefabs/Motherboard/PCI_Slot_White.prefab";
            var go = new GameObject("PCI_Slot_White");
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Слот расширения PCI (32-bit)";
            info.category = ComponentCategory.Expansion;
            info.specification = "Слот шины PCI 33MHz 32-bit (White Plastic)";

            var body = CreateChildBox(go.transform, "Slot_Body", Vector3.zero, new Vector3(75f, 7f, 6.5f), whiteMat);
            CreateChildBox(body.transform, "Slit_Gold_Contacts", new Vector3(0f, 0.51f, 0f), new Vector3(70f / 75f, 0.2f / 7f, 1.4f / 6.5f), goldMat);
            CreateChildBox(body.transform, "Keyway_Notch", new Vector3(-12f / 75f, 0.51f, 0f), new Vector3(4f / 75f, 0.4f / 7f, 5f / 6.5f), whiteMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabSATAPort(Material redMat, Material darkMat)
        {
            string path = "Assets/Prefabs/Motherboard/SATA_Port.prefab";
            var go = new GameObject("SATA_Port");
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Порт SATA 6Gb/s";
            info.category = ComponentCategory.Storage;
            info.specification = "7-контактный разъем SATA Revision 3.0";

            var body = CreateChildBox(go.transform, "SATA_Housing", Vector3.zero, new Vector3(8f, 7f, 8f), redMat);
            CreateChildBox(body.transform, "L_Key", new Vector3(0f, 0.52f, 0f), new Vector3(0.667f, 0.043f, 0.444f), darkMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabMountingHole(Material silverMat, Material darkMat)
        {
            string path = "Assets/Prefabs/Motherboard/PCB_Mounting_Hole.prefab";
            var go = new GameObject("PCB_Mounting_Hole");
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Contact_Ring";
            ring.transform.SetParent(go.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            ring.transform.localScale = new Vector3(4.5f, 0.05f, 4.5f);
            ring.GetComponent<Renderer>().sharedMaterial = silverMat;

            var hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hole.name = "Hole";
            hole.transform.SetParent(ring.transform, false);
            hole.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            hole.transform.localScale = new Vector3(0.5f, 1.2f, 0.5f);
            hole.GetComponent<Renderer>().sharedMaterial = darkMat;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabRAMSlot(string name, Material bodyMat, Material latchMat)
        {
            string path = $"Assets/Prefabs/Motherboard/{name}.prefab";
            var go = new GameObject(name);
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Слот оперативной памяти DDR";
            info.category = ComponentCategory.Motherboard;
            info.specification = "240-контактный слот памяти DIMM Dual Channel";

            // Main slot body
            CreateChildBox(go.transform, "Slot_Body", new Vector3(0f, 2f, 0f), new Vector3(5f, 4f, 85f), bodyMat);
            // Center groove
            CreateChildBox(go.transform, "Slot_Groove", new Vector3(0f, 4.05f, 0f), new Vector3(1.2f, 0.2f, 80f), latchMat);
            // Latch North
            CreateChildBox(go.transform, "Latch_North", new Vector3(0f, 4.5f, 42.5f), new Vector3(4f, 5f, 3f), latchMat);
            // Latch South
            CreateChildBox(go.transform, "Latch_South", new Vector3(0f, 4.5f, -42.5f), new Vector3(4f, 5f, 3f), latchMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabCaseFan(Material whiteMat, Material blackMat, Material rubberMat)
        {
            string path = "Assets/Prefabs/ComputerCase/Case_Fan_120mm.prefab";
            var go = new GameObject("Case_Fan_120mm");
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Корпусный вентилятор 120мм (White Edition)";
            info.category = ComponentCategory.Cooling;
            info.specification = "120mm PWM Fan (White Aerodynamic Blades, 1200 RPM)";
            info.status = "Исправен (Вращается)";

            var frame = new GameObject("Fan_Frame");
            frame.transform.SetParent(go.transform, false);

            CreateChildBox(frame.transform, "Frame_Top", new Vector3(0f, 14.5f, 0f), new Vector3(32f, 3f, 4f), whiteMat);
            CreateChildBox(frame.transform, "Frame_Bottom", new Vector3(0f, -14.5f, 0f), new Vector3(32f, 3f, 4f), whiteMat);
            CreateChildBox(frame.transform, "Frame_Left", new Vector3(-14.5f, 0f, 0f), new Vector3(3f, 26f, 4f), whiteMat);
            CreateChildBox(frame.transform, "Frame_Right", new Vector3(14.5f, 0f, 0f), new Vector3(3f, 26f, 4f), whiteMat);

            Vector2[] corners = new Vector2[] { new Vector2(-14f, 14f), new Vector2(14f, 14f), new Vector2(-14f, -14f), new Vector2(14f, -14f) };
            for (int i = 0; i < 4; i++)
            {
                CreateChildBox(frame.transform, $"Corner_Pad_{i}", new Vector3(corners[i].x, corners[i].y, 0f), new Vector3(4f, 4f, 4.2f), rubberMat ?? blackMat);
            }

            var stator = new GameObject("Stator_Motor_Mount");
            stator.transform.SetParent(go.transform, false);

            var backplate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            backplate.name = "Motor_Backplate";
            backplate.transform.SetParent(stator.transform, false);
            backplate.transform.localPosition = new Vector3(0f, 0f, -1.8f);
            backplate.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            backplate.transform.localScale = new Vector3(9.5f, 0.5f, 9.5f);
            backplate.GetComponent<Renderer>().sharedMaterial = blackMat;

            float[] strutAngles = new float[] { 45f, 135f, 225f, 315f };
            for (int s = 0; s < 4; s++)
            {
                float a = strutAngles[s];
                var strut = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strut.name = $"Stator_Strut_{s}";
                strut.transform.SetParent(stator.transform, false);
                strut.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                strut.transform.localPosition = Quaternion.Euler(0f, 0f, a) * new Vector3(0f, 9.2f, -1.8f);
                strut.transform.localScale = new Vector3(1.2f, 12.5f, 0.4f);
                strut.GetComponent<Renderer>().sharedMaterial = whiteMat;
            }

            var rotor = new GameObject("Fan_Rotor");
            rotor.transform.SetParent(go.transform, false);

            var rotator = rotor.AddComponent<FanRotator>();
            var so = new SerializedObject(rotator);
            so.FindProperty("rotationAxis").vector3Value = Vector3.forward;
            so.FindProperty("maxSpeed").floatValue = 720f;
            so.FindProperty("acceleration").floatValue = 360f;
            so.FindProperty("startActive").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            rotator.isSpinning = true;

            var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "Hub";
            hub.transform.SetParent(rotor.transform, false);
            hub.transform.localPosition = new Vector3(0f, 0f, 0.2f);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            hub.transform.localScale = new Vector3(9.5f, 3.0f, 9.5f);
            hub.GetComponent<Renderer>().sharedMaterial = whiteMat;

            var emblem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            emblem.name = "Hub_Center_Emblem";
            emblem.transform.SetParent(rotor.transform, false);
            emblem.transform.localPosition = new Vector3(0f, 0f, 1.72f);
            emblem.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            emblem.transform.localScale = new Vector3(5.5f, 0.12f, 5.5f);
            emblem.GetComponent<Renderer>().sharedMaterial = blackMat;

            int bladeCount = 9;
            for (int b = 0; b < bladeCount; b++)
            {
                float angle = b * (360f / bladeCount);
                var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = $"Blade_{b}";
                blade.transform.SetParent(rotor.transform, false);
                blade.transform.localRotation = Quaternion.Euler(0f, 0f, angle) * Quaternion.Euler(28f, 15f, 0f);
                blade.transform.localPosition = Quaternion.Euler(0f, 0f, angle) * new Vector3(0f, 8.5f, 0.2f);
                blade.transform.localScale = new Vector3(3.6f, 9.2f, 0.6f);
                blade.GetComponent<Renderer>().sharedMaterial = whiteMat;
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabPCIBracket(Material seccMat, Material darkSteelMat)
        {
            string path = "Assets/Prefabs/ComputerCase/PCI_Bracket_Cover.prefab";
            var go = new GameObject("PCI_Bracket_Cover");
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Заглушка слота расширения PCI";
            info.category = ComponentCategory.ComputerCase;
            info.specification = "Перфорированная металлическая заглушка с винтом-барашком";

            var bracket = CreateChildBox(go.transform, "Bracket_Plate", Vector3.zero, new Vector3(1.2f, 21f, 13.5f), seccMat);

            for (int v = 0; v < 3; v++)
            {
                CreateChildBox(bracket.transform, $"Vent_{v}", new Vector3(0.6f, -0.3f + v * 0.28f, 0f), new Vector3(0.2f, 0.16f, 0.75f), darkSteelMat);
            }

            var screw = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            screw.name = "ThumbScrew";
            screw.transform.SetParent(go.transform, false);
            screw.transform.localPosition = new Vector3(0.7f, 11f, 0f);
            screw.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            screw.transform.localScale = new Vector3(2.5f, 0.8f, 2.5f);
            screw.GetComponent<Renderer>().sharedMaterial = darkSteelMat;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabDriveShelf(Material seccMat, Material blackMat)
        {
            string path = "Assets/Prefabs/ComputerCase/Drive_Shelf_Slot.prefab";
            var go = new GameObject("Drive_Shelf_Slot");
            var info = go.AddComponent<PCComponentInfo>();
            info.componentName = "Слот корзины накопителей";
            info.category = ComponentCategory.Storage;
            info.specification = "Направляющие салазок 3.5\"/2.5\" HDD с фиксатором";

            CreateChildBox(go.transform, "Slide_Rail_West", new Vector3(-17f, 0f, 0f), new Vector3(1.8f, 1.5f, 64f), seccMat);
            CreateChildBox(go.transform, "Slide_Rail_East", new Vector3(17f, 0f, 0f), new Vector3(1.8f, 1.5f, 64f), seccMat);
            CreateChildBox(go.transform, "Caddy_Latch_Handle", new Vector3(-18.5f, 0f, 32f), new Vector3(2.5f, 3.5f, 5f), seccMat);
            CreateChildBox(go.transform, "Shelf_Cross_Support_Front", new Vector3(0f, -0.5f, 28f), new Vector3(32f, 0.8f, 2.5f), seccMat);
            CreateChildBox(go.transform, "Shelf_Cross_Support_Rear", new Vector3(0f, -0.5f, -28f), new Vector3(32f, 0.8f, 2.5f), seccMat);

            var tray = CreateChildBox(go.transform, "Empty_Caddy_Tray", new Vector3(0f, 0.4f, 0f), new Vector3(32f, 0.6f, 52f), seccMat);
            CreateChildBox(tray.transform, "Tray_Hole", new Vector3(0f, 0.6f, 0f), new Vector3(0.6f, 0.2f, 0.65f), blackMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabStandoff(Material brassMat)
        {
            string path = "Assets/Prefabs/ComputerCase/Brass_Standoff.prefab";
            var go = new GameObject("Brass_Standoff");
            var hex = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hex.name = "Standoff_Body";
            hex.transform.SetParent(go.transform, false);
            hex.transform.localScale = new Vector3(2.5f, 0.25f, 2.5f);
            hex.GetComponent<Renderer>().sharedMaterial = brassMat;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabGrommet(Material rubberMat, Material blackMat)
        {
            string path = "Assets/Prefabs/ComputerCase/Cable_Grommet.prefab";
            var go = new GameObject("Cable_Grommet");
            var body = CreateChildBox(go.transform, "Grommet_Rubber_Body", Vector3.zero, new Vector3(6f, 0.2f, 24f), rubberMat);
            CreateChildBox(body.transform, "Slit", new Vector3(0f, 0.55f, 0f), new Vector3(0.2f, 0.2f, 0.85f), blackMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabFoot(Material rubberMat)
        {
            string path = "Assets/Prefabs/ComputerCase/Case_Foot.prefab";
            var go = new GameObject("Case_Foot");
            var foot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            foot.name = "Foot_Rubber";
            foot.transform.SetParent(go.transform, false);
            foot.transform.localScale = new Vector3(12f, 1.0f, 12f);
            foot.GetComponent<Renderer>().sharedMaterial = rubberMat;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabCableComb(Material blackMat)
        {
            string path = "Assets/Prefabs/ComputerCase/Cable_Comb.prefab";
            var go = new GameObject("Cable_Comb");
            CreateChildBox(go.transform, "Comb_Clip", Vector3.zero, new Vector3(7.5f, 7.5f, 1.5f), blackMat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePrefabHardDrive(Material castMat, Material silverMat, Material labelWhiteMat, Material labelBlueMat, Material pcbMat, Material blackMat)
        {
            string path = "Assets/Prefabs/Components/Hard_Drive_3_5.prefab";
            var existingHDD = GameObject.Find("Hard_Drive_3_5");
            if (existingHDD != null)
            {
                var info = existingHDD.GetComponent<PCComponentInfo>();
                if (info == null) info = existingHDD.AddComponent<PCComponentInfo>();
                info.componentName = "Жесткий диск 3.5\" 2TB";
                info.category = ComponentCategory.Storage;
                info.specification = "Seagate Barracuda 2TB 7200 RPM SATA 6Gb/s 3.5\" HDD";
                info.status = "Исправен (SMART OK)";

                var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(existingHDD, path, InteractionMode.AutomatedAction);
                return prefab;
            }
            return null;
        }

        private static GameObject CreatePrefabPSU(Material blackMat, Material darkSteelMat, Material goldMat, Material labelMat, Material rockerMat, Material fanMat, Material wireMat)
        {
            string path = "Assets/Prefabs/Components/Power_Supply_Unit.prefab";
            var existingPSU = GameObject.Find("Power_Supply_Unit");
            if (existingPSU != null)
            {
                var info = existingPSU.GetComponent<PCComponentInfo>();
                if (info == null) info = existingPSU.AddComponent<PCComponentInfo>();
                info.componentName = "Блок питания 750W";
                info.category = ComponentCategory.Power;
                info.specification = "Power Master 750W 80 PLUS Gold Full-Modular ATX Power Supply";
                info.status = "Исправен (12V: 12.08V, 5V: 5.02V)";

                var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(existingPSU, path, InteractionMode.AutomatedAction);
                return prefab;
            }
            return null;
        }

        private static void LinkSceneObjects(
            GameObject vrmChokePrefab,
            GameObject pciSlotPrefab,
            GameObject sataPortPrefab,
            GameObject mountingHolePrefab,
            GameObject ramSlotYellowPrefab,
            GameObject ramSlotBlackPrefab,
            GameObject caseFanPrefab,
            GameObject pciBracketPrefab,
            GameObject driveShelfPrefab,
            GameObject standoffPrefab,
            GameObject grommetPrefab,
            GameObject footPrefab,
            GameObject combPrefab,
            GameObject hddPrefab,
            GameObject psuPrefab)
        {
            var mb = GameObject.Find("Motherboard");
            var cs = GameObject.Find("Computer_Case");

            // 1. Swap VRM Chokes
            if (mb != null && vrmChokePrefab != null)
            {
                var vrm = mb.transform.Find("VRM_Power_Section");
                if (vrm != null)
                {
                    SwapChildrenByNamePattern(vrm, "VRM_Choke_", vrmChokePrefab);
                }
            }

            // 2. Swap PCI Slots
            if (mb != null && pciSlotPrefab != null)
            {
                var slots = mb.transform.Find("Expansion_Slots_Area");
                if (slots != null)
                {
                    SwapChildrenByNamePattern(slots, "Slot_PCI_White_", pciSlotPrefab);
                }
            }

            // 3. Swap SATA Ports
            if (mb != null && sataPortPrefab != null)
            {
                var storage = mb.transform.Find("Storage_And_Power_Section");
                if (storage != null)
                {
                    SwapChildrenByNamePattern(storage, "SATA_Port_", sataPortPrefab);
                }
            }

            // 4. Swap Mounting Holes
            if (mb != null && mountingHolePrefab != null)
            {
                var holes = mb.transform.Find("PCB_Mounting_Holes");
                if (holes != null)
                {
                    SwapChildrenByNamePattern(holes, "MountingHole_Ring_", mountingHolePrefab);
                }
            }

            // 5. Swap RAM Slots
            if (mb != null)
            {
                var ramArea = mb.transform.Find("RAM_Slots_Area");
                if (ramArea != null)
                {
                    var ramA = ramArea.Find("RAM_Slot_ChannelA");
                    if (ramA != null && ramSlotYellowPrefab != null)
                    {
                        ReplaceSingleObjectWithPrefab(ramA.gameObject, ramSlotYellowPrefab);
                    }
                    var ramB = ramArea.Find("RAM_Slot_ChannelB");
                    if (ramB != null && ramSlotBlackPrefab != null)
                    {
                        ReplaceSingleObjectWithPrefab(ramB.gameObject, ramSlotBlackPrefab);
                    }
                }
            }

            // 6. Swap Computer Case Objects
            if (cs != null)
            {
                var floorTray = cs.transform.Find("Chassis_Floor_And_Tray");
                if (floorTray != null)
                {
                    if (standoffPrefab != null) SwapChildrenByNamePattern(floorTray, "Standoff_Brass_", standoffPrefab);
                    if (grommetPrefab != null) SwapChildrenByNamePattern(floorTray, "Cable_Grommet_", grommetPrefab);
                    if (footPrefab != null) SwapChildrenByNamePattern(floorTray, "Case_Foot", footPrefab);
                }

                var walls = cs.transform.Find("Interior_Chassis_Walls");
                if (walls != null)
                {
                    if (pciBracketPrefab != null) SwapChildrenByNamePattern(walls, "PCI_Bracket_Cover_", pciBracketPrefab);

                    var rearFan = walls.Find("Rear_120mm_Exhaust_Fan");
                    if (rearFan != null && caseFanPrefab != null) ReplaceSingleObjectWithPrefab(rearFan.gameObject, caseFanPrefab);

                    var frontFan = walls.Find("Front_120mm_Intake_Fan");
                    if (frontFan != null && caseFanPrefab != null) ReplaceSingleObjectWithPrefab(frontFan.gameObject, caseFanPrefab);
                }

                var rack = cs.transform.Find("Drive_Bay_Rack");
                if (rack != null && driveShelfPrefab != null)
                {
                    SwapChildrenByNamePattern(rack, "Drive_Shelf_Slot_", driveShelfPrefab);
                    var shelf1 = rack.Find("Drive_Shelf_Slot_1");
                    if (shelf1 != null)
                    {
                        var tray = shelf1.Find("Empty_Caddy_Tray");
                        if (tray != null) Object.DestroyImmediate(tray.gameObject);
                    }
                }

                var cables = cs.transform.Find("Cables_And_Wiring");
                if (cables != null && combPrefab != null)
                {
                    SwapChildrenByNamePattern(cables, "Cable_Comb_", combPrefab);
                }
            }
        }

        private static void SwapChildrenByNamePattern(Transform parent, string namePrefix, GameObject prefab)
        {
            var targets = new System.Collections.Generic.List<GameObject>();
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (c.name.StartsWith(namePrefix))
                {
                    targets.Add(c.gameObject);
                }
            }

            foreach (var oldGo in targets)
            {
                ReplaceSingleObjectWithPrefab(oldGo, prefab);
            }
        }

        private static GameObject ReplaceSingleObjectWithPrefab(GameObject oldGo, GameObject prefab)
        {
            var parent = oldGo.transform.parent;
            var pos = oldGo.transform.localPosition;
            var rot = oldGo.transform.localRotation;
            var name = oldGo.name;

            Undo.DestroyObjectImmediate(oldGo);

            var newGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            newGo.name = name;
            newGo.transform.localPosition = pos;
            newGo.transform.localRotation = rot;
            newGo.transform.localScale = Vector3.one;
            Undo.RegisterCreatedObjectUndo(newGo, $"Instantiate Prefab {prefab.name}");
            return newGo;
        }

        private static GameObject CreateChildBox(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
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
