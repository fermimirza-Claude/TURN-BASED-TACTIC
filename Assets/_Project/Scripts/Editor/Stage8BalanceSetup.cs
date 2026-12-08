using System.IO;
using TurnBasedTactics.AI;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 8: balancing musuh.
    ///
    /// 1. Otomatis (sekali) / menu "Setup Tahap 8 (Simulator Balancing)": membuat asset profil AI dan memasang
    ///    AutoBattleSimulator di scene. Belum mengubah angka game (supaya bisa diukur baseline-nya dulu).
    /// 2. Menu "Terapkan Balancing Tahap 8": mengisi angka balancing ke asset & scene (aman diulang).
    /// 3. Menu "Simulasi Balancing (20 pertempuran)": Play mode otomatis AI-vs-AI, hasil di Console.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage8BalanceSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage8_done";
        private const string AutoRunSessionKey = "TBT_Stage8SetupAutoRunChecked";

        private const string DifficultyFolder = "Assets/_Project/ScriptableObjects/AI";
        private const string EnemyDifficultyPath = DifficultyFolder + "/AID_Normal.asset";
        private const string PlayerSimProfilePath = DifficultyFolder + "/AID_PlayerSim.asset";
        private const string EnemyWeaponPath = "Assets/_Project/ScriptableObjects/Weapons/WD_CrabmanGun.asset";
        private const string SimulatorName = "AutoBattleSimulator";
        private const float CellSize = 2f;

        static Stage8BalanceSetup()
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

            Debug.Log("[Stage8] Memasang simulator balancing di Battle_Test...");
            BuildSimulator();
        }

        // ------------------------------------------------------------------
        // Menu
        // ------------------------------------------------------------------

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 8 (Simulator Balancing)")]
        private static void BuildSimulatorFromMenu()
        {
            BuildSimulator();
        }

        [MenuItem("Tools/Turn Based Tactics/Terapkan Balancing Tahap 8")]
        private static void ApplyBalance()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // --- Profil AI musuh (Normal). Lihat Docs untuk alasan tiap angka.
            AIDifficultyDefinition enemyDifficulty = LoadOrCreate<AIDifficultyDefinition>(EnemyDifficultyPath);
            SetDifficulty(enemyDifficulty, "Normal", spreadMultiplier: 1.5f, aimError: 0.45f, overwatchSpread: 1.75f, focusPenalty: 0.5f);

            // --- Senjata musuh sendiri: lebih lemah & kurang presisi dari Assault Rifle pemain.
            WeaponDefinition crabmanGun = LoadOrCreate<WeaponDefinition>(EnemyWeaponPath);
            SerializedObject weaponSo = new SerializedObject(crabmanGun);
            weaponSo.FindProperty("displayName").stringValue = "Crabman Gun";
            weaponSo.FindProperty("actionPointCost").intValue = 2;
            weaponSo.FindProperty("bulletsPerShot").intValue = 3;
            weaponSo.FindProperty("timeBetweenBullets").floatValue = 0.12f;
            weaponSo.FindProperty("damagePerBullet").intValue = 20;
            weaponSo.FindProperty("spreadAngle").floatValue = 3f;
            weaponSo.FindProperty("projectileSpeed").floatValue = 60f;
            weaponSo.FindProperty("maxRange").floatValue = 50f;
            weaponSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(crabmanGun);

            UnitDefinition crabman = AssetDatabase.LoadAssetAtPath<UnitDefinition>(Stage2SceneSetup.EnemyDefinitionPath);
            if (crabman != null)
            {
                SerializedObject unitSo = new SerializedObject(crabman);
                unitSo.FindProperty("primaryWeapon").objectReferenceValue = crabmanGun;
                unitSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(crabman);
            }

            AssetDatabase.SaveAssets();

            // --- Scene: pasang profil ke AI & Overwatch, pindahkan pemain ke posisi awal ber-cover.
            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (EnemyAI ai in root.GetComponentsInChildren<EnemyAI>(true))
                {
                    SetReference(ai, "difficulty", enemyDifficulty);
                }

                foreach (OverwatchSystem overwatch in root.GetComponentsInChildren<OverwatchSystem>(true))
                {
                    SetReference(overwatch, "enemyDifficulty", enemyDifficulty);
                }

                foreach (Unit unit in root.GetComponentsInChildren<Unit>(true))
                {
                    // Assault_A di belakang Half Cover (1,3); Assault_B di belakang Obstacle (3,3).
                    if (unit.name == "Assault_A") MoveToTile(unit, 1, 2);
                    else if (unit.name == "Assault_B") MoveToTile(unit, 3, 2);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Stage8] Balancing diterapkan: Crabman Gun 3x20 (spread 3°), AI spread x1.5 + aim error 0.45 m, " +
                      "Overwatch musuh x1.75, fokus tembak -50%, pemain mulai di belakang cover (1,2) & (3,2).");
        }

        [MenuItem("Tools/Turn Based Tactics/Simulasi Balancing (20 pertempuran)")]
        private static void RunSimulation()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[Stage8] Keluar dari Play mode dulu.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            EditorPrefs.SetInt(AutoBattleSimulator.RequestKey, 20);
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------
        // Simulator
        // ------------------------------------------------------------------

        private static void BuildSimulator()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // Profil "pemain" untuk simulasi: akurasi pemain manusia yang membidik tengah badan dengan jari
            // (spread senjata asli, sedikit aim error), dan memfokuskan tembakan seperti pemain sungguhan.
            AIDifficultyDefinition playerProfile = LoadOrCreate<AIDifficultyDefinition>(PlayerSimProfilePath);
            SetDifficulty(playerProfile, "Pemain (Simulasi)", spreadMultiplier: 1f, aimError: 0.2f, overwatchSpread: 1f, focusPenalty: 0f);
            LoadOrCreate<AIDifficultyDefinition>(EnemyDifficultyPath); // dibuat sekarang, diisi saat "Terapkan Balancing"
            AssetDatabase.SaveAssets();

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            EnemyAI template = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == SimulatorName)
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                if (template == null)
                {
                    template = root.GetComponentInChildren<EnemyAI>(true);
                }
            }

            AutoBattleSimulator simulator = new GameObject(SimulatorName).AddComponent<AutoBattleSimulator>();
            SerializedObject so = new SerializedObject(simulator);
            so.FindProperty("enemyAITemplate").objectReferenceValue = template;
            so.FindProperty("playerProfile").objectReferenceValue = playerProfile;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, "Tahap 8 simulator terpasang.");
            Debug.Log("[Stage8] Simulator terpasang. Tools > Turn Based Tactics > Simulasi Balancing (20 pertempuran).");
        }

        // ------------------------------------------------------------------
        // Helper
        // ------------------------------------------------------------------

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

        private static void SetDifficulty(AIDifficultyDefinition asset, string name, float spreadMultiplier, float aimError,
            float overwatchSpread, float focusPenalty)
        {
            SerializedObject so = new SerializedObject(asset);
            so.FindProperty("displayName").stringValue = name;
            so.FindProperty("aimSpreadMultiplier").floatValue = spreadMultiplier;
            so.FindProperty("aimErrorRadius").floatValue = aimError;
            so.FindProperty("overwatchSpreadMultiplier").floatValue = overwatchSpread;
            so.FindProperty("focusFirePenalty").floatValue = focusPenalty;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void SetReference(Object target, string property, Object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(property);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void MoveToTile(Unit unit, int x, int z)
        {
            Vector3 position = unit.transform.position;
            unit.transform.position = new Vector3(x * CellSize, position.y, z * CellSize);
        }
    }
}
