using UnityEditor;
using UnityEngine;

namespace MicroRepair.Editor
{
    public static class ComputerCaseBuilder
    {
        private static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        private static Material CreateMat(string name, Color color, float metallic = 0.1f, float smoothness = 0.4f, Color? emission = null)
        {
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
            return mat;
        }

        [MenuItem("Tools/MicroRepair/🔄 Полная пересборка корпуса и префабов", false, 2)]
        public static void RebuildCaseAndPrefabs()
        {
            BuildComputerCase();
            PrefabSystemBuilder.BuildAllPrefabsAndLinkScene();
        }

        [MenuItem("Tools/MicroRepair/🖥 Построить корпус компьютера", false, 3)]
        public static void BuildComputerCase()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build Computer Case");
            int group = Undo.GetCurrentGroup();

            // Materials
            Material caseBlackMat = CreateMat("Mat_Case_Black_Metal", new Color(0.12f, 0.12f, 0.14f), 0.35f, 0.4f);
            Material caseSeccMat = CreateMat("Mat_Case_SECC_Steel", new Color(0.72f, 0.74f, 0.76f), 0.85f, 0.65f);
            Material caseDarkSteelMat = CreateMat("Mat_Case_Dark_Steel", new Color(0.22f, 0.23f, 0.25f), 0.75f, 0.5f);
            Material hddSilverMat = CreateMat("Mat_HDD_Silver_Cover", new Color(0.92f, 0.93f, 0.95f), 0.95f, 0.85f);
            Material hddCastDarkMat = CreateMat("Mat_HDD_Cast_Dark", new Color(0.24f, 0.25f, 0.27f), 0.45f, 0.35f);
            Material hddLabelWhiteMat = CreateMat("Mat_HDD_Label_White", new Color(0.95f, 0.96f, 0.97f), 0.05f, 0.6f);
            Material hddLabelBlueMat = CreateMat("Mat_HDD_Label_Blue", new Color(0.10f, 0.45f, 0.85f), 0.1f, 0.5f);
            Material hddPcbGreenMat = CreateMat("Mat_HDD_PCB_Green", new Color(0.12f, 0.44f, 0.22f), 0.05f, 0.35f);
            Material psuGoldMat = CreateMat("Mat_PSU_Gold_Badge", new Color(0.95f, 0.78f, 0.22f), 0.9f, 0.8f);
            Material psuLabelMat = CreateMat("Mat_PSU_Spec_Label", new Color(0.14f, 0.14f, 0.15f), 0.05f, 0.5f);
            Material redRockerMat = CreateMat("Mat_Rocker_Red", new Color(0.85f, 0.15f, 0.12f), 0.1f, 0.55f);
            Material cableBraidedMat = CreateMat("Mat_Cable_Braided_Black", new Color(0.08f, 0.08f, 0.09f), 0.1f, 0.25f);
            Material cableRedMat = CreateMat("Mat_SATA_Red_Cable", new Color(0.85f, 0.18f, 0.14f), 0.05f, 0.4f);
            Material brassMat = CreateMat("Mat_Brass_Standoff", new Color(0.88f, 0.72f, 0.26f), 0.88f, 0.7f);
            Material rubberGrommetMat = CreateMat("Mat_Rubber_Grommet", new Color(0.06f, 0.06f, 0.07f), 0.0f, 0.15f);
            Material fanBladeMat = CreateMat("Mat_Fan_Blades_Black", new Color(0.10f, 0.10f, 0.11f), 0.2f, 0.5f);
            Material chromeWireMat = CreateMat("Mat_Chrome_Wire_Grill", new Color(0.90f, 0.92f, 0.95f), 0.98f, 0.9f);
            Material ledWhiteMat = CreateMat("Mat_Case_LED_White", Color.white, 0.1f, 0.9f, Color.white * 1.5f);

            // Clean up any duplicate or loose debris objects from the scene root
            CleanOrphanSceneObjects();

            // Find or create Root GameObject for Computer Case
            GameObject caseRoot = GameObject.Find("Computer_Case");
            if (caseRoot != null)
            {
                Undo.DestroyObjectImmediate(caseRoot);
            }
            caseRoot = new GameObject("Computer_Case");
            caseRoot.transform.position = Vector3.zero;
            caseRoot.transform.rotation = Quaternion.identity;
            caseRoot.transform.localScale = Vector3.one;
            Undo.RegisterCreatedObjectUndo(caseRoot, "Create Computer Case Root");

            // 1. Chassis Base Floor & Motherboard Tray Standoffs
            BuildChassisFloorAndStandoffs(caseRoot.transform, caseBlackMat, caseSeccMat, brassMat, rubberGrommetMat);

            // 2. Interior Walls & Structural Framing (Rear Wall, PCI Brackets, Exhaust Fan, Front Frame, Top Rails)
            BuildInteriorChassisWalls(caseRoot.transform, caseBlackMat, caseSeccMat, caseDarkSteelMat, fanBladeMat, chromeWireMat, ledWhiteMat);

            // 3. Drive Bay Rack (Open Skeletal Cage with Shelves for Disks)
            BuildDriveBayRack(caseRoot.transform, caseBlackMat, caseSeccMat);

            // 4. 3.5" Hard Drive (Installed in drive shelf facing the motherboard)
            BuildHardDrive(caseRoot.transform, hddCastDarkMat, hddSilverMat, hddLabelWhiteMat, hddLabelBlueMat, hddPcbGreenMat, caseBlackMat, psuGoldMat);

            // 5. Power Supply Unit (PSU) with Fan, Label, AC socket, Power Switch
            BuildPowerSupplyUnit(caseRoot.transform, caseBlackMat, caseDarkSteelMat, psuGoldMat, psuLabelMat, redRockerMat, fanBladeMat, chromeWireMat);

            // 6. Cables (SATA cable from motherboard to HDD, 24-Pin ATX & CPU power cables from PSU)
            BuildCables(caseRoot.transform, cableRedMat, cableBraidedMat, caseBlackMat, psuGoldMat);

            Undo.CollapseUndoOperations(group);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        }

        private static void BuildChassisFloorAndStandoffs(Transform parent, Material blackMat, Material seccMat, Material brassMat, Material rubberMat)
        {
            GameObject group = new GameObject("Chassis_Floor_And_Tray");
            group.transform.SetParent(parent, false);

            // Main chassis bottom floor (covers entire footprint)
            // X: -88 to 152 (width 240), Z: -160 to 112 (depth 272)
            // Center X = 32, Center Z = -24, Y = -1.0
            CreateBox(group.transform, "Chassis_Bottom_Floor", new Vector3(32f, -1.0f, -24f), new Vector3(240f, 1.0f, 272f), blackMat);

            // Motherboard Tray sheet (under the motherboard PCB)
            CreateBox(group.transform, "Motherboard_Tray_Plate", new Vector3(0f, -0.75f, 0f), new Vector3(164f, 0.5f, 204f), seccMat);

            // 9 Motherboard Standoffs (Brass hexagonal standoffs raising PCB from tray)
            Vector2[] standoffCoords = new Vector2[]
            {
                new Vector2(-70f, 90f), new Vector2(-10f, 90f), new Vector2(70f, 90f),
                new Vector2(-70f, 10f), new Vector2(-10f, 10f), new Vector2(70f, 10f),
                new Vector2(-70f, -90f), new Vector2(-10f, -90f), new Vector2(70f, -90f)
            };

            for (int i = 0; i < standoffCoords.Length; i++)
            {
                var sPos = standoffCoords[i];
                var standoff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                standoff.name = $"Standoff_Brass_{i}";
                standoff.transform.SetParent(group.transform, false);
                standoff.transform.localPosition = new Vector3(sPos.x, -0.25f, sPos.y);
                standoff.transform.localScale = new Vector3(2.5f, 0.25f, 2.5f);
                standoff.GetComponent<Renderer>().sharedMaterial = brassMat;
            }

            // Rubber Cable Routing Grommets along the right edge of motherboard
            for (int g = 0; g < 3; g++)
            {
                var grommet = GameObject.CreatePrimitive(PrimitiveType.Cube);
                grommet.name = $"Cable_Grommet_{g}";
                grommet.transform.SetParent(group.transform, false);
                grommet.transform.localPosition = new Vector3(88f, -0.45f, 60f - g * 60f);
                grommet.transform.localScale = new Vector3(6f, 0.2f, 24f);
                grommet.GetComponent<Renderer>().sharedMaterial = rubberMat;

                var slit = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slit.name = "Slit";
                slit.transform.SetParent(grommet.transform, false);
                slit.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                slit.transform.localScale = new Vector3(0.2f, 0.2f, 0.85f);
                slit.GetComponent<Renderer>().sharedMaterial = blackMat;
            }

            // Case feet
            Vector3[] feetPositions = new Vector3[]
            {
                new Vector3(-80f, -2.0f, 100f),
                new Vector3(140f, -2.0f, 100f),
                new Vector3(-80f, -2.0f, -150f),
                new Vector3(140f, -2.0f, -150f)
            };
            foreach (var fp in feetPositions)
            {
                var foot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                foot.name = "Case_Foot";
                foot.transform.SetParent(group.transform, false);
                foot.transform.localPosition = fp;
                foot.transform.localScale = new Vector3(12f, 1.0f, 12f);
                foot.GetComponent<Renderer>().sharedMaterial = rubberMat;
            }
        }

        private static void BuildSpiderwebFanGrill(Transform parent, string hubName, string prefix, Vector3 center, Material blackMat, Material darkSteelMat, bool addCornerScrews = false)
        {
            // 1. Central stamped hub disc matching the fan's motor hub size (diameter 9.5) in deep black metal
            var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = hubName;
            hub.transform.SetParent(parent, false);
            hub.transform.localPosition = center;
            hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            hub.transform.localScale = new Vector3(9.5f, 0.45f, 9.5f);
            hub.GetComponent<Renderer>().sharedMaterial = blackMat;

            // Inner stamped ring detail on the central black hub
            var hubInner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hubInner.name = $"{hubName}_Center";
            hubInner.transform.SetParent(hub.transform, false);
            hubInner.transform.localPosition = Vector3.zero;
            hubInner.transform.localScale = new Vector3(0.65f, 1.05f, 0.65f);
            hubInner.GetComponent<Renderer>().sharedMaterial = darkSteelMat;

            // 2. Structural radial ribs connecting the central black hub to the surrounding chassis wall (zero gaps)
            // 4x Diagonal ribs extending from inside the hub (R = 3.5) into the outer chassis corners (R = 23.5)
            float[] diagAngles = new float[] { 45f, 135f, 225f, 315f };
            for (int d = 0; d < diagAngles.Length; d++)
            {
                float ang = diagAngles[d];
                float rad = ang * Mathf.Deg2Rad;
                Vector3 ribPos = center + new Vector3(0f, 13.5f * Mathf.Sin(rad), 13.5f * Mathf.Cos(rad));
                var rib = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rib.name = $"{prefix}_Rib_Diag_{d}";
                rib.transform.SetParent(parent, false);
                rib.transform.localPosition = ribPos;
                rib.transform.localRotation = Quaternion.Euler(-ang, 0f, 0f);
                rib.transform.localScale = new Vector3(0.45f, 1.4f, 20.0f);
                rib.GetComponent<Renderer>().sharedMaterial = blackMat;
            }

            // 4x Cardinal ribs extending from inside the hub (R = 3.5) into the chassis wall edges (R = 18.0)
            float[] cardAngles = new float[] { 0f, 90f, 180f, 270f };
            for (int c = 0; c < cardAngles.Length; c++)
            {
                float ang = cardAngles[c];
                float rad = ang * Mathf.Deg2Rad;
                Vector3 ribPos = center + new Vector3(0f, 10.75f * Mathf.Sin(rad), 10.75f * Mathf.Cos(rad));
                var rib = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rib.name = $"{prefix}_Rib_Card_{c}";
                rib.transform.SetParent(parent, false);
                rib.transform.localPosition = ribPos;
                rib.transform.localRotation = Quaternion.Euler(-ang, 0f, 0f);
                rib.transform.localScale = new Vector3(0.45f, 1.4f, 14.5f);
                rib.GetComponent<Renderer>().sharedMaterial = blackMat;
            }

            // 3. Continuous stamped reinforcement rings bridging all 8 ribs with ZERO gaps
            // Inner 8-sided ring (connecting ribs at R = 10.5, chord midpoint at R = 9.70, length 9.8 overlapping ribs)
            for (int s = 0; s < 8; s++)
            {
                float midAng = 22.5f + s * 45f;
                float midRad = midAng * Mathf.Deg2Rad;
                Vector3 strutPos = center + new Vector3(0f, 9.70f * Mathf.Sin(midRad), 9.70f * Mathf.Cos(midRad));
                var strut = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strut.name = $"{prefix}_Ring_Inner_{s}";
                strut.transform.SetParent(parent, false);
                strut.transform.localPosition = strutPos;
                strut.transform.localRotation = Quaternion.Euler(-midAng + 90f, 0f, 0f);
                strut.transform.localScale = new Vector3(0.45f, 1.2f, 9.8f);
                strut.GetComponent<Renderer>().sharedMaterial = blackMat;
            }

            // Outer 8-sided ring (connecting ribs at R = 14.5, chord midpoint at R = 13.40, length 12.8 overlapping ribs)
            for (int s = 0; s < 8; s++)
            {
                float midAng = 22.5f + s * 45f;
                float midRad = midAng * Mathf.Deg2Rad;
                Vector3 strutPos = center + new Vector3(0f, 13.40f * Mathf.Sin(midRad), 13.40f * Mathf.Cos(midRad));
                var strut = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strut.name = $"{prefix}_Ring_Outer_{s}";
                strut.transform.SetParent(parent, false);
                strut.transform.localPosition = strutPos;
                strut.transform.localRotation = Quaternion.Euler(-midAng + 90f, 0f, 0f);
                strut.transform.localScale = new Vector3(0.45f, 1.2f, 12.8f);
                strut.GetComponent<Renderer>().sharedMaterial = blackMat;
            }

            if (addCornerScrews)
            {
                float[] dy = new float[] { -12.5f, 12.5f };
                float[] dz = new float[] { -12.5f, 12.5f };
                int scIdx = 0;
                for (int y = 0; y < 2; y++)
                {
                    for (int z = 0; z < 2; z++)
                    {
                        var sc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        sc.name = $"{prefix}_Mount_Screw_{scIdx++}";
                        sc.transform.SetParent(parent, false);
                        sc.transform.localPosition = center + new Vector3(-0.05f, dy[y], dz[z]);
                        sc.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        sc.transform.localScale = new Vector3(2.0f, 0.45f, 2.0f);
                        sc.GetComponent<Renderer>().sharedMaterial = darkSteelMat;
                    }
                }
            }
        }

        private static void BuildInteriorChassisWalls(Transform parent, Material blackMat, Material seccMat, Material darkSteelMat, Material fanMat, Material wireMat, Material ledMat)
        {
            GameObject group = new GameObject("Interior_Chassis_Walls");
            group.transform.SetParent(parent, false);


            // 1. REAR WALL (X = -86): Stamped steel wall with I/O shield opening & PCI brackets
            // Upper rear wall above Y = 52
            CreateBox(group.transform, "Rear_Wall_Top", new Vector3(-86f, 63f, -24f), new Vector3(2f, 22f, 270f), blackMat);

            // North solid wall section (North of Back I/O & fan: Z from 89.5 to 111)
            CreateBox(group.transform, "Rear_Wall_North_Solid", new Vector3(-86f, 26f, 100.25f), new Vector3(2f, 52f, 21.5f), blackMat);

            // South PSU enclosure wall sections (South of PCI brackets: Z < -89.5)
            CreateBox(group.transform, "Rear_Wall_South_Pillar", new Vector3(-86f, 26f, -156.5f), new Vector3(2f, 52f, 5f), blackMat);
            CreateBox(group.transform, "Rear_Wall_PSU_PCI_Divider", new Vector3(-86f, 26f, -95.75f), new Vector3(2f, 52f, 12.5f), blackMat);
            CreateBox(group.transform, "Rear_Wall_Above_PSU", new Vector3(-86f, 42f, -128f), new Vector3(2f, 20f, 52f), blackMat);

            // Solid rear wall section above PCI expansion slot brackets (Y = 21.5 to 52, Z = -89.5 to 3.5)
            CreateBox(group.transform, "Rear_Wall_Above_PCI", new Vector3(-86f, 36.75f, -43f), new Vector3(2f, 30.5f, 93f), blackMat);

            // Vertical divider pillar between Expansion Slot opening (Z = 3.5) and I/O Shield opening (Z = 10.5)
            CreateBox(group.transform, "Rear_Wall_IO_PCI_Divider", new Vector3(-86f, 26f, 7f), new Vector3(2f, 52f, 7f), blackMat);

            // Horizontal stamped divider band between I/O shield cutout and Exhaust Fan (Y = 14.5 to 19.5, Z = 10.5 to 89.5)
            // Note: Directly below this (Y = 0 to 14.5, Z = 10.5 to 89.5) is the opening sized exactly for IO_Shield_Backplate!
            CreateBox(group.transform, "Rear_Wall_Above_IO", new Vector3(-86f, 17f, 50f), new Vector3(2f, 5f, 79f), blackMat);

            // Left & Right flanking walls around the 120mm Exhaust Fan (Y = 19.5 to 52)
            CreateBox(group.transform, "Rear_Wall_Fan_Flank_South", new Vector3(-86f, 35.75f, 22.25f), new Vector3(2f, 32.5f, 23.5f), blackMat);
            CreateBox(group.transform, "Rear_Wall_Fan_Flank_North", new Vector3(-86f, 35.75f, 77.75f), new Vector3(2f, 32.5f, 23.5f), blackMat);

            // Stamped Exhaust Fan Grill on the rear wall (X = -86.6)
            BuildSpiderwebFanGrill(group.transform, "Rear_Wall_Fan_Grill_Hub", "Rear_Grill", new Vector3(-86.6f, 35.5f, 50f), blackMat, darkSteelMat);

            // 6x Expansion Slot Metal Brackets (Silver perforated covers with thumbscrews)
            // Exactly aligned with motherboard slots:
            // Slot 0 (PCIe x16 GPU): Z = -4f
            // Slot 1 (PCIe x1):      Z = -18f
            // Slot 2 (PCI White 1):  Z = -34f
            // Slot 3 (PCI White 2):  Z = -50f
            // Slot 4 (PCI White 3):  Z = -66f
            // Slot 5 (Bottom bay):   Z = -82f
            float[] slotZPositions = new float[] { -4f, -18f, -34f, -50f, -66f, -82f };

            for (int p = 0; p < slotZPositions.Length; p++)
            {
                float z = slotZPositions[p];
                // Bracket width is 13.5f along Z (matching the slot width/pitch with a 2.5 unit frame divider)
                var bracket = CreateBox(group.transform, $"PCI_Bracket_Cover_{p}", new Vector3(-84.5f, 10.5f, z), new Vector3(1.2f, 21f, 13.5f), seccMat);

                for (int v = 0; v < 3; v++)
                {
                    CreateBox(bracket.transform, $"Vent_{v}", new Vector3(0.6f, -0.3f + v * 0.28f, 0f), new Vector3(0.2f, 0.16f, 0.75f), darkSteelMat);
                }

                var screw = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                screw.name = $"ThumbScrew_{p}";
                screw.transform.SetParent(group.transform, false);
                screw.transform.localPosition = new Vector3(-83.8f, 21.5f, z);
                screw.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                screw.transform.localScale = new Vector3(2.5f, 0.8f, 2.5f);
                screw.GetComponent<Renderer>().sharedMaterial = darkSteelMat;
            }

            // Enlarged Rear 120mm Exhaust Fan (mounted above I/O shield opening at X = -84, Z = 50, Y = 35.5)
            Build120mmFan(group.transform, "Rear_120mm_Exhaust_Fan", new Vector3(-84.0f, 35.5f, 50f), Quaternion.Euler(0f, 90f, 0f), blackMat, fanMat, wireMat);

            // 2. FRONT CHASSIS FRAME & WALL PANELS (X = 150)
            CreateBox(group.transform, "Front_Frame_Top", new Vector3(150f, 68f, -24f), new Vector3(2f, 16f, 272f), blackMat);
            CreateBox(group.transform, "Front_Frame_Bottom", new Vector3(150f, 5f, -24f), new Vector3(2f, 12f, 272f), blackMat);
            CreateBox(group.transform, "Front_Frame_NorthPillar", new Vector3(150f, 36f, 110f), new Vector3(2f, 52f, 6f), blackMat);
            CreateBox(group.transform, "Front_Frame_SouthPillar", new Vector3(150f, 36f, -158f), new Vector3(2f, 52f, 6f), blackMat);

            // Front North Solid Fascia Plate (covers the upper front / 5.25" bays: Z from -4 to 107)
            var frontNorthPlate = CreateBox(group.transform, "Front_Panel_North_Plate", new Vector3(150f, 35.5f, 51.5f), new Vector3(2f, 49f, 111f), blackMat);

            // Front Panel I/O: Power Button, Reset, USB 3.0, Audio Jacks & Status LEDs
            var pwrBtn = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pwrBtn.name = "Front_Power_Button";
            pwrBtn.transform.SetParent(frontNorthPlate.transform, false);
            pwrBtn.transform.localPosition = new Vector3(0.55f, 0.35f, 0.35f);
            pwrBtn.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pwrBtn.transform.localScale = new Vector3(0.08f, 0.25f, 0.08f);
            pwrBtn.GetComponent<Renderer>().sharedMaterial = seccMat;

            var rstBtn = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rstBtn.name = "Front_Reset_Button";
            rstBtn.transform.SetParent(frontNorthPlate.transform, false);
            rstBtn.transform.localPosition = new Vector3(0.55f, 0.22f, 0.35f);
            rstBtn.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            rstBtn.transform.localScale = new Vector3(0.045f, 0.2f, 0.045f);
            rstBtn.GetComponent<Renderer>().sharedMaterial = darkSteelMat;

            // Dual USB 3.0 Type-A Ports
            CreateBox(frontNorthPlate.transform, "Front_USB_Port_0", new Vector3(0.55f, 0.08f, 0.35f), new Vector3(0.15f, 0.08f, 0.08f), darkSteelMat);
            CreateBox(frontNorthPlate.transform, "Front_USB_Port_1", new Vector3(0.55f, -0.05f, 0.35f), new Vector3(0.15f, 0.08f, 0.08f), darkSteelMat);

            // 3.5mm Headphone & Mic Jacks
            var audioJack = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            audioJack.name = "Front_Audio_Jack";
            audioJack.transform.SetParent(frontNorthPlate.transform, false);
            audioJack.transform.localPosition = new Vector3(0.55f, -0.18f, 0.35f);
            audioJack.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            audioJack.transform.localScale = new Vector3(0.035f, 0.2f, 0.035f);
            audioJack.GetComponent<Renderer>().sharedMaterial = seccMat;

            // Front South Solid Fascia Plate (covers the front lower cage: Z from -155 to -36)
            var frontSouthPlate = CreateBox(group.transform, "Front_Panel_South_Plate", new Vector3(150f, 35.5f, -95.5f), new Vector3(2f, 49f, 119f), blackMat);

            // Stamped decorative horizontal ventilation grooves on the lower fascia
            for (int gv = 0; gv < 4; gv++)
            {
                CreateBox(frontSouthPlate.transform, $"Front_Louver_{gv}", new Vector3(0.55f, -0.3f + gv * 0.2f, 0f), new Vector3(0.2f, 0.04f, 0.75f), darkSteelMat);
            }

            // Wall sections above and below the Front 120mm Intake Fan (Z from -36 to -4, center Z = -20)
            CreateBox(group.transform, "Front_Panel_Fan_Top", new Vector3(150f, 55f, -20f), new Vector3(2f, 10f, 32f), blackMat);
            CreateBox(group.transform, "Front_Panel_Fan_Bottom", new Vector3(150f, 14.5f, -20f), new Vector3(2f, 7f, 32f), blackMat);

            // Stamped Front Intake Fan Grill on the outer front wall (X = 150.15)
            BuildSpiderwebFanGrill(group.transform, "Front_Wall_Fan_Grill_Hub", "Front_Grill", new Vector3(150.15f, 34f, -20f), blackMat, darkSteelMat);

            // Front Intake Fan Mounting Rails
            CreateBox(group.transform, "Front_Fan_Rail_Left", new Vector3(148f, 38f, -4f), new Vector3(1.5f, 40f, 2f), seccMat);
            CreateBox(group.transform, "Front_Fan_Rail_Right", new Vector3(148f, 38f, -36f), new Vector3(1.5f, 40f, 2f), seccMat);

            // Front 120mm Intake Fan
            Build120mmFan(group.transform, "Front_120mm_Intake_Fan", new Vector3(146f, 34f, -20f), Quaternion.Euler(0f, -90f, 0f), blackMat, fanMat, wireMat);

            // Matching Fan Grill on the inside/reverse side of Front_120mm_Intake_Fan (X = 143.85, facing case interior)
            BuildSpiderwebFanGrill(group.transform, "Front_Inner_Fan_Grill_Hub", "Front_Inner_Grill", new Vector3(143.85f, 34f, -20f), blackMat, darkSteelMat, true);

            // 3. TOP CHASSIS FRAME RAILS (Perimeter at Y = 74)
            CreateBox(group.transform, "Top_Rail_West", new Vector3(-86f, 74f, -24f), new Vector3(3f, 3f, 272f), blackMat);
            CreateBox(group.transform, "Top_Rail_East", new Vector3(150f, 74f, -24f), new Vector3(3f, 3f, 272f), blackMat);
            CreateBox(group.transform, "Top_Rail_North", new Vector3(32f, 74f, 111f), new Vector3(238f, 3f, 3f), blackMat);
            CreateBox(group.transform, "Top_Rail_South", new Vector3(32f, 74f, -159f), new Vector3(238f, 3f, 3f), blackMat);

            // Radiator mounting rails at top
            CreateBox(group.transform, "Top_Radiator_Rail_0", new Vector3(32f, 73.5f, 40f), new Vector3(160f, 1.5f, 3f), seccMat);
            CreateBox(group.transform, "Top_Radiator_Rail_1", new Vector3(32f, 73.5f, -20f), new Vector3(160f, 1.5f, 3f), seccMat);

            // Interior White LED Lighting Strip (under top rail)
            var ledStrip = CreateBox(group.transform, "Interior_Case_LED_Strip", new Vector3(32f, 72f, 108f), new Vector3(180f, 0.8f, 2f), ledMat);
            var lightObj = new GameObject("Case_Interior_PointLight");
            lightObj.transform.SetParent(ledStrip.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, -2f, -1f);
            var light = lightObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.95f, 0.98f, 1.0f);
            light.intensity = 1.2f;
            light.range = 220f;

            // 4. NORTH WALL (Z = 112): Solid backplate behind motherboard tray
            CreateBox(group.transform, "North_Panel_Plate", new Vector3(32f, 36f, 112f), new Vector3(240f, 74f, 2f), blackMat);

            // 5. SOUTH WALL (Z = -159): Solid outer chassis side panel
            var southWall = CreateBox(group.transform, "South_Panel_Plate", new Vector3(32f, 36f, -159f), new Vector3(240f, 74f, 2f), blackMat);

            // Stamped horizontal structural reinforcement ribs along the side panel
            CreateBox(southWall.transform, "Side_Panel_Bevel_Upper", new Vector3(0f, 0.35f, -0.55f), new Vector3(0.92f, 0.04f, 0.3f), darkSteelMat);
            CreateBox(southWall.transform, "Side_Panel_Bevel_Lower", new Vector3(0f, -0.35f, -0.55f), new Vector3(0.92f, 0.04f, 0.3f), darkSteelMat);

            // PSU side intake ventilation mesh cutout zone on the South panel (near PSU at X = -55f, Y = 16f)
            for (int pv = 0; pv < 6; pv++)
            {
                CreateBox(southWall.transform, $"PSU_Intake_Louver_{pv}", new Vector3(-0.35f, -0.32f + pv * 0.08f, -0.55f), new Vector3(0.22f, 0.035f, 0.4f), darkSteelMat);
            }

            // 2x Knurled Captive Thumbscrews at the rear edge of the side panel
            for (int sc = 0; sc < 2; sc++)
            {
                float sy = (sc == 0) ? 0.4f : -0.4f;
                var sideScrew = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                sideScrew.name = $"Side_Panel_ThumbScrew_{sc}";
                sideScrew.transform.SetParent(southWall.transform, false);
                sideScrew.transform.localPosition = new Vector3(-0.485f, sy, -0.6f);
                sideScrew.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                sideScrew.transform.localScale = new Vector3(0.015f, 0.6f, 0.015f);
                sideScrew.GetComponent<Renderer>().sharedMaterial = darkSteelMat;
            }

            // 4 Corner Structural Columns (L-profile steel pillars)
            Vector2[] cornerCoords = new Vector2[]
            {
                new Vector2(-86f, 111f),
                new Vector2(150f, 111f),
                new Vector2(-86f, -159f),
                new Vector2(150f, -159f)
            };
            foreach (var cc in cornerCoords)
            {
                CreateBox(group.transform, "Chassis_Corner_Pillar", new Vector3(cc.x, 36f, cc.y), new Vector3(4f, 74f, 4f), darkSteelMat);
            }
        }

        private static void BuildDriveBayRack(Transform parent, Material blackMat, Material seccMat)
        {
            GameObject rack = new GameObject("Drive_Bay_Rack");
            rack.transform.SetParent(parent, false);

            // Positioned at the front of the case: X from 102 to 140, Z from -45 to 25, height Y up to 66
            // Open Skeletal Cage: 4 corner vertical posts with open front/back and stamped rail guides
            // 4 Vertical Frame Pillars
            CreateBox(rack.transform, "Rack_Pillar_NW", new Vector3(104f, 34f, 24f), new Vector3(3f, 68f, 3f), blackMat);
            CreateBox(rack.transform, "Rack_Pillar_NE", new Vector3(140f, 34f, 24f), new Vector3(3f, 68f, 3f), blackMat);
            CreateBox(rack.transform, "Rack_Pillar_SW", new Vector3(104f, 34f, -44f), new Vector3(3f, 68f, 3f), blackMat);
            CreateBox(rack.transform, "Rack_Pillar_SE", new Vector3(140f, 34f, -44f), new Vector3(3f, 68f, 3f), blackMat);

            // Top and Bottom cross plates
            CreateBox(rack.transform, "Rack_Top_Frame", new Vector3(122f, 68f, -10f), new Vector3(38f, 1.5f, 68f), blackMat);
            CreateBox(rack.transform, "Rack_Bottom_Frame", new Vector3(122f, 0.5f, -10f), new Vector3(38f, 1.2f, 68f), blackMat);

            // Outer side sheet plate with a 32x32 square cutout matching Front_120mm_Intake_Fan (center Y = 34, Z = -20)
            // 4 perimeter sections surrounding the 32x32 fan opening (Y: 18 to 50, Z: -36 to -4):
            // Top section (Y from 50 to 67)
            CreateBox(rack.transform, "Rack_Side_Plate_Top", new Vector3(140.5f, 58.5f, -10f), new Vector3(1.2f, 17f, 66f), blackMat);
            // Bottom section (Y from 1 to 18)
            CreateBox(rack.transform, "Rack_Side_Plate_Bottom", new Vector3(140.5f, 9.5f, -10f), new Vector3(1.2f, 17f, 66f), blackMat);
            // South flanking section (Z from -43 to -36)
            CreateBox(rack.transform, "Rack_Side_Plate_South", new Vector3(140.5f, 34f, -39.5f), new Vector3(1.2f, 32f, 7f), blackMat);
            // North flanking section (Z from -4 to 23)
            CreateBox(rack.transform, "Rack_Side_Plate_North", new Vector3(140.5f, 34f, 9.5f), new Vector3(1.2f, 32f, 27f), blackMat);

            // 4 Drive Shelves (Bays):
            // Shelf 0: Y = 8 (Bottom caddy)
            // Shelf 1: Y = 24 (Hard Drive installed here!)
            // Shelf 2: Y = 40 (Empty shelf with slide rails)
            // Shelf 3: Y = 56 (Empty shelf with slide rails)
            float[] shelfHeights = new float[] { 8f, 24f, 40f, 56f };

            for (int s = 0; s < shelfHeights.Length; s++)
            {
                float sy = shelfHeights[s];
                GameObject shelfGroup = new GameObject($"Drive_Shelf_Slot_{s}");
                shelfGroup.transform.SetParent(rack.transform, false);
                shelfGroup.transform.localPosition = new Vector3(122f, sy, -10f);

                // Left & Right stamped metal slide rails
                CreateBox(shelfGroup.transform, "Slide_Rail_West", new Vector3(-17f, 0f, 0f), new Vector3(1.8f, 1.5f, 64f), seccMat);
                CreateBox(shelfGroup.transform, "Slide_Rail_East", new Vector3(17f, 0f, 0f), new Vector3(1.8f, 1.5f, 64f), seccMat);

                // Tool-less caddy latch handle at front edge
                var latch = CreateBox(shelfGroup.transform, "Caddy_Latch_Handle", new Vector3(-18.5f, 0f, 32f), new Vector3(2.5f, 3.5f, 5f), (s == 1) ? blackMat : seccMat);

                // Bottom shelf support brackets
                CreateBox(shelfGroup.transform, "Shelf_Cross_Support_Front", new Vector3(0f, -0.5f, 28f), new Vector3(32f, 0.8f, 2.5f), seccMat);
                CreateBox(shelfGroup.transform, "Shelf_Cross_Support_Rear", new Vector3(0f, -0.5f, -28f), new Vector3(32f, 0.8f, 2.5f), seccMat);

                // For empty shelves, show an empty metal drive caddy tray
                if (s != 1)
                {
                    var tray = CreateBox(shelfGroup.transform, "Empty_Caddy_Tray", new Vector3(0f, 0.4f, 0f), new Vector3(32f, 0.6f, 52f), seccMat);
                    CreateBox(tray.transform, "Tray_Hole", new Vector3(0f, 0.6f, 0f), new Vector3(0.6f, 0.2f, 0.65f), blackMat);
                }
            }
        }

        private static void BuildHardDrive(Transform parent, Material castMat, Material silverMat, Material labelWhiteMat, Material labelBlueMat, Material pcbMat, Material blackMat, Material goldMat)
        {
            GameObject hdd = new GameObject("Hard_Drive_3_5");
            hdd.transform.SetParent(parent, false);

            // Sits in Shelf 1: Center X = 122, Y = 25, Z = -10
            // Standard 3.5" drive proportions: Width (X) = 32, Height (Y) = 8.5, Depth (Z) = 48
            Vector3 center = new Vector3(122f, 25f, -10f);
            hdd.transform.localPosition = center;

            // 1. Cast Aluminum Base Enclosure (Heavy dark metallic body)
            CreateBox(hdd.transform, "HDD_Cast_Enclosure", Vector3.zero, new Vector3(32f, 8f, 48f), castMat);

            // Side mounting screw holes (3 on each side)
            for (int side = -1; side <= 1; side += 2)
            {
                for (int h = 0; h < 3; h++)
                {
                    var screwHole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    screwHole.name = $"MountScrew_Hole_{h}";
                    screwHole.transform.SetParent(hdd.transform, false);
                    screwHole.transform.localPosition = new Vector3(side * 16.05f, 0f, -16f + h * 16f);
                    screwHole.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    screwHole.transform.localScale = new Vector3(1.2f, 0.2f, 1.2f);
                    screwHole.GetComponent<Renderer>().sharedMaterial = silverMat;
                }
            }

            // 2. Top Stainless Steel Cover Plate (Brushed silver metal)
            CreateBox(hdd.transform, "HDD_Top_Cover_Plate", new Vector3(0f, 4.2f, 0f), new Vector3(31.5f, 0.8f, 47.5f), silverMat);

            // Spindle motor circular hub recess (center-north of top plate)
            var spindle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spindle.name = "Spindle_Motor_Hub";
            spindle.transform.SetParent(hdd.transform, false);
            spindle.transform.localPosition = new Vector3(0f, 4.65f, 7f);
            spindle.transform.localScale = new Vector3(13f, 0.3f, 13f);
            spindle.GetComponent<Renderer>().sharedMaterial = silverMat;

            // Head actuator pivot circle
            var actuator = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            actuator.name = "Actuator_Pivot_Cap";
            actuator.transform.SetParent(hdd.transform, false);
            actuator.transform.localPosition = new Vector3(-8f, 4.65f, -14f);
            actuator.transform.localScale = new Vector3(6.5f, 0.35f, 6.5f);
            actuator.GetComponent<Renderer>().sharedMaterial = silverMat;

            // 6 Perimeter Torx cover screws
            Vector2[] screwCoords = new Vector2[]
            {
                new Vector2(-14f, 21f), new Vector2(14f, 21f),
                new Vector2(-14f, 0f), new Vector2(14f, 0f),
                new Vector2(-14f, -21f), new Vector2(14f, -21f)
            };
            foreach (var sc in screwCoords)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                s.name = "Cover_Torx_Screw";
                s.transform.SetParent(hdd.transform, false);
                s.transform.localPosition = new Vector3(sc.x, 4.7f, sc.y);
                s.transform.localScale = new Vector3(1.4f, 0.2f, 1.4f);
                s.GetComponent<Renderer>().sharedMaterial = castMat;
            }

            // 3. Realistic Specification Label Sticker
            // Main white sticker
            CreateBox(hdd.transform, "HDD_Spec_Label_White", new Vector3(0f, 4.68f, 3f), new Vector3(26f, 0.1f, 30f), labelWhiteMat);

            // Top blue branding banner ("BARRACUDA / 2TB")
            CreateBox(hdd.transform, "HDD_Label_Brand_Blue", new Vector3(0f, 4.75f, 14f), new Vector3(25.6f, 0.1f, 6.5f), labelBlueMat);

            // Black barcode stripes pattern
            CreateBox(hdd.transform, "HDD_Label_Barcode", new Vector3(0f, 4.75f, 7.5f), new Vector3(22f, 0.1f, 3.2f), blackMat);

            // Capacity & text block stripes
            CreateBox(hdd.transform, "HDD_Label_Capacity_Bar", new Vector3(-5f, 4.75f, 1.5f), new Vector3(14f, 0.1f, 4f), blackMat);
            CreateBox(hdd.transform, "HDD_Label_Spec_Lines", new Vector3(0f, 4.75f, -6f), new Vector3(22f, 0.1f, 6f), blackMat);

            // Green regulatory badge
            CreateBox(hdd.transform, "HDD_Label_RoHS_Badge", new Vector3(8f, 4.75f, -10f), new Vector3(5f, 0.1f, 2.5f), pcbMat);

            // 4. Controller Logic Board / PCB (underneath the drive)
            CreateBox(hdd.transform, "HDD_Logic_Board_PCB", new Vector3(0f, -4.1f, -10f), new Vector3(30f, 0.6f, 26f), pcbMat);

            // Controller IC chip on underside
            CreateBox(hdd.transform, "HDD_Controller_IC", new Vector3(3f, -4.5f, -9f), new Vector3(8f, 0.4f, 8f), blackMat);
            CreateBox(hdd.transform, "HDD_Motor_Driver_IC", new Vector3(-7f, -4.5f, -14f), new Vector3(6f, 0.4f, 6f), blackMat);

            // 5. Rear SATA Interface Ports on the SHORT face (Z = -24)
            // 7-Pin SATA Data Port (facing South -Z)
            var dataPort = CreateBox(hdd.transform, "HDD_SATA_Data_Port", new Vector3(-6.5f, -1.8f, -24.1f), new Vector3(7.5f, 3.2f, 0.8f), blackMat);
            var dataLKey = CreateBox(dataPort.transform, "L_Key", new Vector3(0f, -0.15f, -0.4f), new Vector3(0.75f, 0.35f, 0.25f), castMat);
            CreateBox(dataLKey.transform, "Gold_Pins", new Vector3(0f, 0.45f, 0f), new Vector3(0.85f, 0.15f, 0.85f), goldMat);

            // 15-Pin SATA Power Port (facing South -Z)
            var powerPort = CreateBox(hdd.transform, "HDD_SATA_Power_Port", new Vector3(5.5f, -1.8f, -24.1f), new Vector3(13.5f, 3.2f, 0.8f), blackMat);
            var powerLKey = CreateBox(powerPort.transform, "L_Key", new Vector3(0f, -0.15f, -0.4f), new Vector3(0.85f, 0.35f, 0.25f), castMat);
            CreateBox(powerLKey.transform, "Gold_Pins", new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.15f, 0.85f), goldMat);

            // 4-Pin Legacy Jumper Block
            var jumperBlock = CreateBox(hdd.transform, "HDD_Jumper_Block", new Vector3(-13.0f, -1.8f, -24.1f), new Vector3(2.8f, 2.8f, 0.6f), blackMat);
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    var pin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pin.name = $"Jumper_Pin_{r}_{c}";
                    pin.transform.SetParent(jumperBlock.transform, false);
                    pin.transform.localPosition = new Vector3(-0.25f + c * 0.5f, -0.25f + r * 0.5f, -0.4f);
                    pin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    pin.transform.localScale = new Vector3(0.12f, 0.35f, 0.12f);
                    pin.GetComponent<Renderer>().sharedMaterial = goldMat;
                }
            }
        }

        private static void BuildPowerSupplyUnit(Transform parent, Material blackMat, Material darkSteelMat, Material goldMat, Material labelMat, Material rockerMat, Material fanMat, Material wireMat)
        {
            GameObject psu = new GameObject("Power_Supply_Unit");
            psu.transform.SetParent(parent, false);

            // Standard ATX bottom-mount location:
            // X: -84 to -26 (width 58)
            // Z: -154 to -102 (depth 52)
            // Y: 0 to 32 (height 32)
            Vector3 center = new Vector3(-55f, 16f, -128f);
            psu.transform.localPosition = center;

            // 1. Matte Black Steel Housing Box
            CreateBox(psu.transform, "PSU_Enclosure_Box", Vector3.zero, new Vector3(58f, 32f, 52f), blackMat);

            // 2. REAR PANEL (Facing -X = -29.2 relative to center, flush with case rear wall)
            // Honeycomb Exhaust Mesh covering the rear face
            CreateBox(psu.transform, "PSU_Rear_Exhaust_Mesh", new Vector3(-29.1f, 0f, 0f), new Vector3(0.3f, 30f, 50f), darkSteelMat);

            // 3-Pin IEC AC Power Socket (C14 Inlet)
            var acSocket = CreateBox(psu.transform, "AC_Power_Inlet_Socket", new Vector3(-29.3f, 2f, 14f), new Vector3(0.8f, 8f, 12f), blackMat);
            for (int p = 0; p < 3; p++)
            {
                float py = (p == 0) ? 1.5f : -1.5f;
                float pz = (p == 0) ? 0f : (p == 1 ? -2.5f : 2.5f);
                var prong = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                prong.name = $"AC_Prong_{p}";
                prong.transform.SetParent(acSocket.transform, false);
                prong.transform.localPosition = new Vector3(0.5f, py / 8f, pz / 12f);
                prong.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                prong.transform.localScale = new Vector3(0.12f, 0.4f, 0.12f);
                prong.GetComponent<Renderer>().sharedMaterial = goldMat;
            }

            // Power Rocker Switch (Red I/O Switch)
            var switchBody = CreateBox(psu.transform, "Power_Rocker_Switch_Housing", new Vector3(-29.3f, 2f, -14f), new Vector3(0.8f, 7f, 6f), blackMat);
            CreateBox(switchBody.transform, "Rocker_Lever", new Vector3(0.55f, 0f, 0f), new Vector3(0.4f, 0.8f, 0.75f), rockerMat);

            // 3. TOP 135mm COOLING FAN & CHROME WIRE GRILL (at Y = +16.1)
            var fanWell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fanWell.name = "PSU_Fan_Cavity";
            fanWell.transform.SetParent(psu.transform, false);
            fanWell.transform.localPosition = new Vector3(0f, 16.05f, 0f);
            fanWell.transform.localScale = new Vector3(32f, 0.2f, 32f);
            fanWell.GetComponent<Renderer>().sharedMaterial = darkSteelMat;

            // Center hub
            var fanHub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fanHub.name = "Fan_Hub";
            fanHub.transform.SetParent(fanWell.transform, false);
            fanHub.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            fanHub.transform.localScale = new Vector3(0.35f, 1.2f, 0.35f);
            fanHub.GetComponent<Renderer>().sharedMaterial = fanMat;

            // 7 Fan Blades
            for (int b = 0; b < 7; b++)
            {
                float angle = b * (360f / 7f);
                var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = $"Blade_{b}";
                blade.transform.SetParent(fanWell.transform, false);
                blade.transform.localRotation = Quaternion.Euler(18f, angle, 0f);
                blade.transform.localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(0.28f, 0.4f, 0f);
                blade.transform.localScale = new Vector3(0.28f, 0.1f, 0.12f);
                blade.GetComponent<Renderer>().sharedMaterial = fanMat;
            }

            // Chrome Wire Finger Guard (Concentric rings + crossbars)
            for (int r = 1; r <= 3; r++)
            {
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = $"Grill_Wire_Ring_{r}";
                ring.transform.SetParent(psu.transform, false);
                ring.transform.localPosition = new Vector3(0f, 16.2f, 0f);
                ring.transform.localScale = new Vector3(r * 9f, 0.3f, r * 9f);
                ring.GetComponent<Renderer>().sharedMaterial = wireMat;
            }

            for (int a = 0; a < 2; a++)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = $"Grill_Crossbar_{a}";
                bar.transform.SetParent(psu.transform, false);
                bar.transform.localPosition = new Vector3(0f, 16.3f, 0f);
                bar.transform.localRotation = Quaternion.Euler(0f, a * 90f, 0f);
                bar.transform.localScale = new Vector3(30f, 0.4f, 0.6f);
                bar.GetComponent<Renderer>().sharedMaterial = wireMat;
            }

            // Central Gold Emblem Badge ("80 PLUS GOLD")
            var badge = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            badge.name = "PSU_Gold_Emblem_Badge";
            badge.transform.SetParent(psu.transform, false);
            badge.transform.localPosition = new Vector3(0f, 16.5f, 0f);
            badge.transform.localScale = new Vector3(7.5f, 0.4f, 7.5f);
            badge.GetComponent<Renderer>().sharedMaterial = goldMat;

            // 4. SIDE SPECIFICATION LABEL (Facing +Z = 26.1, directly visible to player looking from motherboard!)
            CreateBox(psu.transform, "PSU_Side_Label_Base", new Vector3(0f, 0f, 26.1f), new Vector3(48f, 22f, 0.1f), labelMat);
            CreateBox(psu.transform, "PSU_Label_Gold_Banner", new Vector3(0f, 6.5f, 26.2f), new Vector3(44f, 5.5f, 0.1f), goldMat);
            CreateBox(psu.transform, "PSU_Label_Rating_Block", new Vector3(-12f, 6.5f, 26.25f), new Vector3(14f, 3.5f, 0.1f), blackMat);
            CreateBox(psu.transform, "PSU_Label_Voltage_Table", new Vector3(0f, -3f, 26.2f), new Vector3(44f, 9f, 0.1f), darkSteelMat);
            CreateBox(psu.transform, "PSU_Table_Grid_Line", new Vector3(0f, -3f, 26.25f), new Vector3(42f, 0.4f, 0.1f), goldMat);

            // 5. CABLE OUTPUT HARNESS PANEL (Facing +X = 29.1, towards motherboard)
            var cableExit = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cableExit.name = "Cable_Exit_Grommet";
            cableExit.transform.SetParent(psu.transform, false);
            cableExit.transform.localPosition = new Vector3(29.1f, -4f, 0f);
            cableExit.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cableExit.transform.localScale = new Vector3(12f, 0.5f, 12f);
            cableExit.GetComponent<Renderer>().sharedMaterial = blackMat;
        }

        private static void BuildCables(Transform parent, Material sataRedMat, Material braidedBlackMat, Material blackMat, Material goldMat)
        {
            GameObject cablesGroup = new GameObject("Cables_And_Wiring");
            cablesGroup.transform.SetParent(parent, false);

            // 1. PHYSICAL RED SATA DATA CABLE (Connecting motherboard SATA_Port_0 to HDD SHORT REAR FACE)
            // Motherboard SATA_Port_0 is at (56, 3.5, -44)
            // Hard Drive SATA Data port is at (115.5, 23.2, -34.1) on the short rear face (Z = -24)
            Vector3 sataP0 = new Vector3(56f, 3.5f, -44f);
            Vector3 sataP1 = new Vector3(64f, 1.2f, -44f);        // slope down to chassis floor
            Vector3 sataP2 = new Vector3(104f, 1.2f, -44f);       // run along floor towards rack
            Vector3 sataP3 = new Vector3(115.5f, 1.2f, -44f);     // reach rack base under the port
            Vector3 sataP4 = new Vector3(115.5f, 19.5f, -44f);    // vertical rise up rack frame
            Vector3 sataP5 = new Vector3(115.5f, 23.2f, -41.5f);   // 45 deg chamfer to horizontal
            Vector3 sataP6 = new Vector3(115.5f, 23.2f, -38.6f);   // straight horizontal run flush into plug!

            Vector3[] sataPoints = new Vector3[] { sataP0, sataP1, sataP2, sataP3, sataP4, sataP5, sataP6 };
            for (int i = 0; i < sataPoints.Length - 1; i++)
            {
                Vector3 pA = sataPoints[i];
                Vector3 pB = sataPoints[i + 1];
                Vector3 dir = pB - pA;
                float len = dir.magnitude;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"SATA_Cable_Segment_{i}";
                seg.transform.SetParent(cablesGroup.transform, false);
                seg.transform.position = (pA + pB) * 0.5f;
                Vector3 upRef = Mathf.Abs(Vector3.Dot(dir.normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                seg.transform.rotation = Quaternion.LookRotation(dir, upRef);
                seg.transform.localScale = new Vector3(2.5f, 0.6f, len);
                seg.GetComponent<Renderer>().sharedMaterial = sataRedMat;
            }

            // SATA Connector Plug Moldings
            var plugMb = CreateBox(cablesGroup.transform, "SATA_Plug_Motherboard", sataP0 + new Vector3(0f, 1.2f, 0f), new Vector3(3.2f, 2.5f, 6.5f), blackMat);
            CreateBox(plugMb.transform, "Metal_Latch_Clip", new Vector3(0f, 0.6f, 0f), new Vector3(0.4f, 0.2f, 0.6f), goldMat);

            // Plug on HDD short rear face (plugging into the port at Z = -34.1)
            var plugHdd = CreateBox(cablesGroup.transform, "SATA_Plug_HDD", new Vector3(115.5f, 23.2f, -36.5f), new Vector3(7.2f, 2.8f, 4.2f), blackMat);
            CreateBox(plugHdd.transform, "Metal_Latch_Clip", new Vector3(0f, 0.58f, 0f), new Vector3(0.45f, 0.2f, 0.6f), goldMat);
            CreateBox(plugHdd.transform, "Strain_Relief_Boot", new Vector3(0f, 0f, -0.55f), new Vector3(0.6f, 0.8f, 0.35f), blackMat);

            // 2. MAIN 24-PIN ATX POWER CABLE (Braided black bundle from PSU to Motherboard ATX connector)
            // PSU Cable exit is at (-25.5, 12, -128)
            // Motherboard 24-pin ATX connector is at (64, 4, 32)
            Vector3 atxStart = new Vector3(-25.5f, 12f, -128f);
            Vector3 atxMid1 = new Vector3(0f, 1.5f, -100f);
            Vector3 atxMid2 = new Vector3(45f, 1.5f, -40f);
            Vector3 atxMid3 = new Vector3(72f, 2.0f, 5f);
            Vector3 atxEnd = new Vector3(64f, 6f, 32f);

            Vector3[] atxPoints = new Vector3[] { atxStart, atxMid1, atxMid2, atxMid3, atxEnd };
            for (int i = 0; i < atxPoints.Length - 1; i++)
            {
                Vector3 pA = atxPoints[i];
                Vector3 pB = atxPoints[i + 1];
                Vector3 dir = pB - pA;
                float len = dir.magnitude;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                seg.name = $"ATX_Power_Cable_Segment_{i}";
                seg.transform.SetParent(cablesGroup.transform, false);
                seg.transform.position = (pA + pB) * 0.5f;
                seg.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
                seg.transform.localScale = new Vector3(5.5f, len * 0.5f, 5.5f);
                seg.GetComponent<Renderer>().sharedMaterial = braidedBlackMat;

                var comb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                comb.name = $"Cable_Comb_{i}";
                comb.transform.SetParent(cablesGroup.transform, false);
                comb.transform.position = Vector3.Lerp(pA, pB, 0.5f);
                comb.transform.rotation = Quaternion.LookRotation(dir);
                comb.transform.localScale = new Vector3(7.5f, 7.5f, 1.5f);
                comb.GetComponent<Renderer>().sharedMaterial = blackMat;
            }

            // 3. 8-PIN CPU EPS 12V CABLE (Runs from PSU along floor/front cable channel to top CPU VRM connector)
            // Routed neatly away from the PCI expansion slots and Back I/O shield!
            Vector3 cpuP0 = new Vector3(-25.5f, 12f, -128f);     // PSU Cable Exit
            Vector3 cpuP1 = new Vector3(-10f, 1.5f, -122f);      // down to floor channel
            Vector3 cpuP2 = new Vector3(45f, 1.5f, -110f);       // across floor towards cable management grommets
            Vector3 cpuP3 = new Vector3(72f, 1.5f, -20f);        // up along right channel
            Vector3 cpuP4 = new Vector3(72f, 1.5f, 50f);         // alongside motherboard right edge
            Vector3 cpuP5 = new Vector3(50f, 1.5f, 85f);         // curve around top edge
            Vector3 cpuP6 = new Vector3(25f, 4.5f, 75f);         // plug cleanly into CPU VRM top header!

            Vector3[] cpuPoints = new Vector3[] { cpuP0, cpuP1, cpuP2, cpuP3, cpuP4, cpuP5, cpuP6 };
            for (int i = 0; i < cpuPoints.Length - 1; i++)
            {
                Vector3 pA = cpuPoints[i];
                Vector3 pB = cpuPoints[i + 1];
                Vector3 dir = pB - pA;
                float len = dir.magnitude;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                seg.name = $"CPU_Power_Cable_Segment_{i}";
                seg.transform.SetParent(cablesGroup.transform, false);
                seg.transform.position = (pA + pB) * 0.5f;
                seg.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
                seg.transform.localScale = new Vector3(3.5f, len * 0.5f, 3.5f);
                seg.GetComponent<Renderer>().sharedMaterial = braidedBlackMat;
            }

            // 4. SATA POWER CABLE (From PSU along floor and up rack to HDD 15-pin power port at 127.5, 23.2, -34.1)
            Vector3 hddPwrP0 = new Vector3(-25.5f, 12f, -128f);    // PSU cable exit
            Vector3 hddPwrP1 = new Vector3(-12f, 1.5f, -125f);     // down to floor
            Vector3 hddPwrP2 = new Vector3(35f, 1.5f, -118f);      // across bottom floor behind motherboard
            Vector3 hddPwrP3 = new Vector3(85f, 1.5f, -95f);       // along floor towards drive cage
            Vector3 hddPwrP4 = new Vector3(115f, 1.5f, -65f);      // approach cage
            Vector3 hddPwrP5 = new Vector3(127.5f, 1.5f, -44f);    // base of rack under power port
            Vector3 hddPwrP6 = new Vector3(127.5f, 19.5f, -44f);   // vertical climb up rack frame
            Vector3 hddPwrP7 = new Vector3(127.5f, 23.2f, -41.5f);  // 45 deg chamfer to horizontal
            Vector3 hddPwrP8 = new Vector3(127.5f, 23.2f, -38.6f);  // straight horizontal run into plug!

            Vector3[] hddPwrPoints = new Vector3[] { hddPwrP0, hddPwrP1, hddPwrP2, hddPwrP3, hddPwrP4, hddPwrP5, hddPwrP6, hddPwrP7, hddPwrP8 };
            for (int i = 0; i < hddPwrPoints.Length - 1; i++)
            {
                Vector3 pA = hddPwrPoints[i];
                Vector3 pB = hddPwrPoints[i + 1];
                Vector3 dir = pB - pA;
                float len = dir.magnitude;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                seg.name = $"SATA_Power_Cable_Segment_{i}";
                seg.transform.SetParent(cablesGroup.transform, false);
                seg.transform.position = (pA + pB) * 0.5f;
                seg.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
                seg.transform.localScale = new Vector3(3.2f, len * 0.5f, 3.2f);
                seg.GetComponent<Renderer>().sharedMaterial = braidedBlackMat;
            }

            // Wide 15-pin SATA Power Plug on HDD short rear face
            var plugHddPwr = CreateBox(cablesGroup.transform, "SATA_Plug_HDD_Power", new Vector3(127.5f, 23.2f, -36.5f), new Vector3(13.2f, 2.8f, 4.2f), blackMat);
            CreateBox(plugHddPwr.transform, "Strain_Relief_Boot", new Vector3(0f, 0f, -0.55f), new Vector3(0.65f, 0.8f, 0.35f), blackMat);

            // Cable Zip-Ties along the rack frame and floor holding the cables together neatly
            CreateBox(cablesGroup.transform, "Rack_Cable_Tie_Lower", new Vector3(121.5f, 10f, -44.0f), new Vector3(16f, 0.8f, 1.2f), blackMat);
            CreateBox(cablesGroup.transform, "Rack_Cable_Tie_Upper", new Vector3(121.5f, 18f, -44.0f), new Vector3(16f, 0.8f, 1.2f), blackMat);
            CreateBox(cablesGroup.transform, "Floor_Cable_Clip", new Vector3(85f, 1.6f, -44f), new Vector3(3f, 0.8f, 5f), blackMat);
        }

        private static void Build120mmFan(Transform parent, string name, Vector3 pos, Quaternion rot, Material blackMat, Material fanMat, Material wireMat)
        {
            GameObject fan = new GameObject(name);
            fan.transform.SetParent(parent, false);
            fan.transform.localPosition = pos;
            fan.transform.localRotation = rot;

            CreateBox(fan.transform, "Fan_Outer_Frame", Vector3.zero, new Vector3(32f, 32f, 4f), blackMat);

            var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rim.name = "Fan_Venturi_Rim";
            rim.transform.SetParent(fan.transform, false);
            rim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rim.transform.localScale = new Vector3(29f, 2.1f, 29f);
            rim.GetComponent<Renderer>().sharedMaterial = blackMat;

            var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "Fan_Center_Hub";
            hub.transform.SetParent(fan.transform, false);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            hub.transform.localScale = new Vector3(9.5f, 2.2f, 9.5f);
            hub.GetComponent<Renderer>().sharedMaterial = fanMat;

            for (int b = 0; b < 9; b++)
            {
                float angle = b * (360f / 9f);
                var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = $"Fan_Blade_{b}";
                blade.transform.SetParent(fan.transform, false);
                blade.transform.localRotation = Quaternion.Euler(0f, 0f, angle) * Quaternion.Euler(24f, 12f, 0f);
                blade.transform.localPosition = Quaternion.Euler(0f, 0f, angle) * new Vector3(0f, 8.5f, 0f);
                blade.transform.localScale = new Vector3(3.6f, 9.2f, 0.5f);
                blade.GetComponent<Renderer>().sharedMaterial = fanMat;
            }

            for (int r = 1; r <= 3; r++)
            {
                var wireRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wireRing.name = $"Grill_Ring_{r}";
                wireRing.transform.SetParent(fan.transform, false);
                wireRing.transform.localPosition = new Vector3(0f, 0f, 2.2f);
                wireRing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                wireRing.transform.localScale = new Vector3(r * 9.5f, 0.2f, r * 9.5f);
                wireRing.GetComponent<Renderer>().sharedMaterial = wireMat;
            }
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

        public static void CleanOrphanSceneObjects()
        {
            var rootObjects = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            foreach (var go in rootObjects)
            {
                if (go == null) continue;
                if (go.name == "Motherboard" || go.name == "Computer_Case" || go.name == "Main Camera" || 
                    go.name == "Directional Light" || go.name.Contains("Player") || go.name.Contains("EventSystem") || 
                    go.name.Contains("Canvas") || go.name.Contains("Audio") || go.name.Contains("XR") || go.name.Contains("Manager") ||
                    go.name.Contains("Reflection"))
                {
                    continue;
                }

                // If it's a known loose debris object created without parent or duplicated:
                if (go.name.StartsWith("PCI_Bracket_Cover") ||
                    go.name.StartsWith("Rear_Wall_") ||
                    go.name.StartsWith("Rear_Grill_") ||
                    go.name.StartsWith("Front_Grill_") ||
                    go.name.StartsWith("North_Panel_") ||
                    go.name.StartsWith("South_Panel_") ||
                    go.name.StartsWith("Front_Panel_") ||
                    go.name.StartsWith("Top_Rail_") ||
                    go.name.StartsWith("Front_Frame_") ||
                    go.name.StartsWith("Front_Fan_Rail_") ||
                    go.name.StartsWith("Chassis_Corner_") ||
                    go.name.StartsWith("Frame_") ||
                    go.name.StartsWith("ThumbScrew_") ||
                    go.name.StartsWith("Cube (3)"))
                {
                    Debug.Log($"[ComputerCaseBuilder] Cleaning up loose orphan root object: {go.name}");
                    Undo.DestroyObjectImmediate(go);
                }
            }
        }
    }
}
