using System.IO;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 3: menandai obstacle lama sebagai Full cover, menambah tembok rendah (Half cover),
    /// musuh kedua di balik tembok, LineOfSightSystem, dan CombatPreviewVisual.
    ///
    /// - Otomatis: berjalan sekali bila material M_HalfCover belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 3 (Cover & LoS).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage3SceneSetup
    {
        private const string HalfCoverMaterialPath = "Assets/_Project/Art/Materials/M_HalfCover.mat";
        private const string AutoRunSessionKey = "TBT_Stage3SetupAutoRunChecked";
        private const int ObstacleLayer = 7;
        private const float CellSize = 2f;

        // Tembok rendah: dua di depan musuh 1, dua di tengah peta sebagai posisi berlindung pemain.
        private static readonly Vector2Int[] HalfCoverTiles =
        {
            new Vector2Int(8, 7), new Vector2Int(9, 7),
            new Vector2Int(4, 5), new Vector2Int(5, 5),
            new Vector2Int(1, 3)
        };

        static Stage3SceneSetup()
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
                File.Exists(HalfCoverMaterialPath) || !File.Exists(Stage1SceneSetup.ScenePath))
            {
                return;
            }

            Debug.Log("[Stage3SceneSetup] Menambahkan cover & line of sight ke Battle_Test...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 3 (Cover & LoS)")]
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
            Material halfCoverMaterial = Stage1SceneSetup.CreateOrLoadMaterial(HalfCoverMaterialPath, "Standard", new Color(0.45f, 0.47f, 0.5f));
            Material enemyMaterial = Stage1SceneSetup.CreateOrLoadMaterial(Stage2SceneSetup.EnemyMaterialPath, "Standard", new Color(0.85f, 0.2f, 0.2f));
            UnitDefinition enemyDefinition = Stage2SceneSetup.CreateOrLoadDefinition(Stage2SceneSetup.EnemyDefinitionPath, "Crabman", 4, 3, 4f);

            Transform unitsRoot = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "HalfCovers" || root.name == "LineOfSightSystem" || root.name == "CombatPreviewVisual")
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                if (root.name == "Obstacles")
                {
                    // Obstacle Tahap 1 (kubus 2 m) = Full cover.
                    foreach (Transform child in root.transform)
                    {
                        // Jangan pakai '??' pada komponen Unity: di Editor GetComponent bisa mengembalikan "fake null".
                        CoverObject cover = child.GetComponent<CoverObject>();
                        if (cover == null)
                        {
                            cover = child.gameObject.AddComponent<CoverObject>();
                        }

                        SetCover(cover, CoverType.Full);
                    }
                }

                if (root.name == "Units")
                {
                    unitsRoot = root.transform;
                }
            }

            // --- Tembok rendah (Half cover): tinggi 1 m, layer Obstacle.
            Transform halfRoot = new GameObject("HalfCovers").transform;
            foreach (Vector2Int tile in HalfCoverTiles)
            {
                GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = $"HalfWall_{tile.x}_{tile.y}";
                wall.layer = ObstacleLayer;
                wall.transform.SetParent(halfRoot, false);
                wall.transform.position = new Vector3(tile.x * CellSize, 0.5f, tile.y * CellSize);
                wall.transform.localScale = new Vector3(CellSize * 0.9f, 1f, CellSize * 0.9f);
                wall.GetComponent<MeshRenderer>().sharedMaterial = halfCoverMaterial;
                SetCover(wall.AddComponent<CoverObject>(), CoverType.Half);
            }

            // --- Musuh kedua di balik tembok penuh (6,7), supaya ada contoh target yang tertutup.
            if (unitsRoot == null)
            {
                unitsRoot = new GameObject("Units").transform;
            }

            Transform existing = unitsRoot.Find("Crabman_2");
            if (existing != null)
            {
                Object.DestroyImmediate(existing.gameObject);
            }

            Stage2SceneSetup.CreateUnit(unitsRoot, "Crabman_2", new Vector2Int(6, 8), enemyDefinition, enemyMaterial, true);

            // --- Sistem LoS & visual
            LineOfSightSystem lineOfSight = new GameObject("LineOfSightSystem").AddComponent<LineOfSightSystem>();
            SerializedObject losSo = new SerializedObject(lineOfSight);
            losSo.FindProperty("blockingLayers").intValue = 1 << ObstacleLayer;
            losSo.ApplyModifiedPropertiesWithoutUndo();

            new GameObject("CombatPreviewVisual").AddComponent<CombatPreviewVisual>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage3SceneSetup] Selesai. Tekan Play: lihat perisai cover & garis LoS, tap tile untuk preview posisi.");
        }

        private static void SetCover(CoverObject coverObject, CoverType coverType)
        {
            SerializedObject so = new SerializedObject(coverObject);
            so.FindProperty("coverType").enumValueIndex = (int)coverType;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
