using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using MicroRepair;

namespace MicroRepair.Editor
{
    [InitializeOnLoad]
    public static class ColorizeAndAddCapacitors
    {
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private const string CapPrefabPath = "Assets/Prefabs/kondensator.prefab";
        private const string GoldMatPath = "Assets/Materials/Mat_Cap_Audio_Gold.mat";
        private const string RedMatPath = "Assets/Materials/Mat_Cap_Solid_Red.mat";
        private const string BlueMatPath = "Assets/Materials/Mat_Cap_Solid_Blue.mat";

        static ColorizeAndAddCapacitors()
        {
            EditorApplication.delayCall += Run;
        }

        [MenuItem("Tools/MicroRepair/Окрасить и добавить конденсаторы", false, 40)]
        public static void Run()
        {
            var currentScene = EditorSceneManager.GetActiveScene();
            if (currentScene.path != ScenePath)
            {
                currentScene = EditorSceneManager.OpenScene(ScenePath);
            }

            var matGold = AssetDatabase.LoadAssetAtPath<Material>(GoldMatPath);
            var matRed = AssetDatabase.LoadAssetAtPath<Material>(RedMatPath);
            var matBlue = AssetDatabase.LoadAssetAtPath<Material>(BlueMatPath);
            var capPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CapPrefabPath);

            if (matGold == null || matRed == null || matBlue == null || capPrefab == null)
            {
                Debug.LogError("[ColorizeCapacitors] Failed to load materials or kondensator prefab!");
                return;
            }

            // 1. Add missing capacitors to VRM Left (paired with VRM_Choke_Left_2 and 3)
            var vrmLeft0 = GameObject.Find("VRM_Cap_Left_0");
            Transform vrmParent = vrmLeft0 != null ? vrmLeft0.transform.parent : GameObject.Find("VRM_Power_Section")?.transform;
            if (vrmParent != null)
            {
                EnsureCapacitor(capPrefab, vrmParent, "VRM_Cap_Left_2", new Vector3(-20.02f, 2.65f, 5f));
                EnsureCapacitor(capPrefab, vrmParent, "VRM_Cap_Left_3", new Vector3(-20.02f, 2.65f, 15f));
            }

            // 2. Add missing capacitors to Audio section (HD audio filter bank)
            var audioCap0 = GameObject.Find("Audio_Cap_0");
            Transform audioParent = audioCap0 != null ? audioCap0.transform.parent : GameObject.Find("Integrated_Circuits_ICs")?.transform;
            if (audioParent != null)
            {
                EnsureCapacitor(capPrefab, audioParent, "Audio_Cap_3", new Vector3(-48f, 2.65f, -76f));
                EnsureCapacitor(capPrefab, audioParent, "Audio_Cap_4", new Vector3(-48f, 2.65f, -84f));
            }

            // 3. Add missing capacitors to RAM Slots Area (DRAM VRM filtering)
            var ramArea = GameObject.Find("RAM_Slots_Area");
            if (ramArea != null)
            {
                EnsureCapacitor(capPrefab, ramArea.transform, "RAM_Cap_0", new Vector3(18f, 2.65f, -32f));
                EnsureCapacitor(capPrefab, ramArea.transform, "RAM_Cap_1", new Vector3(18f, 2.65f, 32f));
            }

            // 4. Colorize all capacitors and assign PCComponentInfo:

            // A. GOLD / YELLOW: Audio & Southbridge
            // Nichicon Fine Gold / MUSE audio grade capacitors
            SetCap(GameObject.Find("Audio_Cap_0"), matGold, "Аудио-конденсатор Nichicon Fine Gold", "Высококачественный аудио-фильтр 100мкФ 16V (Nichicon Gold)");
            SetCap(GameObject.Find("Audio_Cap_1"), matGold, "Аудио-конденсатор Nichicon Fine Gold", "Высококачественный аудио-фильтр 100мкФ 16V (Nichicon Gold)");
            SetCap(GameObject.Find("Audio_Cap_2"), matGold, "Аудио-конденсатор Nichicon Fine Gold", "Высококачественный аудио-фильтр 100мкФ 16V (Nichicon Gold)");
            SetCap(GameObject.Find("Audio_Cap_3"), matGold, "Аудио-конденсатор Nichicon Fine Gold", "Высококачественный аудио-фильтр 100мкФ 16V (Nichicon Gold)");
            SetCap(GameObject.Find("Audio_Cap_4"), matGold, "Аудио-конденсатор Nichicon Fine Gold", "Высококачественный аудио-фильтр 100мкФ 16V (Nichicon Gold)");

            // Southbridge / PCH Chipset
            SetCap(GameObject.Find("Southbridge_Cap_0"), matGold, "Конденсатор чипсета (Gold)", "Фильтрация питания южного моста 470мкФ 6.3V");
            SetCap(GameObject.Find("Southbridge_Cap_1"), matGold, "Конденсатор чипсета (Gold)", "Фильтрация питания южного моста 470мкФ 6.3V");

            // B. RED: VRM Left (CPU Vcore) & PCIe GPU 12V
            // Fujitsu FPCAP / Red Solid Polymer high-temperature capacitors
            SetCap(GameObject.Find("VRM_Cap_Left_0"), matRed, "Твердотельный конденсатор Vcore (Красный)", "Fujitsu FPCAP 5K Vcore 820мкФ 2.5V");
            SetCap(GameObject.Find("VRM_Cap_Left_1"), matRed, "Твердотельный конденсатор Vcore (Красный)", "Fujitsu FPCAP 5K Vcore 820мкФ 2.5V");
            SetCap(GameObject.Find("VRM_Cap_Left_2"), matRed, "Твердотельный конденсатор Vcore (Красный)", "Fujitsu FPCAP 5K Vcore 820мкФ 2.5V");
            SetCap(GameObject.Find("VRM_Cap_Left_3"), matRed, "Твердотельный конденсатор Vcore (Красный)", "Fujitsu FPCAP 5K Vcore 820мкФ 2.5V");

            // PCIe GPU Power Rail
            SetCap(GameObject.Find("Slot_Cap_Left_0"), matRed, "Конденсатор шины PCIe GPU (Красный)", "Стабилизация питания видеокарты 12V 270мкФ 16V");
            SetCap(GameObject.Find("Slot_Cap_Left_1"), matRed, "Конденсатор шины PCIe GPU (Красный)", "Стабилизация питания видеокарты 12V 270мкФ 16V");

            // C. BLUE: VRM Top (12V Input), RAM (DRAM VRM), and PCI bus
            // Nippon Chemi-Con PSC / Sanyo OS-CON Solid Polymer capacitors
            SetCap(GameObject.Find("VRM_Cap_Top_0"), matBlue, "Твердотельный конденсатор VRM (Синий)", "Nippon Chemi-Con 12V Input 560мкФ 16V");
            SetCap(GameObject.Find("VRM_Cap_Top_1"), matBlue, "Твердотельный конденсатор VRM (Синий)", "Nippon Chemi-Con 12V Input 560мкФ 16V");
            SetCap(GameObject.Find("VRM_Cap_Top_2"), matBlue, "Твердотельный конденсатор VRM (Синий)", "Nippon Chemi-Con 12V Input 560мкФ 16V");

            // RAM Slots Area
            SetCap(GameObject.Find("RAM_Cap_0"), matBlue, "Конденсатор питания RAM (Синий)", "Фильтрация фазы DDR VDDQ 560мкФ 6.3V");
            SetCap(GameObject.Find("RAM_Cap_1"), matBlue, "Конденсатор питания RAM (Синий)", "Фильтрация фазы DDR VDDQ 560мкФ 6.3V");

            // PCI Expansion slots bus
            SetCap(GameObject.Find("Slot_Cap_Left_2"), matBlue, "Конденсатор слота расширения (Синий)", "Фильтрация шины PCI 470мкФ 6.3V");
            SetCap(GameObject.Find("Slot_Cap_Left_3"), matBlue, "Конденсатор слота расширения (Синий)", "Фильтрация шины PCI 470мкФ 6.3V");
            SetCap(GameObject.Find("Slot_Cap_Right_0"), matBlue, "Конденсатор слота расширения (Синий)", "Фильтрация шины PCI 470мкФ 6.3V");
            SetCap(GameObject.Find("Slot_Cap_Right_1"), matBlue, "Конденсатор слота расширения (Синий)", "Фильтрация шины PCI 470мкФ 6.3V");

            // Save Scene
            EditorSceneManager.MarkSceneDirty(currentScene);
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[ColorizeCapacitors] Successfully colorized capacitors (Gold Audio, Red VRM/PCIe, Blue Input/RAM/PCI) and added missing capacitors!");
        }

        private static GameObject EnsureCapacitor(GameObject prefab, Transform parent, string name, Vector3 localPos)
        {
            var cap = GameObject.Find(name);
            if (cap == null)
            {
                cap = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                cap.name = name;
                cap.transform.localRotation = Quaternion.identity;
                cap.transform.localScale = Vector3.one;
            }
            cap.transform.localPosition = localPos;
            return cap;
        }

        private static void SetCap(GameObject go, Material mat, string compName, string spec)
        {
            if (go == null) return;

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
            }

            var info = go.GetComponent<PCComponentInfo>();
            if (info == null)
            {
                info = go.AddComponent<PCComponentInfo>();
            }
            info.componentName = compName;
            info.specification = spec;
            info.category = ComponentCategory.Motherboard;
            info.status = "Исправен";
        }
    }
}
