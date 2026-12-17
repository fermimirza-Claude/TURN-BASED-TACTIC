using System.IO;
using TurnBasedTactics.AI;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 6: fase musuh (EnemyAI) dan Overwatch.
    ///
    /// - Otomatis: berjalan sekali bila file penanda belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 6 (AI Musuh & Overwatch). Aman dijalankan ulang.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage6SceneSetup
    {
        // File berawalan titik diabaikan Unity (tidak dibuatkan .meta), cocok sebagai penanda "sudah di-setup".
        private const string MarkerPath = "Assets/_Project/Scenes/.stage6_done";
        private const string AutoRunSessionKey = "TBT_Stage6SetupAutoRunChecked";

        private const int GroundLayer = 6;
        private const int ObstacleLayer = 7;
        private const int UnitLayer = 8;

        static Stage6SceneSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += TryAutoRun;
        }

        private static void TryAutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                File.Exists(MarkerPath) || !File.Exists(Stage1SceneSetup.ScenePath))
            {
                return;
            }

            Debug.Log("[Stage6SceneSetup] Menambahkan AI musuh & Overwatch ke Battle_Test...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 6 (AI Musuh & Overwatch)")]
        private static void BuildFromMenu()
        {
            Build();
        }

        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            CameraController cameraController = null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "EnemyAI" || root.name == "OverwatchSystem")
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                if (cameraController == null)
                {
                    cameraController = root.GetComponent<CameraController>();
                }
            }

            int hitMask = (1 << GroundLayer) | (1 << ObstacleLayer) | (1 << UnitLayer);

            OverwatchSystem overwatch = new GameObject("OverwatchSystem").AddComponent<OverwatchSystem>();
            SerializedObject overwatchSo = new SerializedObject(overwatch);
            overwatchSo.FindProperty("projectileMask").intValue = hitMask;
            overwatchSo.ApplyModifiedPropertiesWithoutUndo();

            EnemyAI enemyAI = new GameObject("EnemyAI").AddComponent<EnemyAI>();
            SerializedObject aiSo = new SerializedObject(enemyAI);
            aiSo.FindProperty("cameraController").objectReferenceValue = cameraController;
            aiSo.FindProperty("projectileMask").intValue = hitMask;
            aiSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, "Tahap 6 setup selesai.");
            Debug.Log("[Stage6SceneSetup] Selesai. Play: END TURN untuk melihat musuh bergerak & menembak; tombol OVERWATCH untuk siaga.");
        }
    }
}
