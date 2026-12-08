using System.IO;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.Strategy;
using UnityEditor;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 12: 5 mutasi alien (MU_*) + daftarnya di StrategyCatalog. Menu "Uji Evolusi Alien" memvalidasi
    /// pemilihan mutasi terhadap 5 gaya bermain sintetis (hasil ke Console & Logs/EvolutionTest.txt).
    /// - Otomatis sekali (penanda .stage12_done).  - Manual: Tools > Turn Based Tactics > Setup Tahap 12 (Evolusi Alien).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage12EvolutionSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage12_done";
        private const string AutoRunSessionKey = "TBT_Stage12SetupAutoRunChecked";
        private const string Folder = "Assets/_Project/ScriptableObjects/Strategy/Mutations";
        private const string CatalogPath = "Assets/_Project/ScriptableObjects/Strategy/StrategyCatalog.asset";
        private const string AcidPath = "Assets/_Project/ScriptableObjects/StatusEffects/SE_Acid.asset";

        static Stage12EvolutionSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) && File.Exists(CatalogPath))
                {
                    Build();
                    RunEvolutionTest();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 12 (Evolusi Alien)")]
        private static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/ScriptableObjects/Strategy", "Mutations");
            }

            StatusEffectDefinition acid = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(AcidPath);
            MutationPassive[] mutations =
            {
                Mutation("MU_HeadCarapace", "Karapas Kepala", "Kepala alien dilapisi karapas: +12 armor kepala.", new Color(0.55f, 0.85f, 1f),
                    PlayerTactic.Headshot, p =>
                    {
                        p.FindProperty("armoredPart").enumValueIndex = (int)BodyPartType.Head;
                        p.FindProperty("partArmorBonus").intValue = 12;
                        p.FindProperty("markerPart").enumValueIndex = (int)BodyPartType.Head;
                        p.FindProperty("markerOffset").vector3Value = new Vector3(0f, 0.95f, 0f);
                        p.FindProperty("markerScale").vector3Value = new Vector3(0.6f, 0.22f, 0.6f);
                    }),
                Mutation("MU_AcidSpitter", "Kelenjar Asam", "Tembakan alien lebih akurat (spread x0.8) dan 50% memberi Asam.", new Color(0.55f, 1f, 0.15f),
                    PlayerTactic.LongRange, p =>
                    {
                        p.FindProperty("spreadMultiplier").floatValue = 0.8f;
                        p.FindProperty("onHitStatus").objectReferenceValue = acid;
                        p.FindProperty("onHitChance").floatValue = 0.5f;
                        p.FindProperty("markerPart").enumValueIndex = (int)BodyPartType.RightArm;
                        p.FindProperty("markerOffset").vector3Value = new Vector3(0f, 0.15f, 0.25f);
                        p.FindProperty("markerScale").vector3Value = new Vector3(0.3f, 0.3f, 0.3f);
                    }),
                Mutation("MU_LeapLegs", "Kaki Lompat", "Biaya gerak alien x0.65 (jangkauan jauh lebih luas).", new Color(1f, 0.6f, 0.2f),
                    PlayerTactic.ShortRange, p =>
                    {
                        p.FindProperty("moveCostMultiplier").floatValue = 0.65f;
                        p.FindProperty("markerPart").enumValueIndex = (int)BodyPartType.Legs;
                        p.FindProperty("markerOffset").vector3Value = new Vector3(0f, -0.75f, -0.2f);
                        p.FindProperty("markerScale").vector3Value = new Vector3(0.7f, 0.25f, 0.35f);
                    }),
                Mutation("MU_BlastPlating", "Pelat Anti-Ledakan", "Damage ledakan ke alien x0.5, +3 armor semua bagian.", new Color(0.6f, 0.6f, 0.65f),
                    PlayerTactic.Explosive, p =>
                    {
                        p.FindProperty("resistedTypes").intValue = (int)DamageTypes.ToMask(DamageType.Explosive);
                        p.FindProperty("resistedMultiplier").floatValue = 0.5f;
                        p.FindProperty("allArmorBonus").intValue = 3;
                        p.FindProperty("markerPart").enumValueIndex = (int)BodyPartType.Torso;
                        p.FindProperty("markerOffset").vector3Value = new Vector3(0f, 0.25f, 0.25f);
                        p.FindProperty("markerScale").vector3Value = new Vector3(0.7f, 0.5f, 0.15f);
                    }),
                Mutation("MU_FireGland", "Kelenjar Tahan Api", "Damage api & terbakar ke alien x0.3.", new Color(1f, 0.25f, 0.1f),
                    PlayerTactic.Fire, p =>
                    {
                        p.FindProperty("resistedTypes").intValue = (int)DamageTypes.ToMask(DamageType.Fire);
                        p.FindProperty("resistedMultiplier").floatValue = 0.3f;
                        p.FindProperty("markerPart").enumValueIndex = (int)BodyPartType.Torso;
                        p.FindProperty("markerOffset").vector3Value = new Vector3(0f, 0.5f, -0.25f);
                        p.FindProperty("markerScale").vector3Value = new Vector3(0.35f, 0.35f, 0.35f);
                    })
            };

            StrategyCatalog catalog = AssetDatabase.LoadAssetAtPath<StrategyCatalog>(CatalogPath);
            catalog.mutations = mutations;
            EditorUtility.SetDirty(catalog);

            // Kurva kesulitan kampanye (hasil play-test Tahap 12): serangan Haven lebih jarang, kelas musuh tambahan
            // tiap 3 level evolusi (mutasi yang jadi sumber utama ancaman), maksimal 6 musuh.
            GeoscapeConfig config = AssetDatabase.LoadAssetAtPath<GeoscapeConfig>("Assets/_Project/ScriptableObjects/Strategy/GeoscapeConfig.asset");
            if (config != null)
            {
                config.attackChancePerHourInMist = 0.012f;
                config.evolutionPerExtraClass = 3;
                config.maxEnemies = 6;
                EditorUtility.SetDirty(config);
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 12 setup selesai.");
            Debug.Log($"[Stage12] Selesai: {mutations.Length} mutasi alien di StrategyCatalog.");
        }

        /// <summary>
        /// Validasi: untuk tiap gaya bermain sintetis (3 misi berturut), mutasi pertama yang dipilih harus
        /// melawan taktik dominan gaya itu.
        /// </summary>
        [MenuItem("Tools/Turn Based Tactics/Uji Evolusi Alien")]
        private static void RunEvolutionTest()
        {
            StrategyCatalog catalog = AssetDatabase.LoadAssetAtPath<StrategyCatalog>(CatalogPath);
            (string name, PlayerTactic expected, TacticStats stats)[] styles =
            {
                ("Sniper headshot", PlayerTactic.Headshot, new TacticStats { headHits = 9, partHits = 18, longRangeHits = 12, shortRangeHits = 6, totalDamage = 400 }),
                ("Jarak jauh body", PlayerTactic.LongRange, new TacticStats { headHits = 2, partHits = 20, longRangeHits = 18, shortRangeHits = 2, totalDamage = 420 }),
                ("Shotgun rusher", PlayerTactic.ShortRange, new TacticStats { headHits = 2, partHits = 20, longRangeHits = 2, shortRangeHits = 18, totalDamage = 450 }),
                ("Granat spam", PlayerTactic.Explosive, new TacticStats { headHits = 2, partHits = 12, longRangeHits = 6, shortRangeHits = 6, explosiveDamage = 260, totalDamage = 420 }),
                ("Pembakar", PlayerTactic.Fire, new TacticStats { headHits = 2, partHits = 12, longRangeHits = 6, shortRangeHits = 6, fireDamage = 150, totalDamage = 400 })
            };

            StringBuilder report = new StringBuilder(512);
            int passed = 0;
            foreach ((string name, PlayerTactic expected, TacticStats stats) in styles)
            {
                GameSessionData data = new GameSessionData();
                AlienEvolutionManager manager = new AlienEvolutionManager(data, catalog);
                for (int mission = 0; mission < 3; mission++)
                {
                    manager.RecordMission(stats);
                }

                MutationPassive chosen = manager.ChooseMutation();
                bool ok = chosen != null && chosen.Counters == expected;
                passed += ok ? 1 : 0;
                report.Append(ok ? "OK   " : "GAGAL ").Append(name).Append(" → ").Append(chosen != null ? chosen.DisplayName : "-")
                    .Append("  [").Append(AlienEvolutionManager.Describe(data.tacticProfile)).Append("]\n");
            }

            report.Insert(0, $"[Stage12] Uji evolusi alien: {passed}/{styles.Length} lulus\n");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/EvolutionTest.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        private static MutationPassive Mutation(string file, string name, string description, Color color, PlayerTactic counters, System.Action<SerializedObject> configure)
        {
            string path = $"{Folder}/{file}.asset";
            MutationPassive asset = AssetDatabase.LoadAssetAtPath<MutationPassive>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<MutationPassive>();
                AssetDatabase.CreateAsset(asset, path);
            }

            SerializedObject so = new SerializedObject(asset);
            so.FindProperty("displayName").stringValue = name;
            so.FindProperty("buttonLabel").stringValue = name;
            so.FindProperty("description").stringValue = description;
            so.FindProperty("color").colorValue = color;
            so.FindProperty("counters").enumValueIndex = (int)counters;
            configure(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }
    }
}
