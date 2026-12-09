using TurnBasedTactics.Visuals;
using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.AI;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.Feedback;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.WorldObjects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 14 (game feel & lingkungan):
    ///  - GameFeelConfig asset + objek "GameFeel" (FloatingTextPool + GameFeelDirector) di Battle_Test.
    ///  - Semua obstacle ber-CoverObject diberi DestructibleCover (Full → Half → hilang).
    ///  - 3 barel peledak di baris tengah (bukan baris spawn), dekat cover supaya menggoda untuk ditembak.
    ///  - PerfTestRunner + menu "Uji Performa 8 vs 12" (hasil Logs/PerfTest.txt).
    /// Otomatis sekali (penanda .stage14_done); manual: Tools > Turn Based Tactics > Setup Tahap 14 (Game Feel).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage14GameFeelSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage14_done";
        private const string AutoRunSessionKey = "TBT_Stage14SetupAutoRunChecked";
        private const string FeedbackFolder = "Assets/_Project/ScriptableObjects/Feedback";
        private const string ConfigPath = FeedbackFolder + "/GameFeelConfig.asset";
        private const string BarrelMaterialPath = "Assets/_Project/Materials/M_Barrel.mat";
        private const string RegistryPath = "Assets/_Project/ScriptableObjects/Strategy/UnitRegistry.asset";
        private const string PlayerSimProfilePath = "Assets/_Project/ScriptableObjects/AI/AID_PlayerSim.asset";
        private const int BarrelCount = 3;

        static Stage14GameFeelSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) && File.Exists(Stage1SceneSetup.ScenePath))
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 14 (Game Feel)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (!AssetDatabase.IsValidFolder(FeedbackFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/ScriptableObjects", "Feedback");
            }

            if (AssetDatabase.LoadAssetAtPath<GameFeelConfig>(ConfigPath) == null)
            {
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<GameFeelConfig>(), ConfigPath);
            }

            Material barrelMaterial = AssetDatabase.LoadAssetAtPath<Material>(BarrelMaterialPath);
            if (barrelMaterial == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/_Project/Materials"))
                {
                    AssetDatabase.CreateFolder("Assets/_Project", "Materials");
                }

                barrelMaterial = new Material(RenderShaders.Lit) { color = new Color(0.85f, 0.18f, 0.1f, 1f) };
                AssetDatabase.CreateAsset(barrelMaterial, BarrelMaterialPath);
            }

            AssetDatabase.SaveAssets();

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            // OpenScene(Single) bisa melepas referensi SO di memori → muat ulang dari path.
            GameFeelConfig config = AssetDatabase.LoadAssetAtPath<GameFeelConfig>(ConfigPath);
            config.characterSize = 0.06f; // hasil play-test: 0.09 terlalu besar saat kamera dekat
            EditorUtility.SetDirty(config);
            barrelMaterial = AssetDatabase.LoadAssetAtPath<Material>(BarrelMaterialPath);

            LevelGrid grid = null;
            CameraController cameraController = null;
            EnemyAI enemyAI = null;
            List<CoverObject> covers = new List<CoverObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "GameFeel" || root.name == "Barrels" || root.name == "PerfTestRunner")
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                grid = grid != null ? grid : root.GetComponentInChildren<LevelGrid>(true);
                cameraController = cameraController != null ? cameraController : root.GetComponentInChildren<CameraController>(true);
                enemyAI = enemyAI != null ? enemyAI : root.GetComponentInChildren<EnemyAI>(true);
                covers.AddRange(root.GetComponentsInChildren<CoverObject>(true));
            }

            // --- Game feel
            GameObject feel = new GameObject("GameFeel");
            FloatingTextPool pool = feel.AddComponent<FloatingTextPool>();
            GameFeelDirector director = feel.AddComponent<GameFeelDirector>();
            SetRef(pool, "config", config);
            SetRef(director, "config", config);
            SetRef(director, "cameraController", cameraController);
            SetRef(director, "floatingText", pool);

            // --- Cover hancur
            int destructible = 0;
            for (int i = 0; i < covers.Count; i++)
            {
                if (covers[i].GetComponent<ShieldWall>() == null && covers[i].GetComponent<DestructibleCover>() == null)
                {
                    covers[i].gameObject.AddComponent<DestructibleCover>();
                    destructible++;
                }
            }

            // --- Barel
            int barrels = grid != null ? PlaceBarrels(grid, barrelMaterial) : 0;

            // --- Uji performa
            GameObject perf = new GameObject("PerfTestRunner");
            PerfTestRunner runner = perf.AddComponent<PerfTestRunner>();
            SetRef(runner, "registry", AssetDatabase.LoadAssetAtPath<UnitRegistry>(RegistryPath));
            SetRef(runner, "enemyAITemplate", enemyAI);
            SetRef(runner, "playerProfile", AssetDatabase.LoadAssetAtPath<AIDifficultyDefinition>(PlayerSimProfilePath));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, "Tahap 14 setup selesai.");
            Debug.Log($"[Stage14] Selesai: GameFeel + {destructible} cover hancur + {barrels} barel + PerfTestRunner di Battle_Test.");
        }

        [MenuItem("Tools/Turn Based Tactics/Uji Performa 8 vs 12")]
        private static void RunPerfTest()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            EditorPrefs.SetInt(PerfTestRunner.RequestKey, 1);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>
        /// Cari tile kosong di baris tengah (z = 3..tinggi-4, di luar baris spawn 0-2 & 7-9), utamakan yang
        /// bersebelahan dengan cover, lalu sebar (jarak X minimal 3 tile antar barel). Cek kosong memakai
        /// Physics.CheckBox di pusat tile (scene belum Play, LevelGrid belum dipindai).
        /// </summary>
        private static int PlaceBarrels(LevelGrid grid, Material material)
        {
            SerializedObject gridSo = new SerializedObject(grid);
            int width = gridSo.FindProperty("width").intValue;
            int height = gridSo.FindProperty("height").intValue;
            float cell = gridSo.FindProperty("cellSize").floatValue;
            Vector3 origin = grid.transform.position;
            int obstacleMask = 1 << 7;
            Physics.SyncTransforms();

            List<Vector2Int> candidates = new List<Vector2Int>();
            List<Vector2Int> preferred = new List<Vector2Int>();
            for (int z = 3; z <= height - 4; z++)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    if (IsBlocked(origin, cell, x, z, obstacleMask))
                    {
                        continue;
                    }

                    bool nearCover = IsBlocked(origin, cell, x + 1, z, obstacleMask) || IsBlocked(origin, cell, x - 1, z, obstacleMask) ||
                                     IsBlocked(origin, cell, x, z + 1, obstacleMask) || IsBlocked(origin, cell, x, z - 1, obstacleMask);
                    (nearCover ? preferred : candidates).Add(new Vector2Int(x, z));
                }
            }

            preferred.AddRange(candidates);
            GameObject parent = new GameObject("Barrels");
            List<Vector2Int> placed = new List<Vector2Int>();
            for (int i = 0; i < preferred.Count && placed.Count < BarrelCount; i++)
            {
                Vector2Int tile = preferred[i];
                bool farEnough = true;
                for (int p = 0; p < placed.Count; p++)
                {
                    if (Mathf.Abs(placed[p].x - tile.x) < 3 && Mathf.Abs(placed[p].y - tile.y) < 3)
                    {
                        farEnough = false;
                        break;
                    }
                }

                if (!farEnough)
                {
                    continue;
                }

                GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                barrel.name = $"ExplosiveBarrel_{tile.x}_{tile.y}";
                barrel.layer = 7;
                barrel.transform.SetParent(parent.transform, false);
                // Silinder primitif: tinggi 2 x scale.y → 1.2 m (setara Half cover), alas di lantai.
                barrel.transform.position = origin + new Vector3(tile.x * cell, 0.6f, tile.y * cell);
                barrel.transform.localScale = new Vector3(0.8f, 0.6f, 0.8f);
                barrel.GetComponent<MeshRenderer>().sharedMaterial = material;
                CoverObject cover = barrel.AddComponent<CoverObject>();
                SerializedObject coverSo = new SerializedObject(cover);
                coverSo.FindProperty("coverType").enumValueIndex = (int)CoverType.Half;
                coverSo.ApplyModifiedPropertiesWithoutUndo();
                barrel.AddComponent<ExplosiveBarrel>();
                placed.Add(tile);
            }

            return placed.Count;
        }

        private static bool IsBlocked(Vector3 origin, float cell, int x, int z, int mask)
        {
            Vector3 center = origin + new Vector3(x * cell, 0.8f, z * cell);
            return Physics.CheckBox(center, new Vector3(cell * 0.4f, 0.7f, cell * 0.4f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
        }

        private static void SetRef(Object target, string property, Object value)
        {
            SerializedObject so = new SerializedObject(target);
            so.FindProperty(property).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
