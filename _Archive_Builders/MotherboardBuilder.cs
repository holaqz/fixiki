using UnityEditor;
using UnityEngine;

namespace MicroRepair.Editor
{
    public static class MotherboardBuilder
    {
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        private static Material CreateMat(string name, Color color, float metallic = 0.1f, float smoothness = 0.4f)
        {
            var mat = new Material(LitShader);
            mat.name = name;
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        [MenuItem("Tools/MicroRepair/🖥 Построить модель материнской платы", false, 2)]
        public static void BuildMotherboard()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build Detailed Motherboard");
            int group = Undo.GetCurrentGroup();

            // Materials
            Material pcbMat = CreateMat("Mat_PCB_DarkViolet", new Color(0.18f, 0.14f, 0.20f), 0.05f, 0.25f);
            Material silverMetalMat = CreateMat("Mat_Silver_Metal", new Color(0.85f, 0.86f, 0.88f), 0.9f, 0.7f);
            Material darkMetalMat = CreateMat("Mat_Dark_Metal", new Color(0.25f, 0.26f, 0.28f), 0.8f, 0.5f);
            Material goldMat = CreateMat("Mat_Gold_Contacts", new Color(0.92f, 0.75f, 0.25f), 0.85f, 0.65f);
            Material yellowPlasticMat = CreateMat("Mat_Yellow_Plastic", new Color(0.88f, 0.75f, 0.12f), 0.0f, 0.35f);
            Material whitePlasticMat = CreateMat("Mat_White_Plastic", new Color(0.92f, 0.92f, 0.92f), 0.0f, 0.3f);
            Material blackPlasticMat = CreateMat("Mat_Black_Plastic", new Color(0.12f, 0.12f, 0.12f), 0.05f, 0.3f);
            Material redPlasticMat = CreateMat("Mat_Red_SATA", new Color(0.82f, 0.15f, 0.12f), 0.05f, 0.4f);
            Material bluePlasticMat = CreateMat("Mat_Blue_Header", new Color(0.15f, 0.45f, 0.85f), 0.05f, 0.4f);
            Material icBlackMat = CreateMat("Mat_IC_Epoxy", new Color(0.08f, 0.08f, 0.09f), 0.1f, 0.5f);
            Material batterySilverMat = CreateMat("Mat_Battery_Chrome", new Color(0.95f, 0.96f, 0.98f), 0.95f, 0.85f);

            // Root
            GameObject mbRoot = GameObject.Find("Motherboard");
            if (mbRoot == null)
            {
                mbRoot = new GameObject("Motherboard");
                Undo.RegisterCreatedObjectUndo(mbRoot, "Create Motherboard Root");
            }

            // 1. Motherboard PCB Base Plate (200m x 200m)
            GameObject pcb = GameObject.Find("Motherboard_PCB");
            if (pcb == null)
            {
                pcb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pcb.name = "Motherboard_PCB";
                Undo.RegisterCreatedObjectUndo(pcb, "Create PCB");
            }
            pcb.transform.SetParent(mbRoot.transform);
            pcb.transform.position = new Vector3(0f, -0.5f, 0f);
            pcb.transform.localScale = new Vector3(200f, 1f, 200f);
            pcb.GetComponent<Renderer>().sharedMaterial = pcbMat;

            // Remove old decorative placeholder cubes if any
            var oldRam = GameObject.Find("RAM_Stick_Wall");
            if (oldRam != null) Object.DestroyImmediate(oldRam);
            var oldCpu = GameObject.Find("CPU_Socket");
            if (oldCpu != null) Object.DestroyImmediate(oldCpu);

            // Load user's capacitor prefab
            GameObject capPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/kondensator.prefab");

            // 2. CPU Socket Area (Top-Right: X = 35, Z = 45)
            BuildCpuSocket(mbRoot.transform, new Vector3(35f, 0f, 45f), silverMetalMat, darkMetalMat, goldMat);

            // 3. VRM Power & Capacitors around CPU Socket
            BuildVrmSection(mbRoot.transform, new Vector3(35f, 0f, 45f), capPrefab, darkMetalMat);

            // 4. Northbridge Heatsink (Center-Top: X = -5, Z = 40)
            BuildNorthbridge(mbRoot.transform, new Vector3(-5f, 0f, 40f), silverMetalMat);

            // 5. Integrate User's Southbridge Heatsink (Center-Bottom: X = -10, Z = -25)
            IntegrateSouthbridge(mbRoot.transform, new Vector3(-10f, 0f, -25f), silverMetalMat, capPrefab);

            // 6. Integrate and Build RAM Slots (Right Side: X = 35 & 48, Z = -35)
            BuildRamSlots(mbRoot.transform, new Vector3(35f, 0f, -35f), yellowPlasticMat, blackPlasticMat, goldMat, whitePlasticMat);

            // 7. Expansion Slots: PCIe x16 (GPU), PCIe x1, PCI Slots (Left: X = -50 to -80)
            BuildExpansionSlots(mbRoot.transform, new Vector3(-45f, 0f, 15f), blackPlasticMat, whitePlasticMat, goldMat, capPrefab);

            // 8. Storage: 4x SATA Ports, IDE Header, CMOS Battery (Bottom-Left)
            BuildStorageSection(mbRoot.transform, new Vector3(-50f, 0f, -65f), redPlasticMat, bluePlasticMat, batterySilverMat, blackPlasticMat);

            // 9. Back I/O Shield Ports (Top Edge: Z = 92)
            BuildBackIoPanel(mbRoot.transform, new Vector3(-35f, 0f, 95f), silverMetalMat, darkMetalMat, blackPlasticMat);

            // 10. IC Chips (Audio, BIOS, Super I/O)
            BuildIntegratedCircuits(mbRoot.transform, icBlackMat, silverMetalMat);

            // 11. Connect existing repair station
            var station = GameObject.Find("RepairStation_Capacitor");
            if (station != null)
            {
                station.transform.SetParent(mbRoot.transform);
            }

            Undo.CollapseUndoOperations(group);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        }

        private static void BuildCpuSocket(Transform parent, Vector3 pos, Material metalMat, Material baseMat, Material pinMat)
        {
            GameObject group = new GameObject("CPU_Socket_Area");
            group.transform.SetParent(parent);
            group.transform.position = pos;

            // Socket base plate
            GameObject socketBase = GameObject.CreatePrimitive(PrimitiveType.Cube);
            socketBase.name = "Socket_Base";
            socketBase.transform.SetParent(group.transform);
            socketBase.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            socketBase.transform.localScale = new Vector3(38f, 0.8f, 38f);
            socketBase.GetComponent<Renderer>().sharedMaterial = baseMat;

            // Center Pin Grid (gold)
            GameObject pinGrid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pinGrid.name = "Pin_Grid";
            pinGrid.transform.SetParent(group.transform);
            pinGrid.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            pinGrid.transform.localScale = new Vector3(26f, 0.2f, 26f);
            pinGrid.GetComponent<Renderer>().sharedMaterial = pinMat;

            // Metal retention frame (4 sides)
            CreateFrameBox(group.transform, new Vector3(0f, 1.1f, 15f), new Vector3(34f, 0.5f, 4f), metalMat);
            CreateFrameBox(group.transform, new Vector3(0f, 1.1f, -15f), new Vector3(34f, 0.5f, 4f), metalMat);
            CreateFrameBox(group.transform, new Vector3(-15f, 1.1f, 0f), new Vector3(4f, 0.5f, 26f), metalMat);
            CreateFrameBox(group.transform, new Vector3(15f, 1.1f, 0f), new Vector3(4f, 0.5f, 26f), metalMat);

            // Metal latch lever
            GameObject lever = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lever.name = "Socket_Lever";
            lever.transform.SetParent(group.transform);
            lever.transform.localPosition = new Vector3(18f, 1.2f, 0f);
            lever.transform.localRotation = Quaternion.Euler(0f, 0f, 85f);
            lever.transform.localScale = new Vector3(0.8f, 18f, 0.8f);
            lever.GetComponent<Renderer>().sharedMaterial = metalMat;
        }

        private static void BuildVrmSection(Transform parent, Vector3 cpuPos, GameObject capPrefab, Material chokeMat)
        {
            GameObject group = new GameObject("VRM_Power_Section");
            group.transform.SetParent(parent);
            group.transform.position = cpuPos;

            // VRM Chokes (row of cube inductors along left and top of CPU)
            for (int i = 0; i < 5; i++)
            {
                // Top row
                GameObject chokeTop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chokeTop.name = $"VRM_Choke_Top_{i}";
                chokeTop.transform.SetParent(group.transform);
                chokeTop.transform.localPosition = new Vector3(-16f + (i * 7f), 1.5f, 24f);
                chokeTop.transform.localScale = new Vector3(5f, 3f, 5f);
                chokeTop.GetComponent<Renderer>().sharedMaterial = chokeMat;

                // Capacitors in front of chokes
                if (capPrefab != null)
                {
                    GameObject cap = (GameObject)PrefabUtility.InstantiatePrefab(capPrefab);
                    cap.name = $"VRM_Cap_Top_{i}";
                    cap.transform.SetParent(group.transform);
                    cap.transform.localPosition = new Vector3(-16f + (i * 7f) - 1.02f, 2.65f, 31f);
                }
            }

            // Left side VRM row
            for (int i = 0; i < 4; i++)
            {
                GameObject chokeLeft = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chokeLeft.name = $"VRM_Choke_Left_{i}";
                chokeLeft.transform.SetParent(group.transform);
                chokeLeft.transform.localPosition = new Vector3(-24f, 1.5f, -10f + (i * 7f));
                chokeLeft.transform.localScale = new Vector3(5f, 3f, 5f);
                chokeLeft.GetComponent<Renderer>().sharedMaterial = chokeMat;

                if (capPrefab != null)
                {
                    GameObject cap = (GameObject)PrefabUtility.InstantiatePrefab(capPrefab);
                    cap.name = $"VRM_Cap_Left_{i}";
                    cap.transform.SetParent(group.transform);
                    cap.transform.localPosition = new Vector3(-31f - 1.02f, 2.65f, -10f + (i * 7f));
                }
            }
        }

        private static void BuildNorthbridge(Transform parent, Vector3 pos, Material silverMat)
        {
            GameObject group = new GameObject("Northbridge_Heatsink");
            group.transform.SetParent(parent);
            group.transform.position = pos;

            // Base
            GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = "Heatsink_Base";
            b.transform.SetParent(group.transform);
            b.transform.localPosition = new Vector3(0f, 1f, 0f);
            b.transform.localScale = new Vector3(26f, 2f, 26f);
            b.GetComponent<Renderer>().sharedMaterial = silverMat;

            // Fins
            for (int i = 0; i < 7; i++)
            {
                GameObject fin = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fin.name = $"Fin_{i}";
                fin.transform.SetParent(group.transform);
                fin.transform.localPosition = new Vector3(-11f + (i * 3.6f), 5f, 0f);
                fin.transform.localScale = new Vector3(1.2f, 8f, 25f);
                fin.GetComponent<Renderer>().sharedMaterial = silverMat;
            }
        }

        private static void IntegrateSouthbridge(Transform parent, Vector3 pos, Material silverMat, GameObject capPrefab)
        {
            GameObject south = GameObject.Find("Southbridge_ProBuilder");
            if (south != null)
            {
                south.transform.SetParent(parent);
                south.transform.position = pos;

                // Colorize the fins with aluminum material
                var rends = south.GetComponentsInChildren<Renderer>();
                foreach (var r in rends) r.sharedMaterial = silverMat;

                // 2 Yellow Capacitors next to Southbridge (as in reference diagram!)
                if (capPrefab != null)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        GameObject cap = (GameObject)PrefabUtility.InstantiatePrefab(capPrefab);
                        cap.name = $"Southbridge_Cap_{i}";
                        cap.transform.SetParent(parent);
                        cap.transform.position = pos + new Vector3(-18f + (i * 6f) - 1.02f, 2.65f, -18f);
                    }
                }
            }
        }

        private static void BuildRamSlots(Transform parent, Vector3 pos, Material yellowMat, Material blackMat, Material goldMat, Material whitePlasticMat)
        {
            GameObject ramGroup = new GameObject("RAM_Slots_Area");
            ramGroup.transform.SetParent(parent);
            ramGroup.transform.position = pos;

            // 1. Move user's RAM slot into position
            GameObject ram1 = GameObject.Find("RAM_Slot_ProBuilder");
            if (ram1 != null)
            {
                ram1.name = "RAM_Slot_ChannelA";
                ram1.transform.SetParent(ramGroup.transform);
                ram1.transform.localPosition = new Vector3(-6f, 0f, 0f);
                ram1.transform.localRotation = Quaternion.identity;

                var rends = ram1.GetComponentsInChildren<Renderer>();
                foreach (var r in rends) r.sharedMaterial = yellowMat;
            }

            // 2. Duplicate user's RAM slot for second channel
            if (ram1 != null)
            {
                GameObject ram2 = Object.Instantiate(ram1, ramGroup.transform);
                ram2.name = "RAM_Slot_ChannelB";
                ram2.transform.localPosition = new Vector3(6f, 0f, 0f);
                ram2.transform.localRotation = Quaternion.identity;

                var rends2 = ram2.GetComponentsInChildren<Renderer>();
                foreach (var r in rends2) r.sharedMaterial = blackMat;
            }

            // 3. 24-Pin ATX Main Power Connector next to RAM
            GameObject atx = GameObject.CreatePrimitive(PrimitiveType.Cube);
            atx.name = "ATX_24Pin_Power_Connector";
            atx.transform.SetParent(ramGroup.transform);
            atx.transform.localPosition = new Vector3(18f, 3.5f, 0f);
            atx.transform.localScale = new Vector3(8f, 7f, 45f);
            atx.GetComponent<Renderer>().sharedMaterial = whitePlasticMat;

            // Inside sockets
            GameObject sockets = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sockets.name = "Pins";
            sockets.transform.SetParent(atx.transform);
            sockets.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            sockets.transform.localScale = new Vector3(0.8f, 0.2f, 0.92f);
            sockets.GetComponent<Renderer>().sharedMaterial = goldMat;
        }

        private static void BuildExpansionSlots(Transform parent, Vector3 pos, Material pcieMat, Material pciMat, Material goldMat, GameObject capPrefab)
        {
            GameObject slotsGroup = new GameObject("Expansion_Slots_Area");
            slotsGroup.transform.SetParent(parent);
            slotsGroup.transform.position = pos;

            // PCIe x16 Slot (Black, long)
            CreateSlotMesh(slotsGroup.transform, new Vector3(0f, 2f, 0f), new Vector3(5f, 4f, 75f), pcieMat, goldMat, "PCIe_x16_Slot");

            // PCIe x1 Slot (Short)
            CreateSlotMesh(slotsGroup.transform, new Vector3(-12f, 2f, 22f), new Vector3(5f, 4f, 25f), pcieMat, goldMat, "PCIe_x1_Slot");

            // PCI Slot 1 (White, legacy)
            CreateSlotMesh(slotsGroup.transform, new Vector3(-24f, 2f, -5f), new Vector3(5f, 4f, 65f), pciMat, goldMat, "PCI_Slot_1");

            // PCI Slot 2 (White, legacy)
            CreateSlotMesh(slotsGroup.transform, new Vector3(-36f, 2f, -10f), new Vector3(5f, 4f, 65f), pciMat, goldMat, "PCI_Slot_2");

            // Capacitors between slots
            if (capPrefab != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    GameObject cap = (GameObject)PrefabUtility.InstantiatePrefab(capPrefab);
                    cap.name = $"PCI_Capacitor_{i}";
                    cap.transform.SetParent(slotsGroup.transform);
                    cap.transform.localPosition = new Vector3(-6f - (i * 12f) - 1.02f, 2.65f, 10f - (i * 15f));
                }
            }
        }

        private static void CreateSlotMesh(Transform parent, Vector3 localPos, Vector3 size, Material bodyMat, Material pinMat, string name)
        {
            GameObject slot = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slot.name = name;
            slot.transform.SetParent(parent);
            slot.transform.localPosition = localPos;
            slot.transform.localScale = size;
            slot.GetComponent<Renderer>().sharedMaterial = bodyMat;

            // Center slot groove / contacts
            GameObject groove = GameObject.CreatePrimitive(PrimitiveType.Cube);
            groove.name = "Groove";
            groove.transform.SetParent(slot.transform);
            groove.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            groove.transform.localScale = new Vector3(0.4f, 0.2f, 0.94f);
            groove.GetComponent<Renderer>().sharedMaterial = pinMat;
        }

        private static void BuildStorageSection(Transform parent, Vector3 pos, Material sataMat, Material ideMat, Material batteryMat, Material holderMat)
        {
            GameObject group = new GameObject("Storage_And_Power_Section");
            group.transform.SetParent(parent);
            group.transform.position = pos;

            // CMOS Battery (Silver disk in black socket)
            GameObject socket = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            socket.name = "CMOS_Battery_Socket";
            socket.transform.SetParent(group.transform);
            socket.transform.localPosition = new Vector3(-15f, 0.4f, 0f);
            socket.transform.localScale = new Vector3(12f, 0.6f, 12f);
            socket.GetComponent<Renderer>().sharedMaterial = holderMat;

            GameObject battery = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            battery.name = "CR2032_Coin_Battery";
            battery.transform.SetParent(socket.transform);
            battery.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            battery.transform.localScale = new Vector3(0.92f, 0.8f, 0.92f);
            battery.GetComponent<Renderer>().sharedMaterial = batteryMat;

            // 4x SATA Ports (2x2 grid of red L-blocks)
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    GameObject sata = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    sata.name = $"SATA_Port_{r * 2 + c + 1}";
                    sata.transform.SetParent(group.transform);
                    sata.transform.localPosition = new Vector3(5f + (c * 6f), 2.5f, -8f + (r * 10f));
                    sata.transform.localScale = new Vector3(4.5f, 5f, 6.5f);
                    sata.GetComponent<Renderer>().sharedMaterial = sataMat;
                }
            }

            // Primary IDE Connector header
            GameObject ide = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ide.name = "Primary_ATA_IDE_Connector";
            ide.transform.SetParent(group.transform);
            ide.transform.localPosition = new Vector3(-25f, 2.5f, -12f);
            ide.transform.localScale = new Vector3(5f, 5f, 40f);
            ide.GetComponent<Renderer>().sharedMaterial = ideMat;
        }

        private static void BuildBackIoPanel(Transform parent, Vector3 pos, Material metalMat, Material darkMat, Material blackMat)
        {
            GameObject group = new GameObject("Back_IO_Panel");
            group.transform.SetParent(parent);
            group.transform.position = pos;

            // USB / LAN Tower
            GameObject lanTower = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lanTower.name = "USB_Ethernet_Tower";
            lanTower.transform.SetParent(group.transform);
            lanTower.transform.localPosition = new Vector3(0f, 8f, 0f);
            lanTower.transform.localScale = new Vector3(14f, 16f, 12f);
            lanTower.GetComponent<Renderer>().sharedMaterial = metalMat;

            // Audio Jack Block
            GameObject audioBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            audioBlock.name = "Audio_Jacks_Block";
            audioBlock.transform.SetParent(group.transform);
            audioBlock.transform.localPosition = new Vector3(-18f, 6f, 0f);
            audioBlock.transform.localScale = new Vector3(12f, 12f, 10f);
            audioBlock.GetComponent<Renderer>().sharedMaterial = darkMat;

            // PS/2 / Display Block
            GameObject dispBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dispBlock.name = "Display_PS2_Block";
            dispBlock.transform.SetParent(group.transform);
            dispBlock.transform.localPosition = new Vector3(18f, 7f, 0f);
            dispBlock.transform.localScale = new Vector3(14f, 14f, 10f);
            dispBlock.GetComponent<Renderer>().sharedMaterial = metalMat;
        }

        private static void BuildIntegratedCircuits(Transform parent, Material icMat, Material pinMat)
        {
            GameObject group = new GameObject("Integrated_Circuits_ICs");
            group.transform.SetParent(parent);

            // Audio Codec IC
            CreateIcChip(group.transform, new Vector3(-70f, 0.4f, -15f), new Vector3(10f, 0.8f, 10f), icMat, pinMat, "Realtek_Audio_IC");

            // Super I/O Controller
            CreateIcChip(group.transform, new Vector3(-65f, 0.4f, -40f), new Vector3(14f, 0.8f, 14f), icMat, pinMat, "Super_IO_Chip");

            // BIOS ROM Chip
            CreateIcChip(group.transform, new Vector3(-35f, 0.5f, -48f), new Vector3(8f, 1f, 12f), icMat, pinMat, "BIOS_ROM_Chip");
        }

        private static void CreateIcChip(Transform parent, Vector3 localPos, Vector3 size, Material bodyMat, Material pinMat, string name)
        {
            GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chip.name = name;
            chip.transform.SetParent(parent);
            chip.transform.localPosition = localPos;
            chip.transform.localScale = size;
            chip.GetComponent<Renderer>().sharedMaterial = bodyMat;

            // Silver border for solder pins
            GameObject pins = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pins.name = "Pins";
            pins.transform.SetParent(chip.transform);
            pins.transform.localPosition = new Vector3(0f, -0.2f, 0f);
            pins.transform.localScale = new Vector3(1.15f, 0.4f, 1.15f);
            pins.GetComponent<Renderer>().sharedMaterial = pinMat;
        }

        private static void CreateFrameBox(Transform parent, Vector3 localPos, Vector3 size, Material mat)
        {
            GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.transform.SetParent(parent);
            b.transform.localPosition = localPos;
            b.transform.localScale = size;
            b.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
