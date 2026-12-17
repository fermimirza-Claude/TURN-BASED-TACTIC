using TurnBasedTactics.Visuals;
using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.InputHandling;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 11 (bagian 1): Geoscape.
    ///   - Asset: ScriptableObjects/Strategy/UnitRegistry.asset (10 kelas + Crabman, diambil dari SquadSpawner scene Battle)
    ///            dan GeoscapeConfig.asset (semua angka desain Geoscape).
    ///   - Scene Battle_Test: tambah MissionBridge (squad roster saat ada misi pending, hasil → JSON, tombol KE PETA).
    ///   - Scene baru Scenes/Geoscape.unity: kamera top-down, cahaya, tanah peta, InputReader, EventSystem,
    ///     Canvas "GeoscapeHUD" (1920x1080) + GeoscapeHud, GeoscapeManager.
    ///   - Build Settings: Geoscape (index 0, scene awal build) lalu Battle_Test.
    /// - Otomatis: sekali bila penanda belum ada.  - Manual: Tools > Turn Based Tactics > Setup Tahap 11 (Geoscape).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage11GeoscapeSetup
    {
        public const string GeoscapeScenePath = "Assets/_Project/Scenes/Geoscape.unity";
        private const string MarkerPath = "Assets/_Project/Scenes/.stage11_done";
        private const string AutoRunSessionKey = "TBT_Stage11SetupAutoRunChecked";
        private const string StrategyFolder = "Assets/_Project/ScriptableObjects/Strategy";
        private const string RegistryPath = StrategyFolder + "/UnitRegistry.asset";
        private const string ConfigPath = StrategyFolder + "/GeoscapeConfig.asset";
        private const string PlayerSimProfilePath = "Assets/_Project/ScriptableObjects/AI/AID_PlayerSim.asset";

        static Stage11GeoscapeSetup()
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

            Debug.Log("[Stage11] Membuat Geoscape...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 11 (Geoscape)")]
        private static void BuildFromMenu() => Build();

        [MenuItem("Tools/Turn Based Tactics/Mainkan Kampanye (Geoscape)")]
        private static void PlayCampaign()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (!File.Exists(GeoscapeScenePath))
            {
                Build();
            }

            EditorSceneManager.OpenScene(GeoscapeScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Tools/Turn Based Tactics/Hapus Save Kampanye")]
        private static void DeleteSave()
        {
            SaveSystem.Delete();
            Debug.Log($"[Stage11] Save kampanye dihapus ({SaveSystem.GetPath(SaveSystem.DefaultSlot)}).");
        }

        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // ---------------- Scene Battle: baca pool kelas dari SquadSpawner, pasang MissionBridge ----------------
            Scene battle = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            SquadSpawner spawner = null;
            BattleHud battleHud = null;
            TurnBasedTactics.AI.EnemyAI enemyAI = null;
            foreach (GameObject rootObject in battle.GetRootGameObjects())
            {
                if (rootObject.name == "MissionBridge")
                {
                    Object.DestroyImmediate(rootObject);
                    continue;
                }

                if (spawner == null)
                {
                    spawner = rootObject.GetComponentInChildren<SquadSpawner>(true);
                }

                if (battleHud == null)
                {
                    battleHud = rootObject.GetComponentInChildren<BattleHud>(true);
                }

                if (enemyAI == null)
                {
                    enemyAI = rootObject.GetComponentInChildren<TurnBasedTactics.AI.EnemyAI>(true);
                }
            }

            if (spawner == null)
            {
                Debug.LogError("[Stage11] SquadSpawner tidak ditemukan di scene Battle. Jalankan Setup Tahap 10 dulu.");
                return;
            }

            SerializedObject spawnerSo = new SerializedObject(spawner);
            SerializedProperty poolProperty = spawnerSo.FindProperty("classPool");
            List<string> poolPaths = new List<string>(poolProperty.arraySize);
            for (int i = 0; i < poolProperty.arraySize; i++)
            {
                Object item = poolProperty.GetArrayElementAtIndex(i).objectReferenceValue;
                if (item != null)
                {
                    poolPaths.Add(AssetDatabase.GetAssetPath(item));
                }
            }

            string alienPath = AssetDatabase.GetAssetPath(spawnerSo.FindProperty("enemyBaseUnit").objectReferenceValue);
            string removedItemPath = AssetDatabase.GetAssetPath(spawnerSo.FindProperty("enemyClassRemovedItem").objectReferenceValue);

            // ---------------- Asset strategi ----------------
            EnsureFolder(StrategyFolder);
            UnitRegistry registry = LoadOrCreate<UnitRegistry>(RegistryPath);
            SerializedObject registrySo = new SerializedObject(registry);
            SerializedProperty classes = registrySo.FindProperty("recruitableClasses");
            classes.arraySize = poolPaths.Count;
            for (int i = 0; i < poolPaths.Count; i++)
            {
                classes.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnitDefinition>(poolPaths[i]);
            }

            registrySo.FindProperty("alienBaseUnit").objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnitDefinition>(alienPath);
            registrySo.FindProperty("enemyClassRemovedItem").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ItemDefinition>(removedItemPath);
            registrySo.ApplyModifiedPropertiesWithoutUndo();

            GeoscapeConfig config = LoadOrCreate<GeoscapeConfig>(ConfigPath);
            config.unitRegistry = registry;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            string registryAssetPath = AssetDatabase.GetAssetPath(registry);
            string configAssetPath = AssetDatabase.GetAssetPath(config);

            GameObject bridgeObject = new GameObject("MissionBridge");
            SerializedObject bridge = new SerializedObject(bridgeObject.AddComponent<MissionBridge>());
            bridge.FindProperty("config").objectReferenceValue = config;
            bridge.FindProperty("hud").objectReferenceValue = battleHud;
            bridge.FindProperty("geoscapeSceneName").stringValue = "Geoscape";
            bridge.FindProperty("enemyAITemplate").objectReferenceValue = enemyAI;
            bridge.FindProperty("autoPilotProfile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AIDifficultyDefinition>(PlayerSimProfilePath);
            bridge.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(battle);
            EditorSceneManager.SaveScene(battle);

            // ---------------- Scene Geoscape ----------------
            Scene geoscape = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // OpenScene/NewScene(Single) bisa melepas referensi SO di memori → muat ulang dari path.
            config = AssetDatabase.LoadAssetAtPath<GeoscapeConfig>(configAssetPath);
            registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(registryAssetPath);
            if (config.unitRegistry == null)
            {
                config.unitRegistry = registry;
                EditorUtility.SetDirty(config);
            }

            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.55f);
            GameObject lightObject = new GameObject("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.05f;
            light.shadows = LightShadows.None; // peta strategi tidak butuh bayangan (hemat GPU mobile)
            lightObject.transform.rotation = Quaternion.Euler(55f, -30f, 0f);

            Vector2 mapSize = config.mapSize;
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "MapGround";
            Object.DestroyImmediate(ground.GetComponent<Collider>()); // tap hanya mengenai node
            ground.transform.position = new Vector3(mapSize.x * 0.5f, -0.05f, mapSize.y * 0.5f);
            ground.transform.localScale = new Vector3(mapSize.x / 10f + 4f, 1f, mapSize.y / 10f + 4f); // Plane = 10x10 unit
            Material groundMaterial = LoadOrCreateMaterial("Assets/_Project/Materials/M_GeoscapeGround.mat", GeoscapeVisuals.GroundColor);
            ground.GetComponent<Renderer>().sharedMaterial = groundMaterial;

            GameObject cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.03f, 0.05f, 0.07f);
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 1f;
            camera.farClipPlane = 600f;
            cameraObject.AddComponent<AudioListener>();
            GeoscapeCamera geoCamera = cameraObject.AddComponent<GeoscapeCamera>();
            cameraObject.transform.position = new Vector3(mapSize.x * 0.5f, 90f, mapSize.y * 0.5f - 60f);
            cameraObject.transform.rotation = Quaternion.Euler(58f, 0f, 0f);

            new GameObject("InputReader").AddComponent<TacticalInputReader>();

            GameObject eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();

            GameObject mapRoot = new GameObject("WorldMap");
            GameObject managerObject = new GameObject("GeoscapeManager");
            GeoscapeManager manager = managerObject.AddComponent<GeoscapeManager>();
            SerializedObject managerSo = new SerializedObject(manager);
            managerSo.FindProperty("config").objectReferenceValue = config;
            managerSo.FindProperty("battleSceneName").stringValue = Path.GetFileNameWithoutExtension(Stage1SceneSetup.ScenePath);
            managerSo.FindProperty("geoCamera").objectReferenceValue = geoCamera;
            managerSo.FindProperty("mapRoot").objectReferenceValue = mapRoot.transform;
            managerSo.FindProperty("nodeMask").intValue = 1; // Default
            managerSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject canvasObject = new GameObject("GeoscapeHUD") { layer = 5 };
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();
            SerializedObject hudSo = new SerializedObject(canvasObject.AddComponent<GeoscapeHud>());
            hudSo.FindProperty("manager").objectReferenceValue = manager;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(geoscape, GeoscapeScenePath);

            // ---------------- Build Settings ----------------
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(GeoscapeScenePath, true),
                new EditorBuildSettingsScene(Stage1SceneSetup.ScenePath, true)
            };
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
            {
                if (existing.path != GeoscapeScenePath && existing.path != Stage1SceneSetup.ScenePath)
                {
                    scenes.Add(existing);
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 11 setup selesai.");
            Debug.Log($"[Stage11] Selesai: UnitRegistry ({poolPaths.Count} kelas), GeoscapeConfig, MissionBridge di Battle, scene Geoscape. " +
                      "Tools > Turn Based Tactics > Mainkan Kampanye (Geoscape) untuk mulai.");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static Material LoadOrCreateMaterial(string path, Color color)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
                material = new Material(RenderShaders.Lit);
                AssetDatabase.CreateAsset(material, path);
            }

            material.color = color;
            material.SetFloat("_Glossiness", 0.1f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
