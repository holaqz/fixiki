using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MicroRepair.Editor
{
    public static class MicroRepairSetup
    {
        [MenuItem("Tools/MicroRepair/🛠 Собрать игровую сцену ремонта ПК", false, 1)]
        public static void SetupScene()
        {
            SetupSceneInternal(true);
        }

        public static void SetupSceneHeadless()
        {
            SetupSceneInternal(false);
        }

        private static void SetupSceneInternal(bool showDialog)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Setup MicroRepair Scene");
            int group = Undo.GetCurrentGroup();

            // 1. Create or ensure lighting
            EnsureLighting();

            // 2. Create Motherboard Environment
            GameObject board = CreateMotherboard();

            // 3. Create Cooler Fan
            FanRotator fan = CreateCoolerFan(new Vector3(6f, 0f, 6f));

            // 4. Create Repair Station with Capacitor
            FixableCapacitor capacitor = CreateRepairStation(new Vector3(0f, 0f, 4f), fan);

            // 5. Setup Player
            SetupPlayer(capacitor);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    "MicroRepair",
                    "Сцена успешно настроена!\n\n" +
                    "• Масштаб микро-героя и гигантские компоненты установлены\n" +
                    "• Добавлены инструменты: Пылесос [1], Паяльник [2], Новый конденсатор [3]\n" +
                    "• Нажмите Play (▶), чтобы начать игру!",
                    "Погнали!"
                );
            }
        }

        private static void EnsureLighting()
        {
            var light = Object.FindFirstObjectByType<Light>();
            if (light == null)
            {
                GameObject lightGo = new GameObject("Directional Light");
                Undo.RegisterCreatedObjectUndo(lightGo, "Create Light");
                var l = lightGo.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.2f;
                l.color = new Color(1f, 0.95f, 0.9f);
                lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }
        }

        private static GameObject CreateMotherboard()
        {
            GameObject board = GameObject.Find("Motherboard_PCB");
            if (board != null) return board;

            board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Motherboard_PCB";
            Undo.RegisterCreatedObjectUndo(board, "Create Motherboard");

            board.transform.position = new Vector3(0f, -0.25f, 0f);
            board.transform.localScale = new Vector3(30f, 0.5f, 30f);

            // Dark green PCB material
            var renderer = board.GetComponent<Renderer>();
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(0.04f, 0.22f, 0.12f);
            mat.SetFloat("_Smoothness", 0.3f);
            renderer.sharedMaterial = mat;

            // Add decorative RAM slot (tall slab like in the GDD!)
            CreateRamSlot(new Vector3(-6f, 0f, 3f));
            CreateChip(new Vector3(0f, 0f, -4f), new Vector3(4f, 0.6f, 4f), "CPU_Socket");

            return board;
        }

        private static void CreateRamSlot(Vector3 pos)
        {
            GameObject ram = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ram.name = "RAM_Stick_Wall";
            Undo.RegisterCreatedObjectUndo(ram, "Create RAM");
            ram.transform.position = pos + new Vector3(0f, 2f, 0f);
            ram.transform.localScale = new Vector3(0.4f, 4f, 14f);

            var rend = ram.GetComponent<Renderer>();
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(0.1f, 0.12f, 0.15f);
            rend.sharedMaterial = mat;
        }

        private static void CreateChip(Vector3 pos, Vector3 size, string name)
        {
            GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chip.name = name;
            Undo.RegisterCreatedObjectUndo(chip, "Create Chip");
            chip.transform.position = pos + new Vector3(0f, size.y * 0.5f, 0f);
            chip.transform.localScale = size;

            var rend = chip.GetComponent<Renderer>();
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(0.08f, 0.08f, 0.08f);
            rend.sharedMaterial = mat;
        }

        private static FanRotator CreateCoolerFan(Vector3 pos)
        {
            GameObject fanRoot = new GameObject("Giant_Cooler_Fan");
            Undo.RegisterCreatedObjectUndo(fanRoot, "Create Fan");
            fanRoot.transform.position = pos;

            // Fan Hub
            GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "Fan_Hub";
            hub.transform.SetParent(fanRoot.transform);
            hub.transform.localPosition = new Vector3(0f, 3f, 0f);
            hub.transform.localScale = new Vector3(1.8f, 0.4f, 1.8f);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var hubMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            hubMat.color = new Color(0.15f, 0.15f, 0.15f);
            hub.GetComponent<Renderer>().sharedMaterial = hubMat;

            // Blades container that rotates
            GameObject bladesHolder = new GameObject("Blades");
            bladesHolder.transform.SetParent(hub.transform);
            bladesHolder.transform.localPosition = Vector3.zero;
            bladesHolder.transform.localRotation = Quaternion.identity;

            FanRotator rotator = bladesHolder.AddComponent<FanRotator>();

            // 4 blades
            for (int i = 0; i < 4; i++)
            {
                GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blade.name = $"Blade_{i}";
                blade.transform.SetParent(bladesHolder.transform);
                float angle = i * 90f;
                blade.transform.localPosition = Quaternion.Euler(0, angle, 0) * new Vector3(2.2f, 0f, 0f);
                blade.transform.localRotation = Quaternion.Euler(20f, angle, 0f);
                blade.transform.localScale = new Vector3(3f, 0.1f, 1f);
                blade.GetComponent<Renderer>().sharedMaterial = hubMat;
            }

            return rotator;
        }

        private static FixableCapacitor CreateRepairStation(Vector3 pos, FanRotator fan)
        {
            GameObject station = new GameObject("RepairStation_Capacitor");
            Undo.RegisterCreatedObjectUndo(station, "Create Station");
            station.transform.position = pos;

            // Socket Base Plate
            GameObject basePlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            basePlate.name = "SocketBase";
            basePlate.transform.SetParent(station.transform);
            basePlate.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            basePlate.transform.localScale = new Vector3(4.8f, 0.1f, 4.8f);
            var plateMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            plateMat.color = new Color(0.12f, 0.14f, 0.15f);
            basePlate.GetComponent<Renderer>().sharedMaterial = plateMat;

            // Solder Pads (2 small cylinders in front of the capacitor)
            Renderer[] pads = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pad.name = $"SolderPad_{i}";
                pad.transform.SetParent(station.transform);
                pad.transform.localPosition = new Vector3((i == 0 ? -1.0f : 1.0f), 0.12f, -2.2f);
                pad.transform.localScale = new Vector3(0.6f, 0.1f, 0.6f);
                var padMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                padMat.color = new Color(0.7f, 0.4f, 0.2f);
                pad.GetComponent<Renderer>().sharedMaterial = padMat;
                pads[i] = pad.GetComponent<Renderer>();
            }

            // Status Indicator LED
            GameObject led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            led.name = "Status_LED";
            led.transform.SetParent(station.transform);
            led.transform.localPosition = new Vector3(2.2f, 0.25f, -2.2f);
            led.transform.localScale = new Vector3(0.35f, 0.35f, 0.35f);
            var ledMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            ledMat.color = Color.red;
            led.GetComponent<Renderer>().sharedMaterial = ledMat;

            Light light = led.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = Color.red;
            light.range = 3f;
            light.intensity = 2f;

            // Broken Capacitor Model
            GameObject brokenCap = null;
            GameObject capPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/kondensator.prefab");
            if (capPrefab != null)
            {
                brokenCap = (GameObject)PrefabUtility.InstantiatePrefab(capPrefab);
                brokenCap.name = "Broken_Capacitor";
                brokenCap.transform.SetParent(station.transform);
                brokenCap.transform.localPosition = new Vector3(-1.02f, 2.65f, 0f);
            }
            else
            {
                brokenCap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                brokenCap.name = "Broken_Capacitor";
                brokenCap.transform.SetParent(station.transform);
                brokenCap.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                brokenCap.transform.localScale = new Vector3(1.2f, 1f, 1.2f);
            }

            // Give broken capacitor a swollen / burnt color
            var brokenRends = brokenCap.GetComponentsInChildren<Renderer>();
            Material burntMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            burntMat.color = new Color(0.35f, 0.12f, 0.12f);
            foreach (var r in brokenRends) r.sharedMaterial = burntMat;

            // Ensure collider
            if (brokenCap.GetComponent<Collider>() == null && brokenCap.GetComponentInChildren<Collider>() == null)
            {
                var col = brokenCap.AddComponent<CapsuleCollider>();
                col.height = 2f;
                col.radius = 0.6f;
            }

            // New Capacitor Model
            GameObject newCap = null;
            if (capPrefab != null)
            {
                newCap = (GameObject)PrefabUtility.InstantiatePrefab(capPrefab);
                newCap.name = "New_Capacitor";
                newCap.transform.SetParent(station.transform);
                newCap.transform.localPosition = new Vector3(-1.02f, 2.65f, 0f);
            }
            else
            {
                newCap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                newCap.name = "New_Capacitor";
                newCap.transform.SetParent(station.transform);
                newCap.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                newCap.transform.localScale = new Vector3(1.2f, 1f, 1.2f);
            }

            // Pristine blue material for new capacitor
            Material newCapMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            newCapMat.color = new Color(0.1f, 0.4f, 0.85f);
            foreach (var r in newCap.GetComponentsInChildren<Renderer>()) r.sharedMaterial = newCapMat;

            if (newCap.GetComponent<Collider>() == null && newCap.GetComponentInChildren<Collider>() == null)
            {
                var col = newCap.AddComponent<CapsuleCollider>();
                col.height = 2f;
                col.radius = 0.6f;
            }
            newCap.SetActive(false);

            // Solder Sparks Particle System
            GameObject sparksGo = new GameObject("SolderSparks");
            sparksGo.transform.SetParent(station.transform);
            sparksGo.transform.localPosition = new Vector3(0f, 0.2f, -2.2f);
            ParticleSystem sparks = sparksGo.AddComponent<ParticleSystem>();
            var main = sparks.main;
            main.startLifetime = 0.35f;
            main.startSpeed = 3f;
            main.startSize = 0.08f;
            main.startColor = new Color(1f, 0.7f, 0.1f);
            main.loop = true;
            main.playOnAwake = false;

            var emission = sparks.emission;
            emission.rateOverTime = 35f;

            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.2f;

            // Dust Piles placed in front of the capacitor
            DustPile[] dustPiles = new DustPile[3];
            Vector3[] dustOffsets = {
                new Vector3(-1.0f, 0.35f, -2.3f),
                new Vector3(1.0f, 0.35f, -2.3f),
                new Vector3(0.0f, 0.35f, -2.5f)
            };

            Material dustMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            dustMat.color = new Color(0.72f, 0.68f, 0.62f);

            for (int i = 0; i < 3; i++)
            {
                GameObject dustGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dustGo.name = $"DustPile_{i}";
                dustGo.transform.SetParent(station.transform);
                dustGo.transform.localPosition = dustOffsets[i];
                dustGo.transform.localScale = (i == 2) ? new Vector3(1.3f, 0.65f, 1.3f) : new Vector3(1.2f, 0.6f, 1.2f);
                dustGo.GetComponent<Renderer>().sharedMaterial = dustMat;

                DustPile dp = dustGo.AddComponent<DustPile>();
                dustPiles[i] = dp;
            }

            // Fixable Capacitor Manager Component
            FixableCapacitor fixable = station.AddComponent<FixableCapacitor>();
            fixable.Configure(brokenCap, newCap, dustPiles, pads, sparks, fan, light);

            return fixable;
        }

        private static void SetupPlayer(FixableCapacitor targetCap)
        {
            // Look for existing PlayerCapsule or StarterAssets
            GameObject playerGo = GameObject.Find("PlayerCapsule");
            Camera cam = Camera.main;

            if (playerGo == null)
            {
                // Instantiate NestedParent_Unpack or PlayerCapsule
                string nestedPath = "Assets/Starter Assets/Runtime/FirstPersonController/Prefabs/NestedParent_Unpack.prefab";
                GameObject nestedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(nestedPath);
                if (nestedPrefab != null)
                {
                    GameObject unpack = (GameObject)PrefabUtility.InstantiatePrefab(nestedPrefab);
                    unpack.name = "Player_Rig";
                    Undo.RegisterCreatedObjectUndo(unpack, "Create Player Rig");
                    unpack.transform.position = Vector3.zero;

                    playerGo = GameObject.Find("PlayerCapsule");
                }
            }

            if (playerGo == null)
            {
                // Fallback: create a player capsule
                playerGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                playerGo.name = "PlayerCapsule";
                Undo.RegisterCreatedObjectUndo(playerGo, "Create Capsule Player");
                playerGo.transform.position = new Vector3(0f, 1f, 0f);

                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                camGo.transform.SetParent(playerGo.transform);
                camGo.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            }

            // Position player facing the capacitor
            playerGo.transform.position = new Vector3(0f, 1f, 0f);
            playerGo.transform.rotation = Quaternion.identity;

            if (cam == null) cam = Camera.main;
            if (cam == null) cam = playerGo.GetComponentInChildren<Camera>();

            // Setup Tool Visuals on Camera
            GameObject toolHolder = null;
            if (cam != null)
            {
                Transform existingHolder = cam.transform.Find("ToolHolder");
                if (existingHolder != null) toolHolder = existingHolder.gameObject;
                else
                {
                    toolHolder = new GameObject("ToolHolder");
                    toolHolder.transform.SetParent(cam.transform);
                    toolHolder.transform.localPosition = new Vector3(0.28f, -0.22f, 0.5f);
                    toolHolder.transform.localRotation = Quaternion.identity;
                }
            }

            GameObject vacuumVisual = CreateVacuumToolVisual(toolHolder);
            GameObject ironVisual = CreateSolderingIronToolVisual(toolHolder);
            GameObject capVisual = CreateCapacitorToolVisual(toolHolder);

            // Add gameplay components
            PlayerInventory inv = playerGo.GetComponent<PlayerInventory>() ?? playerGo.AddComponent<PlayerInventory>();
            inv.ConfigureVisuals(vacuumVisual, ironVisual, capVisual);

            PlayerInteraction inter = playerGo.GetComponent<PlayerInteraction>() ?? playerGo.AddComponent<PlayerInteraction>();

            GameHUD hud = playerGo.GetComponent<GameHUD>() ?? playerGo.AddComponent<GameHUD>();
            hud.Configure(inter, inv, targetCap);

            // Ensure Cinemachine follow is correct
            GameObject vcamGo = GameObject.Find("PlayerFollowCamera");
            if (vcamGo != null)
            {
                var vcam = vcamGo.GetComponent<Unity.Cinemachine.CinemachineCamera>();
                Transform camRoot = playerGo.transform.Find("PlayerCameraRoot");
                if (vcam != null && camRoot != null)
                {
                    vcam.Follow = camRoot;
                    vcam.LookAt = null;
                }
            }

            Selection.activeGameObject = playerGo;
        }

        private static GameObject CreateVacuumToolVisual(GameObject parent)
        {
            if (parent == null) return null;
            Transform existing = parent.transform.Find("Vacuum_Visual");
            if (existing != null) return existing.gameObject;

            GameObject root = new GameObject("Vacuum_Visual");
            root.transform.SetParent(parent.transform);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.Euler(15f, -10f, 0f);

            // Nozzle tube
            GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tube.name = "Tube";
            tube.transform.SetParent(root.transform);
            tube.transform.localPosition = new Vector3(0f, 0f, 0.2f);
            tube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tube.transform.localScale = new Vector3(0.08f, 0.25f, 0.08f);
            Object.DestroyImmediate(tube.GetComponent<Collider>());

            var tubeMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            tubeMat.color = new Color(0.9f, 0.7f, 0.1f); // Industrial yellow
            tube.GetComponent<Renderer>().sharedMaterial = tubeMat;

            return root;
        }

        private static GameObject CreateSolderingIronToolVisual(GameObject parent)
        {
            if (parent == null) return null;
            Transform existing = parent.transform.Find("SolderingIron_Visual");
            if (existing != null) return existing.gameObject;

            GameObject root = new GameObject("SolderingIron_Visual");
            root.transform.SetParent(parent.transform);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.Euler(20f, -15f, 0f);

            // Handle
            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            handle.name = "Handle";
            handle.transform.SetParent(root.transform);
            handle.transform.localPosition = new Vector3(0f, 0f, 0f);
            handle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            handle.transform.localScale = new Vector3(0.06f, 0.15f, 0.06f);
            Object.DestroyImmediate(handle.GetComponent<Collider>());

            var handleMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            handleMat.color = new Color(0.15f, 0.35f, 0.75f); // Blue handle
            handle.GetComponent<Renderer>().sharedMaterial = handleMat;

            // Metallic Tip
            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tip.name = "HeaterTip";
            tip.transform.SetParent(root.transform);
            tip.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            tip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tip.transform.localScale = new Vector3(0.03f, 0.12f, 0.03f);
            Object.DestroyImmediate(tip.GetComponent<Collider>());

            var tipMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            tipMat.color = new Color(1f, 0.5f, 0.1f); // Glowing hot
            tip.GetComponent<Renderer>().sharedMaterial = tipMat;

            return root;
        }

        private static GameObject CreateCapacitorToolVisual(GameObject parent)
        {
            if (parent == null) return null;
            Transform existing = parent.transform.Find("Capacitor_Visual");
            if (existing != null) return existing.gameObject;

            GameObject root = new GameObject("Capacitor_Visual");
            root.transform.SetParent(parent.transform);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.Euler(10f, 15f, 0f);

            GameObject miniCap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            miniCap.name = "MiniCap";
            miniCap.transform.SetParent(root.transform);
            miniCap.transform.localPosition = new Vector3(0f, 0f, 0.15f);
            miniCap.transform.localScale = new Vector3(0.12f, 0.15f, 0.12f);
            Object.DestroyImmediate(miniCap.GetComponent<Collider>());

            var capMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            capMat.color = new Color(0.1f, 0.5f, 0.9f);
            miniCap.GetComponent<Renderer>().sharedMaterial = capMat;

            return root;
        }
    }
}
