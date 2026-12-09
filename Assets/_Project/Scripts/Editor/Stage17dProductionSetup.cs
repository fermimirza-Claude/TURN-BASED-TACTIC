using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Boss;
using TurnBasedTactics.Data;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.Visuals;
using UnityEditor;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 17d — memasang aset produksi Blender (Tools/Blender/tbt_production_assets.py → Art/Models/Production):
    ///  1. Import setting semua FBX sama dengan 17c (skala file, tanpa animasi, mesh Medium, material M_Palette → M_Palette_Model).
    ///  2. VP_Humanoid: kit helm + ransel per kelas (HLM_/BPK_&lt;Kelas&gt;), senjata per WeaponDefinition (WPN_*),
    ///     daftar helm/ransel umum = semua kit (dipakai kelas tanpa kit, mis. musuh tanpa kelas).
    ///  3. VP_Alien: 5 bagian mutasi MUT_* di socket Crabman.
    ///  4. BOSS_BroodQueen: model per organ (visualPrefab) — primitive tetap jadi hitbox.
    ///  5. UD_AutoTurret: profil VP_Turret dengan model DEP_AutoTurret.
    ///  v3 (kualitas rilis): palet taktis PAL_Units ditulis ulang dari UnitRegistry + atlas permukaan PAL_Surface
    ///     (metallic/smoothness/emisi) dipasang ke M_Palette_Model (keyword _SURFACE_MAP) — tetap satu material.
    ///     Model dasar di Art/Models (SK_Soldier_Base pose siap tempur, SK_Crabman, WPN_AssaultRifle) ikut diimpor ulang.
    /// Pencarian aset pakai nama file (FindAssets), jadi tidak bergantung folder SO. Aman diulang.
    /// Otomatis sekali (penanda .stage17d_done) begitu folder Production berisi FBX; manual lewat menu.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage17dProductionSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage17d3_done";   // v3: penanda baru → jalan ulang sekali
        private const string ModelRootFolder = "Assets/_Project/Art/Models";
        private const string AutoRunSessionKey = "TBT_Stage17dAutoRunChecked";
        private const string ProductionFolder = "Assets/_Project/Art/Models/Production";
        private const string AtlasPath = "Assets/_Project/Art/Palette/PAL_Units.png";
        private const string VisualFolder = "Assets/_Project/ScriptableObjects/Visuals";

        /// <summary>Nama kelas = akhiran file UC_&lt;Kelas&gt;, HLM_&lt;Kelas&gt;, BPK_&lt;Kelas&gt;.</summary>
        private static readonly string[] ClassNames =
        {
            "Vanguard", "Marksman", "ShadowRecon", "Bastion", "Juggernaut",
            "CombatEngineer", "HazardSpecialist", "OrdnanceExpert", "MindController", "ShockTrooper"
        };

        /// <summary>WeaponDefinition (nama file) → model senjata. Senapan serbu tetap default dari 17c.</summary>
        private static readonly string[,] WeaponMap =
        {
            { "WD_Carbine", "WPN_Carbine" },
            { "WD_PDW", "WPN_PDW" },
            { "WD_Pistol", "WPN_Pistol" },
            { "WD_Shotgun", "WPN_Shotgun" },
            { "WD_SniperRifle", "WPN_SniperRifle" },
            { "WD_HeavyCannon", "WPN_HeavyCannon" }
        };

        /// <summary>Mutasi (nama file SO) → model + socket Crabman.</summary>
        private static readonly (string mutation, string model, VisualSocket socket)[] MutationMap =
        {
            ("MU_HeadCarapace", "MUT_HeadCarapace", VisualSocket.Head),
            ("MU_AcidSpitter", "MUT_AcidSpitter", VisualSocket.Back),
            ("MU_LeapLegs", "MUT_LeapLegs", VisualSocket.Legs),
            ("MU_BlastPlating", "MUT_BlastPlating", VisualSocket.Legs),
            ("MU_FireGland", "MUT_FireGland", VisualSocket.Weapon)
        };

        /// <summary>id organ di BOSS_BroodQueen → model.</summary>
        private static readonly Dictionary<string, string> OrganMap = new Dictionary<string, string>
        {
            { "core", "BOSS_Core" }, { "crown", "BOSS_Crown" }, { "cannon", "BOSS_Cannon" },
            { "claw_l", "BOSS_ClawL" }, { "claw_r", "BOSS_ClawR" }, { "sac_l", "BOSS_Sac" }, { "sac_r", "BOSS_Sac" }
        };

        static Stage17dProductionSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) &&
                    File.Exists(ProductionFolder + "/HLM_Vanguard.fbx"))
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 17d (Aset Produksi)")]
        private static void Build()
        {
            // 0. Palet taktis + atlas permukaan (v3)
            UnitRegistry registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(Stage17VisualSetup.RegistryPath);
            if (registry != null)
            {
                Stage17VisualSetup.WritePaletteAtlas(Stage17VisualSetup.CollectClasses(registry));
            }
            else
            {
                Debug.LogWarning("[Stage17d] UnitRegistry tidak ditemukan; palet lama dipakai.");
            }

            Texture2D surfaceAtlas = Stage17VisualSetup.WriteSurfaceAtlas();
            Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (atlas == null || !AssetDatabase.IsValidFolder(ProductionFolder))
            {
                Debug.LogError("[Stage17d] Atlas palet atau folder Art/Models/Production belum ada. Jalankan Tahap 17 lalu skrip Blender.");
                return;
            }

            // 1. Import setting
            Material material = Stage17cModelSetup.CreatePaletteMaterial(atlas);
            ApplySurface(material, surfaceAtlas);
            int imported = 0;
            // Rekursif: model dasar (Art/Models) + aset produksi (Art/Models/Production).
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelRootFolder }))
            {
                Stage17cModelSetup.ConfigureImporter(AssetDatabase.GUIDToAssetPath(guid), material);
                imported++;
            }

            // 2. Prajurit
            List<ClassVisualKit> kits = new List<ClassVisualKit>(ClassNames.Length);
            List<GameObject> helmets = new List<GameObject>(ClassNames.Length);
            List<GameObject> backpacks = new List<GameObject>(ClassNames.Length);
            for (int i = 0; i < ClassNames.Length; i++)
            {
                GameObject helmet = Model("HLM_" + ClassNames[i]);
                GameObject backpack = Model("BPK_" + ClassNames[i]);
                if (helmet != null) helmets.Add(helmet);
                if (backpack != null) backpacks.Add(backpack);

                UnitClassDefinition unitClass = FindAsset<UnitClassDefinition>("UC_" + ClassNames[i]);
                if (unitClass == null)
                {
                    Debug.LogWarning($"[Stage17d] Kelas UC_{ClassNames[i]} tidak ditemukan; kit dilewati.");
                    continue;
                }

                kits.Add(new ClassVisualKit { unitClass = unitClass, helmet = helmet, backpack = backpack });
            }

            List<WeaponVisual> weapons = new List<WeaponVisual>(WeaponMap.GetLength(0));
            for (int i = 0; i < WeaponMap.GetLength(0); i++)
            {
                WeaponDefinition weapon = FindAsset<WeaponDefinition>(WeaponMap[i, 0]);
                GameObject prefab = Model(WeaponMap[i, 1]);
                if (weapon != null && prefab != null)
                {
                    weapons.Add(new WeaponVisual { weapon = weapon, prefab = prefab });
                }
            }

            UnitVisualProfile humanoid = AssetDatabase.LoadAssetAtPath<UnitVisualProfile>($"{VisualFolder}/VP_Humanoid.asset");
            if (humanoid != null)
            {
                humanoid.ConfigureProduction(kits.ToArray(), weapons.ToArray(), helmets.ToArray(), backpacks.ToArray(), null);
                EditorUtility.SetDirty(humanoid);
            }

            // 3. Alien
            List<MutationVisual> mutations = new List<MutationVisual>(MutationMap.Length);
            foreach ((string mutationName, string modelName, VisualSocket socket) in MutationMap)
            {
                MutationPassive mutation = FindAsset<MutationPassive>(mutationName);
                GameObject prefab = Model(modelName);
                if (mutation != null && prefab != null)
                {
                    mutations.Add(new MutationVisual { mutation = mutation, socket = socket, prefab = prefab });
                }
            }

            UnitVisualProfile alien = AssetDatabase.LoadAssetAtPath<UnitVisualProfile>($"{VisualFolder}/VP_Alien.asset");
            if (alien != null)
            {
                alien.ConfigureProduction(null, null, null, null, mutations.ToArray());
                EditorUtility.SetDirty(alien);
            }

            // 4. Boss
            int organs = AssignBossOrgans();

            // 5. Auto-Turret
            bool turret = AssignTurret(humanoid);

            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 17d selesai");
            Debug.Log($"[Stage17d] Selesai: {imported} FBX diatur; {kits.Count} kit kelas, {weapons.Count} senjata, " +
                      $"{mutations.Count} mutasi, {organs} organ boss, turret {(turret ? "OK" : "dilewati")}.");
        }

        private static int AssignBossOrgans()
        {
            BossDefinition boss = FindAsset<BossDefinition>("BOSS_BroodQueen");
            if (boss == null)
            {
                Debug.LogWarning("[Stage17d] BOSS_BroodQueen tidak ditemukan (Setup Tahap 16?).");
                return 0;
            }

            SerializedObject so = new SerializedObject(boss);
            SerializedProperty limbs = so.FindProperty("limbs");
            int assigned = 0;
            for (int i = 0; i < limbs.arraySize; i++)
            {
                SerializedProperty limb = limbs.GetArrayElementAtIndex(i);
                string id = limb.FindPropertyRelative("id").stringValue;
                if (id != null && OrganMap.TryGetValue(id, out string modelName))
                {
                    GameObject prefab = Model(modelName);
                    if (prefab != null)
                    {
                        limb.FindPropertyRelative("visualPrefab").objectReferenceValue = prefab;
                        assigned++;
                    }
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(boss);
            return assigned;
        }

        private static bool AssignTurret(UnitVisualProfile humanoid)
        {
            UnitDefinition turret = FindAsset<UnitDefinition>("UD_AutoTurret");
            GameObject model = Model("DEP_AutoTurret");
            if (turret == null || model == null)
            {
                return false;
            }

            string path = $"{VisualFolder}/VP_Turret.asset";
            UnitVisualProfile profile = AssetDatabase.LoadAssetAtPath<UnitVisualProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<UnitVisualProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            profile.Configure(model, humanoid != null ? humanoid.Palette : null, new GameObject[0], new GameObject[0], null,
                new MutationVisual[0], humanoid != null ? humanoid.LimbBreakVfx : null);
            EditorUtility.SetDirty(profile);

            SerializedObject so = new SerializedObject(turret);
            so.FindProperty("visualProfile").objectReferenceValue = profile;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(turret);
            return true;
        }

        private static GameObject Model(string name)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ProductionFolder}/{name}.fbx");
            if (model == null)
            {
                Debug.LogWarning($"[Stage17d] Model {name}.fbx tidak ada di {ProductionFolder}.");
            }

            return model;
        }

        /// <summary>Cari aset berdasarkan nama file persis (FindAssets mencocokkan sebagian nama).</summary>
        /// <summary>Atlas permukaan + kekuatan spekular/emisi pada material model palet (varian runtime per baris ikut menyalin).</summary>
        private static void ApplySurface(Material material, Texture2D surfaceAtlas)
        {
            if (surfaceAtlas == null || !material.HasProperty("_SurfaceMap"))
            {
                Debug.LogWarning("[Stage17d] Shader TBT/Toon belum punya _SurfaceMap; material tetap tanpa metallic/emisi.");
                return;
            }

            material.SetTexture("_SurfaceMap", surfaceAtlas);
            material.SetFloat("_UseSurfaceMap", 1f);
            material.EnableKeyword("_SURFACE_MAP");
            material.SetFloat("_SpecStrength", 0.9f);
            material.SetFloat("_EmissionStrength", 2.6f);
            EditorUtility.SetDirty(material);
        }

        private static T FindAsset<T>(string fileName) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{fileName} t:{typeof(T).Name}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == fileName)
                {
                    return AssetDatabase.LoadAssetAtPath<T>(path);
                }
            }

            return null;
        }
    }
}
