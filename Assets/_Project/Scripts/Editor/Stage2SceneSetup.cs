using System.IO;
using TurnBasedTactics.Actions;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Menambahkan isi Tahap 2 ke Scene Battle_Test: asset UnitDefinition, 2 unit pemain, 1 musuh,
    /// UnitActionSystem, TurnSystem, dan HUD debug.
    ///
    /// - Otomatis: berjalan sekali bila asset UD_Assault belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 2 (Unit & Pathfinding).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage2SceneSetup
    {
        private const string PlayerDefinitionPath = "Assets/_Project/ScriptableObjects/UnitClasses/UD_Assault.asset";
        internal const string EnemyDefinitionPath = "Assets/_Project/ScriptableObjects/Enemies/UD_Crabman.asset";
        internal const string EnemyMaterialPath = "Assets/_Project/Art/Materials/M_Enemy.mat";
        private const string UnitMaterialPath = "Assets/_Project/Art/Materials/M_TestUnit.mat";
        private const string AutoRunSessionKey = "TBT_Stage2SetupAutoRunChecked";
        private const float CellSize = 2f;

        static Stage2SceneSetup()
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
                File.Exists(PlayerDefinitionPath))
            {
                return;
            }

            Debug.Log("[Stage2SceneSetup] Menambahkan unit & pathfinding ke Battle_Test...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 2 (Unit & Pathfinding)")]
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

            if (!File.Exists(Stage1SceneSetup.ScenePath))
            {
                Stage1SceneSetup.BuildScene();
            }

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);

            UnitDefinition playerDefinition = CreateOrLoadDefinition(PlayerDefinitionPath, "Assault", 4, 3, 5f);
            UnitDefinition enemyDefinition = CreateOrLoadDefinition(EnemyDefinitionPath, "Crabman", 4, 3, 4f);
            Material playerMaterial = Stage1SceneSetup.CreateOrLoadMaterial(UnitMaterialPath, "Standard", new Color(0.2f, 0.45f, 0.9f));
            Material enemyMaterial = Stage1SceneSetup.CreateOrLoadMaterial(EnemyMaterialPath, "Standard", new Color(0.85f, 0.2f, 0.2f));

            // Bersihkan hasil setup sebelumnya + unit dummy Tahap 1 supaya setup bisa diulang (idempotent).
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Units" || root.name == "UnitActionSystem" || root.name == "TurnSystem" ||
                    root.name == "DebugTurnHud" || root.GetComponent<DebugGridOccupant>() != null)
                {
                    Object.DestroyImmediate(root);
                }
            }

            CameraController cameraController = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (cameraController == null)
                {
                    cameraController = root.GetComponent<CameraController>();
                }

                GridTester tester = root.GetComponent<GridTester>();
                if (tester != null)
                {
                    // Tap sekarang ditangani UnitActionSystem; GridTester tinggal hover + log.
                    SerializedObject testerSo = new SerializedObject(tester);
                    testerSo.FindProperty("handleTap").boolValue = false;
                    testerSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // --- Unit
            Transform unitsRoot = new GameObject("Units").transform;
            CreateUnit(unitsRoot, "Assault_A", new Vector2Int(1, 1), playerDefinition, playerMaterial, false);
            CreateUnit(unitsRoot, "Assault_B", new Vector2Int(2, 0), playerDefinition, playerMaterial, false);
            CreateUnit(unitsRoot, "Crabman_1", new Vector2Int(8, 8), enemyDefinition, enemyMaterial, true);

            // --- Sistem
            new GameObject("TurnSystem").AddComponent<TurnSystem>();

            UnitActionSystem actionSystem = new GameObject("UnitActionSystem").AddComponent<UnitActionSystem>();
            SerializedObject actionSo = new SerializedObject(actionSystem);
            actionSo.FindProperty("cameraController").objectReferenceValue = cameraController;
            actionSo.ApplyModifiedPropertiesWithoutUndo();

            new GameObject("DebugTurnHud").AddComponent<DebugTurnHud>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage2SceneSetup] Selesai. Tekan Play: tap unit biru, tap tile untuk preview, tap lagi untuk bergerak.");
        }

        internal static void CreateUnit(Transform parent, string unitName, Vector2Int tile, UnitDefinition definition,
            Material material, bool isEnemy)
        {
            GameObject unitObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            unitObject.name = unitName;
            unitObject.transform.SetParent(parent, false);
            unitObject.transform.position = new Vector3(tile.x * CellSize, 1f, tile.y * CellSize);
            unitObject.GetComponent<MeshRenderer>().sharedMaterial = material;

            // Collider capsule tidak dibutuhkan untuk picking (pakai Plane.Raycast); dibiarkan untuk LoS nanti.
            Unit unit = unitObject.AddComponent<Unit>();
            SerializedObject unitSo = new SerializedObject(unit);
            unitSo.FindProperty("definition").objectReferenceValue = definition;
            unitSo.FindProperty("isEnemy").boolValue = isEnemy;
            unitSo.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static UnitDefinition CreateOrLoadDefinition(string path, string displayName, int maxActionPoints,
            int tilesPerActionPoint, float moveSpeed)
        {
            UnitDefinition definition = AssetDatabase.LoadAssetAtPath<UnitDefinition>(path);
            if (definition != null)
            {
                return definition;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            definition = ScriptableObject.CreateInstance<UnitDefinition>();
            SerializedObject so = new SerializedObject(definition);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("maxActionPoints").intValue = maxActionPoints;
            so.FindProperty("tilesPerActionPoint").intValue = tilesPerActionPoint;
            so.FindProperty("moveSpeed").floatValue = moveSpeed;
            so.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.CreateAsset(definition, path);
            AssetDatabase.SaveAssets();
            return definition;
        }
    }
}
