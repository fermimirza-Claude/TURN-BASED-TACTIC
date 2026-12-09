using System.IO;
using TurnBasedTactics.CameraSystem;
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
    /// Tahap 4: layer Unit, asset senjata, HP, ProjectilePool, dan FreeAimController.
    ///
    /// - Otomatis: berjalan sekali bila WD_AssaultRifle.asset belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 4 (Free-Aim & Balistik).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage4SceneSetup
    {
        private const string RiflePath = "Assets/_Project/ScriptableObjects/Weapons/WD_AssaultRifle.asset";
        private const string PlayerDefinitionPath = "Assets/_Project/ScriptableObjects/UnitClasses/UD_Assault.asset";
        private const string AutoRunSessionKey = "TBT_Stage4SetupAutoRunChecked";

        private const int GroundLayer = 6;
        private const int ObstacleLayer = 7;
        private const int UnitLayer = 8;

        static Stage4SceneSetup()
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
                File.Exists(RiflePath) || !File.Exists(Stage1SceneSetup.ScenePath))
            {
                return;
            }

            Debug.Log("[Stage4SceneSetup] Menambahkan free-aim & balistik ke Battle_Test...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 4 (Free-Aim & Balistik)")]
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

            Stage1SceneSetup.EnsureLayer(UnitLayer, "Unit");

            // --- Senjata
            WeaponDefinition rifle = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(RiflePath);
            if (rifle == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RiflePath));
                rifle = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(rifle, RiflePath);
            }

            // --- Hubungkan senjata & HP ke definisi unit
            AssignCombatData(Stage2SceneSetup.CreateOrLoadDefinition(PlayerDefinitionPath, "Assault", 4, 3, 5f), rifle, 120);
            AssignCombatData(Stage2SceneSetup.CreateOrLoadDefinition(Stage2SceneSetup.EnemyDefinitionPath, "Crabman", 4, 3, 4f), rifle, 100);
            AssetDatabase.SaveAssets();

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            CameraController cameraController = null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "ProjectilePool" || root.name == "FreeAimController")
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                if (cameraController == null)
                {
                    cameraController = root.GetComponent<CameraController>();
                }

                // Semua unit ke layer Unit supaya bisa dikenai peluru tanpa ikut menghalangi LoS (LoS hanya cek Obstacle).
                foreach (Unit unit in root.GetComponentsInChildren<Unit>(true))
                {
                    unit.gameObject.layer = UnitLayer;
                }
            }

            new GameObject("ProjectilePool").AddComponent<ProjectilePool>();

            FreeAimController aim = new GameObject("FreeAimController").AddComponent<FreeAimController>();
            SerializedObject aimSo = new SerializedObject(aim);
            aimSo.FindProperty("cameraController").objectReferenceValue = cameraController;
            aimSo.FindProperty("projectileMask").intValue = (1 << GroundLayer) | (1 << ObstacleLayer) | (1 << UnitLayer);
            aimSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage4SceneSetup] Selesai. Tekan Play: tap musuh untuk membidik, geser untuk mengarahkan, TEMBAK.");
        }

        private static void AssignCombatData(UnitDefinition definition, WeaponDefinition weapon, int maxHitPoints)
        {
            SerializedObject so = new SerializedObject(definition);
            so.FindProperty("primaryWeapon").objectReferenceValue = weapon;
            so.FindProperty("maxHitPoints").intValue = maxHitPoints;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(definition);
        }
    }
}
