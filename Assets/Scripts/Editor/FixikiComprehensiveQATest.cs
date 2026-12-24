using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using MicroRepair.VR;

namespace MicroRepair.Editor
{
    /// <summary>
    /// Comprehensive automated Visual + Gameplay QA Audit for Fixiki (Unity 6000.3.23f1 URP).
    /// Checks both SampleScene.unity and HubScene.unity for:
    ///   1. Missing scripts, null/broken meshes, missing/pink/error shaders, null materials
    ///   2. Disconnected Renderer references (MonoBehaviours holding disabled primitive MeshRenderers!)
    ///   3. URP _EMISSION keyword audit on materials driven by MaterialPropertyBlock
    ///   4. Sealed-order lighting integrity inside Computer_Case
    ///   5. Runtime-equivalent verification of VRSaboteurBot, VRHingedDoor, VRSupplyContainerController,
    ///      VRPsuStabilizerPuzzle, VRSaboteurWaypointGraph, VRHubController, EditorBuildSettings
    ///   6. Close-up diagnostic URP renders of open supply door, live SaboteurBot, Hub trophies,
    ///      Workshop macro capsule & trash tray, and PSU Electro-Lock!
    /// </summary>
    public static class FixikiComprehensiveQATest
    {
        private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
        private const string HubScenePath = "Assets/Scenes/HubScene.unity";
        private const string QaOutDir = @"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\qa_report";

        public static void RunFullQaAuditBatch()
        {
            Directory.CreateDirectory(QaOutDir);
            var sb = new StringBuilder();
            int issues = 0;

            void Flag(string severity, string msg)
            {
                if (severity == "BUG" || severity == "FAIL") issues++;
                string line = $"[{severity}] {msg}";
                sb.AppendLine(line);
                Debug.Log($"[FixikiQA] {line}");
            }

            sb.AppendLine("=== FIXIKI COMPREHENSIVE VISUAL & GAMEPLAY QA AUDIT ===");

            // 0. Check EditorBuildSettings
            var buildScenes = EditorBuildSettings.scenes;
            if (buildScenes.Length < 2 || !buildScenes[0].path.EndsWith("HubScene.unity") || !buildScenes[1].path.EndsWith("SampleScene.unity"))
            {
                Flag("BUG", $"EditorBuildSettings mismatch! Count={buildScenes.Length} " +
                            (buildScenes.Length > 0 ? $"[0]={buildScenes[0].path}" : "") + " " +
                            (buildScenes.Length > 1 ? $"[1]={buildScenes[1].path}" : ""));
            }
            else
            {
                Flag("PASS", $"EditorBuildSettings OK: [0]={buildScenes[0].path}, [1]={buildScenes[1].path}");
            }

            // 1. Audit SampleScene.unity
            EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
            AuditActiveScene("SampleScene", Flag);
            AuditSampleSceneGameplayAndVisuals(Flag);
            RenderSampleSceneQaShots(Flag);

            // 2. Audit HubScene.unity
            EditorSceneManager.OpenScene(HubScenePath, OpenSceneMode.Single);
            AuditActiveScene("HubScene", Flag);
            AuditHubSceneAndRender(Flag);

            // Reopen SampleScene clean (without saving any QA temp state!)
            EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);

            sb.AppendLine($"=== TOTAL_ISSUES={issues} ===");
            string reportPath = Path.Combine(QaOutDir, "qa_audit_report.txt");
            File.WriteAllText(reportPath, sb.ToString());
            Debug.Log($"[FixikiQA] DONE! TOTAL_ISSUES={issues}, Report={reportPath}");
        }

        private static void AuditActiveScene(string sceneLabel, Action<string, string> Flag)
        {
            var allGos = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int missingScripts = 0;
            int brokenMeshFilters = 0;
            int brokenMaterials = 0;
            int disabledRefCount = 0;
            int zeroScaleRenderers = 0;

            foreach (var go in allGos)
            {
                var comps = go.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    if (comps[i] == null)
                    {
                        missingScripts++;
                        Flag("BUG", $"{sceneLabel}: Missing script on '{GetPath(go.transform)}'");
                    }
                }

                // Check enabled MeshRenderers
                var mr = go.GetComponent<MeshRenderer>();
                var mf = go.GetComponent<MeshFilter>();
                if (mr != null && mr.enabled)
                {
                    if (mf == null || mf.sharedMesh == null)
                    {
                        brokenMeshFilters++;
                        Flag("BUG", $"{sceneLabel}: Enabled MeshRenderer with null mesh on '{GetPath(go.transform)}'");
                    }
                    var mats = mr.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        brokenMaterials++;
                        Flag("BUG", $"{sceneLabel}: Enabled MeshRenderer with 0 materials on '{GetPath(go.transform)}'");
                    }
                    else
                    {
                        for (int m = 0; m < mats.Length; m++)
                        {
                            if (mats[m] == null)
                            {
                                brokenMaterials++;
                                Flag("BUG", $"{sceneLabel}: Null material slot {m} on '{GetPath(go.transform)}'");
                            }
                            else if (mats[m].shader == null || mats[m].shader.name.Contains("Error") || mats[m].shader.name == "Standard")
                            {
                                brokenMaterials++;
                                Flag("BUG", $"{sceneLabel}: Invalid/non-URP shader '{(mats[m].shader != null ? mats[m].shader.name : "NULL")}' on mat '{mats[m].name}' at '{GetPath(go.transform)}'");
                            }
                        }
                    }

                    Vector3 ls = go.transform.lossyScale;
                    if (Mathf.Abs(ls.x) < 1e-5f || Mathf.Abs(ls.y) < 1e-5f || Mathf.Abs(ls.z) < 1e-5f)
                    {
                        zeroScaleRenderers++;
                        Flag("WARN", $"{sceneLabel}: Near-zero lossyScale on enabled renderer '{GetPath(go.transform)}'");
                    }
                }

                // Check ALL MonoBehaviours in MicroRepair namespace for serialized Renderer refs pointing to DISABLED renderers!
                foreach (var c in comps)
                {
                    if (c == null) continue;
                    string ns = c.GetType().Namespace ?? "";
                    if (!ns.StartsWith("MicroRepair")) continue;

                    var so = new SerializedObject(c);
                    var it = so.GetIterator();
                    bool enter = true;
                    while (it.NextVisible(enter))
                    {
                        enter = true;
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue is Renderer r)
                        {
                            if (!r.enabled)
                            {
                                // LineRenderers and VRScrew.highlightRingRenderer are intentionally disabled until aimed/active at runtime!
                                bool intentionalToggle = (r is LineRenderer) ||
                                    (c.GetType().Name == "VRScrew" && it.propertyPath == "highlightRingRenderer");
                                if (intentionalToggle)
                                {
                                    Flag("INFO", $"{sceneLabel}: Runtime-toggled Renderer {c.GetType().Name}.{it.propertyPath} on '{go.name}' (OK)");
                                }
                                else
                                {
                                    disabledRefCount++;
                                    Flag("BUG", $"{sceneLabel}: {c.GetType().Name}.{it.propertyPath} on '{go.name}' points to DISABLED Renderer '{GetPath(r.transform)}'!");
                                }
                            }
                        }
                    }
                }
            }

            Flag(missingScripts == 0 && brokenMeshFilters == 0 && brokenMaterials == 0 && disabledRefCount == 0 ? "PASS" : "INFO",
                $"{sceneLabel} Scan: GOs={allGos.Length}, MissingScripts={missingScripts}, BrokenMeshes={brokenMeshFilters}, BrokenMats={brokenMaterials}, DisabledRendererRefs={disabledRefCount}, ZeroScale={zeroScaleRenderers}");
        }

        private static void AuditSampleSceneGameplayAndVisuals(Action<string, string> Flag)
        {
            // 1. Check Character_SaboteurBot prefab in Resources/Models/
            var sabPrefab = Resources.Load<GameObject>("Models/Character_SaboteurBot");
            if (sabPrefab == null)
            {
                Flag("BUG", "Resources.Load('Models/Character_SaboteurBot') returned NULL!");
            }
            else
            {
                string[] expected = { "Saboteur_Body", "Saboteur_Visor", "Saboteur_Leg_0", "Saboteur_Leg_1", "Saboteur_Leg_2", "Saboteur_Leg_3", "Saboteur_Claw_L", "Saboteur_Claw_R" };
                var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in sabPrefab.GetComponentsInChildren<Transform>(true))
                {
                    foreach (var exp in expected)
                    {
                        if (t.name.IndexOf(exp, StringComparison.OrdinalIgnoreCase) >= 0) found.Add(exp);
                    }
                }
                foreach (var exp in expected)
                {
                    if (!found.Contains(exp)) Flag("BUG", $"Character_SaboteurBot missing child '{exp}'!");
                }
                if (found.Count == expected.Length) Flag("PASS", $"Character_SaboteurBot all {expected.Length} animated sub-meshes present!");
            }

            // 2. Check URP _EMISSION keyword on materials driven by MaterialPropertyBlock emission
            string[] mpbEmissiveMats =
            {
                "Assets/Materials/HeroTools/M_Hero_OrangeAccent.mat",
                "Assets/Materials/HeroTools/M_Hero_IronTipHot.mat",
                "Assets/Materials/HeroTools/M_Hero_CyanGlow.mat",
                "Assets/Materials/HeroTools/M_Hero_Gold24K.mat",
                "Assets/Materials/PsuOverhaul/Mat_Supply_LatchOrange.mat",
                "Assets/Materials/PsuOverhaul/Mat_Supply_LatchLED.mat",
                "Assets/Materials/PsuOverhaul/Mat_Supply_DockCyan.mat",
                "Assets/Materials/PsuOverhaul/Mat_ElectroLock_LED.mat",
                "Assets/Materials/PsuOverhaul/Mat_RevPortal_Ring.mat"
            };
            foreach (string mp in mpbEmissiveMats)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (mat == null) { Flag("WARN", $"Material not found: {mp}"); continue; }
                if (!mat.IsKeywordEnabled("_EMISSION"))
                {
                    Flag("BUG", $"MPB-emissive material '{mp}' does NOT have _EMISSION keyword enabled (MPB glow will be invisible in URP!)");
                }
            }

            // 3. Check Sealed Order dark-mode lighting safety inside Computer_Case (X < 80)
            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var sealedMgr = UnityEngine.Object.FindFirstObjectByType<VRSealedOrderManager>(FindObjectsInactive.Include);
            var sealedKnownLights = new HashSet<Light>();
            if (sealedMgr != null)
            {
                var so = new SerializedObject(sealedMgr);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue is Light sl)
                        sealedKnownLights.Add(sl);
                }
            }
            foreach (var l in lights)
            {
                if (l.transform.position.x > 80f) continue; // Workshop room
                if (l.GetComponentInParent<VRFlashlightTool>() != null) continue;
                if (l.gameObject.name.Contains("WS_") || l.gameObject.name.Contains("Workshop")) continue;
                Flag("INFO", $"PC-Side Light: '{GetPath(l.transform)}' type={l.type} intensity={l.intensity:F2} pos={l.transform.position} active={l.gameObject.activeInHierarchy}");
            }

            // 4. Check Giant_Supply_Container + VRHingedDoor + VRSupplyLatch + VRSupplyDropManager wiring
            var cap = GameObject.Find("Giant_Supply_Container");
            if (cap == null)
            {
                foreach (var g in UnityEngine.Object.FindObjectsByType<VRSupplyContainerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    cap = g.gameObject;
            }
            if (cap != null)
            {
                var hd = cap.GetComponent<VRHingedDoor>();
                if (hd == null) Flag("BUG", "Giant_Supply_Container missing VRHingedDoor!");
                else
                {
                    var so = new SerializedObject(hd);
                    var hr = so.FindProperty("handleRenderer")?.objectReferenceValue as Renderer;
                    var ht = so.FindProperty("handleTransform")?.objectReferenceValue as Transform;
                    var hp = so.FindProperty("hingePivot")?.objectReferenceValue as Transform;
                    if (hr == null || !hr.enabled) Flag("BUG", $"Giant_Supply_Container VRHingedDoor.handleRenderer is null or disabled!");
                    else Flag("PASS", $"Giant_Supply_Container VRHingedDoor.handleRenderer -> '{GetPath(hr.transform)}' (enabled={hr.enabled}, mat={hr.sharedMaterial?.name})");
                    if (ht != null && hp != null)
                    {
                        float hLocalY = hp.InverseTransformPoint(ht.position).y;
                        float doorH = so.FindProperty("doorHeight").floatValue;
                        float centerY = (ht.IsChildOf(hp) && Mathf.Abs(hLocalY) > 0.30f) ? hLocalY : 0f;
                        if (Mathf.Abs(hLocalY - centerY) > doorH * 0.56f)
                        {
                            Flag("BUG", $"VRHingedDoor vertical span bug! Handle is at hingePivot localY={hLocalY:F2} vs centerY={centerY:F2}!");
                        }
                        else
                        {
                            Flag("PASS", $"VRHingedDoor vertical span covers handle cleanly (handleY={hLocalY:F2}, centerY={centerY:F2}, halfSpan={doorH * 0.56f:F2})!");
                        }
                    }
                }
            }
            else Flag("BUG", "Giant_Supply_Container not found in SampleScene!");

            // 5. Check Workshop_Room props: Macro_Supply_Container & Workshop_Trash_Tray heights vs desk top!
            var ws = GameObject.Find("Workshop_Room");
            if (ws != null)
            {
                Transform macro = ws.transform.Find("Macro_Supply_Container");
                Transform tray = ws.transform.Find("Workshop_Trash_Tray");
                Transform urn = ws.transform.Find("Macro_Teleport_Urn");
                if (macro != null) Flag("INFO", $"Macro_Supply_Container localPos={macro.localPosition}, hasBlender={macro.Find("Blender_Hero_Visual") != null}");
                else Flag("BUG", "Macro_Supply_Container missing in Workshop_Room!");
                if (tray != null) Flag("INFO", $"Workshop_Trash_Tray localPos={tray.localPosition}, hasBlender={tray.Find("Blender_Hero_Visual") != null}");
                else Flag("BUG", "Workshop_Trash_Tray missing in Workshop_Room!");
                if (urn != null) Flag("INFO", $"Macro_Teleport_Urn localPos={urn.localPosition}, hasBlender={urn.Find("Blender_Hero_Visual") != null}");
            }

            // 6. Check VRPomogator all tool slots & visual refs
            var pomo = UnityEngine.Object.FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
            if (pomo != null)
            {
                var so = new SerializedObject(pomo);
                var ant = so.FindProperty("antennaTipRenderer")?.objectReferenceValue as Renderer;
                if (ant == null || !ant.enabled) Flag("BUG", "VRPomogator.antennaTipRenderer is null or disabled!");
                else Flag("PASS", $"VRPomogator.antennaTipRenderer -> '{ant.name}' (enabled)");
            }

            // 7. Check PCRepairGameManager key task bindings
            var mgr = UnityEngine.Object.FindFirstObjectByType<PCRepairGameManager>(FindObjectsInactive.Include);
            if (mgr == null) Flag("BUG", "PCRepairGameManager missing from SampleScene!");
            else
            {
                if (mgr.PsuQuestManager == null) Flag("BUG", "PCRepairGameManager.PsuQuestManager is null!");
                if (mgr.FrayedCableTask == null) Flag("BUG", "PCRepairGameManager.FrayedCableTask is null!");
                if (mgr.GpuPowerTask == null) Flag("BUG", "PCRepairGameManager.GpuPowerTask is null!");
                if (mgr.CobwebBarrier == null) Flag("BUG", "PCRepairGameManager.CobwebBarrier is null!");
                var dir = UnityEngine.Object.FindFirstObjectByType<VRSaboteurDirector>(FindObjectsInactive.Include);
                if (dir == null) Flag("BUG", "VRSaboteurDirector missing from SampleScene!");
                else
                {
                    var graph = dir.GetComponent<VRSaboteurWaypointGraph>();
                    if (graph == null) graph = dir.gameObject.AddComponent<VRSaboteurWaypointGraph>();
                    graph.BuildGraph();
                    Vector3 f0 = graph.SampleSpawnPoint(0, true, true, Vector3.zero, 2f);
                    Vector3 f1 = graph.SampleSpawnPoint(1, true, true, Vector3.zero, 2f);
                    Flag("PASS", $"VRSaboteurWaypointGraph built! Sample Floor0={f0}, Floor1(GPU)={f1}");
                }
            }

            // 8. Check GPU_Balcony_Walkway vs Landmark_GPUGraphicsCard top deck clearance
            var gpuBalc = GameObject.Find("GPU_Balcony_Walkway");
            var gpuCard = GameObject.Find("GPU_Graphics_Card");
            if (gpuBalc != null && gpuCard != null)
            {
                var balcCol = gpuBalc.GetComponentInChildren<Collider>(true);
                Transform gpuVis = gpuCard.transform.Find("Blender_Hero_Visual");
                if (balcCol != null && gpuVis != null)
                {
                    Bounds visB = new Bounds(gpuVis.position, Vector3.zero);
                    bool init = false;
                    foreach (var r in gpuVis.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!init) { visB = r.bounds; init = true; } else visB.Encapsulate(r.bounds);
                    }
                    Flag("INFO", $"GPU Balcony Collider maxY={balcCol.bounds.max.y:F3}, GPU Blender Visual maxY={visB.max.y:F3} (delta={visB.max.y - balcCol.bounds.max.y:F3}m)");
                }
            }

            // 9. Check PSU_Shield_ElectroLock
            var elock = GameObject.Find("PSU_Shield_ElectroLock");
            if (elock != null)
            {
                var sp = UnityEngine.Object.FindFirstObjectByType<VRScrewPanel>(FindObjectsInactive.Include);
                Flag("INFO", $"PSU_Shield_ElectroLock pos={elock.transform.position}, childCount={elock.transform.childCount}, VRScrewPanel={(sp != null ? sp.name : "NONE")}");
            }
        }

        private static void RenderSampleSceneQaShots(Action<string, string> Flag)
        {
            var camGo = new GameObject("_Temp_QACam");
            GameObject tempSab = null;
            Quaternion savedLidRot = Quaternion.identity;
            Transform lidPivot = null;
            bool prevAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                var cam = camGo.AddComponent<Camera>();
                var cd = camGo.AddComponent<UniversalAdditionalCameraData>();
                cd.renderPostProcessing = true;
                cam.fieldOfView = 48f;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 250f;

                void Shoot(string file, Vector3 pos, Vector3 look, float fov = 48f)
                {
                    cam.fieldOfView = fov;
                    camGo.transform.position = pos;
                    camGo.transform.LookAt(look);
                    var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(QaOutDir, file), tex.EncodeToPNG());
                    cam.targetTexture = null;
                    RenderTexture.active = null;
                    UnityEngine.Object.DestroyImmediate(rt);
                    UnityEngine.Object.DestroyImmediate(tex);
                }

                // Shot 1: Giant_Supply_Container with door SWUNG OPEN 108 degrees (check alignment, clip, interior!)
                var cap = GameObject.Find("Giant_Supply_Container");
                if (cap != null)
                {
                    // Temporarily mute flashlight edit-mode glare if flashlight is right in front
                    var fl = GameObject.Find("VR_Tool_Flashlight");
                    Light flLight = fl != null ? fl.GetComponentInChildren<Light>(true) : null;
                    bool flWas = flLight != null && flLight.enabled;
                    if (flLight != null) flLight.enabled = false;

                    lidPivot = cap.transform.Find("Lid_Pivot");
                    if (lidPivot != null)
                    {
                        savedLidRot = lidPivot.localRotation;
                        lidPivot.localRotation = savedLidRot * Quaternion.Euler(0f, 108f, 0f);
                    }
                    Vector3 cp = cap.transform.position;
                    // Warm up URP shader variants on frame 1 before capturing final PNG
                    Shoot("qa_supply_door_open.png", cp + new Vector3(1.55f, 1.55f, -3.2f), cp + new Vector3(-0.25f, 1.0f, 0f), 46f);
                    Shoot("qa_supply_door_open.png", cp + new Vector3(1.55f, 1.55f, -3.2f), cp + new Vector3(-0.25f, 1.0f, 0f), 46f);
                    if (lidPivot != null) lidPivot.localRotation = savedLidRot;
                    if (flLight != null) flLight.enabled = flWas;
                }

                // Shot 2: Workshop Desk close-up showing Macro_Supply_Container + Mini PC + Trash Tray!
                var ws = GameObject.Find("Workshop_Room");
                if (ws != null)
                {
                    Transform mcap = ws.transform.Find("Macro_Supply_Container");
                    Vector3 mp = mcap != null ? mcap.position : ws.transform.position + new Vector3(-0.22f, 0.98f, 0.50f);
                    Shoot("qa_workshop_macro_capsule.png", mp + new Vector3(-0.42f, 0.28f, -0.35f), mp + new Vector3(0.05f, 0.01f, -0.10f), 40f);
                }

                // Shot 3: PSU_Shield_ElectroLock close-up inside PSU!
                var elock = GameObject.Find("PSU_Shield_ElectroLock");
                if (elock != null)
                {
                    Vector3 ep = elock.transform.position;
                    Shoot("qa_psu_electrolock.png", ep + new Vector3(1.8f, 0.8f, 2.6f), ep + new Vector3(0f, 0.1f, 0f), 48f);
                }

                // Shot 4: LIVE VRSaboteurBot instantiated via its ACTUAL BuildVisualAndComponents() in SampleScene!
                tempSab = new GameObject("_Temp_QA_SaboteurBot");
                tempSab.transform.position = new Vector3(-1.2f, 0.05f, -21.8f);
                tempSab.transform.rotation = Quaternion.Euler(0f, 165f, 0f);
                var sabComp = tempSab.AddComponent<VRSaboteurBot>();
                var buildMethod = typeof(VRSaboteurBot).GetMethod("BuildVisualAndComponents", BindingFlags.NonPublic | BindingFlags.Instance);
                if (buildMethod != null) buildMethod.Invoke(sabComp, null);
                var animMethod = typeof(VRSaboteurBot).GetMethod("AnimateBody", BindingFlags.NonPublic | BindingFlags.Instance);
                if (animMethod != null) animMethod.Invoke(sabComp, new object[] { 0.016f });
                // Inspect whether legs stay cleanly planted (Z == 0) & visor has URP _EMISSION enabled!
                Transform leg0 = null;
                Renderer visorR = null;
                foreach (var t in tempSab.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.Contains("Saboteur_Leg_0")) leg0 = t;
                    if (t.name.Contains("Saboteur_Visor")) visorR = t.GetComponent<Renderer>();
                }
                if (leg0 != null)
                {
                    float zErr = Mathf.Abs(Mathf.DeltaAngle(0f, leg0.localEulerAngles.z));
                    if (zErr > 1f) Flag("BUG", $"Runtime VRSaboteurBot Saboteur_Leg_0 crooked Z={leg0.localEulerAngles.z:F1}!");
                    else Flag("PASS", $"Runtime VRSaboteurBot Saboteur_Leg_0 planted cleanly (euler={leg0.localEulerAngles})!");
                }
                if (visorR == null || visorR.sharedMaterial == null || !visorR.sharedMaterial.IsKeywordEnabled("_EMISSION"))
                {
                    Flag("BUG", "Runtime VRSaboteurBot Saboteur_Visor missing _EMISSION keyword!");
                }
                else
                {
                    Flag("PASS", $"Runtime VRSaboteurBot Saboteur_Visor has live URP _EMISSION enabled (mat={visorR.sharedMaterial.name})!");
                }
                // Check East_Test_Button/Hand_Trigger has valid VRPsuTestButtonTrigger
                var puz = UnityEngine.Object.FindFirstObjectByType<VRPsuStabilizerPuzzle>(FindObjectsInactive.Include);
                var btnTrig = puz != null ? puz.GetComponentInChildren<VRPsuTestButtonTrigger>(true) : null;
                if (btnTrig == null) Flag("BUG", "PSU_Stabilizer_Puzzle_Root missing VRPsuTestButtonTrigger component!");
                else Flag("PASS", $"VRPsuTestButtonTrigger valid on '{GetPath(btnTrig.transform)}'!");
                Shoot("qa_saboteur_runtime.png", tempSab.transform.position + new Vector3(0.35f, 0.45f, -1.15f), tempSab.transform.position + new Vector3(0f, 0.25f, 0f), 42f);

                // Shot 5: Stage 8A Dust Bunnies & Cobwebs close-up (Under_GPU_Cobweb_Barrier + DustPile_0)!
                var cob = GameObject.Find("Under_GPU_Cobweb_Barrier");
                if (cob != null)
                {
                    Vector3 cb = cob.transform.position;
                    Shoot("qa_dust_cobwebs.png", cb + new Vector3(0.2f, 1.85f, -4.6f), cb + new Vector3(0f, 1.35f, -0.5f), 50f);
                }
                var capStation = GameObject.Find("RepairStation_Capacitor");
                if (capStation != null)
                {
                    Vector3 cs = capStation.transform.position;
                    Shoot("qa_dust_bunnies_cap.png", cs + new Vector3(1.5f, 1.35f, -2.5f), cs + new Vector3(0f, 0.35f, -0.4f), 45f);
                }

                // Shot 6: Stage 8B PSU Stabilizer micro-parts (Resistors, Capacitors, Slots, Button, Dock)!
                var stabRoot = GameObject.Find("PSU_Stabilizer_Puzzle_Root");
                if (stabRoot != null)
                {
                    Shoot("qa_psu_micro_parts.png", new Vector3(-11.8f, 2.35f, -28.8f), new Vector3(-13.6f, 1.15f, -30.5f), 46f);
                }

                // Shot 7: LIVE SIMULATION OF REAL-OBJECT TELEPORT INTO Workshop_Trash_Tray (NO PRIMITIVE CYLINDERS!)
                var revPortal = UnityEngine.Object.FindFirstObjectByType<VRReverseTeleportPortal>(FindObjectsInactive.Include);
                var trashTray = GameObject.Find("Workshop_Trash_Tray");
                if (revPortal != null && trashTray != null)
                {
                    var teleMethod = typeof(VRReverseTeleportPortal).GetMethod("TeleportRealObjectToTray", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (teleMethod != null)
                    {
                        var blownFuse = GameObject.Find("VR_Intact_Fuse_F2_10A");
                        if (blownFuse == null)
                        {
                            foreach (var fi in UnityEngine.Object.FindObjectsByType<VRFuseItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                                if (fi.name == "VR_Intact_Fuse_F2_10A") { blownFuse = fi.gameObject; break; }
                        }
                        if (blownFuse != null)
                        {
                            blownFuse.SetActive(true);
                            blownFuse.GetComponent<VRFuseItem>()?.SetBlownState(true);
                            bool hasBlownMesh = blownFuse.transform.Find("Blender_Blown_Visual") != null &&
                                                blownFuse.transform.Find("Blender_Blown_Visual").gameObject.activeSelf;
                            if (!hasBlownMesh) Flag("BUG", "VRFuseItem.SetBlownState(true) did NOT activate Blender_Blown_Visual!");
                            else Flag("PASS", "VRFuseItem.SetBlownState(true) switched cleanly to charred Part_Fuse_Blown_10A!");
                            teleMethod.Invoke(revPortal, new object[] { blownFuse, DisposableCategory.BlownFuse, 0 });
                        }
                        var bCap = GameObject.Find("Broken_Capacitor");
                        if (bCap != null) teleMethod.Invoke(revPortal, new object[] { bCap, DisposableCategory.OldCapacitor, 1 });
                        var pRes = GameObject.Find("PSU_Part_R1");
                        if (pRes != null) teleMethod.Invoke(revPortal, new object[] { pRes, DisposableCategory.UnusedPsuPart, 2 });
                        if (tempSab != null) teleMethod.Invoke(revPortal, new object[] { tempSab, DisposableCategory.SaboteurBot, 3 });

                        // Verify ALL real objects live under Workshop_Trash_Tray at miniature 1:1 scale!
                        int realCount = 0;
                        foreach (Transform ch in trashTray.transform)
                        {
                            if (ch.name.StartsWith("TrayScrap_")) Flag("BUG", $"Legacy primitive scrap spawned: {ch.name}!");
                            if (ch.name == "VR_Intact_Fuse_F2_10A" || ch.name == "Broken_Capacitor" || ch.name == "PSU_Part_R1" || ch.name == "_Temp_QA_SaboteurBot")
                            {
                                realCount++;
                            }
                        }
                        if (realCount >= 3) Flag("PASS", $"VRReverseTeleportPortal teleported {realCount} REAL 3D objects at miniature scale into Workshop_Trash_Tray!");
                        else Flag("BUG", $"Expected >=3 real objects in Workshop_Trash_Tray, found {realCount}!");

                        Vector3 tp = trashTray.transform.position;
                        Shoot("qa_trash_tray_real_items.png", tp + new Vector3(-0.34f, 0.30f, -0.22f), tp + new Vector3(0f, 0.03f, 0f), 42f);
                    }
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = prevAsync;
                if (lidPivot != null) lidPivot.localRotation = savedLidRot;
                if (tempSab != null) UnityEngine.Object.DestroyImmediate(tempSab);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        private static void AuditHubSceneAndRender(Action<string, string> Flag)
        {
            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<VRHubController>(FindObjectsInactive.Include);
            if (hubCtrl == null)
            {
                Flag("BUG", "HubScene missing VRHubController!");
                return;
            }

            // Temporarily activate all 3 Trophy_Transistor_1..3 to visually inspect scale, height & orientation!
            var trophies = new List<(GameObject go, bool prevActive)>();
            for (int i = 1; i <= 3; i++)
            {
                GameObject t = null;
                foreach (var g in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (g.name == $"Trophy_Transistor_{i}") { t = g; break; }
                if (t == null) Flag("BUG", $"HubScene missing Trophy_Transistor_{i}!");
                else
                {
                    trophies.Add((t, t.activeSelf));
                    t.SetActive(true);
                }
            }

            var camGo = new GameObject("_Temp_HubQACam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                var cd = camGo.AddComponent<UniversalAdditionalCameraData>();
                cd.renderPostProcessing = true;
                cam.fieldOfView = 42f;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 50f;

                var stand = GameObject.Find("Trophy_Transistor_Stand");
                Vector3 sp = stand != null ? stand.transform.position : new Vector3(3.15f, 1.0f, 0.15f);
                camGo.transform.position = sp + new Vector3(-1.05f, 0.38f, -0.55f);
                camGo.transform.LookAt(sp + new Vector3(0f, 0.10f, 0.15f));

                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(QaOutDir, "qa_hub_trophies_unlocked.png"), tex.EncodeToPNG());
                cam.targetTexture = null;
                RenderTexture.active = null;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                foreach (var (go, prev) in trophies) go.SetActive(prev);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        private static string GetPath(Transform t)
        {
            if (t == null) return "NULL";
            var stack = new Stack<string>();
            while (t != null) { stack.Push(t.name); t = t.parent; }
            return string.Join("/", stack);
        }
    }
}
