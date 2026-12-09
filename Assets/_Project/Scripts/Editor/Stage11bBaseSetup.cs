using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.Data;
using TurnBasedTactics.Strategy;
using UnityEditor;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 11 bagian 2: membuat 6 FacilityDefinition (FD_*), 7 ResearchDefinition (RD_*), StrategyCatalog,
    /// lalu menghubungkannya ke GeoscapeConfig; mengisi item bonus riset (granat/medkit) di UnitRegistry.
    /// Hanya asset (tidak menyentuh scene). Angka bisa diubah di Inspector setelahnya.
    /// - Otomatis sekali (penanda .stage11b_done).  - Manual: Tools > Turn Based Tactics > Setup Tahap 11b (Markas & Riset).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage11bBaseSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage11b_done";
        private const string AutoRunSessionKey = "TBT_Stage11bSetupAutoRunChecked";
        private const string Folder = "Assets/_Project/ScriptableObjects/Strategy";
        private const string GrenadePath = "Assets/_Project/ScriptableObjects/Items/ID_FragGrenade.asset";
        private const string MedkitPath = "Assets/_Project/ScriptableObjects/Items/ID_Medkit.asset";

        static Stage11bBaseSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) &&
                    File.Exists(Folder + "/GeoscapeConfig.asset"))
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 11b (Markas & Riset)")]
        private static void Build()
        {
            List<FacilityDefinition> facilities = new List<FacilityDefinition>
            {
                Facility("FD_Clinic", "Klinik", "Prajurit luka pulih 50% lebih cepat per level.", new ResourceWallet(80, 10, 0), 48f, 2,
                    Effect(StrategyEffect.RecoverySpeed, 0.5f)),
                Facility("FD_Workshop", "Bengkel", "+25 Material per hari per level.", new ResourceWallet(100, 10, 0), 48f, 2,
                    Effect(StrategyEffect.DailyMaterials, 25f)),
                Facility("FD_Lab", "Laboratorium", "+10 Tech per hari dan riset 25% lebih cepat per level.", new ResourceWallet(80, 20, 0), 48f, 2,
                    Effect(StrategyEffect.DailyTech, 10f), Effect(StrategyEffect.ResearchSpeed, 0.25f)),
                Facility("FD_Farm", "Kebun Hidroponik", "+20 Food per hari per level.", new ResourceWallet(60, 0, 0), 36f, 2,
                    Effect(StrategyEffect.DailyFood, 20f)),
                Facility("FD_Barracks", "Barak", "+4 kapasitas roster per level.", new ResourceWallet(70, 0, 30), 36f, 2,
                    Effect(StrategyEffect.RosterCap, 4f)),
                Facility("FD_Hangar", "Hangar", "Dropship 30% lebih cepat.", new ResourceWallet(120, 30, 0), 72f, 1,
                    Effect(StrategyEffect.DropshipSpeed, 0.3f))
            };

            ResearchDefinition trauma = Research("RD_TraumaProtocol", "Protokol Trauma", "Pemulihan prajurit +30%.", 40, 48f, null,
                Effect(StrategyEffect.RecoverySpeed, 0.3f));
            List<ResearchDefinition> research = new List<ResearchDefinition>
            {
                Research("RD_FieldMedkit", "Medkit Lapangan", "+1 Medkit untuk tiap prajurit di misi.", 40, 48f, null,
                    Effect(StrategyEffect.ExtraMedkits, 1f)),
                Research("RD_FragMk2", "Granat Mk2", "+1 Granat untuk tiap prajurit di misi.", 50, 60f, null,
                    Effect(StrategyEffect.ExtraGrenades, 1f)),
                trauma,
                Research("RD_TacticalTeam", "Tim Taktis", "Squad misi +1 prajurit (5).", 80, 96f, trauma,
                    Effect(StrategyEffect.SquadSize, 1f)),
                Research("RD_HavenLogistics", "Logistik Haven", "+10 Food per hari.", 30, 36f, null,
                    Effect(StrategyEffect.DailyFood, 10f)),
                Research("RD_MistScanner", "Pemindai Mist", "Timer darurat Haven +12 jam.", 60, 72f, null,
                    Effect(StrategyEffect.EmergencyHours, 12f)),
                Research("RD_AlienSalvage", "Daur Ulang Alien", "Hadiah misi +25%.", 50, 60f, null,
                    Effect(StrategyEffect.MissionReward, 0.25f))
            };

            StrategyCatalog catalog = LoadOrCreate<StrategyCatalog>(Folder + "/StrategyCatalog.asset");
            catalog.facilities = facilities.ToArray();
            catalog.research = research.ToArray();
            EditorUtility.SetDirty(catalog);

            GeoscapeConfig config = AssetDatabase.LoadAssetAtPath<GeoscapeConfig>(Folder + "/GeoscapeConfig.asset");
            if (config != null)
            {
                config.catalog = catalog;
                EditorUtility.SetDirty(config);
            }

            UnitRegistry registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(Folder + "/UnitRegistry.asset");
            if (registry != null)
            {
                SerializedObject so = new SerializedObject(registry);
                so.FindProperty("bonusGrenade").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ItemDefinition>(GrenadePath);
                so.FindProperty("bonusMedkit").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ItemDefinition>(MedkitPath);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 11b setup selesai.");
            Debug.Log($"[Stage11b] Selesai: {facilities.Count} fasilitas, {research.Count} riset, catalog terpasang di GeoscapeConfig.");
        }

        private static StrategyEffectValue Effect(StrategyEffect effect, float value) => new StrategyEffectValue { effect = effect, value = value };

        private static FacilityDefinition Facility(string file, string name, string description, ResourceWallet cost, float hours, int maxLevel, params StrategyEffectValue[] effects)
        {
            FacilityDefinition asset = LoadOrCreate<FacilityDefinition>($"{Folder}/{file}.asset");
            asset.displayName = name;
            asset.description = description;
            asset.cost = cost;
            asset.buildHours = hours;
            asset.maxLevel = maxLevel;
            asset.effects = effects;
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static ResearchDefinition Research(string file, string name, string description, int techCost, float hours, ResearchDefinition prerequisite, params StrategyEffectValue[] effects)
        {
            ResearchDefinition asset = LoadOrCreate<ResearchDefinition>($"{Folder}/{file}.asset");
            asset.displayName = name;
            asset.description = description;
            asset.techCost = techCost;
            asset.hours = hours;
            asset.prerequisite = prerequisite;
            asset.effects = effects;
            EditorUtility.SetDirty(asset);
            return asset;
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
    }
}
