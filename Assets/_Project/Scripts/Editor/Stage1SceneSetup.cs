using TurnBasedTactics.Visuals;
using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.Grid;
using TurnBasedTactics.InputHandling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Membangun Scene tes Tahap 1 secara otomatis (layer, material, lantai, grid, kamera, obstacle, unit dummy).
    ///
    /// - Otomatis: saat Unity selesai mengompilasi dan Scene 'Battle_Test' belum ada, setup langsung berjalan sekali.
    /// - Manual  : menu  Tools > Turn Based Tactics > Setup Tahap 1 Scene  (membangun ulang Scene dari nol).
    ///
    /// Berada di folder 'Editor', jadi tidak ikut masuk build Android.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage1SceneSetup
    {
        internal const string ScenePath = "Assets/_Project/Scenes/Battle_Test.unity";
        private const string MaterialFolder = "Assets/_Project/Art/Materials";
        private const string GridMaterialPath = MaterialFolder + "/M_GridTile.mat";
        private const string GroundMaterialPath = MaterialFolder + "/M_Ground.mat";
        private const string ObstacleMaterialPath = MaterialFolder + "/M_Obstacle.mat";
        private const string UnitMaterialPath = MaterialFolder + "/M_TestUnit.mat";

        private const int GroundLayer = 6;
        private const int ObstacleLayer = 7;
        private const string GroundLayerName = "Ground";
        private const string ObstacleLayerName = "Obstacle";

        private const int GridWidth = 10;
        private const int GridHeight = 10;
        private const float CellSize = 2f;

        private const string AutoRunSessionKey = "TBT_Stage1SetupAutoRunChecked";

        static Stage1SceneSetup()
        {
            // SessionState: cek otomatis hanya sekali per sesi Editor.
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += TryAutoRun;
        }

        private static void TryAutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || File.Exists(ScenePath))
            {
                return;
            }

            Debug.Log("[Stage1SceneSetup] Scene Battle_Test belum ada, membuat otomatis...");
            BuildScene();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 1 Scene")]
        private static void BuildSceneFromMenu()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Setup Tahap 1",
                    "Scene Battle_Test sudah ada. Bangun ulang dari nol? (perubahan manual di Scene itu akan hilang)",
                    "Bangun ulang", "Batal"))
            {
                return;
            }

            BuildScene();
        }

        internal static void BuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EnsureLayer(GroundLayer, GroundLayerName);
            EnsureLayer(ObstacleLayer, ObstacleLayerName);

            Material gridMaterial = CreateOrLoadMaterial(GridMaterialPath, "Sprites/Default", Color.white);
            Material groundMaterial = CreateOrLoadMaterial(GroundMaterialPath, "Standard", new Color(0.32f, 0.36f, 0.3f));
            Material obstacleMaterial = CreateOrLoadMaterial(ObstacleMaterialPath, "Standard", new Color(0.55f, 0.42f, 0.3f));
            Material unitMaterial = CreateOrLoadMaterial(UnitMaterialPath, "Standard", new Color(0.2f, 0.45f, 0.9f));

            // Scene baru dengan Main Camera + Directional Light bawaan.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Camera mainCamera = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (mainCamera == null)
                {
                    mainCamera = root.GetComponent<Camera>();
                }
            }

            // Tengah grid di dunia: tile 0 di X=0, tile terakhir di X=(width-1)*cell.
            Vector3 gridCenter = new Vector3((GridWidth - 1) * CellSize * 0.5f, 0f, (GridHeight - 1) * CellSize * 0.5f);

            // --- Lantai: Plane bawaan berukuran 10x10 unit pada scale 1.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.layer = GroundLayer;
            ground.transform.position = gridCenter;
            ground.transform.localScale = new Vector3(GridWidth * CellSize / 10f, 1f, GridHeight * CellSize / 10f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;

            // --- Obstacle (harus ada sebelum LevelGrid.Awake memindai saat Play).
            GameObject obstacleRoot = new GameObject("Obstacles");
            Vector2Int[] obstacleTiles =
            {
                new Vector2Int(3, 3), new Vector2Int(3, 4), new Vector2Int(6, 7),
                new Vector2Int(7, 2), new Vector2Int(1, 8)
            };
            foreach (Vector2Int tile in obstacleTiles)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"Obstacle_{tile.x}_{tile.y}";
                cube.layer = ObstacleLayer;
                cube.transform.SetParent(obstacleRoot.transform, false);
                cube.transform.position = new Vector3(tile.x * CellSize, CellSize * 0.5f, tile.y * CellSize);
                cube.transform.localScale = new Vector3(CellSize * 0.9f, CellSize, CellSize * 0.9f);
                cube.GetComponent<MeshRenderer>().sharedMaterial = obstacleMaterial;
            }

            // --- LevelGrid
            GameObject levelGridObject = new GameObject("LevelGrid");
            levelGridObject.transform.position = Vector3.zero;
            LevelGrid levelGrid = levelGridObject.AddComponent<LevelGrid>();
            SerializedObject levelGridSo = new SerializedObject(levelGrid);
            levelGridSo.FindProperty("width").intValue = GridWidth;
            levelGridSo.FindProperty("height").intValue = GridHeight;
            levelGridSo.FindProperty("cellSize").floatValue = CellSize;
            levelGridSo.FindProperty("obstacleLayerMask").intValue = 1 << ObstacleLayer;
            levelGridSo.FindProperty("showDebugLabels").boolValue = true;
            levelGridSo.ApplyModifiedPropertiesWithoutUndo();

            // --- GridSystemVisual
            GameObject visualObject = new GameObject("GridSystemVisual");
            GridSystemVisual gridVisual = visualObject.AddComponent<GridSystemVisual>();
            SerializedObject visualSo = new SerializedObject(gridVisual);
            visualSo.FindProperty("levelGrid").objectReferenceValue = levelGrid;
            visualSo.FindProperty("tileMaterial").objectReferenceValue = gridMaterial;
            visualSo.ApplyModifiedPropertiesWithoutUndo();

            // --- Input
            GameObject inputObject = new GameObject("InputReader");
            TacticalInputReader inputReader = inputObject.AddComponent<TacticalInputReader>();

            // --- Camera rig
            GameObject rigObject = new GameObject("CameraRig");
            rigObject.transform.position = gridCenter;
            if (mainCamera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                mainCamera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }

            mainCamera.transform.SetParent(rigObject.transform, false);
            mainCamera.farClipPlane = 200f;
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = new Color(0.12f, 0.14f, 0.17f);

            CameraController cameraController = rigObject.AddComponent<CameraController>();
            SerializedObject cameraSo = new SerializedObject(cameraController);
            cameraSo.FindProperty("cameraTransform").objectReferenceValue = mainCamera.transform;
            cameraSo.FindProperty("input").objectReferenceValue = inputReader;
            cameraSo.FindProperty("levelGrid").objectReferenceValue = levelGrid;
            cameraSo.ApplyModifiedPropertiesWithoutUndo();

            // Posisikan kamera sesuai jarak awal supaya Scene/Game view langsung benar sebelum Play.
            mainCamera.transform.localRotation = Quaternion.Euler(52f, 0f, 0f);
            mainCamera.transform.localPosition = Quaternion.Euler(52f, 0f, 0f) * new Vector3(0f, 0f, -16f);

            // --- Unit dummy
            GameObject unit = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            unit.name = "TestUnit";
            unit.transform.position = new Vector3(1 * CellSize, 1f, 2 * CellSize);
            unit.GetComponent<MeshRenderer>().sharedMaterial = unitMaterial;
            unit.AddComponent<DebugGridOccupant>();

            // --- Tester
            GameObject testerObject = new GameObject("GridTester");
            GridTester tester = testerObject.AddComponent<GridTester>();
            SerializedObject testerSo = new SerializedObject(tester);
            testerSo.FindProperty("cameraController").objectReferenceValue = cameraController;
            testerSo.ApplyModifiedPropertiesWithoutUndo();

            // --- Simpan & daftarkan ke Build Profiles / Build Settings
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);

            Selection.activeGameObject = levelGridObject;
            Debug.Log("[Stage1SceneSetup] Selesai. Scene tersimpan di " + ScenePath + ". Tekan Play untuk mengetes.");
        }

        // ------------------------------------------------------------------
        // Helper
        // ------------------------------------------------------------------

        /// <summary>Isi slot layer di ProjectSettings/TagManager.asset bila masih kosong.</summary>
        internal static void EnsureLayer(int index, string layerName)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogError("[Stage1SceneSetup] TagManager.asset tidak ditemukan.");
                return;
            }

            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            SerializedProperty slot = layers.GetArrayElementAtIndex(index);

            if (slot.stringValue == layerName)
            {
                return;
            }

            if (!string.IsNullOrEmpty(slot.stringValue))
            {
                Debug.LogWarning($"[Stage1SceneSetup] Layer {index} sudah dipakai '{slot.stringValue}'. Diganti menjadi '{layerName}'.");
            }

            slot.stringValue = layerName;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static Material CreateOrLoadMaterial(string path, string shaderName, Color color)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                return material;
            }

            // "Standard" dipetakan ke RenderShaders.Lit supaya setup lama tetap benar setelah migrasi URP.
            Shader shader = shaderName == "Standard" ? RenderShaders.Lit : Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning($"[Stage1SceneSetup] Shader '{shaderName}' tidak ditemukan, memakai Sprites/Default.");
                shader = Shader.Find("Sprites/Default");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static void AddSceneToBuild(string path)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene existing in scenes)
            {
                if (existing.path == path)
                {
                    return;
                }
            }

            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
