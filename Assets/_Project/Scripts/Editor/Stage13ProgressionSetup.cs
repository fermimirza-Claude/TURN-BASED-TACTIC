using System.Collections.Generic;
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
    /// Tahap 13: 8 perk personal (PK_*) + daftarnya di StrategyCatalog, dan nilai dual-class di GeoscapeConfig.
    /// Menu "Uji Perk & Dual-Class" memvalidasi pengacakan perk (500 rekrut) dan aturan dual-class
    /// (hasil ke Console & Logs/ProgressionTest.txt).
    /// - Otomatis sekali (penanda .stage13_done).  - Manual: Tools > Turn Based Tactics > Setup Tahap 13 (Dual-Class Perk).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage13ProgressionSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage13_done";
        private const string AutoRunSessionKey = "TBT_Stage13SetupAutoRunChecked";
        private const string Folder = "Assets/_Project/ScriptableObjects/Strategy/Perks";
        private const string CatalogPath = "Assets/_Project/ScriptableObjects/Strategy/StrategyCatalog.asset";
        private const string ConfigPath = "Assets/_Project/ScriptableObjects/Strategy/GeoscapeConfig.asset";
        private const string GrenadePath = "Assets/_Project/ScriptableObjects/Items/ID_FragGrenade.asset";
        private const string MedkitPath = "Assets/_Project/ScriptableObjects/Items/ID_Medkit.asset";

        static Stage13ProgressionSetup()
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
                    RunProgressionTest();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 13 (Dual-Class Perk)")]
        private static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/ScriptableObjects/Strategy", "Perks");
            }

            ItemDefinition grenade = AssetDatabase.LoadAssetAtPath<ItemDefinition>(GrenadePath);
            ItemDefinition medkit = AssetDatabase.LoadAssetAtPath<ItemDefinition>(MedkitPath);

            // Grup eksklusif: 1 = sikap tempur (Hati-hati vs Nekat), 2 = gaya bidik (Mata Elang vs Tenang).
            PerkPassive[] perks =
            {
                Perk("PK_Quarterback", "Quarterback", "Pelempar andal: +1 granat di awal misi.", new Color(1f, 0.75f, 0.3f), 0, 1f,
                    p =>
                    {
                        p.FindProperty("bonusItem").objectReferenceValue = grenade;
                        p.FindProperty("bonusItemCount").intValue = 1;
                    }),
                Perk("PK_Cautious", "Hati-hati", "Damage diterima x0.85, damage diberikan x0.9.", new Color(0.5f, 0.8f, 1f), 1, 1f,
                    p =>
                    {
                        p.FindProperty("incomingDamageMultiplier").floatValue = 0.85f;
                        p.FindProperty("outgoingDamageMultiplier").floatValue = 0.9f;
                    }),
                Perk("PK_Reckless", "Nekat", "Damage diberikan x1.2, damage diterima x1.15.", new Color(1f, 0.35f, 0.3f), 1, 1f,
                    p =>
                    {
                        p.FindProperty("outgoingDamageMultiplier").floatValue = 1.2f;
                        p.FindProperty("incomingDamageMultiplier").floatValue = 1.15f;
                    }),
                Perk("PK_EagleEye", "Mata Elang", "Sebaran peluru x0.85.", new Color(0.9f, 0.9f, 0.4f), 2, 1f,
                    p => p.FindProperty("spreadMultiplier").floatValue = 0.85f),
                Perk("PK_Steady", "Tenang", "Sebaran peluru x0.7 bila belum bergerak giliran ini.", new Color(0.6f, 0.9f, 0.7f), 2, 1f,
                    p =>
                    {
                        p.FindProperty("spreadMultiplier").floatValue = 0.7f;
                        p.FindProperty("spreadOnlyWhenStationary").boolValue = true;
                    }),
                Perk("PK_Sprinter", "Pelari", "Biaya gerak x0.85.", new Color(0.4f, 1f, 0.6f), 0, 1f,
                    p => p.FindProperty("moveCostMultiplier").floatValue = 0.85f),
                Perk("PK_Brute", "Kekar", "+2 armor semua bagian tubuh.", new Color(0.7f, 0.6f, 0.5f), 0, 1f,
                    p => p.FindProperty("allArmorBonus").intValue = 2),
                Perk("PK_FieldMedic", "Paramedis", "+1 medkit di awal misi.", new Color(0.5f, 1f, 0.8f), 0, 0.8f,
                    p =>
                    {
                        p.FindProperty("bonusItem").objectReferenceValue = medkit;
                        p.FindProperty("bonusItemCount").intValue = 1;
                    })
            };

            StrategyCatalog catalog = AssetDatabase.LoadAssetAtPath<StrategyCatalog>(CatalogPath);
            catalog.perks = perks;
            EditorUtility.SetDirty(catalog);

            GeoscapeConfig config = AssetDatabase.LoadAssetAtPath<GeoscapeConfig>(ConfigPath);
            if (config != null)
            {
                config.dualClassLevel = 4;
                config.minPerks = 2;
                config.maxPerks = 3;
                EditorUtility.SetDirty(config);
            }

            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 13 setup selesai.");
            Debug.Log($"[Stage13] Selesai: {perks.Length} perk personal di StrategyCatalog, dual-class Lv{(config != null ? config.dualClassLevel : 4)}.");
        }

        /// <summary>
        /// Validasi data-side: 500 rekrut acak → jumlah perk 2-3, tanpa duplikat, tanpa dua perk satu grup;
        /// dual-class ditolak di bawah level 4 / kelas sama, diterima di Lv4, level kelas kedua naik per level.
        /// </summary>
        [MenuItem("Tools/Turn Based Tactics/Uji Perk & Dual-Class")]
        private static void RunProgressionTest()
        {
            StrategyCatalog catalog = AssetDatabase.LoadAssetAtPath<StrategyCatalog>(CatalogPath);
            GeoscapeConfig config = AssetDatabase.LoadAssetAtPath<GeoscapeConfig>(ConfigPath);
            StringBuilder report = new StringBuilder(1024);
            int failures = 0;

            // --- Perk
            System.Random random = new System.Random(1234);
            Dictionary<string, int> histogram = new Dictionary<string, int>();
            int[] countHistogram = new int[5];
            for (int n = 0; n < 500; n++)
            {
                SoldierRecord soldier = new SoldierRecord { id = n };
                SoldierProgression.RollPerks(soldier, catalog, config, random);
                countHistogram[Mathf.Clamp(soldier.perks.Count, 0, 4)]++;
                HashSet<int> groups = new HashSet<int>();
                HashSet<string> unique = new HashSet<string>();
                for (int i = 0; i < soldier.perks.Count; i++)
                {
                    PerkPassive perk = catalog.FindPerk(soldier.perks[i]);
                    histogram.TryGetValue(perk.DisplayName, out int count);
                    histogram[perk.DisplayName] = count + 1;
                    if (!unique.Add(perk.name) || (perk.ExclusiveGroup > 0 && !groups.Add(perk.ExclusiveGroup)))
                    {
                        failures++;
                        report.Append("GAGAL: konflik perk pada rekrut ").Append(n).AppendLine();
                    }
                }

                if (soldier.perks.Count < config.minPerks || soldier.perks.Count > config.maxPerks)
                {
                    failures++;
                    report.Append("GAGAL: jumlah perk ").Append(soldier.perks.Count).AppendLine();
                }
            }

            report.Append("Jumlah perk per rekrut: 2=").Append(countHistogram[2]).Append(" 3=").Append(countHistogram[3]).AppendLine();
            foreach (KeyValuePair<string, int> pair in histogram)
            {
                report.Append("  ").Append(pair.Key).Append(": ").Append(pair.Value).AppendLine();
            }

            // --- Dual-class
            UnitRegistry registry = config.unitRegistry;
            UnitDefinition primaryDefinition = registry.RecruitableClasses[0];
            UnitClassDefinition primary = primaryDefinition.UnitClass;
            UnitClassDefinition other = registry.RecruitableClasses[1].UnitClass;
            SoldierRecord test = new SoldierRecord { id = 999, displayName = "Uji", unitKey = UnitRegistry.KeyOf(primaryDefinition), level = 3 };
            Check(SoldierProgression.TryChooseSecondary(test, other, registry, config) != null, "ditolak di Lv3", report, ref failures);
            test.level = 4;
            Check(SoldierProgression.TryChooseSecondary(test, primary, registry, config) != null, "kelas sama ditolak", report, ref failures);
            Check(SoldierProgression.TryChooseSecondary(test, other, registry, config) == null, "diterima di Lv4", report, ref failures);
            Check(registry.ResolveClass(test.secondaryClass) == other, "ResolveClass kembali ke kelas yang sama", report, ref failures);
            Check(SoldierProgression.GetSecondaryLevel(test, config) == 1, "Lv4 → level kelas kedua 1", report, ref failures);
            test.level = 6;
            Check(SoldierProgression.GetSecondaryLevel(test, config) == 3, "Lv6 → level kelas kedua 3", report, ref failures);
            Check(SoldierProgression.TryChooseSecondary(test, registry.RecruitableClasses[2].UnitClass, registry, config) != null, "tidak bisa ganti kelas kedua", report, ref failures);

            string summary = failures == 0 ? "[Stage13] Uji Perk & Dual-Class LULUS." : $"[Stage13] Uji Perk & Dual-Class GAGAL ({failures}).";
            report.Insert(0, summary + "\n");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/ProgressionTest.txt", report.ToString());
            if (failures == 0)
            {
                Debug.Log(report.ToString());
            }
            else
            {
                Debug.LogError(report.ToString());
            }
        }

        private static void Check(bool condition, string label, StringBuilder report, ref int failures)
        {
            report.Append(condition ? "OK   " : "GAGAL ").Append(label).AppendLine();
            if (!condition)
            {
                failures++;
            }
        }

        private static PerkPassive Perk(string file, string name, string description, Color color, int group, float weight, System.Action<SerializedObject> configure)
        {
            string path = $"{Folder}/{file}.asset";
            PerkPassive asset = AssetDatabase.LoadAssetAtPath<PerkPassive>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<PerkPassive>();
                AssetDatabase.CreateAsset(asset, path);
            }

            SerializedObject so = new SerializedObject(asset);
            so.FindProperty("displayName").stringValue = name;
            so.FindProperty("buttonLabel").stringValue = name;
            so.FindProperty("description").stringValue = description;
            so.FindProperty("color").colorValue = color;
            so.FindProperty("exclusiveGroup").intValue = group;
            so.FindProperty("weight").floatValue = weight;
            configure(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }
    }
}
