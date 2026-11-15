using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MicroRepair.Editor
{
    [InitializeOnLoad]
    public static class AutoRebuilder
    {
        private const string REBUILD_KEY = "AutoRebuild_Turn16_DriveRackFanCutout";

        static AutoRebuilder()
        {
            EditorApplication.delayCall += CheckAndRebuild;
        }

        private static void CheckAndRebuild()
        {
            if (EditorPrefs.GetString("MicroRepair_AutoRebuild_Key", "") != REBUILD_KEY)
            {
                Debug.Log($"[AutoRebuilder] Initiating automatic rebuild for {REBUILD_KEY}...");
                try
                {
                    ComputerCaseBuilder.RebuildCaseAndPrefabs();
                    EditorPrefs.SetString("MicroRepair_AutoRebuild_Key", REBUILD_KEY);
                    EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                    EditorSceneManager.SaveOpenScenes();
                    Debug.Log($"[AutoRebuilder] Successfully rebuilt Computer Case: Cut 32x32 fan hole in Drive Bay Rack side plate!");
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[AutoRebuilder] Error during rebuild: {ex}");
                }
            }
        }

        [MenuItem("Tools/MicroRepair/⚡ Принудительная авто-пересборка", false, 1)]
        public static void ForceRebuild()
        {
            EditorPrefs.DeleteKey("MicroRepair_AutoRebuild_Key");
            CheckAndRebuild();
        }
    }
}
