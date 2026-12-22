using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Button = BNG.Button;

namespace MicroRepair.Editor
{
    public static class SceneMeshAndAtlasOptimizer
    {
        private const string PaletteTexturePath = "Assets/Textures/ColorGradientPalette.png";
        private const string PaletteMaterialPath = "Assets/Materials/Mat_Gradient_Palette.mat";
        private const string OptimizedMeshesDir = "Assets/Meshes/Optimized";

        private struct PaletteSlice
        {
            public int col;
            public int row;
            public float uMin;
            public float uMax;
            public float vMin;
            public float vMax;
        }

        private class PaletteSampler
        {
            private readonly Color[,] _samples = new Color[64, 9];
            private readonly float[,] _sampleSats = new float[64, 9];
            private static readonly float[] SampleTs = { 0.12f, 0.22f, 0.31f, 0.41f, 0.50f, 0.60f, 0.70f, 0.79f, 0.88f };

            public PaletteSampler(Texture2D tex)
            {
                const float cellH = 1f / 8f;
                for (int row = 0; row < 8; row++)
                {
                    float vCellBot = (7 - row) * cellH;
                    for (int col = 0; col < 8; col++)
                    {
                        int cellIdx = row * 8 + col;
                        float uCenter = (col + 0.5f) / 8f;
                        for (int k = 0; k < SampleTs.Length; k++)
                        {
                            Color c = tex.GetPixelBilinear(uCenter, vCellBot + SampleTs[k] * cellH);
                            _samples[cellIdx, k] = c;
                            Color.RGBToHSV(c, out _, out float sat, out _);
                            _sampleSats[cellIdx, k] = sat;
                        }
                    }
                }
            }

            public PaletteSlice MatchMaterial(Material mat)
            {
                Color target = GetBaseColor(mat);
                Color.RGBToHSV(target, out _, out float targetSat, out _);

                int bestCell = 0;
                int bestK = 4;
                float bestScore = float.MaxValue;

                for (int cell = 0; cell < 64; cell++)
                {
                    for (int k = 0; k < SampleTs.Length; k++)
                    {
                        Color s = _samples[cell, k];
                        float dr = target.r - s.r;
                        float dg = target.g - s.g;
                        float db = target.b - s.b;
                        float rgbDist = Mathf.Sqrt(dr * dr + dg * dg + db * db);
                        float satPenalty = 0.35f * Mathf.Abs(targetSat - _sampleSats[cell, k]);
                        float score = rgbDist + satPenalty;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestCell = cell;
                            bestK = k;
                        }
                    }
                }

                int col = bestCell % 8;
                int row = bestCell / 8;
                float bestT = SampleTs[bestK];

                const float cellH = 1f / 8f;
                const float span = 0.34f;
                float tLow = Mathf.Clamp(bestT - 0.14f, 0.10f, 0.90f - span);
                float tHigh = Mathf.Clamp(tLow + span, 0.10f + span, 0.90f);
                float vCellBot = (7 - row) * cellH;

                return new PaletteSlice
                {
                    col = col,
                    row = row,
                    uMin = col / 8f + 0.015f,
                    uMax = (col + 1) / 8f - 0.015f,
                    vMin = vCellBot + tLow * cellH,
                    vMax = vCellBot + tHigh * cellH
                };
            }

            private static Color GetBaseColor(Material mat)
            {
                if (mat == null) return new Color(0.55f, 0.55f, 0.55f);
                if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
                if (mat.HasProperty("_Color")) return mat.color;
                return new Color(0.55f, 0.55f, 0.55f);
            }
        }

        private class MeshEntry
        {
            public MeshRenderer renderer;
            public MeshFilter filter;
        }

        private class OptimizationContext
        {
            public PaletteSampler palette;
            public Material paletteMat;
            public HashSet<GameObject> protectedNodes = new HashSet<GameObject>();
            public HashSet<Renderer> materialProtectedRenderers = new HashSet<Renderer>();
            public HashSet<string> usedAssetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<Mesh> tempMeshes = new List<Mesh>();
            public int fanCombinedCount;
            public int assemblyCombinedCount;
            public int standaloneBakedCount;
            public int nonReadableSkipped;
        }

        [MenuItem("Tools/MicroRepair/⚡ Оптимизировать меши и палитру", false, 6)]
        public static void OptimizeSceneMeshesAndPalette()
        {
            var beforeRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var beforeTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int beforeUniqueMats = CountUniqueMaterials(beforeRenderers);

            if (!EnsurePaletteTextureAndMaterial(out Texture2D paletteTex, out Material paletteMat))
            {
                Debug.LogError("[SceneMeshAndAtlasOptimizer] Не удалось подготовить текстуру или материал палитры.");
                return;
            }

            PrepareOptimizedMeshFolder();

            var ctx = new OptimizationContext
            {
                palette = new PaletteSampler(paletteTex),
                paletteMat = paletteMat
            };

            try
            {
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("Optimize Meshes and Gradient Palette");
                int undoGroup = Undo.GetCurrentGroup();

                // Remove dead disabled button templates inside VR_Main_Breaker_Lever first
                CleanDisabledLeverButtons();

                // Build protected object & material sets before mutating hierarchy
                PreloadUsedAssetNames(ctx);
                BuildProtectedSets(ctx);

                // 1. Merge each Fan_Rotor (11 sub-meshes -> 1 rotating mesh)
                OptimizeFanRotors(ctx);

                // 2. Merge complex static assemblies under Motherboard, Computer_Case, VR_MVP_Gameplay
                OptimizeComplexAssemblies(ctx);

                // 3. Re-bake remaining standalone solid meshes onto Mat_Gradient_Palette
                BakeRemainingStandaloneMeshes(ctx);

                // 4. Delete unreferenced old .asset meshes from Assets/Meshes/Optimized
                PruneUnusedOptimizedMeshes();

                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();
                Undo.CollapseUndoOperations(undoGroup);
            }
            finally
            {
                foreach (var tmp in ctx.tempMeshes)
                {
                    if (tmp != null) UnityEngine.Object.DestroyImmediate(tmp);
                }
            }

            var afterRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var afterTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int afterUniqueMats = CountUniqueMaterials(afterRenderers);

            Debug.Log(
                $"<color=#00ff88><b>[Оптимизация завершена]</b></color> " +
                $"Transforms: {beforeTransforms.Length} -> {afterTransforms.Length} | " +
                $"MeshRenderers: {beforeRenderers.Length} -> {afterRenderers.Length} | " +
                $"Unique Materials: {beforeUniqueMats} -> {afterUniqueMats} | " +
                $"Fans merged: {ctx.fanCombinedCount}, Assemblies merged: {ctx.assemblyCombinedCount}, " +
                $"Standalone baked: {ctx.standaloneBakedCount}, Skipped unreadable: {ctx.nonReadableSkipped}");
        }

        private static bool EnsurePaletteTextureAndMaterial(out Texture2D paletteTex, out Material paletteMat)
        {
            paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>(PaletteTexturePath);
            if (paletteTex == null)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>(PaletteTexturePath);
            }

            if (paletteTex == null)
            {
                paletteMat = null;
                Debug.LogError($"[SceneMeshAndAtlasOptimizer] Текстура не найдена: {PaletteTexturePath}");
                return false;
            }

            var importer = AssetImporter.GetAtPath(PaletteTexturePath) as TextureImporter;
            if (importer != null)
            {
                bool dirty = false;
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (!importer.isReadable) { importer.isReadable = true; dirty = true; }

                if (dirty)
                {
                    importer.SaveAndReimport();
                    paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>(PaletteTexturePath);
                }
            }

            EnsureFolder("Assets/Materials");
            paletteMat = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterialPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (paletteMat == null)
            {
                paletteMat = new Material(litShader);
                paletteMat.name = "Mat_Gradient_Palette";
                AssetDatabase.CreateAsset(paletteMat, PaletteMaterialPath);
            }
            else if (paletteMat.shader != litShader && litShader != null)
            {
                paletteMat.shader = litShader;
            }

            if (paletteMat.HasProperty("_BaseMap")) paletteMat.SetTexture("_BaseMap", paletteTex);
            paletteMat.mainTexture = paletteTex;
            if (paletteMat.HasProperty("_BaseColor")) paletteMat.SetColor("_BaseColor", Color.white);
            paletteMat.color = Color.white;
            if (paletteMat.HasProperty("_Metallic")) paletteMat.SetFloat("_Metallic", 0.12f);
            if (paletteMat.HasProperty("_Smoothness")) paletteMat.SetFloat("_Smoothness", 0.22f);
            paletteMat.enableInstancing = true;
            EditorUtility.SetDirty(paletteMat);
            return true;
        }

        private static void PrepareOptimizedMeshFolder()
        {
            EnsureFolder(OptimizedMeshesDir);
        }

        private static void PruneUnusedOptimizedMeshes()
        {
            var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mf != null && mf.sharedMesh != null)
                {
                    string p = AssetDatabase.GetAssetPath(mf.sharedMesh);
                    if (!string.IsNullOrEmpty(p)) usedPaths.Add(p);
                }
            }
            foreach (var mc in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mc != null && mc.sharedMesh != null)
                {
                    string p = AssetDatabase.GetAssetPath(mc.sharedMesh);
                    if (!string.IsNullOrEmpty(p)) usedPaths.Add(p);
                }
            }

            string[] existingGuids = AssetDatabase.FindAssets("t:Mesh", new[] { OptimizedMeshesDir });
            foreach (string guid in existingGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path) && !usedPaths.Contains(path))
                {
                    AssetDatabase.DeleteAsset(path);
                }
            }
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;

            string[] parts = assetPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static void PreloadUsedAssetNames(OptimizationContext ctx)
        {
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                string p = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (!string.IsNullOrEmpty(p) && p.StartsWith(OptimizedMeshesDir, StringComparison.OrdinalIgnoreCase))
                {
                    ctx.usedAssetNames.Add(System.IO.Path.GetFileNameWithoutExtension(p));
                }
            }
            foreach (var mc in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mc == null || mc.sharedMesh == null) continue;
                string p = AssetDatabase.GetAssetPath(mc.sharedMesh);
                if (!string.IsNullOrEmpty(p) && p.StartsWith(OptimizedMeshesDir, StringComparison.OrdinalIgnoreCase))
                {
                    ctx.usedAssetNames.Add(System.IO.Path.GetFileNameWithoutExtension(p));
                }
            }
        }

        private static void CleanDisabledLeverButtons()
        {
            foreach (string leverName in new[] { "VR_Main_Breaker_Lever", "Macro_Breaker_Lever_Prefab" })
            {
                var leverGo = GameObject.Find(leverName);
                if (leverGo == null) continue;

                UnpackIfPrefab(leverGo);
                for (int i = leverGo.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = leverGo.transform.GetChild(i);
                    if (child != null && child.name.StartsWith("BNG_Buttons", StringComparison.Ordinal))
                    {
                        Undo.DestroyObjectImmediate(child.gameObject);
                    }
                }
            }
        }

        private static void BuildProtectedSets(OptimizationContext ctx)
        {
            var rig = GameObject.Find("XR_Rig_Fixiki");
            if (rig != null)
            {
                foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
                {
                    ctx.protectedNodes.Add(t.gameObject);
                }
            }

            string[] explicitProtectedNames =
            {
                "GPU_RGB_LED_Bar",
                "GPU_Balcony_Walkway",
                "Power_Indicator_Lamp",
                "Power_Console_Beacon",
                "SolderPad_0",
                "SolderPad_1",
                "VR_Solder_Zone",
                "Solder_Heat_Indicator",
                "VR_NewCap_SnapZone",
                "VR_EmptySocket_Hologram",
                "RAM_Stick_Ghost",
                "GPU_8Pin_Ghost",
                "VR_Diagnostic_Board",
                "VR_Main_Breaker_Lever",
                "VR_Start_Test_Button",
                "VR_Tool_VacuumBrush",
                "VR_Tool_SolderingIron",
                "Macro_GPU_LED_Bar",
                "Macro_RAM_Status_Lamp",
                "Macro_RAM_Ghost",
                "Upper_Aux_Ghost",
                "Cobweb_Visual_Root",
                "Cobweb_Pile_0",
                "Cobweb_Pile_1",
                "Cobweb_Pile_2",
                "VR_Upper_4Pin_Plug",
                "Macro_RAM_Stick",
                "Macro_PSU_Breaker",
                "Macro_Start_Button_Holder",
                "Big_Scale_Button",
                "Small_Scale_Button",
                "Workshop_Diagnostic_Board",
                "HDD_Cutout_Seam_Blocker",
                "Case_Boundary_Colliders",
                "Blender_Hero_Visual",
                "Blender_SpinShaft",
                "Blender_Chest_Lid",
                "Blender_Winch_Drum",
                "Blender_Winch_CrankArm",
                "Blender_Winch_CrankHandle",
                "Blender_PSU_Transformer",
                "Blender_PSU_BulkCap_0",
                "Blender_PSU_BulkCap_1"
            };

            string[] materialProtectedNames =
            {
                "GPU_RGB_LED_Bar",
                "Power_Indicator_Lamp",
                "Power_Console_Beacon",
                "SolderPad_0",
                "SolderPad_1",
                "Status_LED",
                "Iron_Tip",
                "Solder_Heat_Indicator",
                "VR_EmptySocket_Hologram",
                "RAM_Stick_Ghost",
                "GPU_8Pin_Ghost",
                "Macro_GPU_LED_Bar",
                "Macro_RAM_Status_Lamp",
                "Macro_RAM_Ghost",
                "Upper_Aux_Ghost"
            };

            var nameProtectedSet = new HashSet<string>(explicitProtectedNames, StringComparer.Ordinal);
            var matNameProtectedSet = new HashSet<string>(materialProtectedNames, StringComparer.Ordinal);

            var allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var tr in allTransforms)
            {
                if (tr == null) continue;
                GameObject go = tr.gameObject;

                if (nameProtectedSet.Contains(go.name) || HasProtectedComponent(go))
                {
                    ctx.protectedNodes.Add(go);
                }

                var rend = go.GetComponent<Renderer>();
                if (rend != null)
                {
                    if (matNameProtectedSet.Contains(go.name) || ShouldProtectMaterial(go, rend))
                    {
                        ctx.materialProtectedRenderers.Add(rend);
                    }
                }
            }

            // Also protect serialized renderer references on VR scripts via SerializedObject
            ProtectSerializedRendererField<MicroRepair.VR.VRSolderingIron>(ctx, "tipRenderer");
            ProtectSerializedRendererField<MicroRepair.VR.VRGrappleAnchor>(ctx, "ringRenderer");
            ProtectSerializedRendererField<MicroRepair.VR.VRPowerBreaker>(ctx, "indicatorLamp");
            ProtectSerializedRendererField<MicroRepair.VR.VRPowerBreaker>(ctx, "beaconRenderer");
            ProtectSerializedRendererField<MicroRepair.VR.VRStartButton>(ctx, "capRenderer");
            ProtectSerializedRendererField<MicroRepair.VR.VRMacroRamSlot>(ctx, "statusLampRenderer");
            ProtectSerializedRendererField<MicroRepair.VR.PCRepairGameManager>(ctx, "macroGpuLedRenderer");
        }

        private static void ProtectSerializedRendererField<T>(OptimizationContext ctx, string propName) where T : MonoBehaviour
        {
            foreach (var comp in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (comp == null) continue;
                var so = new SerializedObject(comp);
                var prop = so.FindProperty(propName);
                if (prop != null && prop.objectReferenceValue is Renderer r)
                {
                    ctx.materialProtectedRenderers.Add(r);
                    ctx.protectedNodes.Add(r.gameObject);
                }
            }
        }

        private static bool HasProtectedComponent(GameObject go)
        {
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp == null) continue;
                string tn = comp.GetType().Name;
                if (comp is Canvas
                    || comp is Graphic
                    || comp is Light
                    || comp is ParticleSystem
                    || comp is LineRenderer
                    || comp is HingeJoint
                    || comp is ConfigurableJoint
                    || tn == "FanRotator"
                    || tn == "Grabbable"
                    || tn == "GrabbableChild"
                    || tn == "GrabPoint"
                    || tn == "Lever"
                    || tn == "Button"
                    || tn == "SnapZone"
                    || tn == "GrabbablesInTrigger"
                    || tn == "JointHelper"
                    || tn == "VRDiagnosticBoard"
                    || tn == "FixableCapacitor"
                    || tn == "VRCapacitorRepairStation"
                    || tn == "VRSnapRepairTask"
                    || tn == "VRPowerBreaker"
                    || tn == "VRStartButton"
                    || tn == "VRGrappleAnchor"
                    || tn == "VRVacuumBrush"
                    || tn == "VRSolderingIron"
                    || tn == "DustPile"
                    || tn == "VRCobwebBarrier"
                    || tn == "VRDustGroupTask"
                    || tn == "VRMacroRamSlot"
                    || tn == "VRScaleModeController"
                    || tn == "VRPSUQuestManager"
                    || tn == "VRFuseSlot"
                    || tn == "VRFuseItem"
                    || tn == "VRCircuitSwitchPuzzle"
                    || tn == "VRCircuitSwitchHitbox"
                    || tn == "VRScrew"
                    || tn == "VRScrewPanel"
                    || tn == "VRHingedDoor"
                    || tn == "VRFrayedCableTask"
                    || tn == "VRTapeRollTool"
                    || tn == "VRFlashlightTool"
                    || tn == "VRMultimeterTool"
                    || tn == "VRScrewdriverTool"
                    || tn == "VRPomogator"
                    || tn == "VRPomogatorSlotButton"
                    || tn == "VRRamWinch"
                    || tn == "VRTeleportBeaconFlag"
                    || tn == "VRTeleportUrn"
                    || tn == "VRCollectibleTransistor"
                    || tn == "VRTransistorCoinManager"
                    || tn == "VRCurvedCableBundle"
                    || tn == "VRSealedOrderManager"
                    || tn == "VRChestScaleTrigger"
                    || tn == "VRPsuStabilizerPuzzle"
                    || tn == "VRPsuComponentPart"
                    || tn == "VRPsuComponentSlot"
                    || tn == "VRPsuSolderRouter"
                    || tn == "VRPsuTestButtonTrigger"
                    || tn == "VRFingerMultimeter"
                    || tn == "VRReverseTeleportPortal"
                    || tn == "VRPostRepairCleanupManager"
                    || tn == "VRDisposableItemTag")
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ShouldProtectMaterial(GameObject go, Renderer rend)
        {
            if (go.GetComponent<Button>() != null
                || go.GetComponent<ParticleSystemRenderer>() != null
                || go.GetComponent<LineRenderer>() != null
                || go.GetComponentInParent<Canvas>() != null)
            {
                return true;
            }

            foreach (var m in rend.sharedMaterials)
            {
                if (m == null) continue;
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") >= 0.5f) return true;
                string mn = m.name;
                if (mn.IndexOf("Ghost", StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("Hologram", StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("Solder_Glow", StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.IndexOf("ValidTeleport", StringComparison.OrdinalIgnoreCase) >= 0
                    || mn.StartsWith("Mat_Pipe_", StringComparison.Ordinal)
                    || mn.StartsWith("Mat_SwRing_", StringComparison.Ordinal)
                    || mn.StartsWith("Mat_Term_", StringComparison.Ordinal)
                    || mn == "Mat_Button_Cap"
                    || mn == "Mat_Block2_ShieldGlass"
                    || mn == "Mat_Block2_FuseGhost"
                    || mn == "Mat_Block2_CircuitPulse"
                    || mn == "Mat_Block1_WarrantyLid"
                    || mn == "Mat_Block1_SealStrip"
                    || mn == "Mat_Block1_PortalCyan"
                    || mn == "Mat_Block1_OrangeBtn"
                    || mn.StartsWith("Mat_Block3_Polarity", StringComparison.Ordinal)
                    || mn.StartsWith("Mat_Block3_Tape", StringComparison.Ordinal)
                    || mn == "Mat_Block3_CopperBare"
                    || mn.StartsWith("M_Hero_", StringComparison.Ordinal)
                    || mn.StartsWith("M_Env_", StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static void OptimizeFanRotors(OptimizationContext ctx)
        {
            var fans = UnityEngine.Object.FindObjectsByType<MicroRepair.FanRotator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int index = 0;
            foreach (var fan in fans)
            {
                if (fan == null) continue;
                GameObject rotorGo = fan.gameObject;
                UnpackIfPrefab(rotorGo);

                var existingFanMr = rotorGo.GetComponent<MeshRenderer>();
                var entries = CollectMeshEntries(rotorGo, ctx, includeProtectedSelf: true);
                if (existingFanMr != null &&
                    existingFanMr.sharedMaterials.Length == 1 &&
                    existingFanMr.sharedMaterials[0] == ctx.paletteMat &&
                    entries.Count <= 1)
                {
                    continue;
                }
                if (entries.Count == 0) continue;

                string assetName = $"FanRotor_{index++}_{GetHierarchyPathTag(rotorGo)}";
                Mesh combinedMesh = BuildCombinedMeshAsset(entries, rotorGo.transform, assetName, ctx);
                if (combinedMesh == null) continue;

                // Destroy merged blade/hub children before assigning combined mesh to Fan_Rotor itself
                for (int i = rotorGo.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = rotorGo.transform.GetChild(i);
                    if (child != null && !IsOrHasProtectedDescendant(child, ctx.protectedNodes))
                    {
                        Undo.DestroyObjectImmediate(child.gameObject);
                    }
                }

                StripProBuilderComponents(rotorGo);
                AssignMeshAndMaterial(rotorGo, combinedMesh, ctx.paletteMat);
                ctx.fanCombinedCount++;
            }
        }

        private static void OptimizeComplexAssemblies(OptimizationContext ctx)
        {
            string[] fullAssemblyNames =
            {
                // Motherboard assemblies
                "GPU_Graphics_Card",
                "CPU_Tower_Cooler",
                "Northbridge_Heatsink",
                "Southbridge_ProBuilder",
                "VRM_Power_Section",
                "PCB_Mounting_Holes",
                "Back_IO_Panel",
                "CPU_Socket_Area",
                "RAM_Slots_Area",
                "Expansion_Slots_Area",
                "Storage_And_Power_Section",
                "Integrated_Circuits_ICs",
                // Computer Case assemblies
                "Chassis_Floor_And_Tray",
                "Interior_Chassis_Walls",
                "Drive_Bay_Rack",
                "Hard_Drive_3_5",
                "Power_Supply_Unit",
                "Cables_And_Wiring",
                // Expansion World assemblies
                "Workshop_Room_Static",
                "Macro_Desktop_PC_Static",
                "GPU_Divider_Static",
                "Upper_L_Board_Static",
                "South_Vacuum_Shelf",
                "Case_Seals_Static"
            };

            foreach (string name in fullAssemblyNames)
            {
                GameObject root = GameObject.Find(name);
                if (root == null) continue;
                CombineAssemblyRoot(root, name, ctx);
            }

            // Workbench & Console: merge only their static structural frame children into 1 child mesh
            CombineSelectedStaticChildren(
                "VR_Repair_Workbench",
                "Workbench_Frame",
                new[] { "Bench_TableTop", "Bench_Accent_Trim", "Bench_Leg_FL", "Bench_Leg_FR", "Bench_Leg_BL", "Bench_Leg_BR" },
                ctx);

            CombineSelectedStaticChildren(
                "VR_Power_Control_Panel",
                "Console_Frame",
                new[] { "Console_Base_Pedestal", "Console_Top_Deck", "Console_Backboard" },
                ctx);
        }

        private static void CombineAssemblyRoot(GameObject groupRoot, string label, OptimizationContext ctx)
        {
            UnpackIfPrefab(groupRoot);

            // Re-parent protected descendants (like Fan_Rotor, GPU_RGB_LED_Bar, GPU_Balcony_Walkway)
            // directly onto groupRoot before merging & removing static frame containers.
            var protectedSubRoots = CollectTopProtectedDescendants(groupRoot.transform, ctx.protectedNodes);
            foreach (Transform p in protectedSubRoots)
            {
                if (p.parent != groupRoot.transform)
                {
                    Undo.SetTransformParent(p, groupRoot.transform, true, "Reparent Protected Node");
                }
            }

            var entries = new List<MeshEntry>();
            bool hadAnyCollider = false;

            foreach (var mr in groupRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                if (mr.gameObject != groupRoot && IsDescendantOfAny(mr.transform, protectedSubRoots)) continue;
                if (!mr.gameObject.activeInHierarchy) continue;
                if (ctx.materialProtectedRenderers.Contains(mr)) continue;

                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                entries.Add(new MeshEntry { renderer = mr, filter = mf });
            }

            foreach (var col in groupRoot.GetComponentsInChildren<Collider>(true))
            {
                if (col == null) continue;
                if (col.gameObject != groupRoot && IsDescendantOfAny(col.transform, protectedSubRoots)) continue;
                if (col.enabled && col.gameObject.activeInHierarchy)
                {
                    hadAnyCollider = true;
                    break;
                }
            }

            if (entries.Count == 0) return;

            if (entries.Count == 1 &&
                entries[0].renderer.gameObject == groupRoot &&
                entries[0].renderer.sharedMaterials.Length == 1 &&
                entries[0].renderer.sharedMaterials[0] == ctx.paletteMat)
            {
                return;
            }

            Mesh combinedMesh = BuildCombinedMeshAsset(entries, groupRoot.transform, $"Combined_{label}", ctx);
            if (combinedMesh == null) return;

            // Remove all non-protected children (static geometry + stale inactive parts like lower GPU 8-pin socket)
            for (int i = groupRoot.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = groupRoot.transform.GetChild(i);
                if (child == null) continue;
                if (protectedSubRoots.Contains(child) || IsOrHasProtectedDescendant(child, ctx.protectedNodes)) continue;
                Undo.DestroyObjectImmediate(child.gameObject);
            }

            // Remove old colliders on root before attaching unified static MeshCollider
            foreach (var col in groupRoot.GetComponents<Collider>())
            {
                Undo.DestroyObjectImmediate(col);
            }

            StripProBuilderComponents(groupRoot);
            AssignMeshAndMaterial(groupRoot, combinedMesh, ctx.paletteMat);

            if (hadAnyCollider && groupRoot.GetComponent<Rigidbody>() == null)
            {
                var mc = Undo.AddComponent<MeshCollider>(groupRoot);
                mc.sharedMesh = combinedMesh;
                mc.convex = false;
            }

            ctx.assemblyCombinedCount++;
        }

        private static void CombineSelectedStaticChildren(string parentName, string frameChildName, string[] childNames, OptimizationContext ctx)
        {
            GameObject parent = GameObject.Find(parentName);
            if (parent == null) return;

            UnpackIfPrefab(parent);

            Transform existingFrame = parent.transform.Find(frameChildName);
            if (existingFrame != null && childNames.Length > 0 && parent.transform.Find(childNames[0]) == null)
            {
                // Already merged earlier; standalone bake pass handles updating if needed
                return;
            }

            var targetSet = new HashSet<string>(childNames, StringComparer.Ordinal);
            var entries = new List<MeshEntry>();
            var toDestroy = new List<GameObject>();
            bool hadCollider = false;

            foreach (Transform ch in parent.transform)
            {
                if (ch == null || !targetSet.Contains(ch.name)) continue;
                toDestroy.Add(ch.gameObject);
                if (!ch.gameObject.activeInHierarchy) continue;

                var mr = ch.GetComponent<MeshRenderer>();
                var mf = ch.GetComponent<MeshFilter>();
                if (mr != null && mf != null && mf.sharedMesh != null)
                {
                    entries.Add(new MeshEntry { renderer = mr, filter = mf });
                }

                if (ch.GetComponent<Collider>() != null) hadCollider = true;
            }

            if (entries.Count == 0) return;

            GameObject frameGo = new GameObject(frameChildName);
            Undo.RegisterCreatedObjectUndo(frameGo, $"Create {frameChildName}");
            frameGo.transform.SetParent(parent.transform, false);
            frameGo.transform.localPosition = Vector3.zero;
            frameGo.transform.localRotation = Quaternion.identity;
            frameGo.transform.localScale = Vector3.one;
            frameGo.layer = parent.layer;

            Mesh combinedMesh = BuildCombinedMeshAsset(entries, frameGo.transform, $"Combined_{frameChildName}", ctx);
            if (combinedMesh == null)
            {
                Undo.DestroyObjectImmediate(frameGo);
                return;
            }

            AssignMeshAndMaterial(frameGo, combinedMesh, ctx.paletteMat);
            if (hadCollider)
            {
                var mc = Undo.AddComponent<MeshCollider>(frameGo);
                mc.sharedMesh = combinedMesh;
                mc.convex = false;
            }

            foreach (var old in toDestroy)
            {
                if (old != null) Undo.DestroyObjectImmediate(old);
            }

            ctx.assemblyCombinedCount++;
        }

        private static void BakeRemainingStandaloneMeshes(OptimizationContext ctx)
        {
            string[] rootNames = { "Motherboard", "Computer_Case", "VR_MVP_Gameplay", "Plane", "VR_Expansion_World" };
            var allRenderers = new List<MeshRenderer>();

            foreach (string rName in rootNames)
            {
                GameObject rGo = GameObject.Find(rName);
                if (rGo == null) continue;
                allRenderers.AddRange(rGo.GetComponentsInChildren<MeshRenderer>(true));
            }

            foreach (var mr in allRenderers)
            {
                if (mr == null) continue;
                GameObject go = mr.gameObject;
                if (ctx.materialProtectedRenderers.Contains(mr)) continue;

                // Skip objects inside XR Rig or already using the gradient palette material
                if (IsUnderRootName(mr.transform, "XR_Rig_Fixiki")) continue;
                if (mr.sharedMaterials.Length == 1 && mr.sharedMaterials[0] == ctx.paletteMat) continue;

                var mf = go.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                UnpackIfPrefab(go);

                var singleEntry = new List<MeshEntry> { new MeshEntry { renderer = mr, filter = mf } };
                Mesh bakedMesh = BuildCombinedMeshAsset(singleEntry, go.transform, $"Baked_{GetHierarchyPathTag(go)}", ctx);
                if (bakedMesh == null) continue;

                StripProBuilderComponents(go);
                AssignMeshAndMaterial(go, bakedMesh, ctx.paletteMat);

                var mc = go.GetComponent<MeshCollider>();
                if (mc != null)
                {
                    bool hadRb = go.GetComponent<Rigidbody>() != null;
                    mc.sharedMesh = bakedMesh;
                    if (hadRb) mc.convex = true;
                    EditorUtility.SetDirty(mc);
                }

                ctx.standaloneBakedCount++;
            }
        }

        private static Mesh BuildCombinedMeshAsset(List<MeshEntry> entries, Transform targetRoot, string rawName, OptimizationContext ctx)
        {
            var combines = new List<CombineInstance>();
            int totalVerts = 0;

            foreach (var entry in entries)
            {
                Mesh source = entry.filter.sharedMesh;
                if (source == null) continue;
                if (!source.isReadable)
                {
                    ctx.nonReadableSkipped++;
                    Debug.LogWarning($"[SceneMeshAndAtlasOptimizer] Пропущен нечитаемый меш (isReadable=false): {entry.filter.name} ({source.name})");
                    continue;
                }

                Matrix4x4 localMatrix = (entry.filter.transform == targetRoot)
                    ? Matrix4x4.identity
                    : targetRoot.worldToLocalMatrix * entry.filter.transform.localToWorldMatrix;

                bool flipWinding = localMatrix.determinant < 0f;
                Material[] mats = entry.renderer.sharedMaterials;
                int subCount = Mathf.Max(1, source.subMeshCount);

                Vector3[] srcVerts = source.vertices;
                Vector3[] srcNormals = source.normals;
                Vector2[] srcUvs = source.uv;
                bool hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
                bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;

                for (int s = 0; s < subCount; s++)
                {
                    int[] subTris = source.GetTriangles(s);
                    if (subTris == null || subTris.Length == 0) continue;

                    Material srcMat = (mats != null && mats.Length > 0) ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                    PaletteSlice slice = ctx.palette.MatchMaterial(srcMat);

                    Mesh piece = BuildRemappedSubmeshPiece(
                        srcVerts, srcNormals, srcUvs, hasNormals, hasUvs,
                        subTris, subCount == 1, slice, flipWinding);

                    ctx.tempMeshes.Add(piece);
                    totalVerts += piece.vertexCount;
                    combines.Add(new CombineInstance { mesh = piece, transform = localMatrix });
                }
            }

            if (combines.Count == 0) return null;

            Mesh finalMesh = new Mesh();
            string safeName = MakeUniqueAssetName(SanitizeFileName(rawName), ctx.usedAssetNames);
            finalMesh.name = safeName;
            if (totalVerts > 60000)
            {
                finalMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            finalMesh.CombineMeshes(combines.ToArray(), true, true);
            finalMesh.RecalculateBounds();

            string assetPath = $"{OptimizedMeshesDir}/{safeName}.asset";
            AssetDatabase.CreateAsset(finalMesh, assetPath);
            return finalMesh;
        }

        private static Mesh BuildRemappedSubmeshPiece(
            Vector3[] srcVerts,
            Vector3[] srcNormals,
            Vector2[] srcUvs,
            bool hasNormals,
            bool hasUvs,
            int[] subTris,
            bool singleSubmesh,
            PaletteSlice slice,
            bool flipWinding)
        {
            Vector3[] outVerts;
            Vector3[] outNormals;
            Vector2[] outUvs;
            int[] outTris = new int[subTris.Length];

            if (singleSubmesh)
            {
                outVerts = (Vector3[])srcVerts.Clone();
                outNormals = hasNormals ? (Vector3[])srcNormals.Clone() : null;
                outUvs = new Vector2[srcVerts.Length];
                Array.Copy(subTris, outTris, subTris.Length);

                ComputeYRange(outVerts, out float minY, out float maxY);
                float rangeY = maxY - minY;
                for (int i = 0; i < outVerts.Length; i++)
                {
                    float normU = hasUvs ? Mathf.Clamp01(srcUvs[i].x) : 0.5f;
                    float normV = rangeY > 0.0005f
                        ? Mathf.Clamp01((outVerts[i].y - minY) / rangeY)
                        : (hasUvs ? Mathf.Clamp01(srcUvs[i].y) : 0.5f);
                    outUvs[i] = new Vector2(Mathf.Lerp(slice.uMin, slice.uMax, normU), Mathf.Lerp(slice.vMin, slice.vMax, normV));
                }
            }
            else
            {
                var remap = new Dictionary<int, int>();
                var vList = new List<Vector3>();
                var nList = hasNormals ? new List<Vector3>() : null;
                var uvSrcList = new List<Vector2>();

                for (int t = 0; t < subTris.Length; t++)
                {
                    int oldIdx = subTris[t];
                    if (!remap.TryGetValue(oldIdx, out int newIdx))
                    {
                        newIdx = vList.Count;
                        remap[oldIdx] = newIdx;
                        vList.Add(srcVerts[oldIdx]);
                        if (hasNormals) nList.Add(srcNormals[oldIdx]);
                        uvSrcList.Add(hasUvs ? srcUvs[oldIdx] : new Vector2(0.5f, 0.5f));
                    }
                    outTris[t] = newIdx;
                }

                outVerts = vList.ToArray();
                outNormals = hasNormals ? nList.ToArray() : null;
                outUvs = new Vector2[outVerts.Length];

                ComputeYRange(outVerts, out float minY, out float maxY);
                float rangeY = maxY - minY;
                for (int i = 0; i < outVerts.Length; i++)
                {
                    float normU = Mathf.Clamp01(uvSrcList[i].x);
                    float normV = rangeY > 0.0005f
                        ? Mathf.Clamp01((outVerts[i].y - minY) / rangeY)
                        : Mathf.Clamp01(uvSrcList[i].y);
                    outUvs[i] = new Vector2(Mathf.Lerp(slice.uMin, slice.uMax, normU), Mathf.Lerp(slice.vMin, slice.vMax, normV));
                }
            }

            if (flipWinding)
            {
                for (int t = 0; t + 2 < outTris.Length; t += 3)
                {
                    int tmp = outTris[t + 1];
                    outTris[t + 1] = outTris[t + 2];
                    outTris[t + 2] = tmp;
                }
            }

            Mesh piece = new Mesh();
            if (outVerts.Length > 60000)
            {
                piece.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            piece.vertices = outVerts;
            if (outNormals != null) piece.normals = outNormals;
            piece.uv = outUvs;
            piece.triangles = outTris;
            if (outNormals == null) piece.RecalculateNormals();
            return piece;
        }

        private static void ComputeYRange(Vector3[] verts, out float minY, out float maxY)
        {
            minY = float.MaxValue;
            maxY = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                float y = verts[i].y;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        private static void AssignMeshAndMaterial(GameObject targetGo, Mesh mesh, Material paletteMat)
        {
            var mf = targetGo.GetComponent<MeshFilter>();
            if (mf == null) mf = Undo.AddComponent<MeshFilter>(targetGo);
            Undo.RecordObject(mf, "Assign Optimized Mesh");
            mf.sharedMesh = mesh;
            EditorUtility.SetDirty(mf);

            var mr = targetGo.GetComponent<MeshRenderer>();
            if (mr == null) mr = Undo.AddComponent<MeshRenderer>(targetGo);
            Undo.RecordObject(mr, "Assign Gradient Palette Material");
            mr.sharedMaterials = new[] { paletteMat };
            EditorUtility.SetDirty(mr);
        }

        private static List<MeshEntry> CollectMeshEntries(GameObject root, OptimizationContext ctx, bool includeProtectedSelf)
        {
            var entries = new List<MeshEntry>();
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || !mr.gameObject.activeInHierarchy) continue;
                if (ctx.materialProtectedRenderers.Contains(mr)) continue;
                if (mr.gameObject != root && ctx.protectedNodes.Contains(mr.gameObject)) continue;
                if (!includeProtectedSelf && mr.gameObject == root && ctx.protectedNodes.Contains(mr.gameObject)) continue;

                var mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    entries.Add(new MeshEntry { renderer = mr, filter = mf });
                }
            }
            return entries;
        }

        private static List<Transform> CollectTopProtectedDescendants(Transform root, HashSet<GameObject> protectedNodes)
        {
            var result = new List<Transform>();
            CollectTopProtectedRecursive(root, root, protectedNodes, result);
            return result;
        }

        private static void CollectTopProtectedRecursive(Transform current, Transform root, HashSet<GameObject> protectedNodes, List<Transform> result)
        {
            foreach (Transform child in current)
            {
                if (child != root && protectedNodes.Contains(child.gameObject))
                {
                    result.Add(child);
                }
                else
                {
                    CollectTopProtectedRecursive(child, root, protectedNodes, result);
                }
            }
        }

        private static bool IsOrHasProtectedDescendant(Transform t, HashSet<GameObject> protectedNodes)
        {
            if (protectedNodes.Contains(t.gameObject)) return true;
            foreach (Transform child in t)
            {
                if (IsOrHasProtectedDescendant(child, protectedNodes)) return true;
            }
            return false;
        }

        private static bool IsDescendantOfAny(Transform t, List<Transform> roots)
        {
            foreach (var r in roots)
            {
                if (r != null && t.IsChildOf(r)) return true;
            }
            return false;
        }

        private static bool IsUnderRootName(Transform t, string rootName)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (cur.name == rootName) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void UnpackIfPrefab(GameObject go)
        {
            if (go == null) return;
            while (PrefabUtility.IsPartOfPrefabInstance(go))
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
                if (root == null) break;
                PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
        }

        private static void StripProBuilderComponents(GameObject go)
        {
            if (go == null) return;

            // Destroy ProBuilderShape BEFORE ProBuilderMesh due to [RequireComponent]
            var shapes = new List<Component>();
            var meshes = new List<Component>();
            var others = new List<Component>();

            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp == null) continue;
                string tn = comp.GetType().Name;
                if (!tn.Contains("ProBuilder")) continue;

                if (tn.Contains("Shape")) shapes.Add(comp);
                else if (tn.Contains("Mesh")) meshes.Add(comp);
                else others.Add(comp);
            }

            foreach (var c in shapes) Undo.DestroyObjectImmediate(c);
            foreach (var c in others) Undo.DestroyObjectImmediate(c);
            foreach (var c in meshes) Undo.DestroyObjectImmediate(c);
        }

        private static int CountUniqueMaterials(MeshRenderer[] renderers)
        {
            var set = new HashSet<Material>();
            foreach (var r in renderers)
            {
                if (r == null) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m != null) set.Add(m);
                }
            }
            return set.Count;
        }

        private static string GetHierarchyPathTag(GameObject go)
        {
            if (go == null) return "Mesh";
            if (go.transform.parent != null)
            {
                return $"{go.transform.parent.name}_{go.name}";
            }
            return go.name;
        }

        private static string SanitizeFileName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Mesh";
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = raw.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] == ' ' || chars[i] == '/' || chars[i] == '\\' || Array.IndexOf(invalid, chars[i]) >= 0)
                {
                    chars[i] = '_';
                }
            }
            string s = new string(chars);
            return s.Length > 64 ? s.Substring(0, 64) : s;
        }

        private static string MakeUniqueAssetName(string baseName, HashSet<string> used)
        {
            if (used.Add(baseName)) return baseName;
            int idx = 1;
            while (!used.Add($"{baseName}_{idx}")) idx++;
            return $"{baseName}_{idx}";
        }

        [MenuItem("Tools/MicroRepair/🔧 Запечь новый БП и Уборку в сцену", false, 24)]
        public static void BakePsuOverhaulToSceneMenu()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[BakePsuOverhaul] Выйди из Play Mode перед запеканием в сцену!");
                return;
            }
            bool ok = MicroRepair.VR.VRPsuOverhaulBuilder.BuildAll(destroyExistingImmediate: true);
            if (ok)
            {
                AssetDatabase.SaveAssets();
                var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(active);
                Debug.Log("<color=#4cd137><b>[BakePsuOverhaul OK] Новый БП, портал, лоток и менеджеры запечены в сцену!</b></color>");
            }
        }

        [MenuItem("Tools/MicroRepair/✅ Проверка новых механик (БП, Пальцы, Уборка)", false, 25)]
        public static void VerifyNewMechanicsMenu()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[VerifyNew] Запусти Play Mode перед проверкой!");
                return;
            }

            int fails = 0;
            void Check(bool ok, string label)
            {
                if (!ok) { fails++; Debug.LogError($"[VerifyNew FAIL] {label}"); }
                else { Debug.Log($"[VerifyNew OK] {label}"); }
            }

            var mgr = MicroRepair.VR.PCRepairGameManager.Instance;
            Check(mgr != null, "PCRepairGameManager active");
            if (mgr == null) return;

            var stab = mgr.PsuQuestManager != null ? mgr.PsuQuestManager.StabilizerPuzzle : null;
            Check(stab != null, "VRPsuStabilizerPuzzle wired");
            if (stab != null)
            {
                for (int s = 0; s < MicroRepair.VR.VRPsuStabilizerPuzzle.Seeds.Length; s++)
                {
                    int cnt = MicroRepair.VR.VRPsuStabilizerPuzzle.CountValidSolutions(s);
                    Check(cnt >= 1 && cnt <= 6, $"Stabilizer seed {s} valid solution count in [1..6] (actual: {cnt})");
                    int vPaths = MicroRepair.VR.VRPsuStabilizerPuzzle.CountUniqueVoltagePaths(s);
                    Check(vPaths == 1, $"Stabilizer seed {s} unique voltage/solder path == 1 (actual: {vPaths})");
                }
                bool anyBurnt = false;
                var allParts = UnityEngine.Object.FindObjectsByType<MicroRepair.VR.VRPsuComponentPart>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int p = 0; p < allParts.Length; p++)
                {
                    if (allParts[p] != null && allParts[p].IsBurnt) anyBurnt = true;
                }
                Check(!anyBurnt && allParts.Length == 6, $"Stabilizer has 6 healthy tray parts and zero burnt (count={allParts.Length}, anyBurnt={anyBurnt})");

                var allSlots = UnityEngine.Object.FindObjectsByType<MicroRepair.VR.VRPsuComponentSlot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < allSlots.Length; i++)
                {
                    var s = allSlots[i];
                    float dist = Vector3.Distance(s.SeatPoint.position, s.transform.position);
                    Check(dist < 0.30f, $"Slot {s.name} SeatPoint local offset OK (dist={dist:F3}m)");
                }
                var allRouters = UnityEngine.Object.FindObjectsByType<MicroRepair.VR.VRPsuSolderRouter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < allRouters.Length; i++)
                {
                    var r = allRouters[i];
                    float dist = Vector3.Distance(r.transform.position, r.transform.parent.position);
                    Transform pad0 = r.transform.Find("Pad_0");
                    Transform pad1 = r.transform.Find("Pad_1");
                    bool padsOk = pad0 != null && pad1 != null &&
                                  Vector3.Distance(pad0.position, r.transform.parent.position) < 3.0f &&
                                  Vector3.Distance(pad1.position, r.transform.parent.position) < 3.0f;
                    Check(padsOk && dist < 3.0f, $"SolderRouter {r.name} pads placed on panel (pad0={pad0?.position})");
                }

                bool solved = stab.ForceSolveForTest();
                Check(solved && stab.IsSolved, "ForceSolveForTest solves active seed & opens chest");
            }

            var pomo = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRPomogator>();
            Check(pomo != null && pomo.SlotCount == 6, $"Pomogator multimeter removed (slots: {pomo?.SlotCount ?? -1})");

            var fmm = mgr.GetComponent<MicroRepair.VR.VRFingerMultimeter>();
            Check(fmm != null, "VRFingerMultimeter attached");
            if (fmm != null && mgr.PsuQuestManager != null && mgr.PsuQuestManager.BlownSlot != null)
            {
                var prevScale = mgr.CurrentScaleMode;
                if (prevScale != MicroRepair.VR.PlayerScaleMode.SmallFixik && mgr.ScaleController != null)
                {
                    mgr.ScaleController.SnapImmediateForTest(MicroRepair.VR.PlayerScaleMode.SmallFixik);
                }
                mgr.SetPowerCut(true);
                bool probed = fmm.ForceProbeTargetForTest(mgr.PsuQuestManager.BlownSlot);
                Check(probed && mgr.PsuQuestManager.BlownSlot.IsDiagnosed, "Finger probe diagnoses blown fuse slot");
                if (prevScale != MicroRepair.VR.PlayerScaleMode.SmallFixik && mgr.ScaleController != null)
                {
                    mgr.ScaleController.SnapImmediateForTest(prevScale);
                }
            }

            var cleanup = mgr.CleanupManager;
            var portal = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRReverseTeleportPortal>();
            Check(cleanup != null && portal != null, "VRPostRepairCleanupManager & VRReverseTeleportPortal present");
            if (portal != null)
            {
                Transform pMouth = portal.transform.Find("Portal_Mouth");
                float mDist = pMouth != null ? Vector3.Distance(pMouth.position, portal.transform.position) : 999f;
                Check(mDist < 1.0f, $"VRReverseTeleportPortal Portal_Mouth local offset OK (dist={mDist:F3}m)");
            }
            if (cleanup != null && !mgr.CriticalRepairsComplete)
            {
                Check(!cleanup.IsCleanupTaskComplete, "Cleanup task is NOT green at start before repairs are complete");
            }
            var capStation = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRCapacitorRepairStation>();
            if (capStation != null && capStation.BrokenCapGrabbable != null)
            {
                var capTag = capStation.BrokenCapGrabbable.GetComponent<MicroRepair.VR.VRDisposableItemTag>();
                Check(capTag != null && capTag.category == MicroRepair.VR.DisposableCategory.OldCapacitor, "Broken_Capacitor has VRDisposableItemTag");
            }
            if (cleanup != null && pomo != null)
            {
                pomo.ForceStowAllUsedToolsForTest();
            }

            if (fails == 0) Debug.Log("<color=#4cd137><b>[VerifyNew PASS] Все проверки новых механик пройдены!</b></color>");
            else Debug.LogWarning($"[VerifyNew] Ошибок: {fails}");
        }
    }
}
