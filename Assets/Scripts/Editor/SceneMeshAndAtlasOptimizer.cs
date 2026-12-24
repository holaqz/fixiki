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
                "Blender_Blown_Visual",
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
            }

            // Old client-PC clutter removed
            Check(GameObject.Find("PSU_Star_Chest") == null, "PSU_Star_Chest disabled/hidden");
            Check(GameObject.Find("VR_Repair_Workbench") == null, "VR_Repair_Workbench disabled/hidden");
            Check(GameObject.Find("VR_Spare_Capacitor_Pallet") == null, "VR_Spare_Capacitor_Pallet disabled/hidden");

            // Pomogator: all 6 tools unlocked at start & stowed inside drone initially
            var pomo = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRPomogator>();
            Check(pomo != null && pomo.SlotCount == 6 && pomo.UnlockedCount == 6,
                $"Pomogator has all 6 tools unlocked at start (slots={pomo?.SlotCount ?? -1}, unlocked={pomo?.UnlockedCount ?? -1})");
            string[] canonicalTools = { "VR_Tool_VacuumBrush", "VR_Tool_Flashlight", "VR_Tool_CrossScrewdriver", "VR_Tool_SolderingIron", "VR_Tool_StarScrewdriver", "VR_Tool_Tape" };
            int activeAtStart = 0;
            foreach (var tn in canonicalTools) { if (GameObject.Find(tn) != null) activeAtStart++; }
            Check(activeAtStart == 0, $"All 6 canonical tools stowed in Pomogator at start (active={activeAtStart})");

            // Shared ZIP Supply Container workflow: undelivered -> deliver -> latch 0 -> latch 1 -> deploy PSU pack
            var supplyMgr = mgr.SupplyDropManager;
            Check(supplyMgr != null, "VRSupplyDropManager wired on PCRepairGameManager");
            if (supplyMgr != null && supplyMgr.GiantContainer != null)
            {
                var giant = supplyMgr.GiantContainer;
                Check(supplyMgr.MacroContainer != null && supplyMgr.MacroContainer.gameObject.activeInHierarchy, "Macro_Supply_Container active in Workshop");
                Check(!supplyMgr.IsDelivered && !giant.gameObject.activeInHierarchy, "Giant_Supply_Container hidden before delivery");

                var preParts = UnityEngine.Object.FindObjectsByType<MicroRepair.VR.VRPsuComponentPart>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                int preActiveParts = 0;
                foreach (var p in preParts) if (p != null && p.gameObject.activeInHierarchy) preActiveParts++;
                Check(preActiveParts == 0, $"PSU stabilizer tray parts hidden before PSU pack dock (active={preActiveParts})");

                var spareFuses = mgr.PsuQuestManager != null ? mgr.PsuQuestManager.SpareFuses : null;
                int preActiveFuses = 0;
                if (spareFuses != null) foreach (var f in spareFuses) if (f != null && f.gameObject.activeInHierarchy) preActiveFuses++;
                Check(preActiveFuses == 0, $"PSU spare fuses hidden before PSU pack dock (active={preActiveFuses})");

                Check(supplyMgr.ForceDeliverForTest() && supplyMgr.IsDelivered && giant.gameObject.activeInHierarchy, "ForceDeliverForTest shows Giant_Supply_Container");
                if (!mgr.IsSealedOrder)
                {
                    var dockGo = GameObject.Find("Open_PC_Drop_Zone");
                    bool docked = supplyMgr.MacroContainer != null && supplyMgr.MacroContainer.gameObject.activeInHierarchy &&
                                  dockGo != null && Vector3.Distance(supplyMgr.MacroContainer.transform.position, dockGo.transform.position) < 0.02f;
                    Check(docked, "Open PC order docks 1:1 capsule physically inside Open_PC_Drop_Zone");
                }
                Check(!giant.IsOpened && giant.UnlatchedCount == 0, "Delivered Giant_Supply_Container starts latched shut");

                Check(giant.ForceUnlatchForTest(0) && giant.UnlatchedCount == 1 && !giant.IsOpened, "First snap-latch opens without opening lid");
                Check(giant.ForceUnlatchForTest(1) && giant.UnlatchedCount == 2 && !giant.IsOpened, "Second snap-latch unlocks door (waits for handle pull)");
                Check(giant.HingedDoor != null && giant.HingedDoor.HasHandle && !giant.HingedDoor.IsLocked, "Capsule door has pull handle and unlocks after both latches");
                Check(giant.ForcePullHandleOpenForTest() && giant.IsOpened, "Pulling capsule door handle opens container");
                Check(giant.SpareCapacitor != null && giant.SpareCapacitor.gameObject.activeInHierarchy && giant.SpareCapacitor.enabled,
                    "VR_Spare_Capacitor unlocked after door pulled open");
                Check(giant.PsuSupplyPack != null && giant.PsuSupplyPack.gameObject.activeInHierarchy && giant.PsuSupplyPack.enabled,
                    "VR_PSU_Supply_Pack unlocked after door pulled open");

                Check(giant.ForceDeployPsuPackForTest() && giant.IsPsuPackDeployed, "ForceDeployPsuPackForTest deploys PSU ZIP pack");
                int postActiveParts = 0;
                foreach (var p in preParts) if (p != null && p.gameObject.activeInHierarchy) postActiveParts++;
                Check(postActiveParts == 6, $"All 6 PSU stabilizer tray parts active after deploy (active={postActiveParts})");
                int postActiveFuses = 0;
                if (spareFuses != null) foreach (var f in spareFuses) if (f != null && f.gameObject.activeInHierarchy) postActiveFuses++;
                Check(spareFuses != null && postActiveFuses == spareFuses.Length, $"All spare fuses active after deploy ({postActiveFuses}/{spareFuses?.Length ?? 0})");

                // Verify cleanup tracks delivered capsule and return works cleanly
                var capCleanup = mgr.CleanupManager;
                if (capCleanup != null)
                {
                    var rem = capCleanup.GetRemainingItemNames();
                    bool hasCap = rem.Exists(n => n != null && n.Contains("капсула ЗИП"));
                    Check(hasCap, "Cleanup checklist tracks delivered Giant_Supply_Container");
                }
                if (!mgr.IsSealedOrder)
                {
                    Check(supplyMgr.MacroContainer != null && supplyMgr.MacroContainer.enabled, "Docked Open PC Macro_Supply_Container stays grabbable (enabled=true)");
                    Check(supplyMgr.ForceUndockOpenPcForTest() && !supplyMgr.IsDelivered && !giant.gameObject.activeInHierarchy && supplyMgr.MacroContainer.gameObject.activeInHierarchy,
                        "Open PC capsule pull-out hides Giant_Supply_Container");
                    if (capCleanup != null)
                    {
                        var remAfter = capCleanup.GetRemainingItemNames();
                        Check(!remAfter.Exists(n => n != null && n.Contains("капсула ЗИП")), "Cleanup removes capsule once returned");
                    }
                    Check(supplyMgr.ForceDeliverForTest() && giant.IsPsuPackDeployed, "Re-delivering Open PC capsule preserves IsPsuPackDeployed=true");
                }
                else
                {
                    Check(giant.ForceEvacuateImmediateForTest() && !supplyMgr.IsDelivered && !giant.gameObject.activeInHierarchy && supplyMgr.MacroContainer.gameObject.activeInHierarchy,
                        "Sealed PC re-latch evacuates Giant_Supply_Container back to Workshop desk");
                    if (capCleanup != null)
                    {
                        var remAfter = capCleanup.GetRemainingItemNames();
                        Check(!remAfter.Exists(n => n != null && n.Contains("капсула ЗИП")), "Cleanup removes capsule once evacuated");
                    }
                    Check(supplyMgr.ForceDeliverForTest() && giant.IsPsuPackDeployed, "Re-delivering Sealed PC capsule preserves IsPsuPackDeployed=true");
                }
                Check(supplyMgr.HasBeenDelivered && mgr.IsSupplyDelivered, "Diagnostic Board Step 1 stays checked after capsule return/redelivery");
            }

            // Single PSU test button verification (Center_Test_Button removed, East_Test_Button kept)
            Check(GameObject.Find("Center_Test_Button") == null && GameObject.Find("East_Test_Button") != null,
                "Only East_Test_Button exists on PSU stabilizer (Center_Test_Button removed)");

            // Electromagnetic lock & shop-style pull handle on PSU_Fuse_Shield_Door
            var shieldDoor = GameObject.Find("PSU_Fuse_Shield_Door");
            var shieldPanel = shieldDoor != null ? shieldDoor.GetComponent<MicroRepair.VR.VRScrewPanel>() : mgr.PsuQuestManager?.FuseShieldPanel;
            var shieldHinged = shieldDoor != null ? shieldDoor.GetComponent<MicroRepair.VR.VRHingedDoor>() : null;
            Check(shieldHinged != null && shieldHinged.HasHandle, "PSU_Fuse_Shield_Door has shop-style pull handle");
            if (shieldPanel != null && stab != null)
            {
                var preCleanup = mgr.CleanupManager;
                var allPsuPartsPre = UnityEngine.Object.FindObjectsByType<MicroRepair.VR.VRPsuComponentPart>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (preCleanup != null && allPsuPartsPre.Length > 0)
                {
                    Check(!preCleanup.IsItemCurrentlyDisposable(allPsuPartsPre[0].gameObject),
                        "PSU stabilizer parts rejected as non-disposable BEFORE circuit solved");
                }
                Check(shieldPanel.IsElectromagneticallyLocked, "PSU_Fuse_Shield_Door starts electromagnetically locked");
                bool openedEarly = shieldPanel.ForceOpenForTest(MicroRepair.VR.ScrewHeadType.Star);
                Check(shieldPanel.UnscrewedCount == 4, $"All 4 Star screws unscrewable while electro-locked (actual={shieldPanel.UnscrewedCount})");
                Check(!openedEarly && !shieldPanel.IsOpened && (shieldHinged == null || shieldHinged.IsLocked),
                    "Electro-locked shield door stays physically locked until PSU circuit solved");
                bool solved = stab.ForceSolveForTest();
                Check(solved && stab.IsSolved, "ForceSolveForTest solves active seed & restores PSU circuit");
                Check(!shieldPanel.IsElectromagneticallyLocked, "Electro-lock releases automatically when PSU stabilizer is solved");
                Check(shieldPanel.IsOpened && (shieldHinged == null || !shieldHinged.IsLocked),
                    "Shield door unlocks automatically once PSU circuit is solved and screws are removed");

                var allPsuSlots = UnityEngine.Object.FindObjectsByType<MicroRepair.VR.VRPsuComponentSlot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                int lockedSlots = 0;
                for (int i = 0; i < allPsuSlots.Length; i++) if (allPsuSlots[i] != null && allPsuSlots[i].IsPermanentlyLocked) lockedSlots++;
                Check(lockedSlots == allPsuSlots.Length && allPsuSlots.Length == 4, $"All 4 PSU slots permanently locked after solve ({lockedSlots}/{allPsuSlots.Length})");

                var portalForParts = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRReverseTeleportPortal>(FindObjectsInactive.Include);
                if (preCleanup != null && portalForParts != null)
                {
                    int unusedFound = 0;
                    int unusedDisposed = 0;
                    for (int i = 0; i < allPsuPartsPre.Length; i++)
                    {
                        var part = allPsuPartsPre[i];
                        if (part != null && part.SeatedSlot == null)
                        {
                            unusedFound++;
                            bool dispAllowed = preCleanup.IsItemCurrentlyDisposable(part.gameObject);
                            Check(dispAllowed, $"Unused PSU part {part.name} accepted for capsule disposal after solve");
                            if (portalForParts.ForceDisposeForTest(part.gameObject)) unusedDisposed++;
                        }
                    }
                    Check(unusedFound == 2 && unusedDisposed == 2, $"Both unused PSU parts disposed cleanly ({unusedDisposed}/{unusedFound})");
                    var remParts = preCleanup.GetRemainingItemNames();
                    Check(!remParts.Exists(n => n != null && n.Contains("лишний")), "Cleanup removes unused PSU parts once disposed");
                }
            }
            else if (stab != null)
            {
                bool solved = stab.ForceSolveForTest();
                Check(solved && stab.IsSolved, "ForceSolveForTest solves active seed");
            }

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
            var portal = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRReverseTeleportPortal>(FindObjectsInactive.Include);
            Check(cleanup != null && portal != null, "VRPostRepairCleanupManager & VRReverseTeleportPortal present");
            if (portal != null && !portal.CapsuleDoorMode)
            {
                Transform pMouth = portal.transform.Find("Portal_Mouth");
                float mDist = pMouth != null ? Vector3.Distance(pMouth.position, portal.transform.position) : 999f;
                Check(mDist < 1.0f, $"VRReverseTeleportPortal Portal_Mouth local offset OK (dist={mDist:F3}m)");
            }
            else if (portal != null)
            {
                Check(portal.CapsuleDoorMode && portal.gameObject.name == "Giant_Supply_Container",
                    "Capsule door disposal portal wired on Giant_Supply_Container");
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

            // Saboteur micro-bots verification
            var sabDir = mgr.GetComponent<MicroRepair.VR.VRSaboteurDirector>();
            Check(sabDir != null, "VRSaboteurDirector attached to VR_Repair_Manager");
            if (sabDir != null)
            {
                Check(sabDir.SpawnedCount >= 1 && sabDir.SpawnedCount <= 3, $"Saboteur initial spawn count in [1..3] (actual={sabDir.SpawnedCount})");
                sabDir.ForceSpawnCountForTest(2);
                Check(sabDir.SpawnedCount == 2, $"Saboteur ForceSpawnCountForTest(2) OK (actual={sabDir.SpawnedCount})");
                var bot0 = sabDir.ActiveBots[0];
                Check(bot0 != null && bot0.transform.position.y > -1.0f && bot0.transform.position.y < 15.0f, $"Saboteur bot grounded (y={bot0?.transform.position.y:F2})");
                if (bot0 != null && portal != null && cleanup != null)
                {
                    bool nonStunnedAllowed = cleanup.IsItemCurrentlyDisposable(bot0.gameObject);
                    Check(!nonStunnedAllowed, "Non-stunned saboteur rejected by portal");
                    var prevScaleB = mgr.CurrentScaleMode;
                    if (prevScaleB != MicroRepair.VR.PlayerScaleMode.SmallFixik && mgr.ScaleController != null)
                        mgr.ScaleController.SnapImmediateForTest(MicroRepair.VR.PlayerScaleMode.SmallFixik);
                    bool probedBot = fmm != null && fmm.ForceProbeTargetForTest(bot0);
                    Check(probedBot && bot0.IsStunned && bot0.Grabbable != null && bot0.Grabbable.enabled, "Finger probe overloads & stuns saboteur bot");
                    bool stunnedAllowed = cleanup.IsItemCurrentlyDisposable(bot0.gameObject);
                    Check(stunnedAllowed, "Stunned saboteur accepted by portal");
                    if (prevScaleB != MicroRepair.VR.PlayerScaleMode.SmallFixik && mgr.ScaleController != null)
                        mgr.ScaleController.SnapImmediateForTest(prevScaleB);
                }
            }

            // Flashlight head-mount slot check
            var flash = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRFlashlightTool>(FindObjectsInactive.Include);
            Check(flash != null, "VRFlashlightTool present");
            if (flash != null && mgr.ScaleController != null)
            {
                var prevScaleF = mgr.CurrentScaleMode;
                mgr.ScaleController.SnapImmediateForTest(MicroRepair.VR.PlayerScaleMode.SmallFixik);
                flash.gameObject.SetActive(true);
                bool mounted = flash.ForceMountToHeadForTest();
                Check(mounted && flash.IsShoulderMounted && flash.transform.parent == Camera.main?.transform && flash.transform.localPosition.y > 0.1f,
                    $"Flashlight mounts in head slot above eyes (localPos={flash.transform.localPosition})");
                mgr.ScaleController.SnapImmediateForTest(MicroRepair.VR.PlayerScaleMode.BigHuman);
                Check(!flash.gameObject.activeInHierarchy, "Head-mounted flashlight hides cleanly when switching to BigHuman");
                mgr.ScaleController.SnapImmediateForTest(MicroRepair.VR.PlayerScaleMode.SmallFixik);
                Check(flash.gameObject.activeInHierarchy && flash.IsShoulderMounted, "Head-mounted flashlight restores cleanly when returning to SmallFixik");
                flash.ForceDetachFromShoulder();
                flash.gameObject.SetActive(false);
                mgr.ScaleController.SnapImmediateForTest(prevScaleF);
            }

            if (fails == 0) Debug.Log("<color=#4cd137><b>[VerifyNew PASS] Все проверки новых механик пройдены!</b></color>");
            else Debug.LogWarning($"[VerifyNew] Ошибок: {fails}");
        }

        [MenuItem("Tools/MicroRepair/🏠 Создать Хаб и обновить Мастерскую")]
        public static void BuildHubAndUpgradeWorkshopMenu()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[HubBuilder] Выйдите из Play Mode перед сборкой Хаба.");
                return;
            }

            const string samplePath = "Assets/Scenes/SampleScene.unity";
            const string hubPath = "Assets/Scenes/HubScene.unity";
            const string hubMatDir = "Assets/Materials/Hub";

            EnsureFolder("Assets/Materials");
            EnsureFolder(hubMatDir);
            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Scenes");

            // Ensure overlay UI material lives in Resources so Fixiki/UI_Overlay is always included in builds
            EnsureOverlayUiMaterial();

            // 1. Create persisted anti-glare Hub & Workshop materials
            Material mFloor = GetOrCreateHubMat(hubMatDir, "Mat_Hub_Floor", new Color(0.14f, 0.16f, 0.19f), 0.10f, 0.24f);
            Material mWall = GetOrCreateHubMat(hubMatDir, "Mat_Hub_Wall", new Color(0.20f, 0.23f, 0.27f), 0.05f, 0.18f);
            Material mWallAccent = GetOrCreateHubMat(hubMatDir, "Mat_Hub_WallAccent", new Color(0.11f, 0.14f, 0.19f), 0.15f, 0.22f);
            Material mCeiling = GetOrCreateHubMat(hubMatDir, "Mat_Hub_Ceiling", new Color(0.12f, 0.14f, 0.17f), 0.05f, 0.16f);
            Material mSteel = GetOrCreateHubMat(hubMatDir, "Mat_Hub_Steel", new Color(0.22f, 0.25f, 0.30f), 0.48f, 0.30f);
            Material mDarkSteel = GetOrCreateHubMat(hubMatDir, "Mat_Hub_DarkSteel", new Color(0.09f, 0.11f, 0.14f), 0.35f, 0.26f);
            Material mWoodDesk = GetOrCreateHubMat(hubMatDir, "Mat_Hub_WoodDesk", new Color(0.30f, 0.22f, 0.15f), 0.04f, 0.22f);
            Material mEsdMat = GetOrCreateHubMat(hubMatDir, "Mat_Hub_EsdMat", new Color(0.07f, 0.19f, 0.24f), 0.04f, 0.20f);
            Material mCrate = GetOrCreateHubMat(hubMatDir, "Mat_Hub_Crate", new Color(0.28f, 0.32f, 0.36f), 0.08f, 0.20f);
            Material mLightStrip = GetOrCreateHubMat(hubMatDir, "Mat_Hub_LightStrip", new Color(0.95f, 0.97f, 1.0f), 0.0f, 0.20f, new Color(0.92f, 0.96f, 1.0f) * 2.2f);
            Material mCyanGlow = GetOrCreateHubMat(hubMatDir, "Mat_Hub_CyanGlow", new Color(0.14f, 0.82f, 0.94f), 0.10f, 0.28f, new Color(0.14f, 0.82f, 0.94f) * 1.6f);
            Material mAmberGlow = GetOrCreateHubMat(hubMatDir, "Mat_Hub_AmberGlow", new Color(0.96f, 0.62f, 0.08f), 0.10f, 0.28f, new Color(0.96f, 0.62f, 0.08f) * 1.4f);
            Material mGoldTrophy = GetOrCreateHubMat(hubMatDir, "Mat_Hub_GoldTrophy", new Color(0.96f, 0.78f, 0.22f), 0.72f, 0.38f, new Color(0.96f, 0.72f, 0.14f) * 0.45f);
            Material mPcGlass = GetOrCreateHubMat(hubMatDir, "Mat_Hub_PcGlass", new Color(0.12f, 0.20f, 0.28f), 0.35f, 0.36f);
            AssetDatabase.SaveAssets();

            // 2. Upgrade SampleScene.unity
            var sampleScene = EditorSceneManager.OpenScene(samplePath, OpenSceneMode.Single);
            UpgradeSampleSceneWorkshop(mFloor, mWall, mWallAccent, mSteel, mDarkSteel, mWoodDesk, mEsdMat, mCrate, mLightStrip, mCyanGlow, mAmberGlow);
            EditorSceneManager.MarkSceneDirty(sampleScene);
            EditorSceneManager.SaveScene(sampleScene, samplePath);
            Debug.Log("[HubBuilder] SampleScene.unity обновлён и сохранён.");

            // 3. Create HubScene.unity
            var hubScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildHubSceneContents(mFloor, mWall, mWallAccent, mCeiling, mSteel, mDarkSteel, mWoodDesk, mEsdMat, mCrate, mLightStrip, mCyanGlow, mAmberGlow, mGoldTrophy, mPcGlass);
            EditorSceneManager.MarkSceneDirty(hubScene);
            EditorSceneManager.SaveScene(hubScene, hubPath);
            Debug.Log("[HubBuilder] HubScene.unity создан и сохранён.");

            // 4. Update Build Settings: [0] HubScene, [1] SampleScene
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(hubPath, true),
                new EditorBuildSettingsScene(samplePath, true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log("<color=#4cd137><b>[HubBuilder PASS] HubScene.unity (index 0) и обновлённая Мастерская готовы!</b></color>");
        }

        private static void UpgradeSampleSceneWorkshop(
            Material mFloor, Material mWall, Material mWallAccent, Material mSteel, Material mDarkSteel,
            Material mWoodDesk, Material mEsdMat, Material mCrate, Material mLightStrip, Material mCyanGlow, Material mAmberGlow)
        {
            // Ensure VRUIInputBridge on VR_EventSystem
            var es = GameObject.Find("VR_EventSystem");
            if (es != null)
            {
                var bridge = es.GetComponent<MicroRepair.VR.VRUIInputBridge>();
                if (bridge == null) bridge = es.AddComponent<MicroRepair.VR.VRUIInputBridge>();
                var soBridge = new SerializedObject(bridge);
                var propAlways = soBridge.FindProperty("alwaysShowRightPointer");
                if (propAlways != null) propAlways.boolValue = false;
                soBridge.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(bridge);
                EditorUtility.SetDirty(es);
            }

            // Tune SmoothLocomotion speed parity on XR_Rig_Fixiki
            var sampleRig = GameObject.Find("XR_Rig_Fixiki");
            if (sampleRig != null)
            {
                var smoothLoco = sampleRig.GetComponentInChildren<BNG.SmoothLocomotion>(true);
                if (smoothLoco != null)
                {
                    smoothLoco.MovementSpeed = 3.5f;
                    smoothLoco.StrafeSpeed = 3.5f;
                    smoothLoco.SprintSpeed = 5.2f;
                    smoothLoco.StrafeSprintSpeed = 5.2f;
                    EditorUtility.SetDirty(smoothLoco);
                }
            }

            // Disable B/Y controller toggle on VRScaleModeController so B/Y belong exclusively to Pause menu
            var scaleCtrl = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.VRScaleModeController>(FindObjectsInactive.Include);
            if (scaleCtrl != null)
            {
                var soScale = new SerializedObject(scaleCtrl);
                var propToggle = soScale.FindProperty("enableControllerToggle");
                if (propToggle != null) propToggle.boolValue = false;
                soScale.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(scaleCtrl);
            }

            // Allow PC emulator in Standalone .exe (auto-disabled when VR HMD is active)
            var emu = UnityEngine.Object.FindFirstObjectByType<BNG.VREmulator>(FindObjectsInactive.Include);
            if (emu != null)
            {
                emu.EditorOnly = false;
                EditorUtility.SetDirty(emu);
            }

            // Faster fade-in after scene loads
            var fader = UnityEngine.Object.FindFirstObjectByType<BNG.ScreenFader>(FindObjectsInactive.Include);
            if (fader != null)
            {
                fader.SceneFadeInDelay = 0.25f;
                EditorUtility.SetDirty(fader);
            }

            // Attach VRInGameMenuController & VRSaboteurDirector to VR_Repair_Manager
            var mgr = UnityEngine.Object.FindFirstObjectByType<MicroRepair.VR.PCRepairGameManager>(FindObjectsInactive.Include);
            MicroRepair.VR.VRInGameMenuController inGameMenu = null;
            if (mgr != null)
            {
                inGameMenu = mgr.GetComponent<MicroRepair.VR.VRInGameMenuController>();
                if (inGameMenu == null) inGameMenu = mgr.gameObject.AddComponent<MicroRepair.VR.VRInGameMenuController>();
                if (mgr.GetComponent<MicroRepair.VR.VRSaboteurDirector>() == null) mgr.gameObject.AddComponent<MicroRepair.VR.VRSaboteurDirector>();
                EditorUtility.SetDirty(mgr.gameObject);
            }

            var ws = GameObject.Find("Workshop_Room");
            if (ws == null) return;

            // Hide goofy primitive sealed toggle button & floating label on workbench
            var oldBtn = ws.transform.Find("Workshop_Sealed_Order_Button");
            if (oldBtn != null)
            {
                oldBtn.gameObject.SetActive(false);
                EditorUtility.SetDirty(oldBtn.gameObject);
            }
            var oldLbl = ws.transform.Find("Workshop_Sealed_Order_Label_Canvas");
            if (oldLbl != null)
            {
                oldLbl.gameObject.SetActive(false);
                EditorUtility.SetDirty(oldLbl.gameObject);
            }

            // Rebuild clean Workshop_Room_Decor
            var prevDecor = ws.transform.Find("Workshop_Room_Decor");
            if (prevDecor != null) UnityEngine.Object.DestroyImmediate(prevDecor.gameObject);

            var decor = new GameObject("Workshop_Room_Decor");
            decor.transform.SetParent(ws.transform, false);

            // Anti-static ESD mat on top of workbench surface (Y = 0.941, no collider)
            CreateHubBox(decor.transform, "Bench_ESD_Mat", new Vector3(-0.08f, 0.9415f, -0.18f), new Vector3(0.68f, 0.004f, 1.88f), mEsdMat, false, true);
            CreateHubBox(decor.transform, "Bench_ESD_Border", new Vector3(-0.415f, 0.942f, -0.18f), new Vector3(0.015f, 0.005f, 1.88f), mCyanGlow, false, true);

            // Steel workbench riser frame & pegboard directly behind bench (grounded to floor)
            CreateHubBox(decor.transform, "Peg_Post_Left", new Vector3(0.42f, 1.08f, 0.78f), new Vector3(0.05f, 2.16f, 0.05f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Peg_Post_Right", new Vector3(0.42f, 1.08f, -1.16f), new Vector3(0.05f, 2.16f, 0.05f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Peg_Back_Board", new Vector3(0.44f, 1.56f, -0.19f), new Vector3(0.03f, 1.12f, 1.90f), mWallAccent, true, true);
            CreateHubBox(decor.transform, "Peg_Top_Shelf", new Vector3(0.32f, 2.12f, -0.19f), new Vector3(0.30f, 0.04f, 1.96f), mWoodDesk, false, true);
            CreateHubBox(decor.transform, "Peg_Top_Strip", new Vector3(0.18f, 2.09f, -0.19f), new Vector3(0.02f, 0.02f, 1.84f), mLightStrip, false, true);

            // Decorative storage boxes on upper shelf
            CreateHubBox(decor.transform, "Shelf_Box_1", new Vector3(0.32f, 2.26f, 0.50f), new Vector3(0.22f, 0.24f, 0.34f), mCrate, false, true);
            CreateHubBox(decor.transform, "Shelf_Box_2", new Vector3(0.32f, 2.23f, 0.12f), new Vector3(0.20f, 0.18f, 0.28f), mSteel, false, true);
            CreateHubBox(decor.transform, "Shelf_Box_3", new Vector3(0.32f, 2.25f, -0.78f), new Vector3(0.22f, 0.22f, 0.36f), mCrate, false, true);

            // Decorative mounted tool silhouettes on pegboard (behind player's center/left bench)
            CreateHubBox(decor.transform, "Peg_Tool_Bar", new Vector3(0.415f, 1.80f, 0.16f), new Vector3(0.02f, 0.04f, 0.72f), mSteel, false, true);
            CreateHubBox(decor.transform, "Peg_Driver_1", new Vector3(0.405f, 1.72f, 0.36f), new Vector3(0.02f, 0.18f, 0.02f), mAmberGlow, false, true);
            CreateHubBox(decor.transform, "Peg_Driver_2", new Vector3(0.405f, 1.71f, 0.24f), new Vector3(0.02f, 0.20f, 0.02f), mCyanGlow, false, true);
            CreateHubBox(decor.transform, "Peg_Driver_3", new Vector3(0.405f, 1.73f, 0.12f), new Vector3(0.02f, 0.16f, 0.02f), mSteel, false, true);
            CreateHubBox(decor.transform, "Peg_Wrench", new Vector3(0.405f, 1.69f, -0.02f), new Vector3(0.02f, 0.22f, 0.04f), mSteel, false, true);

            // Overhead industrial linear LED housing
            CreateHubBox(decor.transform, "Overhead_Fixture_Frame", new Vector3(-0.40f, 3.36f, 0f), new Vector3(0.28f, 0.06f, 2.40f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Overhead_Fixture_LED", new Vector3(-0.40f, 3.325f, 0f), new Vector3(0.18f, 0.015f, 2.24f), mLightStrip, false, true);

            // Wall wainscoting / baseboards / vertical corner pilasters inside Workshop_Room (±4.95)
            CreateHubBox(decor.transform, "Baseboard_East", new Vector3(4.92f, 0.10f, 0f), new Vector3(0.06f, 0.20f, 9.88f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Baseboard_West", new Vector3(-4.92f, 0.10f, 0f), new Vector3(0.06f, 0.20f, 9.88f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Baseboard_North", new Vector3(0f, 0.10f, 4.92f), new Vector3(9.88f, 0.20f, 0.06f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Baseboard_South", new Vector3(0f, 0.10f, -4.92f), new Vector3(9.88f, 0.20f, 0.06f), mDarkSteel, false, true);

            CreateHubBox(decor.transform, "Accent_Band_East", new Vector3(4.93f, 1.05f, 0f), new Vector3(0.04f, 0.05f, 9.80f), mCyanGlow, false, true);
            CreateHubBox(decor.transform, "Pilaster_NE", new Vector3(4.84f, 1.80f, 4.84f), new Vector3(0.24f, 3.60f, 0.24f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Pilaster_SE", new Vector3(4.84f, 1.80f, -4.84f), new Vector3(0.24f, 3.60f, 0.24f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Pilaster_NW", new Vector3(-4.84f, 1.80f, 4.84f), new Vector3(0.24f, 3.60f, 0.24f), mDarkSteel, false, true);
            CreateHubBox(decor.transform, "Pilaster_SW", new Vector3(-4.84f, 1.80f, -4.84f), new Vector3(0.24f, 3.60f, 0.24f), mDarkSteel, false, true);

            // Side storage rack on the right (far enough not to block player)
            CreateHubBox(decor.transform, "Side_Rack_Frame", new Vector3(2.8f, 1.05f, -3.2f), new Vector3(0.65f, 2.10f, 1.80f), mDarkSteel, true, true);
            CreateHubBox(decor.transform, "Side_Rack_BoxA", new Vector3(2.8f, 1.35f, -2.8f), new Vector3(0.52f, 0.36f, 0.48f), mCrate, false, true);
            CreateHubBox(decor.transform, "Side_Rack_BoxB", new Vector3(2.8f, 1.35f, -3.6f), new Vector3(0.52f, 0.30f, 0.56f), mSteel, false, true);

            // Wall-mounted / floor-standing Workshop Terminal to the LEFT of the workbench (clear of Peg_Post_Left & Peg_Back_Board)
            var termGo = new GameObject("Workshop_Wall_Terminal");
            termGo.transform.SetParent(decor.transform, false);
            termGo.transform.localPosition = new Vector3(0.02f, 1.48f, 1.28f);
            termGo.transform.localRotation = Quaternion.Euler(0f, 42f, 0f);

            // Sturdy steel bezel + floor stand so terminal never floats or clips into pegboard
            CreateHubBox(termGo.transform, "Terminal_Bezel", new Vector3(0f, 0f, 0.03f), new Vector3(0.92f, 0.58f, 0.045f), mDarkSteel, false, true);
            CreateHubBox(termGo.transform, "Terminal_Trim", new Vector3(0f, 0.295f, 0.015f), new Vector3(0.88f, 0.016f, 0.02f), mCyanGlow, false, true);
            CreateHubBox(termGo.transform, "Terminal_Stand_Post", new Vector3(0f, -0.88f, 0.045f), new Vector3(0.08f, 1.22f, 0.08f), mDarkSteel, false, true);
            CreateHubBox(termGo.transform, "Terminal_Stand_Base", new Vector3(0f, -1.46f, 0.045f), new Vector3(0.38f, 0.04f, 0.34f), mDarkSteel, false, true);

            var mount = new GameObject("Canvas_Mount");
            mount.transform.SetParent(termGo.transform, false);
            mount.transform.localPosition = new Vector3(0f, 0f, -0.002f);
            mount.transform.localRotation = Quaternion.identity;

            if (inGameMenu != null)
            {
                inGameMenu.ConfigureWallTerminalMount(mount.transform);
                EditorUtility.SetDirty(inGameMenu);
            }

            // Tune Workshop_Ceiling_Light slightly warmer/softer
            var wsLightGo = ws.transform.Find("Workshop_Ceiling_Light");
            if (wsLightGo != null)
            {
                var l = wsLightGo.GetComponent<Light>();
                if (l != null)
                {
                    l.intensity = 2.9f;
                    l.range = 16f;
                    l.color = new Color(0.94f, 0.96f, 1.0f);
                    EditorUtility.SetDirty(l);
                }
            }
        }

        private static void BuildHubSceneContents(
            Material mFloor, Material mWall, Material mWallAccent, Material mCeiling,
            Material mSteel, Material mDarkSteel, Material mWoodDesk, Material mEsdMat,
            Material mCrate, Material mLightStrip, Material mCyanGlow, Material mAmberGlow,
            Material mGoldTrophy, Material mPcGlass)
        {
            // Render settings for clean moody tech-workshop Hub
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.18f, 0.21f, 0.26f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.reflectionIntensity = 0.25f;

            // Persistent Session Manager
            var sessionGo = new GameObject("VR_Game_Session");
            sessionGo.AddComponent<MicroRepair.VR.VRGameSession>();

            // XR Rig prefab instance
            const string rigPrefabPath = "Assets/BNG Framework/Prefabs/Player/XR Rig Advanced.prefab";
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(rigPrefabPath);
            if (rigPrefab != null)
            {
                var rigGo = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
                rigGo.name = "XR_Rig_Hub";
                rigGo.transform.position = new Vector3(0f, 1.05f, -1.90f);
                rigGo.transform.rotation = Quaternion.identity;

                var emu = rigGo.GetComponent<BNG.VREmulator>();
                if (emu != null)
                {
                    emu.EditorOnly = false;
                    EditorUtility.SetDirty(emu);
                }
                var fader = rigGo.GetComponentInChildren<BNG.ScreenFader>(true);
                if (fader != null)
                {
                    fader.SceneFadeInDelay = 0.25f;
                    EditorUtility.SetDirty(fader);
                }
                var smoothLoco = rigGo.GetComponentInChildren<BNG.SmoothLocomotion>(true);
                if (smoothLoco != null)
                {
                    smoothLoco.MovementSpeed = 3.5f;
                    smoothLoco.StrafeSpeed = 3.5f;
                    smoothLoco.SprintSpeed = 5.2f;
                    smoothLoco.StrafeSprintSpeed = 5.2f;
                    EditorUtility.SetDirty(smoothLoco);
                }
                foreach (var ptr in rigGo.GetComponentsInChildren<BNG.UIPointer>(true))
                {
                    ptr.FixedPointerLength = 2.4f;
                    ptr.LineDistanceModifier = 1.0f;
                    if (ptr.ControllerSide == BNG.ControllerHand.Right)
                    {
                        ptr.HidePointerIfNoObjectsFound = false;
                        ptr.gameObject.SetActive(true);
                    }
                    else
                    {
                        ptr.HidePointerIfNoObjectsFound = true;
                        ptr.gameObject.SetActive(false);
                    }
                    EditorUtility.SetDirty(ptr);
                }
            }
            else
            {
                Debug.LogError("[HubBuilder] XR Rig Advanced.prefab не найден: " + rigPrefabPath);
            }

            // VR EventSystem + VRUISystem + VRUIInputBridge
            var esGo = new GameObject("VR_EventSystem");
            esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            var vrUi = esGo.AddComponent<BNG.VRUISystem>();
            vrUi.SelectedHand = BNG.ControllerHand.Right;
            var hubBridge = esGo.AddComponent<MicroRepair.VR.VRUIInputBridge>();
            var soHubBridge = new SerializedObject(hubBridge);
            var propHubAlways = soHubBridge.FindProperty("alwaysShowRightPointer");
            if (propHubAlways != null) propHubAlways.boolValue = true;
            soHubBridge.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hubBridge);

            // Service Center Architecture (8m x 3.5m x 8m)
            var room = new GameObject("Hub_Room_Architecture");
            // Floor, Ceiling, 4 Walls (solid 1m floor foundation keeps top at Y=0.00)
            CreateHubBox(room.transform, "Floor", new Vector3(0f, -0.50f, 0f), new Vector3(8.2f, 1.0f, 8.2f), mFloor, true, true);
            CreateHubBox(room.transform, "Floor_Mat_Center", new Vector3(0f, 0.004f, -0.6f), new Vector3(3.8f, 0.008f, 3.8f), mEsdMat, false, true);
            CreateHubBox(room.transform, "Ceiling", new Vector3(0f, 3.55f, 0f), new Vector3(8.2f, 0.10f, 8.2f), mCeiling, false, true);

            CreateHubBox(room.transform, "Wall_North", new Vector3(0f, 1.75f, 4.05f), new Vector3(8.2f, 3.50f, 0.10f), mWall, true, true);
            CreateHubBox(room.transform, "Wall_South", new Vector3(0f, 1.75f, -4.05f), new Vector3(8.2f, 3.50f, 0.10f), mWall, true, true);
            CreateHubBox(room.transform, "Wall_West", new Vector3(-4.05f, 1.75f, 0f), new Vector3(0.10f, 3.50f, 8.2f), mWall, true, true);
            CreateHubBox(room.transform, "Wall_East", new Vector3(4.05f, 1.75f, 0f), new Vector3(0.10f, 3.50f, 8.2f), mWall, true, true);

            // Baseboards & dark accent backdrop behind terminal
            CreateHubBox(room.transform, "Baseboard_N", new Vector3(0f, 0.10f, 3.96f), new Vector3(8.0f, 0.20f, 0.08f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Baseboard_S", new Vector3(0f, 0.10f, -3.96f), new Vector3(8.0f, 0.20f, 0.08f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Baseboard_W", new Vector3(-3.96f, 0.10f, 0f), new Vector3(0.08f, 0.20f, 8.0f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Baseboard_E", new Vector3(3.96f, 0.10f, 0f), new Vector3(0.08f, 0.20f, 8.0f), mDarkSteel, false, true);

            CreateHubBox(room.transform, "Back_Accent_Panel", new Vector3(0f, 1.75f, 3.94f), new Vector3(5.6f, 3.1f, 0.08f), mWallAccent, false, true);
            CreateHubBox(room.transform, "Back_Cyan_Rail_Top", new Vector3(0f, 3.22f, 3.90f), new Vector3(5.4f, 0.04f, 0.04f), mCyanGlow, false, true);
            CreateHubBox(room.transform, "Back_Cyan_Rail_Low", new Vector3(0f, 0.26f, 3.90f), new Vector3(5.4f, 0.03f, 0.04f), mCyanGlow, false, true);

            // Corner columns
            CreateHubBox(room.transform, "Column_NW", new Vector3(-3.88f, 1.75f, 3.88f), new Vector3(0.28f, 3.50f, 0.28f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Column_NE", new Vector3(3.88f, 1.75f, 3.88f), new Vector3(0.28f, 3.50f, 0.28f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Column_SW", new Vector3(-3.88f, 1.75f, -3.88f), new Vector3(0.28f, 3.50f, 0.28f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Column_SE", new Vector3(3.88f, 1.75f, -3.88f), new Vector3(0.28f, 3.50f, 0.28f), mDarkSteel, false, true);

            // Ceiling industrial LED strips
            CreateHubBox(room.transform, "Ceil_Beam_L", new Vector3(-1.8f, 3.44f, 0f), new Vector3(0.22f, 0.12f, 7.6f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Ceil_LED_L", new Vector3(-1.8f, 3.37f, 0f), new Vector3(0.14f, 0.02f, 6.2f), mLightStrip, false, true);
            CreateHubBox(room.transform, "Ceil_Beam_R", new Vector3(1.8f, 3.44f, 0f), new Vector3(0.22f, 0.12f, 7.6f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Ceil_LED_R", new Vector3(1.8f, 3.37f, 0f), new Vector3(0.14f, 0.02f, 6.2f), mLightStrip, false, true);

            // Left Service Rack with spare PC towers & boxes
            CreateHubBox(room.transform, "Left_Rack_Base", new Vector3(-3.25f, 0.04f, 1.1f), new Vector3(0.9f, 0.08f, 2.8f), mDarkSteel, true, true);
            CreateHubBox(room.transform, "Left_Rack_Shelf1", new Vector3(-3.25f, 1.05f, 1.1f), new Vector3(0.9f, 0.06f, 2.8f), mWoodDesk, true, true);
            CreateHubBox(room.transform, "Left_Rack_Shelf2", new Vector3(-3.25f, 2.05f, 1.1f), new Vector3(0.9f, 0.06f, 2.8f), mWoodDesk, true, true);
            CreateHubBox(room.transform, "Left_Rack_Post1", new Vector3(-3.65f, 1.10f, -0.25f), new Vector3(0.06f, 2.20f, 0.06f), mSteel, false, true);
            CreateHubBox(room.transform, "Left_Rack_Post2", new Vector3(-2.85f, 1.10f, -0.25f), new Vector3(0.06f, 2.20f, 0.06f), mSteel, false, true);
            CreateHubBox(room.transform, "Left_Rack_Post3", new Vector3(-3.65f, 1.10f, 2.45f), new Vector3(0.06f, 2.20f, 0.06f), mSteel, false, true);
            CreateHubBox(room.transform, "Left_Rack_Post4", new Vector3(-2.85f, 1.10f, 2.45f), new Vector3(0.06f, 2.20f, 0.06f), mSteel, false, true);

            CreateHubBox(room.transform, "Spare_Tower_1", new Vector3(-3.25f, 1.33f, 0.35f), new Vector3(0.46f, 0.50f, 0.24f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Spare_Tower_1_Glass", new Vector3(-3.01f, 1.33f, 0.35f), new Vector3(0.02f, 0.42f, 0.18f), mPcGlass, false, true);
            CreateHubBox(room.transform, "Spare_Tower_2", new Vector3(-3.25f, 1.33f, 1.15f), new Vector3(0.46f, 0.50f, 0.24f), mCrate, false, true);
            CreateHubBox(room.transform, "Spare_Box_Top1", new Vector3(-3.25f, 2.26f, 0.55f), new Vector3(0.48f, 0.36f, 0.62f), mCrate, false, true);
            CreateHubBox(room.transform, "Spare_Box_Top2", new Vector3(-3.25f, 2.22f, 1.55f), new Vector3(0.44f, 0.28f, 0.48f), mSteel, false, true);

            // Right Display Counter + Showcase PC + Trophy Shelf (3 golden transistors)
            CreateHubBox(room.transform, "Right_Counter_Body", new Vector3(3.25f, 0.46f, 0.9f), new Vector3(0.85f, 0.92f, 2.8f), mDarkSteel, true, true);
            CreateHubBox(room.transform, "Right_Counter_Top", new Vector3(3.25f, 0.94f, 0.9f), new Vector3(0.95f, 0.05f, 2.9f), mWoodDesk, true, true);
            CreateHubBox(room.transform, "Showcase_PC", new Vector3(3.20f, 1.24f, 1.55f), new Vector3(0.48f, 0.54f, 0.26f), mDarkSteel, false, true);
            CreateHubBox(room.transform, "Showcase_PC_Glass", new Vector3(2.955f, 1.24f, 1.55f), new Vector3(0.02f, 0.44f, 0.20f), mPcGlass, false, true);
            CreateHubBox(room.transform, "Showcase_PC_Accent", new Vector3(2.95f, 1.46f, 1.55f), new Vector3(0.02f, 0.025f, 0.18f), mCyanGlow, false, true);

            var trophyShelf = new GameObject("Trophy_Transistor_Stand");
            trophyShelf.transform.SetParent(room.transform, false);
            trophyShelf.transform.localPosition = new Vector3(3.15f, 1.00f, 0.15f);
            CreateHubBox(trophyShelf.transform, "Stand_Base", Vector3.zero, new Vector3(0.32f, 0.06f, 0.92f), mDarkSteel, false, true);

            var trophies = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                var tr = new GameObject("Trophy_Transistor_" + (i + 1));
                tr.transform.SetParent(trophyShelf.transform, false);
                tr.transform.localPosition = new Vector3(0f, 0.14f, (i - 1) * 0.26f);
                CreateHubCyl(tr.transform, "Body", Vector3.zero, new Vector3(0.09f, 0.09f, 0.09f), mGoldTrophy, false, false);
                CreateHubCyl(tr.transform, "LegL", new Vector3(0f, -0.09f, -0.025f), new Vector3(0.016f, 0.05f, 0.016f), mSteel, false, false);
                CreateHubCyl(tr.transform, "LegR", new Vector3(0f, -0.09f, 0.025f), new Vector3(0.016f, 0.05f, 0.016f), mSteel, false, false);
                trophies[i] = tr;
            }

            // Sleek Terminal Pedestal under the 3-wing VR Hub Terminal
            var pedestal = new GameObject("VR_Hub_Pedestal");
            pedestal.transform.position = new Vector3(0f, 0f, 0.60f);
            CreateHubBox(pedestal.transform, "Ped_Base", new Vector3(0f, 0.05f, 0f), new Vector3(2.8f, 0.10f, 0.62f), mDarkSteel, true, true);
            CreateHubBox(pedestal.transform, "Ped_Desk", new Vector3(0f, 0.72f, 0.06f), new Vector3(2.6f, 0.06f, 0.44f), mWoodDesk, true, true);
            CreateHubBox(pedestal.transform, "Ped_Post_L", new Vector3(-0.95f, 0.39f, 0.08f), new Vector3(0.12f, 0.60f, 0.12f), mSteel, false, true);
            CreateHubBox(pedestal.transform, "Ped_Post_R", new Vector3(0.95f, 0.39f, 0.08f), new Vector3(0.12f, 0.60f, 0.12f), mSteel, false, true);
            CreateHubBox(pedestal.transform, "Ped_Glow_Bar", new Vector3(0f, 0.11f, -0.30f), new Vector3(2.4f, 0.02f, 0.02f), mCyanGlow, false, true);

            // VR Hub Terminal Controller
            var termRoot = new GameObject("VR_Hub_Terminal");
            termRoot.transform.position = new Vector3(0f, 0f, 0.45f);
            termRoot.transform.rotation = Quaternion.identity;
            var hubCtrl = termRoot.AddComponent<MicroRepair.VR.VRHubController>();
            hubCtrl.SetTrophyTransistors(trophies);

            // Balanced Hub Lighting (0 shadow-atlas issues!)
            CreateHubPointLight("Hub_Light_Main", new Vector3(0f, 3.05f, -0.8f), 11.5f, 13f, new Color(0.96f, 0.97f, 1.0f));
            CreateHubPointLight("Hub_Light_Side", new Vector3(2.4f, 2.75f, 1.4f), 6.5f, 10f, new Color(1.0f, 0.92f, 0.80f));
            CreateHubPointLight("Hub_Light_Accent", new Vector3(0f, 1.85f, 2.8f), 5.0f, 8f, new Color(0.28f, 0.82f, 1.0f));
        }

        private static void EnsureOverlayUiMaterial()
        {
            const string path = "Assets/Resources/Mat_UI_Overlay.mat";
            Shader sh = Shader.Find("Fixiki/UI_Overlay");
            if (sh == null)
            {
                Debug.LogWarning("[HubBuilder] Шейдер Fixiki/UI_Overlay не найден.");
                return;
            }
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh) { name = "Mat_UI_Overlay" };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != sh)
            {
                m.shader = sh;
            }
            EditorUtility.SetDirty(m);
        }

        private static Material GetOrCreateHubMat(string dir, string name, Color col, float metallic, float smoothness, Color? emission = null)
        {
            string path = dir + "/" + name + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (m == null)
            {
                m = new Material(lit) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != lit && lit != null)
            {
                m.shader = lit;
            }
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static GameObject CreateHubBox(Transform parent, string name, Vector3 lpos, Vector3 lscale, Material mat, bool withCollider, bool markStatic)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            go.transform.localScale = lscale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (!withCollider)
            {
                var c = go.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
            }
            if (markStatic) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        private static GameObject CreateHubCyl(Transform parent, string name, Vector3 lpos, Vector3 lscale, Material mat, bool withCollider, bool markStatic)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            go.transform.localScale = lscale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (!withCollider)
            {
                var c = go.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
            }
            if (markStatic) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        private static void CreateHubPointLight(string name, Vector3 pos, float intensity, float range, Color color)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.intensity = intensity;
            l.range = range;
            l.color = color;
            l.shadows = LightShadows.None;
        }
    }
}
