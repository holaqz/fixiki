using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using BNG;
using MicroRepair.VR;

namespace MicroRepair.Editor
{
    /// <summary>
    /// Unified idempotent Unity 6 URP visual upgrade pipeline for Fixiki (main branch):
    /// - Stage 1: Pomogator Drone (+ radial holo-pucks & wing FX) + all 7 VR handheld tools
    /// - Stage 2: Capacitors (healthy/broken), Glass Fuses (5A/10A/16A), Golden Transistors,
    ///            Giant & Macro RAM Sticks, 8-Pin & 4-Pin Power Plugs, 10 Curved 7-Blade Fan Rotors,
    ///            Engineer Workbench & Reverse Teleport Portal
    /// - Stage 3: Seamless PBR Motherboard PCB (Albedo/Normal/MetallicSmoothness), Reflection Probes,
    ///            and Pixar-Fixiki ACES/Bloom/ColorAdjustments URP Volume polish.
    /// Non-destructive: preserves 100% of existing colliders, GrabPoints, SnapZones, triggers, and scripts.
    /// </summary>
    public static class FixikiBlenderVisualsApplier
    {
        private const string HeroModelsDir = "Assets/Models/HeroTools";
        private const string Stage2ModelsDir = "Assets/Models/Stage2Parts";
        private const string ResourceModelsDir = "Assets/Resources/Models";
        private const string HeroTexturesDir = "Assets/Textures/HeroTools";
        private const string MoboTexturesDir = "Assets/Textures/Motherboard";
        private const string EnvTexturesDir  = "Assets/Textures/Environment";
        private const string TexturedMeshesDir = "Assets/Meshes/Textured";
        private const string MaterialsDir = "Assets/Materials/HeroTools";
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private const string HubScenePath = "Assets/Scenes/HubScene.unity";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string VisualChildName = "Blender_Hero_Visual";

        [MenuItem("Tools/MicroRepair/🎨 Применить все Blender-улучшения (Этапы 1–3)", false, 20)]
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

            ConfigureTextureFolder(HeroTexturesDir);
            ConfigureTextureFolder(MoboTexturesDir);
            ConfigureTextureFolder(EnvTexturesDir);
            var mats = BuildOrUpdatePbrMaterials();
            ConfigureFbxFolder(HeroModelsDir, mats);
            ConfigureFbxFolder(Stage2ModelsDir, mats);
            ConfigureFbxFolder(ResourceModelsDir, mats);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Stage 1: Hero Companion & 7 VR Tools
            int s1 = 0;
            if (ApplyPomogator(mats)) s1++;
            if (ApplySolderingIron()) s1++;
            if (ApplyVacuumBrush()) s1++;
            if (ApplyFlashlight()) s1++;
            if (ApplyScrewdriver("VR_Tool_CrossScrewdriver", "Tool_Screwdriver_Cross.fbx")) s1++;
            if (ApplyScrewdriver("VR_Tool_StarScrewdriver", "Tool_Screwdriver_Star.fbx")) s1++;
            if (ApplyElectricalTape()) s1++;
            if (ApplyBeaconFlag()) s1++;

            // Stage 2: Repair Parts, Collectibles, Fans & Stations
            int s2 = 0;
            s2 += ApplyCapacitors();
            s2 += ApplyFuses(mats);
            s2 += ApplyGoldenTransistors();
            s2 += ApplyRamSticks();
            s2 += ApplyPowerPlugs();
            s2 += ApplyFanRotors();
            if (ApplyWorkbench()) s2++;
            if (ApplyReversePortal()) s2++;
            if (ApplyTeleportUrn()) s2++;
            if (ApplyStarChest()) s2++;
            if (ApplyFrayedCable()) s2++;
            if (ApplyRamWinch()) s2++;
            s2 += ApplyMotherboardLandmarks();
            s2 += ApplyPsuInternals(mats);
            s2 += ApplySupplyCapsuleAndPack();
            s2 += ApplyStage8SmallModels(mats);

            // Stage 3-5: Motherboard PCB PBR, Chassis Steel & Daughterboard PBR, Workshop Lighting, Ambient Dust Motes, Probes & ACES
            ApplyMotherboardPcbPbr(mats);
            ApplyChassisBoxUvPbr(mats);
            FixBrokenStandardShadersInActiveScene(mats);
            UpgradeWorkshopLighting();
            EnsureAmbientDustMotes();
            UpgradeVolumePostProcessing();
            EnsureReflectionProbes();

            if (saveScene)
            {
                AssetDatabase.SaveAssets();
                var scene = EditorSceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            Debug.Log($"[FixikiBlenderVisualsApplier] COMPLETE! Stage1={s1}/8 hero tools, Stage2={s2} parts/fans/stations, Stage3=PCB+ACES+Probes.");

            if (renderPreviews && !string.IsNullOrEmpty(previewDir))
            {
                RenderUnityVerificationPreviews(previewDir);
            }

            // Stage 7: Upgrade HubScene.unity (VR Main Menu / Workshop Hub) PBR materials, Gold Trophies, Probe & ACES!
            UpgradeHubScenePbr(saveScene, renderPreviews, previewDir);
            if (saveScene)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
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
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        private static void ConfigureTextureFolder(string dir)
        {
            if (!AssetDatabase.IsValidFolder(dir)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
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
                if (imp.anisoLevel != 8) { imp.anisoLevel = 8; dirty = true; }
                if (imp.maxTextureSize != 2048) { imp.maxTextureSize = 2048; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }
        }

        private static Dictionary<string, Material> BuildOrUpdatePbrMaterials()
        {
            EnsureFolder(MaterialsDir);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");

            var texMetalN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_BrushedMetal_N.png");
            var texMetalMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_BrushedMetal_MS.png");
            var texRubberN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_KnurledRubber_N.png");
            var texRubberMS = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_KnurledRubber_MS.png");
            var texPlastN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_SoftTouchPlastic_N.png");
            var texPlastMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_SoftTouchPlastic_MS.png");
            var texNylonN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_WovenNylon_N.png");
            var texKraftA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_KraftCardboard_A.png");
            var texKraftN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_KraftCardboard_N.png");

            var texPcbA     = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MoboTexturesDir}/T_Motherboard_PCB_A.png");
            var texPcbN     = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MoboTexturesDir}/T_Motherboard_PCB_N.png");
            var texPcbMS    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MoboTexturesDir}/T_Motherboard_PCB_MS.png");

            var texSteelA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_ChassisSteel_A.png");
            var texSteelN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_ChassisSteel_N.png");
            var texSteelMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_ChassisSteel_MS.png");
            var texWoodA    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWood_A.png");
            var texWoodN    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWood_N.png");
            var texWoodMS   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWood_MS.png");
            var texMatA     = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_CuttingMat_A.png");
            var texMatN     = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_CuttingMat_N.png");
            var texWallA    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWall_A.png");
            var texWallN    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWall_N.png");
            var texWallMS   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWall_MS.png");
            var texFloorA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopFloor_A.png");
            var texFloorN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopFloor_N.png");
            var texFloorMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopFloor_MS.png");
            var texSubPcbA  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_DaughterboardPCB_A.png");
            var texSubPcbN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_DaughterboardPCB_N.png");
            var texSubPcbMS = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_DaughterboardPCB_MS.png");
            var texBraidA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_BraidedCable_A.png");
            var texBraidN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_BraidedCable_N.png");
            var texBraidMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_BraidedCable_MS.png");
            var texHazA     = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_PsuHazardSteel_A.png");
            var texHazN     = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_PsuHazardSteel_N.png");
            var texHazMS    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_PsuHazardSteel_MS.png");

            var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material Make(
                string name, string hex, float metallic, float smoothness,
                Texture2D normalMap = null, float bumpScale = 0.35f,
                Texture2D msMap = null, Texture2D albedoMap = null,
                string emissionHex = null, float emissionMult = 0f,
                bool transparent = false, float alpha = 1f, Vector2? tiling = null,
                bool allowMpbEmission = false)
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

                Vector2 tile = tiling ?? Vector2.one;
                ColorUtility.TryParseHtmlString(hex, out Color baseCol);
                baseCol.a = alpha;

                mat.SetColor("_BaseColor", baseCol);
                mat.SetColor("_Color", baseCol);
                mat.SetTexture("_BaseMap", albedoMap);
                if (albedoMap != null) mat.SetTextureScale("_BaseMap", tile);

                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetTexture("_MetallicGlossMap", msMap);
                if (msMap != null)
                {
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetTextureScale("_MetallicGlossMap", tile);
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
                    mat.SetTextureScale("_BumpMap", tile);
                }
                else
                {
                    mat.SetTexture("_BumpMap", null);
                    mat.DisableKeyword("_NORMALMAP");
                }

                if (!string.IsNullOrEmpty(emissionHex) && emissionMult > 0f && ColorUtility.TryParseHtmlString(emissionHex, out Color emCol))
                {
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emCol * emissionMult);
                }
                else if (allowMpbEmission)
                {
                    // Keeps _EmissionColor black at rest while allowing URP MaterialPropertyBlock emission highlights!
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
                else
                {
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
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

            Vector2 t2 = new Vector2(2f, 2f);
            // Core Stage 1 & 2 Stylized PBR Library
            Make("M_Hero_CeramicWhite",   "#E9EFF5", 0.04f, 0.66f, texPlastN,  0.22f, texPlastMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_SlateDark",      "#252D38", 0.22f, 0.56f, texPlastN,  0.28f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_RubberGrip",     "#1A1F26", 0.00f, 0.26f, texRubberN, 0.72f, texRubberMS,null, null, 0f, false, 1f, new Vector2(2.2f, 2.2f));
            Make("M_Hero_CyanAccent",     "#18BFE8", 0.10f, 0.68f, texPlastN,  0.18f, texPlastMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_CyanGlow",       "#24DCFF", 0.00f, 0.80f, null,       0.00f, null,       null, "#24DCFF", 2.0f);
            Make("M_Hero_OrangeAccent",   "#F2681A", 0.05f, 0.64f, texPlastN,  0.22f, texPlastMS, null, null, 0f, false, 1f, t2, allowMpbEmission: true);
            Make("M_Hero_BlueAccent",     "#1F6FE5", 0.05f, 0.64f, texPlastN,  0.22f, texPlastMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_YellowAccent",   "#F5C024", 0.08f, 0.62f, texPlastN,  0.20f, texPlastMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_RedAccent",      "#E63228", 0.08f, 0.64f, texPlastN,  0.20f, texPlastMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_Copper",         "#DC7A3C", 0.92f, 0.74f, texMetalN,  0.26f, texMetalMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_Brass",          "#DFB145", 0.92f, 0.72f, texMetalN,  0.24f, texMetalMS, null, null, 0f, false, 1f, t2);
            Make("M_Hero_Gold24K",        "#FFCE38", 0.96f, 0.84f, texMetalN,  0.14f, null,       null, "#FFB81C", 0.25f, false, 1f, t2);
            Make("M_Hero_BrushedSteel",   "#C8D2DC", 0.92f, 0.76f, texMetalN,  0.32f, texMetalMS, null, null, 0f, false, 1f, new Vector2(2.2f, 2.2f));
            Make("M_Hero_FanBlade",       "#46566A", 0.42f, 0.66f, texMetalN,  0.22f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_ChromeMirror",   "#E8EFF6", 0.98f, 0.94f, null,       0.00f, null);
            Make("M_Hero_DarkOxideMetal", "#3C4450", 0.86f, 0.64f, texMetalN,  0.30f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_OledGlass",      "#08111A", 0.12f, 0.94f, null,       0.00f, null);
            Make("M_Hero_ClearAcrylic",   "#B8E6FA", 0.04f, 0.94f, null,       0.00f, null,       null, null, 0f, true, 0.22f);
            Make("M_Hero_FuseGlass",      "#C6ECFA", 0.04f, 0.94f, null,       0.00f, null,       null, null, 0f, true, 0.38f);
            Make("M_Hero_FuseGlassBlown", "#24201E", 0.06f, 0.78f, null,       0.00f, null,       null, null, 0f, true, 0.72f);
            Make("M_Hero_DustFuzz",       "#A29E96", 0.00f, 0.08f, texNylonN,  0.65f, null,       null, null, 0f, false, 1f, new Vector2(3f, 3f));
            Make("M_Hero_DustLintDark",   "#76736C", 0.00f, 0.06f, texNylonN,  0.70f, null,       null, null, 0f, false, 1f, new Vector2(3f, 3f));
            Make("M_Hero_CobwebSilk",     "#DDE2DC", 0.00f, 0.18f, texNylonN,  0.40f, null,       null, null, 0f, true, 0.80f, new Vector2(3f, 3f));
            Make("M_Hero_BristleCyan",    "#6FDDF5", 0.00f, 0.38f, texNylonN,  0.35f, null,       null, null, 0f, false, 1f, new Vector2(3f, 3f));
            Make("M_Hero_IronTipHot",     "#D49B6A", 0.88f, 0.74f, texMetalN,  0.20f, null,       null, null, 0f, false, 1f, t2, allowMpbEmission: true);
            Make("M_Hero_FlashlightLens", "#FFF5D6", 0.00f, 0.88f, null,       0.00f, null,       null, "#FFEFA8", 1.35f);
            Make("M_Hero_AntennaOrb",     "#30E2FF", 0.05f, 0.85f, null,       0.00f, null,       null, "#30E2FF", 1.8f);
            Make("M_Hero_AmberLED",       "#FF9822", 0.00f, 0.80f, null,       0.00f, null,       null, "#FF9822", 2.0f);
            Make("M_Hero_GreenLED",       "#2CE870", 0.00f, 0.80f, null,       0.00f, null,       null, "#2CE870", 1.8f);
            Make("M_Hero_HoloPuck",       "#24AEE8", 0.15f, 0.72f, null,       0.00f, null,       null, "#1898D8", 0.7f);
            Make("M_Hero_TapeVinylBlue",  "#185BD6", 0.02f, 0.74f, texPlastN,  0.15f, null,       null, null, 0f, false, 1f, new Vector2(2.5f, 2.5f));
            Make("M_Hero_KraftCardboard", "#FFFFFF", 0.00f, 0.18f, texKraftN,  0.55f, null,  texKraftA, null, 0f, false, 1f, t2);
            Make("M_Hero_FlagBanner",     "#FA841A", 0.02f, 0.44f, texNylonN,  0.42f, null,       null, "#FA841A", 1.2f, false, 1f, new Vector2(2.4f, 2.4f));

            // Stage 2 specific materials
            Make("M_Hero_CapSleeveBlue",  "#1A4FA8", 0.36f, 0.70f, texPlastN,  0.18f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_CapCharred",     "#22252C", 0.24f, 0.42f, texPlastN,  0.40f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_CapOozeCrust",   "#6E4420", 0.02f, 0.22f, texKraftN,  0.65f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_RamPcbDark",     "#183E30", 0.12f, 0.62f, texPlastN,  0.20f, null,       null, null, 0f, false, 1f, t2);
            Make("M_Hero_PortalOrange",   "#FF7B1C", 0.05f, 0.76f, null,       0.00f, null,       null, "#FF6E12", 2.2f);
            Make("M_Hero_EsdMatTeal",     "#FFFFFF", 0.00f, 0.26f, texMatN,    0.25f, null,       texMatA,   null, 0f, false, 1f, new Vector2(1f, 1f));
            Make("M_Hero_WoodWarm",       "#9E7048", 0.00f, 0.38f, texKraftN,  0.32f, null,       null, null, 0f, false, 1f, new Vector2(2f, 4f));

            // Stage 3 Motherboard PCB PBR Material (4:5 exact aspect tiling across 160x200 board!)
            Make("M_Hero_MotherboardPCB", "#FFFFFF", 0.85f, 0.76f, texPcbN,    0.72f, texPcbMS, texPcbA, null, 0f, false, 1f, new Vector2(4f, 5f));

            // Stage 4B-5 Whole-Project Seamless Environment PBR Materials
            Make("M_Env_ChassisSteel",    "#FFFFFF", 0.78f, 0.56f, texSteelN,  0.55f, texSteelMS, texSteelA, null, 0f, false, 1f, Vector2.one);
            Make("M_Env_WorkshopWood",    "#FFFFFF", 0.00f, 0.48f, texWoodN,   0.48f, texWoodMS,  texWoodA,  null, 0f, false, 1f, Vector2.one);
            Make("M_Env_CuttingMat",      "#FFFFFF", 0.00f, 0.24f, texMatN,    0.25f, null,       texMatA,   null, 0f, false, 1f, Vector2.one);
            Make("M_Env_WorkshopWall",    "#FFFFFF", 0.00f, 0.22f, texWallN,   0.45f, texWallMS,  texWallA,  null, 0f, false, 1f, Vector2.one);
            Make("M_Env_WorkshopFloor",   "#FFFFFF", 0.00f, 0.44f, texFloorN,  0.52f, texFloorMS, texFloorA, null, 0f, false, 1f, Vector2.one);
            Make("M_Env_DaughterboardPCB","#FFFFFF", 0.78f, 0.72f, texSubPcbN, 0.65f, texSubPcbMS,texSubPcbA,null, 0f, false, 1f, Vector2.one);
            Make("M_Env_BraidedCable",    "#FFFFFF", 0.25f, 0.45f, texBraidN,  0.70f, texBraidMS, texBraidA, null, 0f, false, 1f, Vector2.one);
            Make("M_Env_PsuHazardSteel",  "#FFFFFF", 0.35f, 0.50f, texHazN,    0.55f, texHazMS,   texHazA,   null, 0f, false, 1f, Vector2.one);

            return dict;
        }

        private static void ConfigureFbxFolder(string dir, Dictionary<string, Material> mats)
        {
            if (!AssetDatabase.IsValidFolder(dir)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { dir }))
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

                foreach (var kv in mats)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                    imp.AddRemap(id, kv.Value);
                }

                imp.SaveAndReimport();
            }
        }

        private static GameObject FindObjectEvenIfInactive(string name)
        {
            var active = GameObject.Find(name);
            if (active != null) return active;
            foreach (var tr in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tr != null && tr.name == name) return tr.gameObject;
            }
            return null;
        }

        private static void DisablePrimitiveRenderer(Transform parent, string childName)
        {
            Transform t = parent.Find(childName);
            if (t == null) return;
            var mr = t.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;
        }

        private static void DisableOwnRenderer(GameObject go)
        {
            if (go == null) return;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;
        }

        private static GameObject ReplaceVisualChild(Transform parent, string fbxFullPath, string childName = VisualChildName)
        {
            Transform existing = parent.Find(childName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxFullPath);
            if (prefab == null)
            {
                Debug.LogError($"[FixikiBlenderVisualsApplier] Could not load FBX: {fbxFullPath}");
                return null;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = childName;
            inst.transform.SetParent(parent, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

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
        }

        private static Renderer FindChildRenderer(GameObject root, string containsName)
        {
            if (root == null) return null;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.IndexOf(containsName, StringComparison.OrdinalIgnoreCase) >= 0) return r;
            }
            return null;
        }

        private static Transform FindChildTransform(GameObject root, string containsName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf(containsName, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            }
            return null;
        }

        private static Mesh LoadFirstMeshFromFbx(string fbxPath, string nameContains = null)
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is Mesh m)
                {
                    if (string.IsNullOrEmpty(nameContains) || m.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return m;
                    }
                }
            }
            return null;
        }

        // ==================== STAGE 1 ====================
        private static bool ApplyPomogator(Dictionary<string, Material> mats)
        {
            var drone = FindObjectEvenIfInactive("VR_Pomogator_Drone");
            if (drone == null) return false;
            Transform visRoot = drone.transform.Find("Visual_Root");
            if (visRoot == null) return false;

            DisablePrimitiveRenderer(visRoot, "Drone_Body");
            DisablePrimitiveRenderer(visRoot, "Screen_Visor");
            DisablePrimitiveRenderer(visRoot, "Wing_Left");
            DisablePrimitiveRenderer(visRoot, "Wing_Right");
            DisablePrimitiveRenderer(visRoot, "Antenna_Stalk");
            DisablePrimitiveRenderer(visRoot, "Antenna_Tip");

            var inst = ReplaceVisualChild(visRoot, $"{HeroModelsDir}/Pomogator_Drone.fbx");
            if (inst == null) return false;

            var pomoComp = drone.GetComponent<VRPomogator>();
            AssignSerializedRenderer(pomoComp, "antennaTipRenderer", FindChildRenderer(inst, "Pomogator_AntennaOrb"));

            var fx = inst.GetComponent<VRPomogatorVisualFX>();
            if (fx == null) fx = inst.AddComponent<VRPomogatorVisualFX>();
            fx.Configure(FindChildTransform(inst, "Pomogator_WingLeft"), FindChildTransform(inst, "Pomogator_WingRight"));
            EditorUtility.SetDirty(fx);

            Mesh puckMesh = LoadFirstMeshFromFbx($"{HeroModelsDir}/Pomogator_SlotPuck.fbx");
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
            return true;
        }

        private static bool ApplySolderingIron()
        {
            var go = FindObjectEvenIfInactive("VR_Tool_SolderingIron");
            if (go == null) return false;
            DisablePrimitiveRenderer(go.transform, "Iron_Grip");
            DisablePrimitiveRenderer(go.transform, "Iron_Shaft");
            DisablePrimitiveRenderer(go.transform, "Iron_Hot_Tip");

            var inst = ReplaceVisualChild(go.transform, $"{HeroModelsDir}/Tool_SolderingIron.fbx");
            if (inst == null) return false;
            AssignSerializedRenderer(go.GetComponent<VRSolderingIron>(), "tipRenderer", FindChildRenderer(inst, "SolderingIron_HotTip"));
            return true;
        }

        private static bool ApplyVacuumBrush()
        {
            var go = FindObjectEvenIfInactive("VR_Tool_VacuumBrush");
            if (go == null) return false;
            DisablePrimitiveRenderer(go.transform, "Vacuum_Handle");
            DisablePrimitiveRenderer(go.transform, "Vacuum_Motor");
            DisablePrimitiveRenderer(go.transform, "Vacuum_Nozzle");
            DisablePrimitiveRenderer(go.transform, "Vacuum_Bristles");
            return ReplaceVisualChild(go.transform, $"{HeroModelsDir}/Tool_VacuumBrush.fbx") != null;
        }

        private static bool ApplyFlashlight()
        {
            var go = FindObjectEvenIfInactive("VR_Tool_Flashlight");
            if (go == null) return false;
            DisablePrimitiveRenderer(go.transform, "Flashlight_Handle");
            DisablePrimitiveRenderer(go.transform, "Flashlight_Head");
            DisablePrimitiveRenderer(go.transform, "Flashlight_Lens");

            var inst = ReplaceVisualChild(go.transform, $"{HeroModelsDir}/Tool_Flashlight.fbx");
            if (inst == null) return false;
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            AssignSerializedRenderer(go.GetComponent<VRFlashlightTool>(), "lensRenderer", FindChildRenderer(inst, "Flashlight_LensMesh"));
            return true;
        }

        private static bool ApplyScrewdriver(string goName, string fbxName)
        {
            var go = FindObjectEvenIfInactive(goName);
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

            var inst = ReplaceVisualChild(go.transform, $"{HeroModelsDir}/{fbxName}");
            if (inst == null) return false;

            if (spinPivot != null)
            {
                Transform oldSpin = spinPivot.Find("Blender_SpinShaft");
                if (oldSpin != null) UnityEngine.Object.DestroyImmediate(oldSpin.gameObject);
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
            return true;
        }

        private static bool ApplyElectricalTape()
        {
            var go = FindObjectEvenIfInactive("VR_Tool_Tape");
            if (go == null) return false;
            DisablePrimitiveRenderer(go.transform, "Tape_Outer_Roll");
            DisablePrimitiveRenderer(go.transform, "Tape_Inner_Core");
            DisablePrimitiveRenderer(go.transform, "Tape_Tail");
            return ReplaceVisualChild(go.transform, $"{HeroModelsDir}/Tool_ElectricalTape.fbx") != null;
        }

        private static bool ApplyBeaconFlag()
        {
            var go = FindObjectEvenIfInactive("VR_Teleport_Beacon_Flag");
            if (go == null) return false;
            DisablePrimitiveRenderer(go.transform, "Flag_Base");
            DisablePrimitiveRenderer(go.transform, "Flag_Pole");
            DisablePrimitiveRenderer(go.transform, "Flag_Banner");

            var inst = ReplaceVisualChild(go.transform, $"{HeroModelsDir}/Tool_BeaconFlag.fbx");
            if (inst == null) return false;
            AssignSerializedRenderer(go.GetComponent<VRTeleportBeaconFlag>(), "bannerRenderer", FindChildRenderer(inst, "BeaconFlag_Banner"));
            return true;
        }

        // ==================== STAGE 2 ====================
        private static int ApplyCapacitors()
        {
            int count = 0;
            void SwapCap(GameObject capGo, string fbxName)
            {
                if (capGo == null) return;
                DisableOwnRenderer(capGo);
                foreach (Transform ch in capGo.transform)
                {
                    if (ch.name == VisualChildName) continue;
                    if (ch.GetComponent<ParticleSystem>() != null) continue;
                    var mr = ch.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
                if (ReplaceVisualChild(capGo.transform, $"{Stage2ModelsDir}/{fbxName}") != null) count++;
            }

            SwapCap(FindObjectEvenIfInactive("VR_Spare_Capacitor"), "Part_Capacitor_Healthy.fbx");
            var station = FindObjectEvenIfInactive("RepairStation_Capacitor");
            if (station != null)
            {
                Transform newCap = station.transform.Find("New_Capacitor");
                if (newCap != null) SwapCap(newCap.gameObject, "Part_Capacitor_Healthy.fbx");
                Transform brokenCap = station.transform.Find("Broken_Capacitor");
                if (brokenCap != null) SwapCap(brokenCap.gameObject, "Part_Capacitor_Broken.fbx");
            }
            return count;
        }

        private static int ApplyFuses(Dictionary<string, Material> mats)
        {
            int count = 0;
            var fuseSpecs = new[]
            {
                ("VR_Spare_Fuse_5A",       "Part_Fuse_5A.fbx",  "Part_Fuse_Blown_5A.fbx"),
                ("VR_Spare_Fuse_10A",      "Part_Fuse_10A.fbx", "Part_Fuse_Blown_10A.fbx"),
                ("VR_Spare_Fuse_16A",      "Part_Fuse_16A.fbx", "Part_Fuse_Blown_16A.fbx"),
                ("VR_Intact_Fuse_F1_5A",   "Part_Fuse_5A.fbx",  "Part_Fuse_Blown_5A.fbx"),
                ("VR_Intact_Fuse_F2_10A",  "Part_Fuse_10A.fbx", "Part_Fuse_Blown_10A.fbx"),
                ("VR_Intact_Fuse_F3_16A",  "Part_Fuse_16A.fbx", "Part_Fuse_Blown_16A.fbx"),
            };

            foreach (var (goName, fbx, blownFbx) in fuseSpecs)
            {
                var go = FindObjectEvenIfInactive(goName);
                if (go == null) continue;

                DisablePrimitiveRenderer(go.transform, "Cap_Top");
                DisablePrimitiveRenderer(go.transform, "Cap_Bot");

                string fbxPath = $"{Stage2ModelsDir}/{fbx}";
                var inst = ReplaceVisualChild(go.transform, fbxPath);
                if (inst == null) continue;

                // Attach distinct charred BLOWN fuse visual (toggled on automatically by VRFuseItem.SetBlownState(true)!)
                var blownInst = ReplaceVisualChild(go.transform, $"{Stage2ModelsDir}/{blownFbx}", "Blender_Blown_Visual");
                if (blownInst != null)
                {
                    var fi = go.GetComponent<VRFuseItem>();
                    bool blown = fi != null && fi.IsBlown;
                    blownInst.SetActive(blown);
                    inst.SetActive(!blown);
                }

                // Keep existing Fuse_Glass GameObject for healthy glass tint fallback
                Transform origGlass = go.transform.Find("Fuse_Glass");
                var blenderGlassRend = FindChildRenderer(inst, "_Glass");
                if (origGlass != null && blenderGlassRend != null)
                {
                    var bmf = blenderGlassRend.GetComponent<MeshFilter>();
                    var omf = origGlass.GetComponent<MeshFilter>();
                    var omr = origGlass.GetComponent<MeshRenderer>();
                    if (bmf != null && omf != null && omr != null)
                    {
                        omf.sharedMesh = bmf.sharedMesh;
                        if (mats.TryGetValue("M_Hero_FuseGlass", out var gMat)) omr.sharedMaterial = gMat;
                        origGlass.localPosition = Vector3.zero;
                        origGlass.localRotation = Quaternion.identity;
                        origGlass.localScale = Vector3.one;
                        omr.enabled = inst.activeSelf;
                        blenderGlassRend.enabled = false;
                        EditorUtility.SetDirty(origGlass);
                    }
                }
                count++;
            }

            // Upgrade Old_Fuse_Visual & Clip_Top / Clip_Bottom inside Fuse_Slot_F1/F2/F3!
            var slotSpecs = new[]
            {
                ("Fuse_Slot_F1", "Part_Fuse_5A.fbx",  "Part_Fuse_Blown_5A.fbx"),
                ("Fuse_Slot_F2", "Part_Fuse_10A.fbx", "Part_Fuse_Blown_10A.fbx"),
                ("Fuse_Slot_F3", "Part_Fuse_16A.fbx", "Part_Fuse_Blown_16A.fbx"),
            };
            foreach (var (slotName, healthyFbx, blownFbx) in slotSpecs)
            {
                var slotGo = FindObjectEvenIfInactive(slotName);
                if (slotGo == null) continue;

                Transform oldVis = slotGo.transform.Find("Old_Fuse_Visual");
                if (oldVis != null)
                {
                    DisablePrimitiveRenderer(oldVis, "Fuse_Glass");
                    DisablePrimitiveRenderer(oldVis, "Fuse_Cap_Top");
                    DisablePrimitiveRenderer(oldVis, "Fuse_Cap_Bot");
                    var hInst = ReplaceVisualChild(oldVis, $"{Stage2ModelsDir}/{healthyFbx}", VisualChildName);
                    var bInst = ReplaceVisualChild(oldVis, $"{Stage2ModelsDir}/{blownFbx}", "Blender_Blown_Visual");
                    if (bInst != null && hInst != null)
                    {
                        // Default edit state: F2 shows blown, F1/F3 show healthy; VRFuseSlot.RefreshVisuals toggles live at runtime!
                        bool defaultBlown = slotName == "Fuse_Slot_F2";
                        hInst.SetActive(!defaultBlown);
                        bInst.SetActive(defaultBlown);
                        count++;
                    }
                }

                // Sculpted spring-copper fuse retention clips on Clip_Top / Clip_Bottom!
                foreach (string clipName in new[] { "Clip_Top", "Clip_Bottom" })
                {
                    Transform clipTr = slotGo.transform.Find(clipName);
                    if (clipTr == null) continue;
                    DisableOwnRenderer(clipTr.gameObject);
                    var clipInst = ReplaceVisualChild(clipTr, $"{Stage2ModelsDir}/Part_FuseClip_Hardware.fbx");
                    if (clipInst != null)
                    {
                        // Cancel non-uniform scale (0.24, 0.12, 0.14) so sculpted clip keeps exact true proportions!
                        Vector3 ps = clipTr.localScale;
                        clipInst.transform.localScale = new Vector3(
                            1f / Mathf.Max(0.01f, ps.x),
                            1f / Mathf.Max(0.01f, ps.y),
                            1f / Mathf.Max(0.01f, ps.z));
                        count++;
                    }
                }
            }
            return count;
        }

        private static int ApplyGoldenTransistors()
        {
            int count = 0;
            foreach (string name in new[] { "Golden_Transistor_0", "Golden_Transistor_1", "Golden_Transistor_2" })
            {
                var go = FindObjectEvenIfInactive(name);
                if (go == null) continue;
                Transform visRoot = go.transform.Find("Visual_Root");
                if (visRoot == null) continue;
                foreach (Transform ch in visRoot)
                {
                    if (ch.name == VisualChildName) continue;
                    var mr = ch.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
                if (ReplaceVisualChild(visRoot, $"{Stage2ModelsDir}/Part_GoldenTransistor.fbx") != null) count++;
            }
            return count;
        }

        private static int ApplyRamSticks()
        {
            int count = 0;
            var giantRam = FindObjectEvenIfInactive("VR_RAM_Stick_Repair");
            if (giantRam != null)
            {
                DisablePrimitiveRenderer(giantRam.transform, "RAM_Heatsink_Body");
                DisablePrimitiveRenderer(giantRam.transform, "RAM_Top_Spine");
                DisablePrimitiveRenderer(giantRam.transform, "RAM_Gold_Contacts");
                DisablePrimitiveRenderer(giantRam.transform, "RAM_Visual_Merged");
                var ramVis = ReplaceVisualChild(giantRam.transform, $"{Stage2ModelsDir}/Part_RAM_Stick_Giant.fbx");
                if (ramVis != null)
                {
                    // Match installed RAM height & length in Landmark_RamSlotsArea (flush top spine & seated gold pins)
                    ramVis.transform.localPosition = new Vector3(0f, -1.02f, 0f);
                    ramVis.transform.localScale = new Vector3(1.10f, 1.38f, 1.10f);
                    count++;
                }
            }

            var macroRam = FindObjectEvenIfInactive("Macro_RAM_Stick");
            if (macroRam != null)
            {
                DisablePrimitiveRenderer(macroRam.transform, "RAM_Visual_Merged");
                if (ReplaceVisualChild(macroRam.transform, $"{Stage2ModelsDir}/Part_RAM_Stick_Macro.fbx") != null) count++;
            }
            return count;
        }

        private static int ApplyPowerPlugs()
        {
            int count = 0;
            var p8 = FindObjectEvenIfInactive("VR_GPU_8Pin_Plug");
            if (p8 != null)
            {
                DisablePrimitiveRenderer(p8.transform, "Plug_Body");
                DisablePrimitiveRenderer(p8.transform, "Plug_Latch");
                if (ReplaceVisualChild(p8.transform, $"{Stage2ModelsDir}/Part_GPU_8Pin_Plug.fbx") != null) count++;
            }

            var p4 = FindObjectEvenIfInactive("VR_Upper_4Pin_Plug");
            if (p4 != null)
            {
                DisablePrimitiveRenderer(p4.transform, "Aux_Plug_Body");
                DisablePrimitiveRenderer(p4.transform, "Aux_Plug_Latch");
                if (ReplaceVisualChild(p4.transform, $"{Stage2ModelsDir}/Part_Upper_4Pin_Plug.fbx") != null) count++;
            }
            return count;
        }

        private static int ApplyFanRotors()
        {
            int count = 0;
            var fans = UnityEngine.Object.FindObjectsByType<FanRotator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var fan in fans)
            {
                if (fan == null) continue;
                DisableOwnRenderer(fan.gameObject);
                if (ReplaceVisualChild(fan.transform, $"{Stage2ModelsDir}/Part_FanRotor_120mm.fbx") != null) count++;
            }
            return count;
        }

        private static bool ApplyWorkbench()
        {
            var wb = FindObjectEvenIfInactive("VR_Repair_Workbench");
            if (wb == null) return false;
            DisablePrimitiveRenderer(wb.transform, "Workbench_Frame");
            return ReplaceVisualChild(wb.transform, $"{Stage2ModelsDir}/Station_Workbench.fbx") != null;
        }

        private static bool ApplyReversePortal()
        {
            var portal = FindObjectEvenIfInactive("VR_Reverse_Teleport_Portal");
            if (portal == null) return false;
            DisablePrimitiveRenderer(portal.transform, "Portal_Base");
            DisablePrimitiveRenderer(portal.transform, "Portal_Ring");
            var inst = ReplaceVisualChild(portal.transform, $"{Stage2ModelsDir}/Station_ReversePortal.fbx");
            if (inst == null) return false;
            AssignSerializedRenderer(portal.GetComponent<VRReverseTeleportPortal>(), "portalRingRenderer", FindChildRenderer(inst, "ReversePortal_Ring"));
            return true;
        }

        private static bool ApplyTeleportUrn()
        {
            var urn = FindObjectEvenIfInactive("Macro_Teleport_Urn");
            if (urn == null) return false;
            Transform shell = urn.transform.Find("Urn_Hollow_Shell");
            if (shell != null)
            {
                foreach (var mr in shell.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = false;
            }
            DisablePrimitiveRenderer(urn.transform, "Urn_Portal_Ring");
            DisablePrimitiveRenderer(urn.transform, "Urn_Body");
            var inst = ReplaceVisualChild(urn.transform, $"{Stage2ModelsDir}/Station_TeleportUrn.fbx");
            if (inst == null) return false;
            AssignSerializedRenderer(urn.GetComponent<VRTeleportUrn>(), "portalRingRenderer", FindChildRenderer(inst, "TeleportUrn_PortalRing"));
            return true;
        }

        private static bool ApplyStarChest()
        {
            var chest = FindObjectEvenIfInactive("PSU_Star_Chest");
            if (chest == null) return false;
            DisablePrimitiveRenderer(chest.transform, "Chest_Box_Static");
            DisablePrimitiveRenderer(chest.transform, "Chest_Pad");

            Transform hinge = chest.transform.Find("Chest_Lid_Hinge");
            if (hinge != null)
            {
                DisablePrimitiveRenderer(hinge, "Chest_Lid_Panel");
                DisablePrimitiveRenderer(hinge, "Chest_Lid_Trim");
            }

            var inst = ReplaceVisualChild(chest.transform, $"{Stage2ModelsDir}/Station_StarChest.fbx");
            if (inst == null) return false;

            if (hinge != null)
            {
                Transform oldLid = hinge.Find("Blender_Chest_Lid");
                if (oldLid != null) UnityEngine.Object.DestroyImmediate(oldLid.gameObject);
                Transform lidTr = FindChildTransform(inst, "StarChest_Lid");
                if (lidTr != null)
                {
                    PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    lidTr.name = "Blender_Chest_Lid";
                    lidTr.SetParent(hinge, false);
                    lidTr.localPosition = Vector3.zero;
                    lidTr.localRotation = Quaternion.identity;
                    lidTr.localScale = Vector3.one;
                }
            }
            return true;
        }

        private static bool ApplyFrayedCable()
        {
            var cable = FindObjectEvenIfInactive("VR_Frayed_Cable_Task");
            if (cable == null) return false;

            string[] oldParts =
            {
                "Cable_Clamp_0", "Cable_Riser_0", "Cable_Elbow_0", "Cable_Sleeve_0",
                "Cable_Clamp_1", "Cable_Riser_1", "Cable_Elbow_1", "Cable_Sleeve_1",
                "Bare_Copper_0", "Bare_Copper_1", "Bare_Copper_2", "Bare_Copper_3", "Bare_Copper_4"
            };
            foreach (string part in oldParts) DisablePrimitiveRenderer(cable.transform, part);

            var inst = ReplaceVisualChild(cable.transform, $"{Stage2ModelsDir}/Station_FrayedCable.fbx");
            if (inst == null) return false;

            // Wire FrayedCable_BareCopper into VRFrayedCableTask.bareCopperVisuals so it hides cleanly once wrapped!
            var task = cable.GetComponent<VRFrayedCableTask>();
            var bareCopperTr = FindChildTransform(inst, "FrayedCable_BareCopper");
            if (task != null && bareCopperTr != null)
            {
                var so = new SerializedObject(task);
                var prop = so.FindProperty("bareCopperVisuals");
                if (prop != null && prop.isArray)
                {
                    prop.ClearArray();
                    prop.InsertArrayElementAtIndex(0);
                    prop.GetArrayElementAtIndex(0).objectReferenceValue = bareCopperTr.gameObject;
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(task);
                }
            }
            return true;
        }

        private static bool ApplyRamWinch()
        {
            var winch = FindObjectEvenIfInactive("VR_RAM_Winch_Station");
            if (winch == null) return false;

            DisablePrimitiveRenderer(winch.transform, "Winch_Pedestal");
            DisablePrimitiveRenderer(winch.transform, "Winch_Drum");

            Transform crankPivot = winch.transform.Find("Crank_Pivot");
            if (crankPivot != null)
            {
                DisablePrimitiveRenderer(crankPivot, "Crank_Arm");
                DisablePrimitiveRenderer(crankPivot, "Crank_Handle");
            }

            var inst = ReplaceVisualChild(winch.transform, $"{Stage2ModelsDir}/Station_RamWinch.fbx");
            if (inst == null) return false;

            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            var winchComp = winch.GetComponent<VRRamWinch>();

            // Wire rotating grooved drum around clean local +X axis at (0, 1.18, 0)
            Transform oldDrumPivot = winch.transform.Find("Blender_Winch_Drum");
            if (oldDrumPivot != null) UnityEngine.Object.DestroyImmediate(oldDrumPivot.gameObject);
            Transform drumTr = FindChildTransform(inst, "RamWinch_Drum");
            if (drumTr != null)
            {
                drumTr.name = "Blender_Winch_Drum";
                drumTr.SetParent(winch.transform, false);
                drumTr.localPosition = new Vector3(0f, 1.18f, 0f);
                drumTr.localRotation = Quaternion.identity;
                drumTr.localScale = Vector3.one;
                if (winchComp != null)
                {
                    var so = new SerializedObject(winchComp);
                    var drumProp = so.FindProperty("drumVisual");
                    if (drumProp != null)
                    {
                        drumProp.objectReferenceValue = drumTr;
                        so.ApplyModifiedProperties();
                        EditorUtility.SetDirty(winchComp);
                    }
                }
            }

            // Wire Crank Arm + Crank Handle under Crank_Pivot (keep Crank_Handle collider untouched!)
            if (crankPivot != null)
            {
                Transform oldArm = crankPivot.Find("Blender_Winch_CrankArm");
                if (oldArm != null) UnityEngine.Object.DestroyImmediate(oldArm.gameObject);
                Transform oldHdl = crankPivot.Find("Blender_Winch_CrankHandle");
                if (oldHdl != null) UnityEngine.Object.DestroyImmediate(oldHdl.gameObject);

                Transform armTr = FindChildTransform(inst, "RamWinch_CrankArm");
                if (armTr != null)
                {
                    armTr.name = "Blender_Winch_CrankArm";
                    armTr.SetParent(crankPivot, false);
                    armTr.localPosition = Vector3.zero;
                    armTr.localRotation = Quaternion.identity;
                    armTr.localScale = Vector3.one;
                }

                Transform hdlTr = FindChildTransform(inst, "RamWinch_CrankHandle");
                if (hdlTr != null)
                {
                    hdlTr.name = "Blender_Winch_CrankHandle";
                    hdlTr.SetParent(crankPivot, false);
                    hdlTr.localPosition = Vector3.zero;
                    hdlTr.localRotation = Quaternion.identity;
                    hdlTr.localScale = Vector3.one;
                    var hdlRend = hdlTr.GetComponent<Renderer>();
                    AssignSerializedRenderer(winchComp, "handleRenderer", hdlRend);
                }
            }
            return true;
        }

        private static int ApplyMotherboardLandmarks()
        {
            int count = 0;
            var landmarks = new[]
            {
                ("CPU_Tower_Cooler",       "Landmark_CPUTowerCooler.fbx"),
                ("Northbridge_Heatsink",   "Landmark_NorthbridgeHeatsink.fbx"),
                ("Southbridge_ProBuilder", "Landmark_SouthbridgeHeatsink.fbx"),
                ("GPU_Graphics_Card",      "Landmark_GPUGraphicsCard.fbx"),
                ("VRM_Power_Section",      "Landmark_VRMPowerSection.fbx"),
                ("Back_IO_Panel",          "Landmark_BackIOPanel.fbx"),
                ("Hard_Drive_3_5",         "Landmark_HardDrive35.fbx"),
                ("RAM_Slots_Area",         "Landmark_RamSlotsArea.fbx"),
                ("Expansion_Slots_Area",   "Landmark_ExpansionSlotsArea.fbx"),
                ("Integrated_Circuits_ICs","Landmark_MotherboardICs.fbx"),
                ("Southbridge_Cap_0",      "Part_BoardCap_Decorative.fbx"),
                ("Southbridge_Cap_1",      "Part_BoardCap_Decorative.fbx"),
                ("Workshop_Room_Static",   "Landmark_WorkshopRoom.fbx"),
            };

            foreach (var (goName, fbx) in landmarks)
            {
                var go = FindObjectEvenIfInactive(goName);
                if (go == null) continue;
                // Keep MeshCollider on root 100% untouched; hide only flat primitive renderer!
                DisableOwnRenderer(go);
                if (ReplaceVisualChild(go.transform, $"{Stage2ModelsDir}/{fbx}") != null) count++;
            }
            return count;
        }

        private static int ApplyPsuInternals(Dictionary<string, Material> mats)
        {
            int count = 0;
            var psuRoot = FindObjectEvenIfInactive("PSU_WalkIn_Enclosure");
            if (psuRoot != null)
            {
                // Giant HV Transformer mounted at PSU_Transformer_Core's exact localPosition with clean scale (1,1,1)!
                Transform xfmCore = psuRoot.transform.Find("PSU_Transformer_Core");
                Transform xfmCoil = psuRoot.transform.Find("PSU_Copper_Coil");
                if (xfmCore != null)
                {
                    DisableOwnRenderer(xfmCore.gameObject);
                    if (xfmCoil != null) DisableOwnRenderer(xfmCoil.gameObject);
                    var inst = ReplaceVisualChild(psuRoot.transform, $"{Stage2ModelsDir}/Landmark_PSUTransformer.fbx", "Blender_PSU_Transformer");
                    if (inst != null)
                    {
                        inst.transform.localPosition = xfmCore.localPosition;
                        count++;
                    }
                }

                // Twin 450V Giant Bulk Electrolytic Capacitors at exact localPositions with clean scale (1,1,1)!
                for (int i = 0; i < 2; i++)
                {
                    Transform bcap = psuRoot.transform.Find($"PSU_Bulk_Cap_{i}");
                    if (bcap == null) continue;
                    DisableOwnRenderer(bcap.gameObject);
                    var inst = ReplaceVisualChild(psuRoot.transform, $"{Stage2ModelsDir}/Part_PSUBulkCap.fbx", $"Blender_PSU_BulkCap_{i}");
                    if (inst != null)
                    {
                        inst.transform.localPosition = bcap.localPosition;
                        count++;
                    }
                }

                // Industrial Fuse Cabinet with copper busbars & safety frame around Fuse_Slot_F1/F2/F3
                Transform fusePanel = psuRoot.transform.Find("PSU_Fuse_Panel");
                if (fusePanel != null)
                {
                    DisablePrimitiveRenderer(fusePanel, "Fuse_Cabinet_Static");
                    DisablePrimitiveRenderer(fusePanel, "Fuse_Board_Back");
                    DisablePrimitiveRenderer(fusePanel, "Fuse_Cabinet_Frame_Top");
                    DisablePrimitiveRenderer(fusePanel, "Fuse_Cabinet_Frame_Bottom");
                    DisablePrimitiveRenderer(fusePanel, "Fuse_Cabinet_Frame_Left");
                    DisablePrimitiveRenderer(fusePanel, "Fuse_Cabinet_Frame_Right");
                    if (ReplaceVisualChild(fusePanel, $"{Stage2ModelsDir}/Station_FuseCabinet.fbx") != null) count++;
                }

                // PSU Service Door Hatch (stamped steel) + Caution Trim (yellow/black hazard stripes!)
                Transform door = psuRoot.transform.Find("PSU_Service_Door");
                if (door != null)
                {
                    Transform hatch = door.Find("Door_Hatch_Panel");
                    if (hatch != null && mats.TryGetValue("M_Env_ChassisSteel", out var sMat))
                    {
                        var mr = hatch.GetComponent<MeshRenderer>();
                        if (mr != null) { mr.sharedMaterial = sMat; EditorUtility.SetDirty(mr); count++; }
                    }
                    Transform caution = door.Find("Door_Caution_Trim");
                    if (caution != null && mats.TryGetValue("M_Env_PsuHazardSteel", out var hMat))
                    {
                        var mr = caution.GetComponent<MeshRenderer>();
                        if (mr != null) { mr.sharedMaterial = hMat; EditorUtility.SetDirty(mr); count++; }
                    }
                }
            }

            // Polish PSU Stabilizer Puzzle PBR materials + enable URP _EMISSION on all MPB-glow materials!
            void PolishMat(string path, float met, float sm, bool enableEmission = false)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) return;
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", met);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", sm);
                if (enableEmission)
                {
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    m.EnableKeyword("_EMISSION");
                }
                EditorUtility.SetDirty(m);
            }
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_Gold.mat",          0.94f, 0.84f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_AmberBus.mat",      0.82f, 0.72f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_BlueBus.mat",       0.82f, 0.72f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_Copper.mat",        0.90f, 0.72f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_LedOff.mat",        0.10f, 0.72f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_OrbMain.mat",       0.08f, 0.82f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_OrbBlue.mat",       0.08f, 0.82f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_OrbAmber.mat",      0.08f, 0.82f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_TestBtn.mat",       0.12f, 0.68f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Stab_Glass.mat",         0.06f, 0.94f, false);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Supply_LidGlass.mat",    0.05f, 0.94f, false);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Supply_LatchOrange.mat", 0.12f, 0.64f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Supply_LatchLED.mat",    0.10f, 0.76f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_Supply_DockCyan.mat",    0.18f, 0.78f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_ElectroLock_LED.mat",    0.10f, 0.76f, true);
            PolishMat("Assets/Materials/PsuOverhaul/Mat_RevPortal_Ring.mat",     0.20f, 0.68f, true);

            // Repair missing VRPsuTestButtonTrigger script on East_Test_Button/Hand_Trigger!
            var puzzleRoot = FindObjectEvenIfInactive("PSU_Stabilizer_Puzzle_Root");
            if (puzzleRoot != null)
            {
                var stab = puzzleRoot.GetComponent<VRPsuStabilizerPuzzle>();
                foreach (var tr in puzzleRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name == "Hand_Trigger" && tr.parent != null && tr.parent.name.Contains("Test_Button"))
                    {
                        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
                        var trig = tr.GetComponent<VRPsuTestButtonTrigger>();
                        if (trig == null) trig = tr.gameObject.AddComponent<VRPsuTestButtonTrigger>();
                        trig.Init(stab);
                        EditorUtility.SetDirty(trig);
                        EditorUtility.SetDirty(tr.gameObject);
                        count++;
                    }
                }
            }

            return count;
        }

        private static void FixBrokenStandardShadersInActiveScene(Dictionary<string, Material> mats)
        {
            if (mats == null || !mats.TryGetValue("M_Hero_SlateDark", out var fallbackMat) || fallbackMat == null) return;
            var renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int fixedCount = 0;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var smats = r.sharedMaterials;
                if (smats == null || smats.Length == 0) continue;
                bool changed = false;
                for (int i = 0; i < smats.Length; i++)
                {
                    if (smats[i] != null && smats[i].shader != null &&
                        (smats[i].shader.name == "Standard" || smats[i].shader.name.Contains("Error")))
                    {
                        smats[i] = fallbackMat;
                        changed = true;
                    }
                }
                if (changed)
                {
                    r.sharedMaterials = smats;
                    EditorUtility.SetDirty(r);
                    fixedCount++;
                }
            }
            if (fixedCount > 0) Debug.Log($"[FixikiBlenderVisualsApplier] Replaced {fixedCount} non-URP Standard shaders with URP Lit.");
        }

        private static int ApplySupplyCapsuleAndPack()
        {
            int count = 0;
            var cap = FindObjectEvenIfInactive("Giant_Supply_Container");
            if (cap != null)
            {
                string[] staticParts =
                {
                    "Base_Disc", "Base_Rim", "Top_Cap", "Top_Rim",
                    "Back_Wall_0", "Back_Wall_1", "Back_Wall_2", "Back_Wall_3", "Back_Wall_4", "Back_Wall_5", "Back_Wall_6",
                    "Post_Left", "Post_Right", "Cap_Cradle_L", "Cap_Cradle_R",
                    "Upper_Shelf", "Upper_Shelf_Lip", "Flag_Clip"
                };
                foreach (string p in staticParts) DisablePrimitiveRenderer(cap.transform, p);
                if (ReplaceVisualChild(cap.transform, $"{Stage2ModelsDir}/Station_SupplyCapsule.fbx") != null) count++;

                // Curved Seamless Acrylic Door + Curved Steel Rails + Ergonomic Orange Pull Handle on Lid_Pivot!
                Transform lidPivot = cap.transform.Find("Lid_Pivot");
                if (lidPivot != null)
                {
                    string[] doorPrims = { "Door_Glass_0", "Door_Glass_1", "Door_Glass_2", "Door_Top_Bar", "Door_Bot_Bar" };
                    foreach (string p in doorPrims) DisablePrimitiveRenderer(lidPivot, p);
                    Transform dh = lidPivot.Find("Door_Handle");
                    if (dh != null)
                    {
                        DisablePrimitiveRenderer(dh, "Handle_Bar");
                        DisablePrimitiveRenderer(dh, "Handle_Post_T");
                        DisablePrimitiveRenderer(dh, "Handle_Post_B");
                    }
                    var doorInst = ReplaceVisualChild(lidPivot, $"{Stage2ModelsDir}/Part_SupplyCapsuleDoor.fbx");
                    if (doorInst != null)
                    {
                        count++;
                        // Make capsule door opaque (replace M_Hero_ClearAcrylic slot with M_Hero_SlateDark)
                        var opaqueMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/M_Hero_SlateDark.mat");
                        var doorFrameRend = FindChildRenderer(doorInst, "CapsuleDoor_Frame");
                        if (doorFrameRend != null && opaqueMat != null)
                        {
                            var sm = doorFrameRend.sharedMaterials;
                            for (int mi = 0; mi < sm.Length; mi++)
                            {
                                if (sm[mi] != null && sm[mi].name.Contains("ClearAcrylic"))
                                    sm[mi] = opaqueMat;
                            }
                            doorFrameRend.sharedMaterials = sm;
                            EditorUtility.SetDirty(doorFrameRend);
                        }
                        AssignSerializedRenderer(cap.GetComponent<VRHingedDoor>(), "handleRenderer", FindChildRenderer(doorInst, "Door_HandleGrip"));
                        // Keep handle grab radius cleanly below 0.357m latch distance so relatching never yanks door open
                        var hinged = cap.GetComponent<VRHingedDoor>();
                        if (hinged != null)
                        {
                            var hso = new SerializedObject(hinged);
                            var radProp = hso.FindProperty("handleGrabRadius");
                            if (radProp != null) { radProp.floatValue = 0.22f; hso.ApplyModifiedProperties(); EditorUtility.SetDirty(hinged); }
                        }
                    }
                }
            }

            var macroCap = FindObjectEvenIfInactive("Macro_Supply_Container");
            if (macroCap != null)
            {
                string[] macroParts =
                {
                    "Base_Cap", "Top_Cap", "Accent_Ring_B", "Accent_Ring_T",
                    "Back_Shell", "Clear_Window", "Top_Handle",
                    "Mini_Latch_T", "Mini_Latch_B", "Deco_Cap", "Deco_Pack"
                };
                foreach (string p in macroParts) DisablePrimitiveRenderer(macroCap.transform, p);
                if (ReplaceVisualChild(macroCap.transform, $"{Stage2ModelsDir}/Part_MacroSupplyCapsule.fbx") != null) count++;
            }

            var trashTray = FindObjectEvenIfInactive("Workshop_Trash_Tray");
            if (trashTray != null)
            {
                string[] trayParts = { "Tray_Base", "Tray_Rim_F", "Tray_Rim_B", "Tray_Rim_L", "Tray_Rim_R" };
                foreach (string p in trayParts) DisablePrimitiveRenderer(trashTray.transform, p);
                if (ReplaceVisualChild(trashTray.transform, $"{Stage2ModelsDir}/Part_WorkshopTrashTray.fbx") != null) count++;
            }

            var pack = FindObjectEvenIfInactive("VR_PSU_Supply_Pack");
            if (pack != null)
            {
                string[] packParts = { "Pack_Base", "Pack_Rim", "Pack_Glass", "Pack_Handle", "Mini_Res", "Mini_Cap", "Mini_Fuse" };
                foreach (string p in packParts) DisablePrimitiveRenderer(pack.transform, p);
                if (ReplaceVisualChild(pack.transform, $"{Stage2ModelsDir}/Part_PSUSupplyPack.fbx") != null) count++;
            }
            return count;
        }

        // ==================== STAGE 8: SMALL MODELS ON ALL REMAINING PRIMITIVES ====================
        private static int ApplyStage8SmallModels(Dictionary<string, Material> mats)
        {
            int count = 0;

            // 1. Clean up leftover primitive Petal_Leaf cubes on Broken_Capacitor
            var brokenCap = FindObjectEvenIfInactive("Broken_Capacitor");
            if (brokenCap != null)
            {
                foreach (Transform ch in brokenCap.transform)
                {
                    if (ch.name.Contains("Petal_Leaf"))
                    {
                        var mr = ch.GetComponent<MeshRenderer>();
                        if (mr != null) { mr.enabled = false; EditorUtility.SetDirty(mr); }
                    }
                }
            }

            // 2. Fluffy stylized 3D dust-bunny clumps for ALL DustPile instances!
            string[] dustVariants = { "Part_DustClump_A.fbx", "Part_DustClump_B.fbx", "Part_DustClump_C.fbx" };
            var dustPiles = UnityEngine.Object.FindObjectsByType<DustPile>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int dIdx = 0;
            foreach (var dp in dustPiles)
            {
                if (dp == null) continue;
                string n = dp.gameObject.name;

                // Cobweb_Pile_0/1/2 get sculpted radial cobweb knots!
                if (n.StartsWith("Cobweb_Pile_", StringComparison.OrdinalIgnoreCase))
                {
                    DisableOwnRenderer(dp.gameObject);
                    foreach (Transform ch in dp.transform)
                    {
                        if (ch.name == VisualChildName) continue;
                        var mr = ch.GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = false;
                    }
                    var kInst = ReplaceVisualChild(dp.transform, $"{Stage2ModelsDir}/Part_CobwebKnot.fbx");
                    if (kInst != null)
                    {
                        kInst.transform.localRotation = Quaternion.Euler(0f, 0f, dIdx * 37f);
                        count++;
                    }
                    dIdx++;
                    continue;
                }

                // All other DustPiles (DustPile_0/1/2, RAM_Latch_Dust_0/1, Upper_Dust_0/1/2) -> organic dust-bunny clumps!
                DisableOwnRenderer(dp.gameObject);
                foreach (Transform ch in dp.transform)
                {
                    if (ch.name == VisualChildName) continue;
                    var mr = ch.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
                string fbx = dustVariants[dIdx % dustVariants.Length];
                var dInst = ReplaceVisualChild(dp.transform, $"{Stage2ModelsDir}/{fbx}");
                if (dInst != null)
                {
                    dInst.transform.localRotation = Quaternion.Euler(0f, (dIdx * 67f) % 360f, 0f);
                    // DustPile_0/1/2 under RepairStation_Capacitor (Motherboard 0.25x scale) -> fuller, fluffier footprint!
                    if (n.StartsWith("DustPile_", StringComparison.OrdinalIgnoreCase))
                    {
                        dInst.transform.localScale = new Vector3(2.1f, 2.5f, 2.1f);
                        dInst.transform.localPosition = new Vector3(0f, -0.08f, 0f);
                    }
                    else
                    {
                        dInst.transform.localScale = Vector3.one * 0.96f;
                        dInst.transform.localPosition = new Vector3(0f, -0.05f, 0f);
                    }
                    count++;
                }
                dIdx++;
            }

            // 3. Sculpted Cobweb Strands under GPU (Cobweb_Strand_0..5)
            var cobRoot = FindObjectEvenIfInactive("Cobweb_Visual_Root");
            if (cobRoot != null)
            {
                foreach (Transform ch in cobRoot.transform)
                {
                    if (!ch.name.StartsWith("Cobweb_Strand_", StringComparison.OrdinalIgnoreCase)) continue;
                    DisableOwnRenderer(ch.gameObject);
                    var sInst = ReplaceVisualChild(ch, $"{Stage2ModelsDir}/Part_CobwebStrand.fbx");
                    if (sInst != null) count++;
                }
            }

            // 4. PSU Stabilizer Resistors (PSU_Part_R0..R2) & Capacitors (PSU_Part_C0..C2)
            var resMatPaths = new[]
            {
                "Assets/Materials/PsuOverhaul/Mat_Stab_Res_1V_Green.mat",
                "Assets/Materials/PsuOverhaul/Mat_Stab_Res_2V_Yellow.mat",
                "Assets/Materials/PsuOverhaul/Mat_Stab_Res_3V_Red.mat"
            };
            var capMatPaths = new[]
            {
                "Assets/Materials/PsuOverhaul/Mat_Stab_Cap_1R_Cyan.mat",
                "Assets/Materials/PsuOverhaul/Mat_Stab_Cap_2R_Blue.mat",
                "Assets/Materials/PsuOverhaul/Mat_Stab_Cap_3R_Violet.mat"
            };
            var texPlastN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_SoftTouchPlastic_N.png");
            foreach (string mp in resMatPaths)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m != null && texPlastN != null) { m.SetTexture("_BumpMap", texPlastN); m.SetFloat("_BumpScale", 0.22f); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_Smoothness", 0.56f); EditorUtility.SetDirty(m); }
            }
            foreach (string mp in capMatPaths)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m != null && texPlastN != null) { m.SetTexture("_BumpMap", texPlastN); m.SetFloat("_BumpScale", 0.20f); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_Smoothness", 0.64f); EditorUtility.SetDirty(m); }
            }

            for (int i = 0; i < 3; i++)
            {
                var rGo = FindObjectEvenIfInactive($"PSU_Part_R{i}");
                if (rGo != null)
                {
                    DisablePrimitiveRenderer(rGo.transform, "Body");
                    DisablePrimitiveRenderer(rGo.transform, "Contact_A");
                    DisablePrimitiveRenderer(rGo.transform, "Contact_B");
                    var rInst = ReplaceVisualChild(rGo.transform, $"{Stage2ModelsDir}/Part_PsuResistor.fbx");
                    if (rInst != null)
                    {
                        var colRend = FindChildRenderer(rInst, "PsuPart_ColorBody");
                        var rm = AssetDatabase.LoadAssetAtPath<Material>(resMatPaths[i]);
                        if (colRend != null && rm != null) { colRend.sharedMaterial = rm; EditorUtility.SetDirty(colRend); }
                        AssignSerializedRenderer(rGo.GetComponent<VRPsuComponentPart>(), "bodyRenderer", colRend);
                        count++;
                    }
                }

                var cGo = FindObjectEvenIfInactive($"PSU_Part_C{i}");
                if (cGo != null)
                {
                    DisablePrimitiveRenderer(cGo.transform, "Body");
                    DisablePrimitiveRenderer(cGo.transform, "Contact_A");
                    DisablePrimitiveRenderer(cGo.transform, "Contact_B");
                    var cInst = ReplaceVisualChild(cGo.transform, $"{Stage2ModelsDir}/Part_PsuCapacitor.fbx");
                    if (cInst != null)
                    {
                        var colRend = FindChildRenderer(cInst, "PsuPart_ColorBody");
                        var cm = AssetDatabase.LoadAssetAtPath<Material>(capMatPaths[i]);
                        if (colRend != null && cm != null) { colRend.sharedMaterial = cm; EditorUtility.SetDirty(colRend); }
                        AssignSerializedRenderer(cGo.GetComponent<VRPsuComponentPart>(), "bodyRenderer", colRend);
                        count++;
                    }
                }
            }

            // 5. PSU Stabilizer Slots (Slot_Res_Main, Slot_Res_A, Slot_Cap_1, Slot_Cap_B)
            foreach (string sn in new[] { "Slot_Res_Main", "Slot_Res_A" })
            {
                var sGo = FindObjectEvenIfInactive(sn);
                if (sGo == null) continue;
                DisablePrimitiveRenderer(sGo.transform, "Jaw_L");
                DisablePrimitiveRenderer(sGo.transform, "Jaw_R");
                // Keep Slot_Ring enabled so VRPsuComponentSlot highlight MPB still works!
                if (ReplaceVisualChild(sGo.transform, $"{Stage2ModelsDir}/Part_PsuResistorSlot.fbx") != null) count++;
            }
            foreach (string sn in new[] { "Slot_Cap_1", "Slot_Cap_B" })
            {
                var sGo = FindObjectEvenIfInactive(sn);
                if (sGo == null) continue;
                DisablePrimitiveRenderer(sGo.transform, "Thread_Cup");
                // Keep Thread_Ring enabled for glowing slot status ring!
                if (ReplaceVisualChild(sGo.transform, $"{Stage2ModelsDir}/Part_PsuCapacitorSlot.fbx") != null) count++;
            }

            // 6. PSU East_Test_Button, PSU_Shield_ElectroLock & PSU_Zip_Dock
            var eastBtn = FindObjectEvenIfInactive("East_Test_Button");
            if (eastBtn != null)
            {
                DisablePrimitiveRenderer(eastBtn.transform, "Base");
                DisablePrimitiveRenderer(eastBtn.transform, "Cap");
                for (int bi = 0; bi < 8; bi++) DisablePrimitiveRenderer(eastBtn.transform, $"Bezel_{bi}");
                if (ReplaceVisualChild(eastBtn.transform, $"{Stage2ModelsDir}/Part_PsuTestButton.fbx") != null) count++;
            }

            var eLock = FindObjectEvenIfInactive("PSU_Shield_ElectroLock");
            if (eLock != null)
            {
                DisablePrimitiveRenderer(eLock.transform, "Lock_Body");
                if (ReplaceVisualChild(eLock.transform, $"{Stage2ModelsDir}/Part_PsuElectroLock.fbx") != null) count++;
            }

            var zipDock = FindObjectEvenIfInactive("PSU_Zip_Dock");
            if (zipDock != null)
            {
                Transform ringFrame = zipDock.transform.Find("Dock_Ring_Frame");
                if (ringFrame != null)
                {
                    foreach (var mr in ringFrame.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = false;
                }
                var dInst = ReplaceVisualChild(zipDock.transform, $"{Stage2ModelsDir}/Part_PsuZipDock.fbx");
                if (dInst != null)
                {
                    var capCtrl = UnityEngine.Object.FindFirstObjectByType<VRSupplyContainerController>(FindObjectsInactive.Include);
                    AssignSerializedRenderer(capCtrl, "psuDockRingRenderer", FindChildRenderer(dInst, "ZipDock_GlowRing"));
                    count++;
                }
            }

            // 7. All 8 Machine Screws (PSU_Service_Door x4 + PSU_Fuse_Shield_Door x4)
            var allScrews = UnityEngine.Object.FindObjectsByType<VRScrew>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var scr in allScrews)
            {
                if (scr == null) continue;
                Transform sv = scr.transform.Find("Screw_Visual");
                if (sv == null) continue;
                foreach (Transform ch in sv)
                {
                    if (ch.name == VisualChildName) continue;
                    var mr = ch.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
                if (ReplaceVisualChild(sv, $"{Stage2ModelsDir}/Part_MachineScrew.fbx") != null) count++;
            }

            // 8. Giant_Supply_Container Snap-Latches (Latch_Top & Latch_Bottom)
            var supplyCap = FindObjectEvenIfInactive("Giant_Supply_Container");
            if (supplyCap != null)
            {
                foreach (string ln in new[] { "Latch_Top", "Latch_Bottom" })
                {
                    Transform lTr = supplyCap.transform.Find(ln);
                    if (lTr == null) continue;
                    DisablePrimitiveRenderer(lTr, "Base_Plate");
                    if (ReplaceVisualChild(lTr, $"{Stage2ModelsDir}/Part_CapsuleLatchBase.fbx") != null) count++;

                    Transform piv = lTr.Find("Latch_Lever_Pivot");
                    if (piv != null)
                    {
                        DisablePrimitiveRenderer(piv, "Lever_Clasp");
                        DisablePrimitiveRenderer(piv, "Lever_Lip");
                        var lInst = ReplaceVisualChild(piv, $"{Stage2ModelsDir}/Part_CapsuleLatch.fbx");
                        if (lInst != null)
                        {
                            AssignSerializedRenderer(lTr.GetComponent<VRSupplyLatch>(), "leverRenderer", FindChildRenderer(lInst, "Latch_LeverGrip"));
                            count++;
                        }
                    }
                }
            }

            // 9. Grapple Anchors (CPU Cooler Top, GPU Balcony, Upper L-Board)
            foreach (string gn in new[] { "Grapple_Anchor_CPU_Cooler_Top", "Grapple_Anchor_GPU_Balcony", "Grapple_Anchor_Upper_LBoard" })
            {
                var gGo = FindObjectEvenIfInactive(gn);
                if (gGo == null) continue;
                DisablePrimitiveRenderer(gGo.transform, "Grapple_Ring_Visual");
                DisablePrimitiveRenderer(gGo.transform, "Anchor_Ring");
                var gInst = ReplaceVisualChild(gGo.transform, $"{Stage2ModelsDir}/Part_GrappleAnchor.fbx");
                if (gInst != null)
                {
                    AssignSerializedRenderer(gGo.GetComponent<VRGrappleAnchor>(), "ringRenderer", FindChildRenderer(gInst, "GrappleAnchor_GlowHalo"));
                    count++;
                }

                // Ensure active Upper L-Board anchor is properly targetable by VRGrappleHook (Layer 11 + SphereCollider)
                if (gn == "Grapple_Anchor_Upper_LBoard")
                {
                    gGo.layer = 11;
                    var sc = gGo.GetComponent<SphereCollider>();
                    if (sc == null) sc = gGo.AddComponent<SphereCollider>();
                    sc.isTrigger = true;
                    sc.center = Vector3.zero;
                    sc.radius = 0.95f;
                    EditorUtility.SetDirty(gGo);
                }
            }

            // 9b. Clean Under_GPU_Cobweb_Barrier.gatedAnchors so clearing cobwebs never resurrects disabled CPU_Cooler_Top anchor!
            var cobBarrier = FindObjectEvenIfInactive("Under_GPU_Cobweb_Barrier");
            if (cobBarrier != null)
            {
                var cb = cobBarrier.GetComponent<VRCobwebBarrier>();
                if (cb != null)
                {
                    var cbSo = new SerializedObject(cb);
                    var gaProp = cbSo.FindProperty("gatedAnchors");
                    if (gaProp != null && gaProp.isArray)
                    {
                        for (int ai = gaProp.arraySize - 1; ai >= 0; ai--)
                        {
                            var obj = gaProp.GetArrayElementAtIndex(ai).objectReferenceValue as GameObject;
                            if (obj != null && obj.name == "Grapple_Anchor_CPU_Cooler_Top")
                            {
                                gaProp.DeleteArrayElementAtIndex(ai);
                            }
                        }
                        cbSo.ApplyModifiedProperties();
                        EditorUtility.SetDirty(cb);
                    }
                }
            }

            // 9c. Fix VR_Tool_StarScrewdriver zero-gravity Rigidbody & VR_Tool_SolderingIron remote-grab self-burn!
            var starTool = FindObjectEvenIfInactive("VR_Tool_StarScrewdriver");
            if (starTool != null)
            {
                var sRb = starTool.GetComponent<Rigidbody>();
                if (sRb != null && !sRb.useGravity)
                {
                    sRb.useGravity = true;
                    EditorUtility.SetDirty(sRb);
                }
            }
            var ironTool = FindObjectEvenIfInactive("VR_Tool_SolderingIron");
            if (ironTool != null)
            {
                var iGrab = ironTool.GetComponent<Grabbable>();
                if (iGrab != null && iGrab.GrabMechanic != GrabType.Snap)
                {
                    iGrab.GrabMechanic = GrabType.Snap;
                    EditorUtility.SetDirty(iGrab);
                }
            }

            // 10. Overhead Pulley on VR_RAM_Winch_Station
            var pulley = FindObjectEvenIfInactive("Overhead_Pulley");
            if (pulley != null)
            {
                DisablePrimitiveRenderer(pulley.transform, "Pulley_Housing");
                DisablePrimitiveRenderer(pulley.transform, "Pulley_Wheel");
                if (ReplaceVisualChild(pulley.transform, $"{Stage2ModelsDir}/Part_OverheadPulley.fbx") != null) count++;
            }

            // 11. Workshop Decor Storage Crates (Shelf_Box_1/2/3, Side_Rack_BoxA/B)
            var wsDecor = FindObjectEvenIfInactive("Workshop_Room_Decor");
            if (wsDecor != null)
            {
                foreach (string bn in new[] { "Shelf_Box_1", "Shelf_Box_2", "Shelf_Box_3", "Side_Rack_BoxA", "Side_Rack_BoxB" })
                {
                    Transform bTr = wsDecor.transform.Find(bn);
                    if (bTr == null) continue;
                    DisableOwnRenderer(bTr.gameObject);
                    if (ReplaceVisualChild(bTr, $"{Stage2ModelsDir}/Part_HubStorageCrate.fbx") != null) count++;
                }
            }

            return count;
        }

        private static void UpgradeHubScenePbr(bool saveScene, bool renderPreview, string previewDir)
        {
            if (!File.Exists(HubScenePath)) return;

            var texFloorA  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopFloor_A.png");
            var texFloorN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopFloor_N.png");
            var texFloorMS = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopFloor_MS.png");
            var texWallA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWall_A.png");
            var texWallN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWall_N.png");
            var texWallMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWall_MS.png");
            var texSteelA  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_ChassisSteel_A.png");
            var texSteelN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_ChassisSteel_N.png");
            var texSteelMS = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_ChassisSteel_MS.png");
            var texWoodA   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWood_A.png");
            var texWoodN   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWood_N.png");
            var texWoodMS  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_WorkshopWood_MS.png");
            var texMatA    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_CuttingMat_A.png");
            var texMatN    = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnvTexturesDir}/T_CuttingMat_N.png");
            var texKraftA  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_KraftCardboard_A.png");
            var texKraftN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_KraftCardboard_N.png");
            var texMetalN  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_BrushedMetal_N.png");

            void TexHubMat(string matName, Texture2D a, Texture2D n, Texture2D ms, float bump, float met, float sm, Vector2 tile, Color? tint = null)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Hub/{matName}.mat");
                if (m == null) return;
                if (tint.HasValue)
                {
                    m.SetColor("_BaseColor", tint.Value);
                    m.SetColor("_Color", tint.Value);
                }
                if (a != null) { m.SetTexture("_BaseMap", a); m.SetTextureScale("_BaseMap", tile); }
                if (n != null) { m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", bump); m.SetTextureScale("_BumpMap", tile); m.EnableKeyword("_NORMALMAP"); }
                if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.SetTextureScale("_MetallicGlossMap", tile); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
                m.SetFloat("_Metallic", met);
                m.SetFloat("_Smoothness", sm);
                EditorUtility.SetDirty(m);
            }

            TexHubMat("Mat_Hub_Floor",      texFloorA, texFloorN, texFloorMS, 0.55f, 0.00f, 0.44f, new Vector2(5f, 5f), Color.white);
            TexHubMat("Mat_Hub_Wall",       texWallA,  texWallN,  texWallMS,  0.45f, 0.00f, 0.24f, new Vector2(4f, 2f), Color.white);
            TexHubMat("Mat_Hub_WallAccent", texSteelA, texSteelN, texSteelMS, 0.50f, 0.72f, 0.56f, new Vector2(3f, 2f), Color.white);
            TexHubMat("Mat_Hub_WoodDesk",   texWoodA,  texWoodN,  texWoodMS,  0.48f, 0.00f, 0.48f, new Vector2(2f, 1f), Color.white);
            TexHubMat("Mat_Hub_EsdMat",     texMatA,   texMatN,   null,       0.25f, 0.00f, 0.26f, new Vector2(1f, 1f), Color.white);
            TexHubMat("Mat_Hub_DarkSteel",  texSteelA, texSteelN, texSteelMS, 0.48f, 0.78f, 0.56f, new Vector2(2f, 2f), Color.white);
            TexHubMat("Mat_Hub_Steel",      null,      texMetalN, null,       0.30f, 0.88f, 0.74f, new Vector2(2f, 2f));
            TexHubMat("Mat_Hub_Crate",      texKraftA, texKraftN, null,       0.55f, 0.00f, 0.18f, new Vector2(1.5f, 1.5f), Color.white);
            TexHubMat("Mat_Hub_GoldTrophy", null,      texMetalN, null,       0.14f, 0.96f, 0.86f, new Vector2(2f, 2f));

            EditorSceneManager.OpenScene(HubScenePath, OpenSceneMode.Single);

            // Replace any non-URP Standard shaders on BNG IK placeholder hand cubes in HubScene!
            var slateFallback = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/M_Hero_SlateDark.mat");
            if (slateFallback != null)
            {
                FixBrokenStandardShadersInActiveScene(new Dictionary<string, Material> { ["M_Hero_SlateDark"] = slateFallback });
            }

            // Upgrade Hub Trophy Golden Transistors with our sculpted 24K Gold Blender GoldenTransistor seated solidly in Stand_Base!
            for (int i = 1; i <= 3; i++)
            {
                var trGo = FindObjectEvenIfInactive($"Trophy_Transistor_{i}");
                if (trGo == null) continue;
                foreach (Transform ch in trGo.transform)
                {
                    if (ch.name == VisualChildName) continue;
                    var mr = ch.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
                var inst = ReplaceVisualChild(trGo.transform, $"{Stage2ModelsDir}/Part_GoldenTransistor.fbx");
                if (inst != null)
                {
                    inst.transform.localPosition = new Vector3(0f, -0.098f, 0f);
                    inst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    inst.transform.localScale = Vector3.one * 0.25f;
                }
            }

            // Stage 8C: Upgrade HubScene furniture & hardware props (Showcase PC, Spare Towers, Trophy Stand, Storage Crates, Pedestal!)
            var hubStand = FindObjectEvenIfInactive("Trophy_Transistor_Stand");
            if (hubStand != null)
            {
                DisablePrimitiveRenderer(hubStand.transform, "Stand_Base");
                ReplaceVisualChild(hubStand.transform, $"{Stage2ModelsDir}/Part_HubTrophyStand.fbx");
            }

            var hubPed = FindObjectEvenIfInactive("VR_Hub_Pedestal");
            if (hubPed != null)
            {
                foreach (string pn in new[] { "Ped_Base", "Ped_Desk", "Ped_Glow_Bar", "Ped_Post_L", "Ped_Post_R" })
                    DisablePrimitiveRenderer(hubPed.transform, pn);
                ReplaceVisualChild(hubPed.transform, $"{Stage2ModelsDir}/Part_HubPedestal.fbx");
            }

            var hubArch = FindObjectEvenIfInactive("Hub_Room_Architecture");
            if (hubArch != null)
            {
                // Showcase PC on right desk
                Transform spc = hubArch.transform.Find("Showcase_PC");
                if (spc != null)
                {
                    DisableOwnRenderer(spc.gameObject);
                    DisablePrimitiveRenderer(hubArch.transform, "Showcase_PC_Glass");
                    DisablePrimitiveRenderer(hubArch.transform, "Showcase_PC_Accent");
                    var pcInst = ReplaceVisualChild(spc, $"{Stage2ModelsDir}/Part_HubShowcasePC.fbx");
                    if (pcInst != null)
                    {
                        Vector3 ps = spc.localScale;
                        pcInst.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, ps.x), 1f / Mathf.Max(0.01f, ps.y), 1f / Mathf.Max(0.01f, ps.z));
                    }
                }
                // Spare PC towers on left rack (facing +X into room -> rotate 180 Y!)
                foreach (string stName in new[] { "Spare_Tower_1", "Spare_Tower_2" })
                {
                    Transform st = hubArch.transform.Find(stName);
                    if (st == null) continue;
                    DisableOwnRenderer(st.gameObject);
                    if (stName == "Spare_Tower_1") DisablePrimitiveRenderer(hubArch.transform, "Spare_Tower_1_Glass");
                    var tInst = ReplaceVisualChild(st, $"{Stage2ModelsDir}/Part_HubShowcasePC.fbx");
                    if (tInst != null)
                    {
                        Vector3 ps = st.localScale;
                        tInst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        tInst.transform.localScale = new Vector3(0.95f / Mathf.Max(0.01f, ps.x), 0.92f / Mathf.Max(0.01f, ps.y), 0.92f / Mathf.Max(0.01f, ps.z));
                    }
                }
                // Storage crates on top of left rack
                foreach (string bxName in new[] { "Spare_Box_Top1", "Spare_Box_Top2" })
                {
                    Transform bx = hubArch.transform.Find(bxName);
                    if (bx == null) continue;
                    DisableOwnRenderer(bx.gameObject);
                    ReplaceVisualChild(bx, $"{Stage2ModelsDir}/Part_HubStorageCrate.fbx");
                }
            }

            EnsureProbe("RP_Hub_Room", new Vector3(0f, 1.8f, 0f), new Vector3(9f, 4f, 9f), 1.0f);

            // Ensure ACES + Bloom Global Volume exists in HubScene too!
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                var volGo = FindObjectEvenIfInactive("Hub_Global_Volume");
                if (volGo == null) volGo = new GameObject("Hub_Global_Volume");
                var vol = volGo.GetComponent<Volume>();
                if (vol == null) vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
                EditorUtility.SetDirty(volGo);
            }

            if (saveScene)
            {
                AssetDatabase.SaveAssets();
                var hubScene = EditorSceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(hubScene);
                EditorSceneManager.SaveScene(hubScene);
            }

            if (renderPreview && !string.IsNullOrEmpty(previewDir))
            {
                var camGo = new GameObject("_Temp_HubVerifyCam");
                try
                {
                    var cam = camGo.AddComponent<Camera>();
                    var cd = camGo.AddComponent<UniversalAdditionalCameraData>();
                    cd.renderPostProcessing = true;
                    cam.fieldOfView = 55f;
                    cam.nearClipPlane = 0.05f;
                    cam.farClipPlane = 50f;
                    camGo.transform.position = new Vector3(-1.55f, 1.85f, -1.65f);
                    camGo.transform.LookAt(new Vector3(0.95f, 1.05f, 1.15f));

                    var rt = new RenderTexture(1440, 810, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1440, 810, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1440, 810), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(previewDir, "unity_scene_hub.png"), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    RenderTexture.active = null;
                    UnityEngine.Object.DestroyImmediate(rt);
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(camGo);
                }
            }
            Debug.Log("[FixikiBlenderVisualsApplier] HubScene.unity PBR upgrade & verification complete!");
        }

        // ==================== STAGE 3 ====================
        private static void ApplyMotherboardPcbPbr(Dictionary<string, Material> mats)
        {
            var pcb = FindObjectEvenIfInactive("Motherboard_PCB");
            if (pcb != null && mats.TryGetValue("M_Hero_MotherboardPCB", out var pcbMat))
            {
                // Restore clean [0..1] planar cube UVs (SceneMeshAndAtlasOptimizer had squashed them into a 1/8x1/24 palette strip!)
                var mf = pcb.GetComponent<MeshFilter>();
                Mesh cubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                if (mf != null && cubeMesh != null)
                {
                    mf.sharedMesh = cubeMesh;
                    EditorUtility.SetDirty(mf);
                }
                var mr = pcb.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.sharedMaterial = pcbMat;
                    EditorUtility.SetDirty(mr);
                }
            }

            // Gently refine Mat_Gradient_Palette so remaining static assemblies gain crisp tactile micro-relief
            var palMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Gradient_Palette.mat");
            if (palMat != null)
            {
                if (palMat.HasProperty("_Metallic")) palMat.SetFloat("_Metallic", 0.22f);
                if (palMat.HasProperty("_Smoothness")) palMat.SetFloat("_Smoothness", 0.38f);
                var microN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HeroTexturesDir}/T_SoftTouchPlastic_N.png");
                if (microN != null && palMat.HasProperty("_DetailNormalMap"))
                {
                    palMat.SetTexture("_DetailNormalMap", microN);
                    palMat.SetFloat("_DetailNormalMapScale", 0.24f);
                    palMat.SetTextureScale("_DetailAlbedoMap", new Vector2(24f, 24f));
                    palMat.EnableKeyword("_DETAIL_MULX2");
                }
                EditorUtility.SetDirty(palMat);
            }
        }

        /// <summary>
        /// Replaces squashed gradient-palette UVs on giant steel PC chassis shells with clean world-scale
        /// box-projected UVs (saved as reusable Mesh assets) and assigns 1024x1024 M_Env_ChassisSteel PBR.
        /// Preserves 100% of existing MeshColliders untouched!
        /// </summary>
        private static void ApplyChassisBoxUvPbr(Dictionary<string, Material> mats)
        {
            if (!mats.TryGetValue("M_Env_ChassisSteel", out var steelMat) || steelMat == null) return;
            EnsureFolder(TexturedMeshesDir);

            // (GameObject name, uvScale in local units -> crisp ~4.5m panel tiles in world space!)
            var targets = new[]
            {
                ("Interior_Chassis_Walls",   0.032f),
                ("Chassis_Floor_And_Tray",   0.032f),
                ("PSU_Walls_DarkSteel",      0.22f),
                ("PSU_Walls_DarkSteel_Batch",0.22f),
                ("PSU_Multimeter_Shelf",     0.45f),
                ("PSU_Spare_Fuse_Tray",      0.45f),
                ("Drive_Bay_Rack",           0.045f),
                ("Power_Supply_Unit",        0.045f),
                ("GPU_Divider_Static",       0.18f),
                ("South_Vacuum_Shelf",       0.22f),
            };

            foreach (var (goName, uvScale) in targets)
            {
                var go = FindObjectEvenIfInactive(goName);
                if (go != null) ApplyBoxUvToGameObject(go, goName, uvScale, steelMat);
            }

            // Apply Braided Techflex Nylon Cable Sleeving to Cables_And_Wiring!
            if (mats.TryGetValue("M_Env_BraidedCable", out var braidMat) && braidMat != null)
            {
                var cables = FindObjectEvenIfInactive("Cables_And_Wiring");
                if (cables != null) ApplyBoxUvToGameObject(cables, "Cables_And_Wiring", 0.25f, braidMat);
            }

            // Also apply Emerald Daughterboard PCB PBR to Upper_L_Board_Static walkways & steel to Spare Capacitor Pallet!
            if (mats.TryGetValue("M_Env_DaughterboardPCB", out var subPcbMat) && subPcbMat != null)
            {
                int idx = 0;
                foreach (var tr in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (tr == null || tr.name != "Upper_L_Board_Static") continue;
                    ApplyBoxUvToGameObject(tr.gameObject, $"Upper_L_Board_Static_{idx++}", 0.22f, subPcbMat);
                }
            }
            var capPallet = FindObjectEvenIfInactive("VR_Spare_Capacitor_Pallet");
            if (capPallet != null)
            {
                ApplyBoxUvToGameObject(capPallet, "VR_Spare_Capacitor_Pallet", 0.55f, steelMat);
            }
        }

        private static void ApplyBoxUvToGameObject(GameObject go, string assetTag, float uvScale, Material targetMat)
        {
            if (go == null || targetMat == null) return;
            var mf = go.GetComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;

            string meshPath = $"{TexturedMeshesDir}/{assetTag}_BoxUV.asset";
            Mesh boxMesh = UnityEngine.Object.Instantiate(mf.sharedMesh);
            boxMesh.name = $"{assetTag}_BoxUV";
            var verts = boxMesh.vertices;
            var norms = boxMesh.normals;
            if (norms == null || norms.Length != verts.Length)
            {
                boxMesh.RecalculateNormals();
                norms = boxMesh.normals;
            }
            var uvs = new Vector2[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                Vector3 n = norms[i];
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                if (ay >= ax && ay >= az) uvs[i] = new Vector2(v.x * uvScale, v.z * uvScale);
                else if (ax >= ay && ax >= az) uvs[i] = new Vector2(v.z * uvScale, v.y * uvScale);
                else uvs[i] = new Vector2(v.x * uvScale, v.y * uvScale);
            }
            boxMesh.uv = uvs;
            boxMesh.RecalculateTangents();

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(boxMesh, meshPath);

            mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            mr.sharedMaterial = targetMat;
            EditorUtility.SetDirty(mf);
            EditorUtility.SetDirty(mr);
        }

        private static void EnsureAmbientDustMotes()
        {
            var go = FindObjectEvenIfInactive("PC_Ambient_DustMotes");
            if (go == null) go = new GameObject("PC_Ambient_DustMotes");
            go.transform.position = new Vector3(0f, 5.5f, 0f);

            var ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.085f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.82f, 0.92f, 1.0f, 0.28f), new Color(1.0f, 0.88f, 0.72f, 0.22f));
            main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 10f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 11f, 44f);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0.85f, 0.75f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (pShader == null) pShader = Shader.Find("Particles/Standard Unlit");
                string matPath = $"{MaterialsDir}/M_Env_DustMote.mat";
                var pMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (pMat == null && pShader != null)
                {
                    pMat = new Material(pShader);
                    pMat.name = "M_Env_DustMote";
                    pMat.SetFloat("_Surface", 1f);
                    pMat.SetFloat("_Blend", 0f);
                    pMat.SetColor("_BaseColor", new Color(0.90f, 0.95f, 1.0f, 0.45f));
                    AssetDatabase.CreateAsset(pMat, matPath);
                }
                if (pMat != null) psr.sharedMaterial = pMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            EditorUtility.SetDirty(go);
        }

        private static void UpgradeWorkshopLighting()
        {
            var wsRoom = FindObjectEvenIfInactive("Workshop_Room");
            if (wsRoom == null) return;

            // Gently warm the Workshop overhead light for cozy Pixar workshop contrast vs cool PC interior
            Transform ceilTr = wsRoom.transform.Find("Workshop_Ceiling_Light");
            if (ceilTr != null)
            {
                var cl = ceilTr.GetComponent<Light>();
                if (cl != null)
                {
                    cl.color = new Color(1.0f, 0.94f, 0.85f);
                    cl.intensity = Mathf.Max(cl.intensity, 2.2f);
                    cl.range = Mathf.Max(cl.range, 11f);
                    EditorUtility.SetDirty(cl);
                }
            }

            // Cozy warm Pixar desk lamp spotlight under WS_LampShade (strictly inside Workshop_Room at X=150!)
            Transform lampTr = wsRoom.transform.Find("WS_DeskLamp_Spot");
            GameObject lampGo = lampTr != null ? lampTr.gameObject : new GameObject("WS_DeskLamp_Spot");
            lampGo.transform.SetParent(wsRoom.transform, false);
            lampGo.transform.localPosition = new Vector3(0.03f, 1.44f, 0.56f);
            lampGo.transform.LookAt(wsRoom.transform.TransformPoint(new Vector3(-0.10f, 0.93f, 0.14f)));

            var spot = lampGo.GetComponent<Light>();
            if (spot == null) spot = lampGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1.0f, 0.86f, 0.64f);
            spot.intensity = 3.8f;
            spot.range = 3.4f;
            spot.spotAngle = 74f;
            spot.innerSpotAngle = 36f;
            spot.shadows = LightShadows.None;
            EditorUtility.SetDirty(lampGo);
        }

        private static void UpgradeVolumePostProcessing()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null) return;

            if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.12f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.28f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.58f;
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = true;

            if (!profile.TryGet(out ColorAdjustments colorAdj)) colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.active = true;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 6f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = 9f;

            if (!profile.TryGet(out Vignette vig)) vig = profile.Add<Vignette>(true);
            vig.active = true;
            vig.intensity.overrideState = true;
            vig.intensity.value = 0.16f;

            EditorUtility.SetDirty(profile);
        }

        private static void EnsureReflectionProbes()
        {
            EnsureProbe("RP_PC_Interior", new Vector3(0f, 6.5f, 0f), new Vector3(58f, 22f, 70f), 1.0f);
            EnsureProbe("RP_Workshop_Room", new Vector3(150f, 1.8f, 0f), new Vector3(10f, 5f, 10f), 0.9f);
        }

        private static void EnsureProbe(string name, Vector3 pos, Vector3 size, float intensity)
        {
            GameObject go = FindObjectEvenIfInactive(name);
            if (go == null) go = new GameObject(name);
            go.transform.position = pos;
            var rp = go.GetComponent<ReflectionProbe>();
            if (rp == null) rp = go.AddComponent<ReflectionProbe>();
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

        // ==================== UNITY 6 URP VERIFICATION PREVIEWS ====================
        private static void RenderUnityVerificationPreviews(string outDir)
        {
            Directory.CreateDirectory(outDir);

            void RenderCamera(Camera cam, string filename, int w = 1440, int h = 810)
            {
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
            }

            // 1. Live in-scene views inside SampleScene.unity (PC interior + Workshop 1:1!)
            var sceneCamGo = new GameObject("_Temp_SceneVerifyCam");
            try
            {
                var cam = sceneCamGo.AddComponent<Camera>();
                var camData = sceneCamGo.AddComponent<UniversalAdditionalCameraData>();
                camData.renderPostProcessing = true;
                cam.fieldOfView = 52f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 250f;

                // Giant PC Interior: Workbench + Soldering Iron + Tape + Capacitor Station (clean unobstructed angle!)
                sceneCamGo.transform.position = new Vector3(-8.4f, 2.5f, 8.8f);
                sceneCamGo.transform.LookAt(new Vector3(-11.2f, 0.95f, 5.8f));
                RenderCamera(cam, "unity_scene_workbench_cap.png");

                // Wide overview of Giant PC Interior (Motherboard PCB traces, GPU, CPU Cooler, curved Fan Rotors!)
                sceneCamGo.transform.position = new Vector3(16.5f, 12.0f, -18.5f);
                sceneCamGo.transform.LookAt(new Vector3(-3.0f, 2.2f, 4.0f));
                RenderCamera(cam, "unity_scene_pc_overview.png");

                // Hero Landmarks Close-Up: CPU Tower Cooler + Northbridge Heatsink + RAM Winch
                sceneCamGo.transform.position = new Vector3(9.5f, 6.0f, 2.8f);
                sceneCamGo.transform.LookAt(new Vector3(-3.5f, 4.0f, 11.8f));
                RenderCamera(cam, "unity_scene_cpu_landmarks.png");

                // RAM Winch close-up in-situ
                sceneCamGo.transform.position = new Vector3(8.2f, 1.9f, -0.8f);
                sceneCamGo.transform.LookAt(new Vector3(6.3f, 0.95f, 1.4f));
                RenderCamera(cam, "unity_scene_ram_winch.png");

                // Star Chest close-up inside PSU Walk-In (looking from inside enclosure toward chest)
                sceneCamGo.transform.position = new Vector3(-7.65f, 1.35f, -33.2f);
                sceneCamGo.transform.LookAt(new Vector3(-7.65f, 0.48f, -35.4f));
                RenderCamera(cam, "unity_scene_star_chest.png");

                // Frayed Cable + Spare Capacitor + Workbench close-up in-situ
                sceneCamGo.transform.position = new Vector3(-11.8f, 2.2f, -0.8f);
                sceneCamGo.transform.LookAt(new Vector3(-13.5f, 1.0f, 2.0f));
                RenderCamera(cam, "unity_scene_frayed_cable.png");

                // Pomogator + Flashlight + Portal close-up in-situ
                sceneCamGo.transform.position = new Vector3(-1.4f, 1.85f, -22.8f);
                sceneCamGo.transform.LookAt(new Vector3(-2.1f, 1.45f, -21.2f));
                RenderCamera(cam, "unity_scene_pomogator.png");

                // Workshop Room 1:1 (Macro PC + Macro RAM Stick + Teleport Urn + Oak Desk + ESD Cutting Mat + Pixar Lamp!)
                sceneCamGo.transform.position = new Vector3(148.65f, 1.58f, -1.15f);
                sceneCamGo.transform.LookAt(new Vector3(150.05f, 1.05f, 0.12f));
                RenderCamera(cam, "unity_scene_workshop.png");

                // Hero GPU Graphics Card close-up (dual circular fan cowls, aluminum fins, copper heatpipes, PCIe armored slots!)
                sceneCamGo.transform.position = new Vector3(5.8f, 6.2f, -14.2f);
                sceneCamGo.transform.LookAt(new Vector3(-5.8f, 5.2f, -4.5f));
                RenderCamera(cam, "unity_scene_gpu_closeup.png");

                // PSU Walk-In Interior: Giant HV Transformer + Bulk Caps + Industrial Fuse Cabinet + Stamped Steel Walls!
                sceneCamGo.transform.position = new Vector3(-11.2f, 2.3f, -29.8f);
                sceneCamGo.transform.LookAt(new Vector3(-16.2f, 1.7f, -34.2f));
                RenderCamera(cam, "unity_scene_psu_interior.png");

                // PSU Walk-In Service Door (stamped steel hatch + yellow/black hazard caution stripes!)
                sceneCamGo.transform.position = new Vector3(-9.5f, 2.2f, -20.5f);
                sceneCamGo.transform.LookAt(new Vector3(-9.5f, 2.0f, -25.4f));
                RenderCamera(cam, "unity_scene_psu_door.png");

                // Supply Capsule & PSU Supply Pack (temporarily enable if hidden until delivery for verification!)
                var supCap = FindObjectEvenIfInactive("Giant_Supply_Container");
                bool prevSupActive = supCap != null && supCap.activeSelf;
                if (supCap != null) supCap.SetActive(true);
                sceneCamGo.transform.position = new Vector3(-1.35f, 1.45f, -22.8f);
                sceneCamGo.transform.LookAt(new Vector3(0.25f, 1.02f, -19.6f));
                RenderCamera(cam, "unity_scene_supply_capsule.png");
                if (supCap != null) supCap.SetActive(prevSupActive);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sceneCamGo);
            }

            // 2. Clean Studio Stage Lineup inside Unity URP (verify zero pink shaders, proper normal maps & PBR lighting!)
            var stageRoot = new GameObject("_Temp_Unity_PreviewStage");
            try
            {
                stageRoot.transform.position = new Vector3(0f, 500f, 0f);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.SetParent(stageRoot.transform, false);
                floor.transform.localPosition = new Vector3(0f, -0.22f, 0f);
                floor.transform.localScale = new Vector3(6f, 0.04f, 5f);
                var floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                floorMat.SetColor("_BaseColor", new Color(0.11f, 0.14f, 0.19f));
                floorMat.SetFloat("_Smoothness", 0.35f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

                var keyGo = new GameObject("KeyLight");
                keyGo.transform.SetParent(stageRoot.transform, false);
                keyGo.transform.localPosition = new Vector3(-1.5f, 2.2f, -2.0f);
                keyGo.transform.LookAt(stageRoot.transform.position);
                var keyL = keyGo.AddComponent<Light>();
                keyL.type = LightType.Spot;
                keyL.spotAngle = 95f;
                keyL.range = 12f;
                keyL.color = new Color(1.0f, 0.95f, 0.88f);
                keyL.intensity = 18f;

                var fillGo = new GameObject("FillLight");
                fillGo.transform.SetParent(stageRoot.transform, false);
                fillGo.transform.localPosition = new Vector3(1.8f, 1.2f, -1.5f);
                var fillL = fillGo.AddComponent<Light>();
                fillL.type = LightType.Point;
                fillL.color = new Color(0.75f, 0.88f, 1.0f);
                fillL.range = 10f;
                fillL.intensity = 7f;

                var camGo = new GameObject("StageCam");
                camGo.transform.SetParent(stageRoot.transform, false);
                var cam = camGo.AddComponent<Camera>();
                var cData = camGo.AddComponent<UniversalAdditionalCameraData>();
                cData.renderPostProcessing = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.08f, 0.10f, 0.15f, 1f);
                cam.fieldOfView = 32f;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 20f;

                void CaptureGroup(string filename, (string goName, Vector3 pos, Vector3 euler, float scale)[] items, Vector3 camPos, Vector3 lookAt)
                {
                    var clones = new List<GameObject>();
                    foreach (var it in items)
                    {
                        var src = FindObjectEvenIfInactive(it.goName);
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
                    RenderCamera(cam, filename);
                    foreach (var cl in clones) UnityEngine.Object.DestroyImmediate(cl);
                }

                CaptureGroup(
                    "unity_urp_hero_tools.png",
                    new[]
                    {
                        ("VR_Pomogator_Drone",       new Vector3(-0.92f, 0.04f,  0.00f), new Vector3(0f,  18f, 0f), 1.0f),
                        ("VR_Tool_SolderingIron",    new Vector3(-0.56f, 0.04f,  0.05f), new Vector3(28f, 206f, 0f), 1.0f),
                        ("VR_Tool_VacuumBrush",      new Vector3(-0.24f, 0.02f,  0.06f), new Vector3(22f, 204f, 0f), 1.0f),
                        ("VR_Tool_Flashlight",       new Vector3( 0.12f, 0.02f,  0.00f), new Vector3(16f, 152f, 0f), 1.0f),
                        ("VR_Tool_CrossScrewdriver", new Vector3( 0.42f, 0.04f,  0.02f), new Vector3(34f, 204f, 0f), 1.0f),
                        ("VR_Tool_StarScrewdriver",  new Vector3( 0.66f, 0.04f,  0.02f), new Vector3(34f, 204f, 0f), 1.0f),
                        ("VR_Tool_Tape",             new Vector3( 0.88f, -0.14f, -0.06f), new Vector3(-14f, 22f, 0f), 1.0f),
                        ("VR_Teleport_Beacon_Flag",  new Vector3( 1.10f, -0.20f,  0.06f), new Vector3(0f,  16f, 0f), 0.42f),
                    },
                    new Vector3(0.12f, 0.62f, -2.95f),
                    new Vector3(0.12f, 0.04f, 0.0f)
                );

                // Also capture Character_SaboteurBot + Part_PSUSupplyPack directly inside Unity 6 URP!
                var sabPref = AssetDatabase.LoadAssetAtPath<GameObject>($"{ResourceModelsDir}/Character_SaboteurBot.fbx");
                var pckPref = AssetDatabase.LoadAssetAtPath<GameObject>($"{Stage2ModelsDir}/Part_PSUSupplyPack.fbx");
                if (sabPref != null)
                {
                    var sabCl = (GameObject)PrefabUtility.InstantiatePrefab(sabPref, stageRoot.transform);
                    sabCl.transform.localPosition = new Vector3(0.32f, -0.19f, 0f);
                    sabCl.transform.localRotation = Quaternion.Euler(0f, 154f, 0f);
                    GameObject pckCl = null;
                    if (pckPref != null)
                    {
                        pckCl = (GameObject)PrefabUtility.InstantiatePrefab(pckPref, stageRoot.transform);
                        pckCl.transform.localPosition = new Vector3(-0.34f, -0.11f, 0.05f);
                        pckCl.transform.localRotation = Quaternion.Euler(0f, -22f, 0f);
                    }
                    camGo.transform.localPosition = new Vector3(0f, 0.36f, -1.65f);
                    camGo.transform.LookAt(stageRoot.transform.TransformPoint(new Vector3(0f, 0.05f, 0f)));
                    RenderCamera(cam, "unity_urp_saboteur_pack.png");
                    UnityEngine.Object.DestroyImmediate(sabCl);
                    if (pckCl != null) UnityEngine.Object.DestroyImmediate(pckCl);
                }

                // Stage 8 micro-models & hero repair parts studio showcase for defense presentation!
                var stage8Items = new (string fbx, Vector3 pos, Vector3 euler, float scale)[]
                {
                    ("Part_Fuse_10A.fbx",          new Vector3(-0.78f, -0.02f, 0.00f), new Vector3(0f,  24f, 0f), 0.34f),
                    ("Part_Fuse_Blown_10A.fbx",    new Vector3(-0.54f, -0.02f, 0.00f), new Vector3(0f, -20f, 0f), 0.34f),
                    ("Part_Capacitor_Healthy.fbx", new Vector3(-0.26f, -0.06f, 0.02f), new Vector3(0f,  32f, 0f), 0.14f),
                    ("Part_Capacitor_Broken.fbx",  new Vector3( 0.02f, -0.06f, 0.02f), new Vector3(0f, -26f, 0f), 0.14f),
                    ("Part_GoldenTransistor.fbx",  new Vector3( 0.28f, -0.04f, 0.00f), new Vector3(0f,  25f, 0f), 0.42f),
                    ("Part_PsuResistor.fbx",       new Vector3( 0.54f, -0.10f, -0.04f),new Vector3(12f, 35f, 0f), 0.40f),
                    ("Part_PsuCapacitor.fbx",      new Vector3( 0.78f, -0.10f, 0.00f), new Vector3(0f, -30f, 0f), 0.40f),
                    ("Part_DustClump_A.fbx",       new Vector3(-0.62f, -0.17f, -0.34f),new Vector3(0f,  15f, 0f), 0.24f),
                    ("Part_MachineScrew.fbx",      new Vector3(-0.22f, -0.15f, -0.32f),new Vector3(28f, 18f, 0f), 0.48f),
                    ("Part_GrappleAnchor.fbx",     new Vector3( 0.20f, -0.08f, -0.32f),new Vector3(0f,  18f, 0f), 0.26f),
                    ("Part_CapsuleLatch.fbx",      new Vector3( 0.62f, -0.14f, -0.32f),new Vector3(12f, -32f,0f), 0.48f),
                };
                var s8Clones = new List<GameObject>();
                foreach (var it in stage8Items)
                {
                    var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{Stage2ModelsDir}/{it.fbx}");
                    if (pf == null) continue;
                    var cl = (GameObject)PrefabUtility.InstantiatePrefab(pf, stageRoot.transform);
                    cl.transform.localPosition = it.pos;
                    cl.transform.localRotation = Quaternion.Euler(it.euler);
                    cl.transform.localScale = Vector3.one * it.scale;
                    s8Clones.Add(cl);
                }
                camGo.transform.localPosition = new Vector3(0.0f, 0.46f, -2.15f);
                camGo.transform.LookAt(stageRoot.transform.TransformPoint(new Vector3(0.0f, -0.06f, -0.10f)));
                RenderCamera(cam, "unity_urp_stage8_models.png");
                foreach (var cl in s8Clones) UnityEngine.Object.DestroyImmediate(cl);

                UnityEngine.Object.DestroyImmediate(floorMat);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stageRoot);
            }

            Debug.Log($"[FixikiBlenderVisualsApplier] Rendered Unity 6 URP verification PNGs to {outDir}");
        }
    }
}
