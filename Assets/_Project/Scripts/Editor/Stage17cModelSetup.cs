using System.IO;
using TurnBasedTactics.Visuals;
using UnityEditor;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 17c — memasang model prototipe hasil Blender (Tools/Blender/tbt_prototype_assets.py) ke sistem visual:
    ///  1. Import setting FBX di Art/Models: skala file, tanpa animasi/kamera/lampu, Read/Write mati, kompresi mesh Medium,
    ///     material "M_Palette" di-remap ke M_Palette_Model (TBT/Toon + atlas palet, tiling 1 / offset 0).
    ///  2. VP_Humanoid.modelPrefab = SK_Soldier_Base, senjata default = WPN_AssaultRifle.
    ///  3. VP_Alien.modelPrefab = SK_Crabman.
    /// Aman diulang: menjalankan lagi hanya menimpa referensi yang sama. Otomatis sekali (penanda .stage17c_done)
    /// begitu FBX prajurit ada; manual lewat menu.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage17cModelSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage17c_done";
        private const string AutoRunSessionKey = "TBT_Stage17cAutoRunChecked";
        private const string ModelFolder = "Assets/_Project/Art/Models";
        private const string SoldierPath = ModelFolder + "/SK_Soldier_Base.fbx";
        private const string CrabmanPath = ModelFolder + "/SK_Crabman.fbx";
        private const string RiflePath = ModelFolder + "/WPN_AssaultRifle.fbx";
        private const string MaterialPath = ModelFolder + "/M_Palette_Model.mat";
        private const string AtlasPath = "Assets/_Project/Art/Palette/PAL_Units.png";
        private const string VisualFolder = "Assets/_Project/ScriptableObjects/Visuals";

        /// <summary>Nama material di file Blender (harus sama dengan skrip generator & panduan).</summary>
        public const string BlenderMaterialName = "M_Palette";

        static Stage17cModelSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) && File.Exists(SoldierPath))
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 17c (Model Prototipe)")]
        private static void Build()
        {
            Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (atlas == null)
            {
                Debug.LogError("[Stage17c] Atlas palet belum ada. Jalankan Setup Tahap 17 (Visual) dulu.");
                return;
            }

            Material material = CreatePaletteMaterial(atlas);
            int imported = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelFolder }))
            {
                ConfigureImporter(AssetDatabase.GUIDToAssetPath(guid), material);
                imported++;
            }

            GameObject soldier = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPath);
            GameObject crabman = AssetDatabase.LoadAssetAtPath<GameObject>(CrabmanPath);
            GameObject rifle = AssetDatabase.LoadAssetAtPath<GameObject>(RiflePath);

            AssignProfile($"{VisualFolder}/VP_Humanoid.asset", soldier, rifle);
            AssignProfile($"{VisualFolder}/VP_Alien.asset", crabman, null);
            AssetDatabase.SaveAssets();

            File.WriteAllText(MarkerPath, "Tahap 17c selesai");
            Debug.Log($"[Stage17c] Selesai: {imported} FBX diatur; VP_Humanoid ← {Name(soldier)} + {Name(rifle)}, VP_Alien ← {Name(crabman)}. " +
                      "Uji: Tools > Uji Visual, tombol M (penanda socket), H/J/K (ganti aksesori).");
        }

        /// <summary>Satu material untuk semua model: atlas tanpa tiling (UV Blender sudah menunjuk sel baris 0).</summary>
        internal static Material CreatePaletteMaterial(Texture2D atlas)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Directory.CreateDirectory(ModelFolder);
                material = new Material(RenderShaders.Lit);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.shader = RenderShaders.Lit;
            material.mainTexture = atlas;
            material.mainTextureScale = Vector2.one;
            material.mainTextureOffset = Vector2.zero;
            material.color = Color.white;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static void ConfigureImporter(string path, Material material)
        {
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                return;
            }

            importer.globalScale = 1f;
            importer.useFileScale = true;           // FBX dari Blender sudah dalam meter
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;       // prototipe statis; rig Mixamo nanti → Humanoid
            importer.animationType = ModelImporterAnimationType.None;
            importer.isReadable = false;            // hemat RAM (tidak perlu baca mesh dari script)
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.importBlendShapes = false;
            importer.importNormals = ModelImporterNormals.Import; // flat shading dari Blender dipertahankan
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), BlenderMaterialName), material);
            importer.SaveAndReimport();
        }

        private static void AssignProfile(string path, GameObject model, GameObject weapon)
        {
            UnitVisualProfile profile = AssetDatabase.LoadAssetAtPath<UnitVisualProfile>(path);
            if (profile == null || model == null)
            {
                Debug.LogWarning($"[Stage17c] Lewati {path} (profil atau model tidak ada).");
                return;
            }

            SerializedObject so = new SerializedObject(profile);
            so.FindProperty("modelPrefab").objectReferenceValue = model;
            if (weapon != null)
            {
                so.FindProperty("defaultWeapon").objectReferenceValue = weapon;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);
        }

        private static string Name(Object asset) => asset != null ? asset.name : "(tidak ada)";
    }
}
