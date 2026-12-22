using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using MicroRepair.VR;

namespace MicroRepair.Editor
{
    /// <summary>
    /// Imports Blender Stylized PBR hero models & micro-detail textures, creates shared URP/Lit
    /// materials, and non-destructively applies them to VR_Pomogator_Drone and all 7 handheld VR tools
    /// in SampleScene.unity while preserving 100% of existing colliders, GrabPoints, SnapZones, and scripts.
    /// </summary>
    public static class FixikiBlenderVisualsApplier
    {
        private const string ModelsDir = "Assets/Models/HeroTools";
        private const string TexturesDir = "Assets/Textures/HeroTools";
        private const string MaterialsDir = "Assets/Materials/HeroTools";
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private const string VisualChildName = "Blender_Hero_Visual";

        [MenuItem("Tools/MicroRepair/🎨 Применить Blender-модели (Помогатор + Инструменты)", false, 20)]
        public static void ApplyAllInOpenScene()
        {
            ApplyAllInternal(saveScene: true, renderPreviews: false, previewDir: null);
        }

        public static void ApplyAllAndVerifyBatch()
        {
            string previewDir = @"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\unity_previews";
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            ApplyAllInternal(saveScene: true, renderPreviews: true, previewDir: previewDir);
        }

        private static void ApplyAllInternal(bool saveScene, bool renderPreviews, string previewDir)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureHeroTextures();
            var mats = BuildOrUpdateHeroMaterials();
            ConfigureHeroFbxImports(mats);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int applied = 0;
            if (ApplyPomogator(mats)) applied++;
            if (ApplySolderingIron(mats)) applied++;
            if (ApplyVacuumBrush(mats)) applied++;
            if (ApplyFlashlight(mats)) applied++;
            if (ApplyScrewdriver("VR_Tool_CrossScrewdriver", "Tool_Screwdriver_Cross.fbx", "Cross", mats)) applied++;
            if (ApplyScrewdriver("VR_Tool_StarScrewdriver", "Tool_Screwdriver_Star.fbx", "Star", mats)) applied++;
            if (ApplyElectricalTape(mats)) applied++;
            if (ApplyBeaconFlag(mats)) applied++;

            EnsureReflectionProbes();

            if (saveScene)
            {
                AssetDatabase.SaveAssets();
                var scene = EditorSceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            Debug.Log($"[FixikiBlenderVisualsApplier] Applied Blender Stylized PBR models to {applied}/8 hero objects.");

            if (renderPreviews && !string.IsNullOrEmpty(previewDir))
            {
                RenderUnityVerificationPreviews(previewDir);
            }
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(cur, parts[i]);
                }
                cur = next;
            }
        }

        private static void ConfigureHeroTextures()
        {
            if (!AssetDatabase.IsValidFolder(TexturesDir)) return;
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesDir });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;

                string fname = Path.GetFileNameWithoutExtension(path);
                bool dirty = false;

                if (fname.EndsWith("_N", StringComparison.OrdinalIgnoreCase))
                {
                    if (imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; dirty = true; }
                    if (imp.sRGBTexture) { imp.sRGBTexture = false; dirty = true; }
                }
                else if (fname.EndsWith("_MS", StringComparison.OrdinalIgnoreCase))
                {
                    if (imp.textureType != TextureImporterType.Default) { imp.textureType = TextureImporterType.Default; dirty = true; }
                    if (imp.sRGBTexture) { imp.sRGBTexture = false; dirty = true; }
                    if (imp.alphaSource != TextureImporterAlphaSource.FromInput) { imp.alphaSource = TextureImporterAlphaSource.FromInput; dirty = true; }
                }
                else
                {
                    if (imp.textureType != TextureImporterType.Default) { imp.textureType = TextureImporterType.Default; dirty = true; }
                    if (!imp.sRGBTexture) { imp.sRGBTexture = true; dirty = true; }
                }

                if (imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                if (imp.anisoLevel != 4) { imp.anisoLevel = 4; dirty = true; }
                if (imp.maxTextureSize != 1024) { imp.maxTextureSize = 1024; dirty = true; }

                if (dirty) imp.SaveAndReimport();
            }
        }

        private static Dictionary<string, Material> BuildOrUpdateHeroMaterials()
        {
            EnsureFolder(MaterialsDir);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            var texMetalN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_BrushedMetal_N.png");
            var texMetalMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_BrushedMetal_MS.png");
            var texRubberN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_KnurledRubber_N.png");
            var texRubberMS = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_KnurledRubber_MS.png");
            var texPlastN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_SoftTouchPlastic_N.png");
            var texPlastMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_SoftTouchPlastic_MS.png");
            var texNylonN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_WovenNylon_N.png");
            var texKraftA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_KraftCardboard_A.png");
            var texKraftN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/T_KraftCardboard_N.png");

            var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material Make(
                string name, string hex, float metallic, float smoothness,
                Texture2D normalMap = null, float bumpScale = 0.35f,
                Texture2D msMap = null, Texture2D albedoMap = null,
                string emissionHex = null, float emissionMult = 0f,
                bool transparent = false, float alpha = 1f, float tiling = 1f)
            {
                string path = $"{MaterialsDir}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(litShader);
                    mat.name = name;
                    AssetDatabase.CreateAsset(mat, path);
                }
                else if (litShader != null && mat.shader != litShader)
                {
                    mat.shader = litShader;
                }

                ColorUtility.TryParseHtmlString(hex, out Color baseCol);
                baseCol.a = alpha;

                mat.SetColor("_BaseColor", baseCol);
                mat.SetColor("_Color", baseCol);
                mat.SetTexture("_BaseMap", albedoMap);
                if (albedoMap != null) mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));

                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetTexture("_MetallicGlossMap", msMap);
                if (msMap != null)
                {
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetTextureScale("_MetallicGlossMap", new Vector2(tiling, tiling));
                }
                else
                {
                    mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                }

                if (normalMap != null)
                {
                    mat.SetTexture("_BumpMap", normalMap);
                    mat.SetFloat("_BumpScale", bumpScale);
                    mat.EnableKeyword("_NORMALMAP");
                    mat.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
                }
                else
                {
                    mat.SetTexture("_BumpMap", null);
                    mat.DisableKeyword("_NORMALMAP");
                }

                if (!string.IsNullOrEmpty(emissionHex) && emissionMult > 0f && ColorUtility.TryParseHtmlString(emissionHex, out Color emCol))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emCol * emissionMult);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }

                if (transparent)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
                else
                {
                    mat.SetFloat("_Surface", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                    mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    mat.SetFloat("_ZWrite", 1f);
                    mat.SetOverrideTag("RenderType", "Opaque");
                    mat.renderQueue = -1;
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }

                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                dict[name] = mat;
                return mat;
            }

            // Pixar-Fixiki Stylized PBR Material Library
            Make("M_Hero_CeramicWhite",   "#E9EFF5", 0.04f, 0.66f, texPlastN,  0.22f, texPlastMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_SlateDark",      "#252D38", 0.22f, 0.56f, texPlastN,  0.28f, null,       null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_RubberGrip",     "#1A1F26", 0.00f, 0.26f, texRubberN, 0.72f, texRubberMS,null, null, 0f, false, 1f, 2.2f);
            Make("M_Hero_CyanAccent",     "#18BFE8", 0.10f, 0.68f, texPlastN,  0.18f, texPlastMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_CyanGlow",       "#24DCFF", 0.00f, 0.80f, null,       0.00f, null,       null, "#24DCFF", 2.2f);
            Make("M_Hero_OrangeAccent",   "#F2681A", 0.05f, 0.64f, texPlastN,  0.22f, texPlastMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_BlueAccent",     "#1F6FE5", 0.05f, 0.64f, texPlastN,  0.22f, texPlastMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_YellowAccent",   "#F5C024", 0.08f, 0.62f, texPlastN,  0.20f, texPlastMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_Copper",         "#DC7A3C", 0.92f, 0.74f, texMetalN,  0.26f, texMetalMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_Brass",          "#DFB145", 0.92f, 0.72f, texMetalN,  0.24f, texMetalMS, null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_BrushedSteel",   "#C8D2DC", 0.92f, 0.76f, texMetalN,  0.32f, texMetalMS, null, null, 0f, false, 1f, 2.2f);
            Make("M_Hero_ChromeMirror",   "#E8EFF6", 0.98f, 0.94f, null,       0.00f, null);
            Make("M_Hero_DarkOxideMetal", "#3C4450", 0.86f, 0.64f, texMetalN,  0.30f, null,       null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_OledGlass",      "#08111A", 0.12f, 0.94f, null,       0.00f, null);
            Make("M_Hero_ClearAcrylic",   "#B8E6FA", 0.04f, 0.92f, null,       0.00f, null,       null, null, 0f, true, 0.34f);
            Make("M_Hero_BristleCyan",    "#6FDDF5", 0.00f, 0.38f, texNylonN,  0.35f, null,       null, null, 0f, false, 1f, 3.0f);
            Make("M_Hero_IronTipHot",     "#D49B6A", 0.88f, 0.74f, texMetalN,  0.20f, null,       null, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_FlashlightLens", "#FFF5D6", 0.00f, 0.88f, null,       0.00f, null,       null, "#FFEFA8", 1.35f);
            Make("M_Hero_AntennaOrb",     "#30E2FF", 0.05f, 0.85f, null,       0.00f, null,       null, "#30E2FF", 1.8f);
            Make("M_Hero_AmberLED",       "#FF9822", 0.00f, 0.80f, null,       0.00f, null,       null, "#FF9822", 2.0f);
            Make("M_Hero_GreenLED",       "#2CE870", 0.00f, 0.80f, null,       0.00f, null,       null, "#2CE870", 1.8f);
            Make("M_Hero_HoloPuck",       "#24AEE8", 0.15f, 0.72f, null,       0.00f, null,       null, "#1898D8", 0.7f);
            Make("M_Hero_TapeVinylBlue",  "#185BD6", 0.02f, 0.74f, texPlastN,  0.15f, null,       null, null, 0f, false, 1f, 2.5f);
            Make("M_Hero_KraftCardboard", "#FFFFFF", 0.00f, 0.18f, texKraftN,  0.55f, null,  texKraftA, null, 0f, false, 1f, 2.0f);
            Make("M_Hero_FlagBanner",     "#FA841A", 0.02f, 0.44f, texNylonN,  0.42f, null,       null, "#FA841A", 1.2f, false, 1f, 2.4f);

            return dict;
        }

        private static void ConfigureHeroFbxImports(Dictionary<string, Material> mats)
        {
            if (!AssetDatabase.IsValidFolder(ModelsDir)) return;
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsDir });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;

                imp.globalScale = 1f;
                imp.useFileScale = true;
                imp.importBlendShapes = false;
                imp.importCameras = false;
                imp.importLights = false;
                imp.importAnimation = false;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.isReadable = true;
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;

                // Remap every embedded FBX material by exact name to our curated URP/Lit PBR material!
                foreach (var kv in mats)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                    imp.AddRemap(id, kv.Value);
                }

                imp.SaveAndReimport();
            }
        }

        private static void DisablePrimitiveRenderer(Transform parent, string childName)
        {
            Transform t = parent.Find(childName);
            if (t == null) return;
            var mr = t.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;
        }

        private static GameObject ReplaceVisualChild(Transform parent, string fbxFileName, string childName = VisualChildName)
        {
            Transform existing = parent.Find(childName);
            if (existing != null)
            {
                UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }

            string fbxPath = $"{ModelsDir}/{fbxFileName}";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (prefab == null)
            {
                Debug.LogError($"[FixikiBlenderVisualsApplier] Could not load FBX: {fbxPath}");
                return null;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = childName;
            inst.transform.SetParent(parent, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            // Remove any accidental colliders from visual mesh hierarchy so original colliders stay canonical
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            return inst;
        }

        private static void AssignSerializedRenderer(Component comp, string fieldName, Renderer rend)
        {
            if (comp == null || rend == null) return;
            var so = new SerializedObject(comp);
            var prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = rend;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(comp);
            }
            else
            {
                Debug.LogWarning($"[FixikiBlenderVisualsApplier] Property '{fieldName}' not found on {comp.GetType().Name}");
            }
        }

        private static Renderer FindChildRenderer(GameObject root, string containsName)
        {
            if (root == null) return null;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.IndexOf(containsName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return r;
                }
            }
            return null;
        }

        private static Transform FindChildTransform(GameObject root, string containsName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf(containsName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return t;
                }
            }
            return null;
        }

        private static bool ApplyPomogator(Dictionary<string, Material> mats)
        {
            var drone = GameObject.Find("VR_Pomogator_Drone");
            if (drone == null) return false;

            Transform visRoot = drone.transform.Find("Visual_Root");
            if (visRoot == null) return false;

            // Keep Drone_Body's SphereCollider & VRPomogatorSlotButton, Screen_Canvas, Launch_Point, Radial_Menu_Root!
            DisablePrimitiveRenderer(visRoot, "Drone_Body");
            DisablePrimitiveRenderer(visRoot, "Screen_Visor");
            DisablePrimitiveRenderer(visRoot, "Wing_Left");
            DisablePrimitiveRenderer(visRoot, "Wing_Right");
            DisablePrimitiveRenderer(visRoot, "Antenna_Stalk");
            DisablePrimitiveRenderer(visRoot, "Antenna_Tip");

            var inst = ReplaceVisualChild(visRoot, "Pomogator_Drone.fbx");
            if (inst == null) return false;

            // Wire dynamic antennaTipRenderer on VRPomogator to Blender AntennaOrb!
            var pomoComp = drone.GetComponent<VRPomogator>();
            var orbRend = FindChildRenderer(inst, "Pomogator_AntennaOrb");
            AssignSerializedRenderer(pomoComp, "antennaTipRenderer", orbRend);

            // Attach subtle Pixar wing-hover FX
            var fx = inst.GetComponent<VRPomogatorVisualFX>() ?? inst.AddComponent<VRPomogatorVisualFX>();
            fx.Configure(FindChildTransform(inst, "Pomogator_WingLeft"), FindChildTransform(inst, "Pomogator_WingRight"));
            EditorUtility.SetDirty(fx);

            // Upgrade Radial_Slot_*/Disc primitive cylinders to beveled octagonal HoloPuck mesh!
            Mesh puckMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{ModelsDir}/Pomogator_SlotPuck.fbx");
            if (puckMesh == null)
            {
                var puckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Pomogator_SlotPuck.fbx");
                if (puckPrefab != null)
                {
                    var mfP = puckPrefab.GetComponentInChildren<MeshFilter>(true);
                    if (mfP != null) puckMesh = mfP.sharedMesh;
                }
            }

            Transform radialRoot = visRoot.Find("Radial_Menu_Root");
            if (radialRoot != null && puckMesh != null)
            {
                foreach (Transform slotTr in radialRoot)
                {
                    Transform disc = slotTr.Find("Disc");
                    if (disc == null) continue;
                    var mf = disc.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        mf.sharedMesh = puckMesh;
                        disc.localRotation = Quaternion.identity;
                        disc.localScale = Vector3.one;
                        EditorUtility.SetDirty(disc);
                        EditorUtility.SetDirty(mf);
                    }
                }
            }

            Debug.Log("[FixikiBlenderVisualsApplier] Upgraded VR_Pomogator_Drone + radial slot pucks.");
            return true;
        }

        private static bool ApplySolderingIron(Dictionary<string, Material> mats)
        {
            var go = GameObject.Find("VR_Tool_SolderingIron");
            if (go == null) return false;

            // Keep Iron_Grip (transform + BoxCollider + GrabbableChild), Iron_Shaft (CapsuleCollider), Iron_Hot_Tip (SphereCollider), Grip_GrabPoint!
            DisablePrimitiveRenderer(go.transform, "Iron_Grip");
            DisablePrimitiveRenderer(go.transform, "Iron_Shaft");
            DisablePrimitiveRenderer(go.transform, "Iron_Hot_Tip");

            var inst = ReplaceVisualChild(go.transform, "Tool_SolderingIron.fbx");
            if (inst == null) return false;

            var ironComp = go.GetComponent<VRSolderingIron>();
            var tipRend = FindChildRenderer(inst, "SolderingIron_HotTip");
            AssignSerializedRenderer(ironComp, "tipRenderer", tipRend);

            Debug.Log("[FixikiBlenderVisualsApplier] Upgraded VR_Tool_SolderingIron.");
            return true;
        }

        private static bool ApplyVacuumBrush(Dictionary<string, Material> mats)
        {
            var go = GameObject.Find("VR_Tool_VacuumBrush");
            if (go == null) return false;

            // Keep all 4 BoxColliders & Nozzle_Trigger intact!
            DisablePrimitiveRenderer(go.transform, "Vacuum_Handle");
            DisablePrimitiveRenderer(go.transform, "Vacuum_Motor");
            DisablePrimitiveRenderer(go.transform, "Vacuum_Nozzle");
            DisablePrimitiveRenderer(go.transform, "Vacuum_Bristles");

            var inst = ReplaceVisualChild(go.transform, "Tool_VacuumBrush.fbx");
            if (inst == null) return false;

            Debug.Log("[FixikiBlenderVisualsApplier] Upgraded VR_Tool_VacuumBrush.");
            return true;
        }

        private static bool ApplyFlashlight(Dictionary<string, Material> mats)
        {
            var go = GameObject.Find("VR_Tool_Flashlight");
            if (go == null) return false;

            DisablePrimitiveRenderer(go.transform, "Flashlight_Handle");
            DisablePrimitiveRenderer(go.transform, "Flashlight_Head");
            DisablePrimitiveRenderer(go.transform, "Flashlight_Lens");

            var inst = ReplaceVisualChild(go.transform, "Tool_Flashlight.fbx");
            if (inst == null) return false;

            // Disable shadows on flashlight own meshes so it never shadows its own SpotLight
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            var flComp = go.GetComponent<VRFlashlightTool>();
            var lensRend = FindChildRenderer(inst, "Flashlight_LensMesh");
            AssignSerializedRenderer(flComp, "lensRenderer", lensRend);

            Debug.Log("[FixikiBlenderVisualsApplier] Upgraded VR_Tool_Flashlight.");
            return true;
        }

        private static bool ApplyScrewdriver(string goName, string fbxName, string label, Dictionary<string, Material> mats)
        {
            var go = GameObject.Find(goName);
            if (go == null) return false;

            DisablePrimitiveRenderer(go.transform, "Screwdriver_Grip");
            Transform spinPivot = go.transform.Find("Spin_Pivot");
            if (spinPivot != null)
            {
                foreach (Transform ch in spinPivot)
                {
                    var mr = ch.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
            }

            var inst = ReplaceVisualChild(go.transform, fbxName);
            if (inst == null) return false;

            // Move the SpinShaft sub-mesh cleanly under Spin_Pivot so VRScrewdriverTool rotates ONLY shaft+bit!
            if (spinPivot != null)
            {
                Transform oldSpinChild = spinPivot.Find("Blender_SpinShaft");
                if (oldSpinChild != null) UnityEngine.Object.DestroyImmediate(oldSpinChild.gameObject);

                Transform shaftTr = FindChildTransform(inst, "SpinShaft");
                if (shaftTr != null)
                {
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    shaftTr.name = "Blender_SpinShaft";
                    shaftTr.SetParent(spinPivot, false);
                    shaftTr.localPosition = Vector3.zero;
                    shaftTr.localRotation = Quaternion.identity;
                    shaftTr.localScale = Vector3.one;
                }
            }

            Debug.Log($"[FixikiBlenderVisualsApplier] Upgraded {goName}.");
            return true;
        }

        private static bool ApplyElectricalTape(Dictionary<string, Material> mats)
        {
            var go = GameObject.Find("VR_Tool_Tape");
            if (go == null) return false;

            DisablePrimitiveRenderer(go.transform, "Tape_Outer_Roll");
            DisablePrimitiveRenderer(go.transform, "Tape_Inner_Core");
            DisablePrimitiveRenderer(go.transform, "Tape_Tail");

            var inst = ReplaceVisualChild(go.transform, "Tool_ElectricalTape.fbx");
            if (inst == null) return false;

            Debug.Log("[FixikiBlenderVisualsApplier] Upgraded VR_Tool_Tape.");
            return true;
        }

        private static bool ApplyBeaconFlag(Dictionary<string, Material> mats)
        {
            var go = GameObject.Find("VR_Teleport_Beacon_Flag");
            if (go == null) return false;

            // Keep Footprint_Preview, Beacon_Beam, root BoxCollider!
            DisablePrimitiveRenderer(go.transform, "Flag_Base");
            DisablePrimitiveRenderer(go.transform, "Flag_Pole");
            DisablePrimitiveRenderer(go.transform, "Flag_Banner");

            var inst = ReplaceVisualChild(go.transform, "Tool_BeaconFlag.fbx");
            if (inst == null) return false;

            var flagComp = go.GetComponent<VRTeleportBeaconFlag>();
            var bannerRend = FindChildRenderer(inst, "BeaconFlag_Banner");
            AssignSerializedRenderer(flagComp, "bannerRenderer", bannerRend);

            Debug.Log("[FixikiBlenderVisualsApplier] Upgraded VR_Teleport_Beacon_Flag.");
            return true;
        }

        private static void EnsureReflectionProbes()
        {
            // Add clean Box-Projected Reflection Probes so brushed steel, copper, brass, and OLED glass
            // reflect the real PC interior & workshop instead of flat Unity default skybox!
            EnsureProbe("RP_PC_Interior", new Vector3(0f, 6.5f, 0f), new Vector3(58f, 22f, 70f), 1.0f);
            EnsureProbe("RP_Workshop_Room", new Vector3(150f, 1.8f, 0f), new Vector3(10f, 5f, 10f), 0.9f);
        }

        private static void EnsureProbe(string name, Vector3 pos, Vector3 size, float intensity)
        {
            GameObject go = GameObject.Find(name);
            if (go == null)
            {
                go = new GameObject(name);
            }
            go.transform.position = pos;
            var rp = go.GetComponent<ReflectionProbe>() ?? go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            rp.size = size;
            rp.boxProjection = true;
            rp.resolution = 256;
            rp.intensity = intensity;
            rp.clearFlags = ReflectionProbeClearFlags.Skybox;
            EditorUtility.SetDirty(go);
        }

        private static void RenderUnityVerificationPreviews(string outDir)
        {
            Directory.CreateDirectory(outDir);

            // Build a temporary lit showcase stage high above scene (y=500) instantiating the ACTUAL scene hero objects' visual clones
            // AND also capture close-ups of Pomogator & tools in-situ in SampleScene!
            var stageRoot = new GameObject("_Temp_Unity_PreviewStage");
            try
            {
                stageRoot.transform.position = new Vector3(0f, 500f, 0f);

                // Backdrop floor
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.SetParent(stageRoot.transform, false);
                floor.transform.localPosition = new Vector3(0f, -0.22f, 0f);
                floor.transform.localScale = new Vector3(4f, 0.04f, 4f);
                var floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                floorMat.SetColor("_BaseColor", new Color(0.11f, 0.14f, 0.19f));
                floorMat.SetFloat("_Smoothness", 0.35f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

                // Studio key & rim lights
                var keyGo = new GameObject("KeyLight");
                keyGo.transform.SetParent(stageRoot.transform, false);
                keyGo.transform.localPosition = new Vector3(-1.2f, 1.8f, -1.6f);
                keyGo.transform.LookAt(stageRoot.transform.position);
                var keyL = keyGo.AddComponent<Light>();
                keyL.type = LightType.Directional;
                keyL.color = new Color(1.0f, 0.95f, 0.88f);
                keyL.intensity = 1.6f;

                var fillGo = new GameObject("FillLight");
                fillGo.transform.SetParent(stageRoot.transform, false);
                fillGo.transform.localPosition = new Vector3(1.5f, 0.8f, -1.0f);
                var fillL = fillGo.AddComponent<Light>();
                fillL.type = LightType.Point;
                fillL.color = new Color(0.75f, 0.88f, 1.0f);
                fillL.range = 8f;
                fillL.intensity = 4.5f;

                var camGo = new GameObject("PreviewCam");
                camGo.transform.SetParent(stageRoot.transform, false);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.08f, 0.10f, 0.15f, 1f);
                cam.fieldOfView = 34f;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 20f;

                void CaptureGroup(string filename, (string goName, Vector3 pos, Vector3 euler, float scale)[] items, Vector3 camPos, Vector3 lookAt)
                {
                    var clones = new List<GameObject>();
                    foreach (var it in items)
                    {
                        var src = GameObject.Find(it.goName);
                        if (src == null) continue;
                        var cl = UnityEngine.Object.Instantiate(src, stageRoot.transform);
                        foreach (var mb in cl.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
                        foreach (var rb in cl.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(rb);
                        cl.transform.localPosition = it.pos;
                        cl.transform.localRotation = Quaternion.Euler(it.euler);
                        cl.transform.localScale = Vector3.one * it.scale;
                        cl.SetActive(true);
                        clones.Add(cl);
                    }

                    camGo.transform.localPosition = camPos;
                    camGo.transform.LookAt(stageRoot.transform.TransformPoint(lookAt));

                    int w = 1280, h = 720;
                    var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, filename), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    RenderTexture.active = null;
                    UnityEngine.Object.DestroyImmediate(rt);
                    UnityEngine.Object.DestroyImmediate(tex);

                    foreach (var cl in clones) UnityEngine.Object.DestroyImmediate(cl);
                }

                CaptureGroup(
                    "unity_urp_batch_a.png",
                    new[]
                    {
                        ("VR_Pomogator_Drone",    new Vector3(-0.52f, 0.02f, 0.0f), new Vector3(0f, 20f, 0f), 1.0f),
                        ("VR_Tool_SolderingIron", new Vector3(-0.14f, 0.00f, -0.10f), new Vector3(-28f, 35f, 0f), 1.0f),
                        ("VR_Tool_VacuumBrush",   new Vector3( 0.22f, 0.00f, -0.08f), new Vector3(-20f, 32f, 0f), 1.0f),
                        ("VR_Tool_Flashlight",    new Vector3( 0.56f, 0.02f,  0.02f), new Vector3(-22f, 36f, 0f), 1.0f),
                    },
                    new Vector3(0.02f, 0.42f, -1.65f),
                    new Vector3(0.02f, 0.02f, 0.0f)
                );

                CaptureGroup(
                    "unity_urp_batch_b.png",
                    new[]
                    {
                        ("VR_Tool_CrossScrewdriver", new Vector3(-0.52f, 0.14f, 0.0f), new Vector3(-35f, 30f, 0f), 1.0f),
                        ("VR_Tool_StarScrewdriver",  new Vector3(-0.18f, 0.14f, 0.0f), new Vector3(-35f, 30f, 0f), 1.0f),
                        ("VR_Tool_Tape",             new Vector3( 0.16f, 0.04f, 0.0f), new Vector3(-18f, 25f, 0f), 1.0f),
                        ("VR_Teleport_Beacon_Flag",  new Vector3( 0.50f, -0.18f, 0.06f), new Vector3(0f, 18f, 0f), 0.44f),
                    },
                    new Vector3(0.02f, 0.48f, -1.75f),
                    new Vector3(0.02f, 0.08f, 0.0f)
                );

                UnityEngine.Object.DestroyImmediate(floorMat);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stageRoot);
            }

            Debug.Log($"[FixikiBlenderVisualsApplier] Rendered Unity URP verification PNGs to {outDir}");
        }
    }
}
