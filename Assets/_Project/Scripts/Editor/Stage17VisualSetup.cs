using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.Visuals;
using UnityEditor;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 17a — fondasi visual yang tidak bergantung render pipeline:
    ///  - Atlas palet 256x256 (Art/Palette/PAL_Units.png) + ClassPalette SO (baris per kelas).
    ///  - Placeholder aksesori dari primitive (4 helm, 3 ransel, 1 senapan, 3 bagian mutasi) memakai material palet,
    ///    supaya alur socket + palet + efek bisa diuji sebelum model Blender ada. Ganti prefab-nya dengan FBX nanti.
    ///  - Prefab efek VFX_LimbBreak (pecahan kubus, di-pool).
    ///  - UnitVisualProfile VP_Humanoid (prajurit) & VP_Alien (Crabman + bagian mutasi), dipasang ke semua UnitDefinition.
    /// Otomatis sekali (penanda .stage17_done); manual lewat menu.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage17VisualSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage17_done";
        private const string AutoRunSessionKey = "TBT_Stage17SetupAutoRunChecked";
        private const string ArtFolder = "Assets/_Project/Art";
        private const string PaletteFolder = "Assets/_Project/Art/Palette";
        private const string PlaceholderFolder = "Assets/_Project/Art/Placeholder";
        private const string VfxFolder = "Assets/_Project/Art/VFX";
        private const string VisualFolder = "Assets/_Project/ScriptableObjects/Visuals";
        internal const string AtlasPath = PaletteFolder + "/PAL_Units.png";
        internal const string SurfaceAtlasPath = PaletteFolder + "/PAL_Surface.png";
        internal const string RegistryPath = "Assets/_Project/ScriptableObjects/Strategy/UnitRegistry.asset";
        private const string MutationFolder = "Assets/_Project/ScriptableObjects/Strategy/Mutations";

        private const int Cell = 16;
        private const int Size = Cell * ClassPalette.Rows; // 256

        static Stage17VisualSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) &&
                    AssetDatabase.LoadAssetAtPath<UnitRegistry>(RegistryPath) != null)
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 17 (Visual)")]
        private static void Build()
        {
            UnitRegistry registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(RegistryPath);
            if (registry == null)
            {
                Debug.LogError("[Stage17] UnitRegistry tidak ditemukan. Jalankan Setup Tahap 11 dulu.");
                return;
            }

            EnsureFolder("Assets/_Project", "Art");
            EnsureFolder(ArtFolder, "Palette");
            EnsureFolder(ArtFolder, "Placeholder");
            EnsureFolder(ArtFolder, "VFX");
            EnsureFolder("Assets/_Project/ScriptableObjects", "Visuals");

            // 1. Palet
            List<UnitClassDefinition> classes = CollectClasses(registry);
            Texture2D atlas = WritePaletteAtlas(classes);
            ClassPalette palette = LoadOrCreate<ClassPalette>($"{VisualFolder}/PAL_Units.asset");
            palette.Configure(atlas, classes.ToArray());
            EditorUtility.SetDirty(palette);

            // 2. Material palet per kolom (placeholder primitive: UV 0..1 dipetakan ke satu sel 16x16).
            Material armor = PaletteMaterial(atlas, 3, "M_Pal_Armor");
            Material cloth = PaletteMaterial(atlas, 1, "M_Pal_Cloth");
            Material clothDark = PaletteMaterial(atlas, 2, "M_Pal_ClothDark");
            Material metal = PaletteMaterial(atlas, 4, "M_Pal_Metal");
            Material leather = PaletteMaterial(atlas, 5, "M_Pal_Leather");
            Material visor = PaletteMaterial(atlas, 6, "M_Pal_Visor");
            Material accent = PaletteMaterial(atlas, 7, "M_Pal_Accent");
            Material skin = PaletteMaterial(atlas, 0, "M_Pal_Skin");

            // 3. Aksesori placeholder (posisi lokal relatif socket).
            GameObject[] helmets =
            {
                Prefab("HLM_Dome", P(PrimitiveType.Sphere, new Vector3(0f, -0.08f, 0f), new Vector3(0.52f, 0.34f, 0.52f), armor)),
                Prefab("HLM_Visor", P(PrimitiveType.Cube, new Vector3(0f, -0.1f, 0f), new Vector3(0.5f, 0.22f, 0.5f), armor),
                    P(PrimitiveType.Cube, new Vector3(0f, -0.2f, 0.22f), new Vector3(0.42f, 0.1f, 0.1f), visor)),
                Prefab("HLM_Crest", P(PrimitiveType.Sphere, new Vector3(0f, -0.08f, 0f), new Vector3(0.5f, 0.3f, 0.5f), cloth),
                    P(PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(0.06f, 0.16f, 0.5f), accent)),
                Prefab("HLM_Cap", P(PrimitiveType.Cylinder, new Vector3(0f, -0.1f, 0f), new Vector3(0.48f, 0.06f, 0.48f), clothDark),
                    P(PrimitiveType.Cube, new Vector3(0f, -0.14f, 0.24f), new Vector3(0.36f, 0.03f, 0.2f), clothDark))
            };
            GameObject[] backpacks =
            {
                Prefab("BPK_Box", P(PrimitiveType.Cube, Vector3.zero, new Vector3(0.46f, 0.5f, 0.22f), leather)),
                Prefab("BPK_Tanks", P(PrimitiveType.Cylinder, new Vector3(-0.12f, 0f, 0f), new Vector3(0.18f, 0.26f, 0.18f), metal),
                    P(PrimitiveType.Cylinder, new Vector3(0.12f, 0f, 0f), new Vector3(0.18f, 0.26f, 0.18f), metal)),
                Prefab("BPK_Radio", P(PrimitiveType.Cube, Vector3.zero, new Vector3(0.4f, 0.44f, 0.2f), clothDark),
                    P(PrimitiveType.Cylinder, new Vector3(0.14f, 0.45f, 0f), new Vector3(0.03f, 0.3f, 0.03f), metal))
            };
            GameObject rifle = Prefab("WPN_Rifle", P(PrimitiveType.Cube, new Vector3(0f, 0f, 0.15f), new Vector3(0.1f, 0.14f, 0.75f), metal),
                P(PrimitiveType.Cube, new Vector3(0f, -0.12f, 0.1f), new Vector3(0.07f, 0.16f, 0.1f), accent));

            // 4. Mutasi alien (Tahap 12) → bagian tubuh tambahan.
            GameObject carapace = Prefab("MUT_HeadCarapace", P(PrimitiveType.Sphere, new Vector3(0f, -0.1f, -0.04f), new Vector3(0.6f, 0.3f, 0.62f), armor));
            GameObject spitter = Prefab("MUT_AcidSpitter", P(PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.16f, 0.22f, 0.16f), accent),
                P(PrimitiveType.Sphere, new Vector3(0f, 0.3f, 0f), new Vector3(0.22f, 0.22f, 0.22f), skin));
            GameObject leapLegs = Prefab("MUT_LeapLegs", P(PrimitiveType.Cube, new Vector3(-0.3f, -0.1f, -0.15f), new Vector3(0.08f, 0.5f, 0.08f), armor),
                P(PrimitiveType.Cube, new Vector3(0.3f, -0.1f, -0.15f), new Vector3(0.08f, 0.5f, 0.08f), armor));
            List<MutationVisual> mutationVisuals = new List<MutationVisual>(3);
            AddMutation(mutationVisuals, "MU_HeadCarapace", VisualSocket.Head, carapace);
            AddMutation(mutationVisuals, "MU_AcidSpitter", VisualSocket.Back, spitter);
            AddMutation(mutationVisuals, "MU_LeapLegs", VisualSocket.Legs, leapLegs);

            // 5. Efek
            GameObject vfx = CreateLimbBreakVfx();

            // 6. Profil
            UnitVisualProfile humanoid = LoadOrCreate<UnitVisualProfile>($"{VisualFolder}/VP_Humanoid.asset");
            // Pertahankan model/senjata FBX yang sudah dipasang Tahap 17c (jangan kembali ke primitive saat setup diulang).
            humanoid.Configure(humanoid.ModelPrefab, palette, helmets, backpacks, humanoid.DefaultWeapon != null ? humanoid.DefaultWeapon : rifle, new MutationVisual[0], vfx);
            EditorUtility.SetDirty(humanoid);
            UnitVisualProfile alien = LoadOrCreate<UnitVisualProfile>($"{VisualFolder}/VP_Alien.asset");
            alien.Configure(alien.ModelPrefab, palette, new GameObject[0], new GameObject[0], null, mutationVisuals.ToArray(), vfx);
            EditorUtility.SetDirty(alien);

            int assigned = AssignProfiles(registry, humanoid, alien);

            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 17 visual setup selesai.");
            AssetDatabase.Refresh();
            Debug.Log($"[Stage17] Selesai: palet {classes.Count} kelas, 4 helm, 3 ransel, {mutationVisuals.Count} mutasi, " +
                      $"profil dipasang ke {assigned} UnitDefinition.");
        }

        [MenuItem("Tools/Turn Based Tactics/Uji Visual (Rekrut Acak)")]
        private static void PlayVisualTest()
        {
            if (EditorApplication.isPlaying)
            {
                return;
            }

            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------
        // Palet
        // ------------------------------------------------------------------

        internal static List<UnitClassDefinition> CollectClasses(UnitRegistry registry)
        {
            List<UnitClassDefinition> classes = new List<UnitClassDefinition>(10);
            for (int i = 0; i < registry.RecruitableClasses.Count; i++)
            {
                UnitDefinition unit = registry.RecruitableClasses[i];
                if (unit != null && unit.UnitClass != null && !classes.Contains(unit.UnitClass))
                {
                    classes.Add(unit.UnitClass);
                }
            }

            return classes;
        }

        internal static Texture2D WritePaletteAtlas(List<UnitClassDefinition> classes)
        {
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            for (int row = 0; row < ClassPalette.Rows; row++)
            {
                bool alienRow = row == ClassPalette.AlienRow;
                Color classColor = alienRow ? new Color(0.45f, 0.75f, 0.25f)
                    : row - 1 < classes.Count ? classes[row - 1].Color
                    : new Color(0.6f, 0.6f, 0.6f);

                for (int column = 0; column < ClassPalette.Rows; column++)
                {
                    Color color = SwatchColor(column, classColor, alienRow);
                    for (int y = 0; y < Cell; y++)
                    {
                        for (int x = 0; x < Cell; x++)
                        {
                            texture.SetPixel(column * Cell + x, row * Cell + y, color);
                        }
                    }
                }
            }

            File.WriteAllBytes(AtlasPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(AtlasPath);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Point;        // sel warna tajam, tanpa bleeding antar sel
            importer.mipmapEnabled = false;                // mip akan mencampur sel tetangga
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed; // 256 KB; kompresi ASTC merusak tepi sel
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
        }

        /// <summary>
        /// Kolom: 0 kulit, 1 kain, 2 kain gelap, 3 armor, 4 logam, 5 kulit/strap, 6 visor (emisi), 7 aksen kelas,
        /// 8-15 ramp abu kecuali 10 = cahaya (emisi: lampu taktis warna kelas / racun hijau alien) dan 12 = logam senjata.
        /// v3 (palet taktis): kain & armor didominasi warna militer gelap, warna kelas hanya sebagai tint (kontras dengan
        /// lantai terang), sedangkan aksen (bahu, garis helm) memakai versi jenuh dan terang dari warna kelas.
        /// </summary>
        private static Color SwatchColor(int column, Color classColor, bool alien)
        {
            Color.RGBToHSV(classColor, out float hue, out float saturation, out float value);
            Color accent = Color.HSVToRGB(hue, Mathf.Max(saturation, 0.8f), Mathf.Max(value, 0.95f));
            Color gunMetal = new Color(0.22f, 0.23f, 0.26f);

            if (alien)
            {
                switch (column)
                {
                    case 0: return new Color(0.62f, 0.42f, 0.55f);
                    case 1: return classColor;
                    case 2: return classColor * 0.55f + new Color(0f, 0f, 0f, 0.45f);
                    case 3: return new Color(0.26f, 0.2f, 0.32f);   // chitin ungu tua (mengilap lewat peta permukaan)
                    case 4: return new Color(0.48f, 0.5f, 0.54f);
                    case 5: return new Color(0.24f, 0.19f, 0.14f);
                    case 6: return new Color(1f, 0.85f, 0.2f);       // mata kuning menyala
                    case 7: return Color.Lerp(classColor, Color.white, 0.35f);
                    case 10: return new Color(0.45f, 1f, 0.2f);      // racun hijau menyala
                    case 12: return gunMetal;
                }
            }
            else
            {
                switch (column)
                {
                    case 0: return new Color(0.93f, 0.76f, 0.62f);
                    case 1: return Color.Lerp(new Color(0.34f, 0.37f, 0.31f), classColor, 0.35f);
                    case 2: return Color.Lerp(new Color(0.2f, 0.22f, 0.19f), classColor, 0.15f);
                    case 3: return Color.Lerp(new Color(0.42f, 0.44f, 0.46f), classColor, 0.28f);
                    case 4: return new Color(0.48f, 0.5f, 0.54f);
                    case 5: return new Color(0.36f, 0.28f, 0.2f);
                    case 6: return Color.Lerp(new Color(0.3f, 0.9f, 1f), classColor, 0.25f);
                    case 7: return accent;
                    case 10: return Color.Lerp(accent, Color.white, 0.35f);
                    case 12: return gunMetal;
                }
            }

            float grey = Mathf.Lerp(0.1f, 0.95f, (column - 8) / 7f);
            return new Color(grey, grey, grey);
        }

        /// <summary>Nilai permukaan per kolom: R metallic, G smoothness, B emission mask (lihat TBT_Toon _SURFACE_MAP).</summary>
        private static Color SurfaceValue(int column, bool alien)
        {
            switch (column)
            {
                case 0: return alien ? new Color(0f, 0.45f, 0f) : new Color(0f, 0.25f, 0f);   // kulit / kulit alien basah
                case 1: return alien ? new Color(0f, 0.4f, 0f) : new Color(0f, 0.1f, 0f);     // kain matte
                case 2: return alien ? new Color(0f, 0.3f, 0f) : new Color(0f, 0.1f, 0f);
                case 3: return alien ? new Color(0.1f, 0.75f, 0f) : new Color(0.3f, 0.55f, 0f); // chitin mengilap / pelat
                case 4: return new Color(0.9f, 0.7f, 0f);                                     // logam
                case 5: return new Color(0f, 0.3f, 0f);                                       // kulit/strap
                case 6: return new Color(0.2f, 0.9f, 1f);                                     // visor/goggle: kaca + emisi
                case 7: return new Color(0.2f, 0.45f, 0f);                                    // aksen cat
                case 10: return new Color(0f, 0.5f, 1f);                                      // lampu / racun menyala
                case 12: return new Color(0.95f, 0.8f, 0f);                                   // laras senjata
                default: return new Color(0.1f, 0.35f, 0f);
            }
        }

        /// <summary>Atlas kedua (linear, tata letak sama dengan PAL_Units) untuk metallic/smoothness/emisi.</summary>
        internal static Texture2D WriteSurfaceAtlas()
        {
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            for (int row = 0; row < ClassPalette.Rows; row++)
            {
                bool alienRow = row == ClassPalette.AlienRow;
                for (int column = 0; column < ClassPalette.Rows; column++)
                {
                    Color value = SurfaceValue(column, alienRow);
                    for (int y = 0; y < Cell; y++)
                    {
                        for (int x = 0; x < Cell; x++)
                        {
                            texture.SetPixel(column * Cell + x, row * Cell + y, value);
                        }
                    }
                }
            }

            File.WriteAllBytes(SurfaceAtlasPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(SurfaceAtlasPath);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(SurfaceAtlasPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;                  // data, bukan warna
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(SurfaceAtlasPath);
        }

        private static Material PaletteMaterial(Texture2D atlas, int column, string name)
        {
            string path = $"{PlaceholderFolder}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(RenderShaders.Lit);
                AssetDatabase.CreateAsset(material, path);
            }

            material.mainTexture = atlas;
            material.color = Color.white;
            // Primitive punya UV 0..1 → diperkecil ke satu sel di baris 0. Offset sedikit ke dalam sel (setengah texel)
            // supaya sampling Point tidak jatuh di tepi sel.
            float cell = 1f / ClassPalette.Rows;
            material.mainTextureScale = new Vector2(cell * 0.5f, cell * 0.5f);
            material.mainTextureOffset = new Vector2(column * cell + cell * 0.25f, cell * 0.25f);
            material.SetFloat("_Glossiness", 0.2f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ------------------------------------------------------------------
        // Prefab placeholder
        // ------------------------------------------------------------------

        private struct PartSpec
        {
            public PrimitiveType type;
            public Vector3 position;
            public Vector3 scale;
            public Material material;
        }

        private static PartSpec P(PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            return new PartSpec { type = type, position = position, scale = scale, material = material };
        }

        private static GameObject Prefab(string name, params PartSpec[] parts)
        {
            GameObject root = new GameObject(name);
            for (int i = 0; i < parts.Length; i++)
            {
                GameObject part = GameObject.CreatePrimitive(parts[i].type);
                part.name = $"{name}_{i}";
                Object.DestroyImmediate(part.GetComponent<Collider>());
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = parts[i].position;
                part.transform.localScale = parts[i].scale;
                part.GetComponent<MeshRenderer>().sharedMaterial = parts[i].material;
            }

            string path = $"{PlaceholderFolder}/{name}.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void AddMutation(List<MutationVisual> list, string assetName, VisualSocket socket, GameObject prefab)
        {
            MutationPassive mutation = AssetDatabase.LoadAssetAtPath<MutationPassive>($"{MutationFolder}/{assetName}.asset");
            if (mutation == null)
            {
                Debug.LogWarning($"[Stage17] Mutasi {assetName} tidak ditemukan (Setup Tahap 12 belum dijalankan?).");
                return;
            }

            list.Add(new MutationVisual { mutation = mutation, socket = socket, prefab = prefab, localPosition = Vector3.zero, localEulerAngles = Vector3.zero });
        }

        private static GameObject CreateLimbBreakVfx()
        {
            string materialPath = $"{VfxFolder}/M_VfxChunk.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(RenderShaders.ParticlesUnlit);
                AssetDatabase.CreateAsset(material, materialPath);
            }

            GameObject root = new GameObject("VFX_LimbBreak");
            ParticleSystem system = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.duration = 0.6f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startRotation3D = true;
            main.gravityModifier = 1.6f;
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });

            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);

            // Pecahan kubus (mesh) → kesan "chunky" stilized, lebih terbaca di layar HP daripada billboard.
            ParticleSystemRenderer renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{VfxFolder}/VFX_LimbBreak.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------
        // Pemasangan
        // ------------------------------------------------------------------

        private static int AssignProfiles(UnitRegistry registry, UnitVisualProfile humanoid, UnitVisualProfile alien)
        {
            int count = 0;
            string[] guids = AssetDatabase.FindAssets("t:UnitDefinition");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                UnitDefinition unit = AssetDatabase.LoadAssetAtPath<UnitDefinition>(path);
                if (unit == null || unit.IsDeployable || unit.FootprintSize > 1 || unit.BodyPlan == null)
                {
                    continue; // turret/decoy/boss punya visual sendiri
                }

                bool isAlien = unit == registry.AlienBaseUnit || path.Contains("/Enemies/");
                SerializedObject so = new SerializedObject(unit);
                so.FindProperty("visualProfile").objectReferenceValue = isAlien ? alien : humanoid;
                so.ApplyModifiedPropertiesWithoutUndo();
                count++;
            }

            return count;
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

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
