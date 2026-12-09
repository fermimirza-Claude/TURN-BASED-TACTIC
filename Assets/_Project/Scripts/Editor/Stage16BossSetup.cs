using System.IO;
using TurnBasedTactics.Boss;
using TurnBasedTactics.Data;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.Tutorial;
using TurnBasedTactics.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 16: boss 2x2 "Ratu Induk" (7 organ, 2 Kantung Telur), tutorial prolog 3 langkah, tooltip tekan-lama.
    ///  - Asset: ScriptableObjects/Boss/{WD_BossAcidCannon, UD_BossBroodQueen, BOSS_BroodQueen}; UnitRegistry.boss diisi.
    ///  - Battle_Test: objek "BossEncounter" (uji boss) + "Tutorial" (TutorialDirector); BattleHUD + BossHudView,
    ///    TooltipView, HudTooltips.
    ///  - Geoscape: TutorialLauncher (tombol TUTORIAL) di canvas GeoscapeHUD.
    /// Otomatis sekali (penanda .stage16_done); manual lewat menu. Menu uji: "Uji Boss 2x2", "Mainkan Tutorial".
    /// </summary>
    [InitializeOnLoad]
    public static class Stage16BossSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage16_done";
        private const string AutoRunSessionKey = "TBT_Stage16SetupAutoRunChecked";
        private const string BossFolder = "Assets/_Project/ScriptableObjects/Boss";
        private const string RegistryPath = "Assets/_Project/ScriptableObjects/Strategy/UnitRegistry.asset";
        private const string UnitFolder = "Assets/_Project/ScriptableObjects/UnitClasses";

        static Stage16BossSetup()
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

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 16 (Boss & Tutorial)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            UnitRegistry registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(RegistryPath);
            if (registry == null || registry.AlienBaseUnit == null)
            {
                Debug.LogError("[Stage16] UnitRegistry / unit alien dasar tidak ditemukan. Jalankan Setup Tahap 11 dulu.");
                return;
            }

            BossDefinition boss = CreateBossAssets(registry.AlienBaseUnit);
            SerializedObject registrySo = new SerializedObject(registry);
            registrySo.FindProperty("boss").objectReferenceValue = boss;
            registrySo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();

            UnitDefinition bastion = AssetDatabase.LoadAssetAtPath<UnitDefinition>($"{UnitFolder}/UD_Bastion.asset");
            UnitDefinition[] bossSquad =
            {
                AssetDatabase.LoadAssetAtPath<UnitDefinition>($"{UnitFolder}/UD_Marksman.asset"),
                AssetDatabase.LoadAssetAtPath<UnitDefinition>($"{UnitFolder}/UD_Juggernaut.asset"),
                AssetDatabase.LoadAssetAtPath<UnitDefinition>($"{UnitFolder}/UD_Ordnance.asset"),
                bastion
            };

            // --- Battle_Test
            Scene battle = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            // OpenScene(Single) membuang referensi SO di memori → muat ulang dari path.
            boss = AssetDatabase.LoadAssetAtPath<BossDefinition>($"{BossFolder}/BOSS_BroodQueen.asset");
            registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(RegistryPath);
            bastion = AssetDatabase.LoadAssetAtPath<UnitDefinition>($"{UnitFolder}/UD_Bastion.asset");
            for (int i = 0; i < bossSquad.Length; i++)
            {
                bossSquad[i] = AssetDatabase.LoadAssetAtPath<UnitDefinition>(AssetDatabase.GetAssetPath(bossSquad[i]));
            }

            BattleHud hud = null;
            BossEncounter encounter = null;
            TutorialDirector tutorial = null;
            foreach (GameObject root in battle.GetRootGameObjects())
            {
                hud = hud != null ? hud : root.GetComponentInChildren<BattleHud>(true);
                encounter = encounter != null ? encounter : root.GetComponentInChildren<BossEncounter>(true);
                tutorial = tutorial != null ? tutorial : root.GetComponentInChildren<TutorialDirector>(true);
            }

            if (hud == null)
            {
                Debug.LogError("[Stage16] BattleHud tidak ditemukan. Jalankan Setup Tahap 7 dulu.");
                return;
            }

            AddIfMissing<BossHudView>(hud.gameObject);
            AddIfMissing<TooltipView>(hud.gameObject);
            AddIfMissing<HudTooltips>(hud.gameObject);

            if (encounter == null)
            {
                encounter = new GameObject("BossEncounter").AddComponent<BossEncounter>();
            }

            encounter.Configure(boss, bossSquad, registry.AlienBaseUnit);
            EditorUtility.SetDirty(encounter);

            if (tutorial == null)
            {
                tutorial = new GameObject("Tutorial").AddComponent<TutorialDirector>();
            }

            tutorial.Configure(bastion, registry.AlienBaseUnit);
            EditorUtility.SetDirty(tutorial);

            EditorSceneManager.MarkSceneDirty(battle);
            EditorSceneManager.SaveScene(battle);

            // --- Geoscape: tombol TUTORIAL
            if (File.Exists(Stage11GeoscapeSetup.GeoscapeScenePath))
            {
                Scene geo = EditorSceneManager.OpenScene(Stage11GeoscapeSetup.GeoscapeScenePath, OpenSceneMode.Single);
                GeoscapeHud geoHud = null;
                foreach (GameObject root in geo.GetRootGameObjects())
                {
                    geoHud = geoHud != null ? geoHud : root.GetComponentInChildren<GeoscapeHud>(true);
                }

                if (geoHud != null)
                {
                    AddIfMissing<TutorialLauncher>(geoHud.gameObject);
                    EditorSceneManager.MarkSceneDirty(geo);
                    EditorSceneManager.SaveScene(geo);
                }

                EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            }

            File.WriteAllText(MarkerPath, "Tahap 16 setup selesai.");
            Debug.Log($"[Stage16] Selesai: boss '{boss.BossTitle}' ({boss.Limbs.Length} organ, HP {boss.Unit.MaxHitPoints}), " +
                      "BossEncounter + Tutorial di Battle_Test, BossHudView/TooltipView/HudTooltips di HUD, tombol TUTORIAL di Geoscape.");
        }

        [MenuItem("Tools/Turn Based Tactics/Uji Boss 2x2")]
        private static void PlayBossTest()
        {
            PlayBattleWith(BossEncounter.SessionKey);
        }

        [MenuItem("Tools/Turn Based Tactics/Mainkan Tutorial")]
        private static void PlayTutorial()
        {
            PlayBattleWith(TutorialDirector.SessionKey);
        }

        private static void PlayBattleWith(string sessionKey)
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            SessionState.SetBool(sessionKey, true);
            EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------
        // Asset boss
        // ------------------------------------------------------------------

        private static BossDefinition CreateBossAssets(UnitDefinition minion)
        {
            if (!AssetDatabase.IsValidFolder(BossFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/ScriptableObjects", "Boss");
            }

            WeaponDefinition cannon = LoadOrCreate<WeaponDefinition>($"{BossFolder}/WD_BossAcidCannon.asset");
            SerializedObject w = new SerializedObject(cannon);
            w.FindProperty("displayName").stringValue = "Meriam Asam";
            w.FindProperty("actionPointCost").intValue = 3; // 1 tembakan per giliran (AP 4): uji autopilot kalah di giliran 4 dengan biaya 2
            w.FindProperty("requiresBothArms").boolValue = false;
            w.FindProperty("bulletsPerShot").intValue = 4;
            w.FindProperty("timeBetweenBullets").floatValue = 0.12f;
            w.FindProperty("damagePerBullet").intValue = 14;
            w.FindProperty("damageType").enumValueIndex = (int)DamageType.Acid;
            w.FindProperty("spreadAngle").floatValue = 4f;
            w.FindProperty("projectileSpeed").floatValue = 40f;
            w.FindProperty("maxRange").floatValue = 40f;
            w.ApplyModifiedPropertiesWithoutUndo();

            UnitDefinition queen = LoadOrCreate<UnitDefinition>($"{BossFolder}/UD_BossBroodQueen.asset");
            SerializedObject u = new SerializedObject(queen);
            u.FindProperty("displayName").stringValue = "Ratu Induk";
            u.FindProperty("maxActionPoints").intValue = 4;
            u.FindProperty("tilesPerActionPoint").intValue = 1;
            u.FindProperty("maxHitPoints").intValue = 450;
            u.FindProperty("bodyPlan").objectReferenceValue = null;
            u.FindProperty("primaryWeapon").objectReferenceValue = cannon;
            u.FindProperty("startingItems").arraySize = 0;
            u.FindProperty("unitClass").objectReferenceValue = null;
            u.FindProperty("level").intValue = 1;
            u.FindProperty("isDeployable").boolValue = false;
            u.FindProperty("targetPriority").floatValue = 1f;
            u.FindProperty("footprintSize").intValue = 2;
            u.FindProperty("immobile").boolValue = true;
            u.ApplyModifiedPropertiesWithoutUndo();

            Color shell = new Color(0.35f, 0.18f, 0.42f);
            Color crown = new Color(0.95f, 0.35f, 0.85f);
            Color acid = new Color(0.55f, 0.95f, 0.2f);
            Color bone = new Color(0.85f, 0.8f, 0.65f);
            Color sac = new Color(1f, 0.55f, 0.2f);
            // Pusat boss = tengah kotak 2x2 (4 x 4 m, cell 2 m), pivot 1 m di atas tanah → y -1 = tanah. +z = depan (ke pemain).
            BossLimbStats[] organs =
            {
                Organ("core", "Karapas Inti", BossLimbRole.Core, 180, 6, 1f, new Vector3(0f, -0.1f, 0f), new Vector3(3.0f, 1.8f, 3.0f), BossLimbShape.Cube, shell),
                Organ("crown", "Mahkota Psionik", BossLimbRole.Crown, 60, 0, 1.5f, new Vector3(0f, 1.15f, 0.5f), new Vector3(1.1f, 0.7f, 1.1f), BossLimbShape.Sphere, crown),
                Organ("cannon", "Meriam Asam", BossLimbRole.AcidCannon, 90, 4, 0.6f, new Vector3(0f, 0.45f, 1.9f), new Vector3(0.55f, 0.55f, 1.4f), BossLimbShape.Cube, acid),
                Organ("claw_l", "Cakar Kiri", BossLimbRole.Claw, 70, 3, 0.6f, new Vector3(-1.85f, -0.35f, 1.1f), new Vector3(0.5f, 0.65f, 0.5f), BossLimbShape.Capsule, bone),
                Organ("claw_r", "Cakar Kanan", BossLimbRole.Claw, 70, 3, 0.6f, new Vector3(1.85f, -0.35f, 1.1f), new Vector3(0.5f, 0.65f, 0.5f), BossLimbShape.Capsule, bone),
                Organ("sac_l", "Kantung Telur Kiri", BossLimbRole.SpawnSac, 50, 0, 0.8f, new Vector3(-1.2f, -0.35f, -1.55f), new Vector3(1.1f, 1.1f, 1.1f), BossLimbShape.Sphere, sac),
                Organ("sac_r", "Kantung Telur Kanan", BossLimbRole.SpawnSac, 50, 0, 0.8f, new Vector3(1.2f, -0.35f, -1.55f), new Vector3(1.1f, 1.1f, 1.1f), BossLimbShape.Sphere, sac)
            };

            BossDefinition boss = LoadOrCreate<BossDefinition>($"{BossFolder}/BOSS_BroodQueen.asset");
            boss.Configure("Ratu Induk", queen, organs, minion, 2, 4, 25, 1.8f, 1.5f);
            EditorUtility.SetDirty(cannon);
            EditorUtility.SetDirty(queen);
            EditorUtility.SetDirty(boss);
            AssetDatabase.SaveAssets();
            return boss;
        }

        private static BossLimbStats Organ(string id, string displayName, BossLimbRole role, int hp, int armor, float coreMultiplier,
            Vector3 position, Vector3 scale, BossLimbShape shape, Color color)
        {
            return new BossLimbStats
            {
                id = id,
                displayName = displayName,
                role = role,
                maxHitPoints = hp,
                armor = armor,
                coreDamageMultiplier = coreMultiplier,
                localPosition = position,
                localScale = scale,
                shape = shape,
                color = color
            };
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

        private static void AddIfMissing<T>(GameObject target) where T : Component
        {
            if (target.GetComponent<T>() == null)
            {
                target.AddComponent<T>();
            }
        }
    }
}
