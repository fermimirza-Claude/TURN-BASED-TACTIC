using System.IO;
using TurnBasedTactics.Actions;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 9: item & granat.
    ///   - Asset ID_FragGrenade (GrenadeDefinition) & ID_Medkit (MedkitDefinition).
    ///   - UD_Assault membawa 1 granat + 1 medkit; UD_Crabman membawa 1 granat + 1 medkit.
    ///   - GameObject ItemActionSystem di scene.
    ///   - HUD dibangun ulang (Stage7SceneSetup) dengan tombol item & panel sasaran.
    ///
    /// - Otomatis: berjalan sekali bila file penanda belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 9 (Item & Granat). Aman dijalankan ulang.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage9ItemSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage9_done";
        private const string AutoRunSessionKey = "TBT_Stage9SetupAutoRunChecked";
        private const string ItemFolder = "Assets/_Project/ScriptableObjects/Items";
        private const string GrenadePath = ItemFolder + "/ID_FragGrenade.asset";
        private const string MedkitPath = ItemFolder + "/ID_Medkit.asset";
        private const string PlayerDefinitionPath = "Assets/_Project/ScriptableObjects/UnitClasses/UD_Assault.asset";
        private const int ObstacleLayer = 7;
        private const int UnitLayer = 8;

        static Stage9ItemSetup()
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

            Debug.Log("[Stage9] Menambahkan item & granat...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 9 (Item & Granat)")]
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

            // --- Data item
            GrenadeDefinition grenade = LoadOrCreate<GrenadeDefinition>(GrenadePath);
            SerializedObject g = new SerializedObject(grenade);
            g.FindProperty("displayName").stringValue = "Frag Grenade";
            g.FindProperty("buttonLabel").stringValue = "GRANAT";
            g.FindProperty("actionPointCost").intValue = 2;
            g.FindProperty("maxRangeTiles").floatValue = 6f;
            g.FindProperty("requiresFreeArm").boolValue = true;
            g.FindProperty("damageAtCenter").intValue = 40;
            g.FindProperty("blastRadius").floatValue = 3f;
            g.FindProperty("edgeDamageFraction").floatValue = 0.5f;
            g.FindProperty("limbDamageFraction").floatValue = 0.35f;
            g.FindProperty("coverDamageMultiplier").floatValue = 0.25f;
            g.FindProperty("flightTime").floatValue = 0.8f;
            g.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(grenade);

            MedkitDefinition medkit = LoadOrCreate<MedkitDefinition>(MedkitPath);
            SerializedObject m = new SerializedObject(medkit);
            m.FindProperty("displayName").stringValue = "Medkit";
            m.FindProperty("buttonLabel").stringValue = "MEDKIT";
            m.FindProperty("actionPointCost").intValue = 2;
            m.FindProperty("maxRangeTiles").floatValue = 1f;
            m.FindProperty("requiresFreeArm").boolValue = true;
            m.FindProperty("healAmount").intValue = 40;
            m.FindProperty("limbHealAmount").intValue = 25;
            m.FindProperty("restoresDisabledParts").boolValue = true;
            m.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(medkit);

            UnitDefinition assault = AssetDatabase.LoadAssetAtPath<UnitDefinition>(PlayerDefinitionPath);
            if (assault != null)
            {
                SerializedObject a = new SerializedObject(assault);
                SerializedProperty items = a.FindProperty("startingItems");
                items.arraySize = 2;
                SetLoadout(items.GetArrayElementAtIndex(0), grenade, 1);
                SetLoadout(items.GetArrayElementAtIndex(1), medkit, 1);
                a.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(assault);
            }

            // Crabman membawa 1 granat + 1 medkit (setara pemain): AI melempar bila bisa mengenai 2 pemain sekaligus atau pemain bersembunyi
            // di balik full cover (lihat EnemyAI.TryPickGrenadeTarget). Tanpa item, simulasi pemain menang 90-100% (terlalu mudah).
            UnitDefinition crabman = AssetDatabase.LoadAssetAtPath<UnitDefinition>(Stage2SceneSetup.EnemyDefinitionPath);
            if (crabman != null)
            {
                SerializedObject c = new SerializedObject(crabman);
                SerializedProperty items = c.FindProperty("startingItems");
                items.arraySize = 2;
                SetLoadout(items.GetArrayElementAtIndex(0), grenade, 1);
                SetLoadout(items.GetArrayElementAtIndex(1), medkit, 1);
                c.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(crabman);
            }

            AssetDatabase.SaveAssets();

            // --- Scene: ItemActionSystem
            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            CameraController cameraController = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "ItemActionSystem")
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                if (cameraController == null)
                {
                    cameraController = root.GetComponentInChildren<CameraController>(true);
                }
            }

            ItemActionSystem itemSystem = new GameObject("ItemActionSystem").AddComponent<ItemActionSystem>();
            SerializedObject so = new SerializedObject(itemSystem);
            so.FindProperty("cameraController").objectReferenceValue = cameraController;
            so.FindProperty("obstacleMask").intValue = 1 << ObstacleLayer;
            so.FindProperty("unitTapMask").intValue = 1 << UnitLayer;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // --- HUD dibangun ulang dengan tombol item & panel sasaran.
            Stage7SceneSetup.Build();

            File.WriteAllText(MarkerPath, "Tahap 9 setup selesai.");
            Debug.Log("[Stage9] Selesai. Play: tombol GRANAT/MEDKIT di atas tombol aksi; tap tile untuk preview, tap lagi untuk lempar.");
        }

        private static void SetLoadout(SerializedProperty element, ItemDefinition item, int count)
        {
            element.FindPropertyRelative("item").objectReferenceValue = item;
            element.FindPropertyRelative("count").intValue = count;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
