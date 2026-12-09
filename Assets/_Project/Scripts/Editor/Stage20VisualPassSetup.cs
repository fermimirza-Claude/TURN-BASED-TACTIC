using System.IO;
using TurnBasedTactics.Actions;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.Map;
using TurnBasedTactics.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 20 — Visual Pass 1 (peta, overlay grid, pencahayaan):
    ///  1. Membuat tekstur prosedural (sekali, deterministik):
    ///     - 4 tekstur detail lantai 256 px tileable per biome (Haven rumput-tanah, Wasteland tanah retak,
    ///       Sarang Alien sel organik, Markas pelat logam).
    ///     - 1 atlas decal 512 px (2x2): retakan, rumput/lumut, lendir alien, noda/bekas bakar.
    ///  2. Material aset M_MapFloor (vertex color) & M_MapDecal (vertex color + alpha clip) → varian shader ikut build.
    ///  3. Data biome (tekstur, decal, warna lantai lebih kontras, ambient/min light biome gelap) & waktu
    ///     (senja: matahari lebih tinggi, ambient & kabut lebih terang; min light + rim boost per waktu).
    ///  4. Battle_Test: material peta di MapBuilder + SelectionRingVisual di UnitActionSystem.
    /// Menu: "Setup Tahap 20 (Visual Pass 1)", "Label Debug Dunia (Nyala-Mati)".
    /// </summary>
    [InitializeOnLoad]
    public static class Stage20VisualPassSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage20_done";
        private const string AutoRunSessionKey = "TBT_Stage20SetupAutoRunChecked";
        private const string TextureFolder = "Assets/_Project/Art/Textures/Map";
        private const string MaterialFolder = "Assets/_Project/Art/Materials/Map";
        private const string MapFolder = "Assets/_Project/ScriptableObjects/Map";
        private const string LabelMenu = "Tools/Turn Based Tactics/Label Debug Dunia (Nyala-Mati)";

        private const int FloorSize = 256;
        private const int AtlasSize = 512;

        private enum FloorPattern
        {
            Meadow,
            CrackedEarth,
            Organic,
            MetalPlates
        }

        static Stage20VisualPassSetup()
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

        // ------------------------------------------------------------------
        // Menu
        // ------------------------------------------------------------------

        [MenuItem(LabelMenu)]
        private static void ToggleDebugLabels()
        {
            bool enabled = !EditorPrefs.GetBool(DebugWorldLabels.EditorPrefsKey, false);
            EditorPrefs.SetBool(DebugWorldLabels.EditorPrefsKey, enabled);
            Debug.Log($"[Stage20] Label debug dunia {(enabled ? "NYALA" : "MATI")} (berlaku saat Play berikutnya).");
        }

        [MenuItem(LabelMenu, true)]
        private static bool ToggleDebugLabelsValidate()
        {
            Menu.SetChecked(LabelMenu, EditorPrefs.GetBool(DebugWorldLabels.EditorPrefsKey, false));
            return true;
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 20 (Visual Pass 1)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Directory.CreateDirectory(TextureFolder);
            Directory.CreateDirectory(MaterialFolder);

            // 1. Tekstur
            Texture2D haven = WriteTexture($"{TextureFolder}/T_Floor_Haven.png", GenerateFloor(FloorPattern.Meadow, 11), true);
            Texture2D wasteland = WriteTexture($"{TextureFolder}/T_Floor_Wasteland.png", GenerateFloor(FloorPattern.CrackedEarth, 23), true);
            Texture2D nest = WriteTexture($"{TextureFolder}/T_Floor_AlienNest.png", GenerateFloor(FloorPattern.Organic, 37), true);
            Texture2D playerBase = WriteTexture($"{TextureFolder}/T_Floor_PlayerBase.png", GenerateFloor(FloorPattern.MetalPlates, 41), true);
            Texture2D decals = WriteTexture($"{TextureFolder}/T_Decals_Atlas.png", GenerateDecalAtlas(59), false);

            // 2. Material
            Material floorMaterial = CreateMapMaterial($"{MaterialFolder}/M_MapFloor.mat", haven, false);
            Material decalMaterial = CreateMapMaterial($"{MaterialFolder}/M_MapDecal.mat", decals, true);

            // 3. Data biome & waktu
            ConfigureBiome("BIO_Haven", haven, decals,
                new[] { new Color(0.6f, 0.62f, 0.48f), new Color(0.52f, 0.58f, 0.42f), new Color(0.68f, 0.62f, 0.5f) },
                new Color(0.4f, 0.47f, 0.33f),
                new Vector4(0.25f, 0.55f, 0f, 0.2f),
                new[] { new Color(0.36f, 0.32f, 0.27f), new Color(0.42f, 0.66f, 0.26f), new Color(0.55f, 0.95f, 0.35f), new Color(0.32f, 0.28f, 0.23f) },
                0.24f, Color.black, 0f, 0.14f);
            ConfigureBiome("BIO_Wasteland", wasteland, decals,
                new[] { new Color(0.76f, 0.64f, 0.46f), new Color(0.69f, 0.57f, 0.41f), new Color(0.8f, 0.7f, 0.52f) },
                new Color(0.52f, 0.44f, 0.32f),
                new Vector4(0.55f, 0.15f, 0f, 0.3f),
                new[] { new Color(0.34f, 0.26f, 0.19f), new Color(0.66f, 0.58f, 0.32f), new Color(0.55f, 0.95f, 0.35f), new Color(0.24f, 0.2f, 0.17f) },
                0.22f, new Color(0.1f, 0.08f, 0.05f), 0.42f, 0.16f);
            ConfigureBiome("BIO_AlienNest", nest, decals,
                new[] { new Color(0.42f, 0.32f, 0.46f), new Color(0.36f, 0.28f, 0.4f), new Color(0.46f, 0.38f, 0.33f) },
                new Color(0.24f, 0.18f, 0.26f),
                new Vector4(0.2f, 0.2f, 0.45f, 0.15f),
                new[] { new Color(0.22f, 0.15f, 0.24f), new Color(0.5f, 0.32f, 0.6f), new Color(0.55f, 0.95f, 0.3f), new Color(0.32f, 0.16f, 0.3f) },
                0.28f, new Color(0.06f, 0.04f, 0.07f), 0.36f, 0.18f);
            ConfigureBiome("BIO_PlayerBase", playerBase, decals,
                new[] { new Color(0.6f, 0.63f, 0.68f), new Color(0.53f, 0.56f, 0.61f), new Color(0.66f, 0.68f, 0.72f) },
                new Color(0.32f, 0.34f, 0.38f),
                new Vector4(0.35f, 0f, 0f, 0.65f),
                new[] { new Color(0.3f, 0.32f, 0.35f), new Color(0.4f, 0.6f, 0.3f), new Color(0.55f, 0.95f, 0.35f), new Color(0.16f, 0.16f, 0.18f) },
                0.12f, Color.black, 0f, 0.08f);

            ConfigureTime("TOD_Day", null, null, null, null, null, null, 0.32f, 0f);
            // Senja: matahari 14° → 28° (lantai tidak lagi jatuh ke pita bayangan toon), ambient & kabut lebih terang.
            ConfigureTime("TOD_Dusk", new Vector3(28f, -120f, 0f), 0.95f, new Color(0.62f, 0.52f, 0.56f), new Color(0.78f, 0.54f, 0.46f),
                new Color(0.8f, 0.62f, 0.54f), 0.006f, 0.46f, 0.6f);
            // Malam berkabut: tetap gelap (jarak pandang = gameplay) tapi siluet & lantai masih terbaca.
            ConfigureTime("TOD_Night", null, null, new Color(0.24f, 0.29f, 0.4f), new Color(0.1f, 0.12f, 0.19f),
                new Color(0.17f, 0.21f, 0.31f), 0.02f, 0.38f, 1f);
            AssetDatabase.SaveAssets();

            string floorPath = AssetDatabase.GetAssetPath(floorMaterial);
            string decalPath = AssetDatabase.GetAssetPath(decalMaterial);

            // 4. Scene (catat path SEBELUM OpenScene; referensi aset di memori bisa jadi "fake null" sesudahnya)
            Scene battle = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(floorPath);
            decalMaterial = AssetDatabase.LoadAssetAtPath<Material>(decalPath);

            MapBuilder builder = null;
            UnitActionSystem actionSystem = null;
            foreach (GameObject root in battle.GetRootGameObjects())
            {
                builder = builder != null ? builder : root.GetComponentInChildren<MapBuilder>(true);
                actionSystem = actionSystem != null ? actionSystem : root.GetComponentInChildren<UnitActionSystem>(true);
            }

            if (builder != null)
            {
                SerializedObject so = new SerializedObject(builder);
                so.FindProperty("floorMaterial").objectReferenceValue = floorMaterial;
                so.FindProperty("decalMaterial").objectReferenceValue = decalMaterial;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[Stage20] MapBuilder tidak ditemukan di Battle_Test (jalankan Setup Tahap 18 dulu).");
            }

            if (actionSystem != null && actionSystem.GetComponent<SelectionRingVisual>() == null)
            {
                actionSystem.gameObject.AddComponent<SelectionRingVisual>();
            }

            EditorSceneManager.MarkSceneDirty(battle);
            EditorSceneManager.SaveScene(battle);
            File.WriteAllText(MarkerPath, "Tahap 20 setup selesai.");
            Debug.Log("[Stage20] Selesai: 4 tekstur lantai + atlas decal, M_MapFloor/M_MapDecal, 4 biome & 3 waktu diperbarui, " +
                      $"MapBuilder {(builder != null ? "OK" : "TIDAK ADA")}, cincin seleksi {(actionSystem != null ? "OK" : "TIDAK ADA")}.");
        }

        // ------------------------------------------------------------------
        // Aset
        // ------------------------------------------------------------------

        private static Texture2D WriteTexture(string path, Color32[] pixels, bool tiling)
        {
            int size = Mathf.RoundToInt(Mathf.Sqrt(pixels.Length));
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = tiling ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = tiling ? 2 : 1; // lantai dilihat miring → sedikit anisotropic agar tidak blur di kejauhan
            importer.alphaSource = tiling ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = !tiling;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreateMapMaterial(string path, Texture2D texture, bool alphaClip)
        {
            Shader shader = Shader.Find(RenderShaders.ToonShaderName);
            if (shader == null)
            {
                shader = RenderShaders.Lit;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            SetIfPresent(material, "_UseVertexColor", 1f);
            material.EnableKeyword("_VERTEX_COLOR");
            SetIfPresent(material, "_RimStrength", 0.08f); // lantai: hampir tanpa rim (rim untuk siluet unit)
            SetIfPresent(material, "_AmbientStrength", 0.45f);
            if (alphaClip)
            {
                SetIfPresent(material, "_AlphaClip", 1f);
                SetIfPresent(material, "_Cutoff", 0.5f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                SetIfPresent(material, "_AlphaClip", 0f);
                material.DisableKeyword("_ALPHATEST_ON");
                material.renderQueue = -1;
            }

            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void SetIfPresent(Material material, string property, float value)
        {
            if (material.HasProperty(property))
            {
                material.SetFloat(property, value);
            }
        }

        private static void ConfigureBiome(string asset, Texture2D floor, Texture2D decals, Color[] floorColors, Color ground,
            Vector4 decalWeights, Color[] decalColors, float density, Color ambientBoost, float minLight, float shadeVariation)
        {
            BiomeThemeDefinition biome = AssetDatabase.LoadAssetAtPath<BiomeThemeDefinition>($"{MapFolder}/{asset}.asset");
            if (biome == null)
            {
                Debug.LogWarning($"[Stage20] Biome {asset} tidak ditemukan (jalankan Setup Tahap 18 dulu).");
                return;
            }

            biome.ConfigureVisualPass(floor, decals, decalWeights, decalColors, density, ambientBoost, minLight, shadeVariation);
            SerializedObject so = new SerializedObject(biome);
            SerializedProperty floors = so.FindProperty("floorColors");
            floors.arraySize = floorColors.Length;
            for (int i = 0; i < floorColors.Length; i++)
            {
                floors.GetArrayElementAtIndex(i).colorValue = floorColors[i];
            }

            so.FindProperty("groundColor").colorValue = ground;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(biome);
        }

        /// <summary>Nilai null = biarkan nilai Tahap 18.</summary>
        private static void ConfigureTime(string asset, Vector3? sunEuler, float? sunIntensity, Color? ambient, Color? background,
            Color? fogColor, float? fogDensity, float minLight, float rimBoost)
        {
            TimeOfDayDefinition time = AssetDatabase.LoadAssetAtPath<TimeOfDayDefinition>($"{MapFolder}/{asset}.asset");
            if (time == null)
            {
                Debug.LogWarning($"[Stage20] Waktu {asset} tidak ditemukan (jalankan Setup Tahap 18 dulu).");
                return;
            }

            time.ConfigureReadability(minLight, rimBoost);
            SerializedObject so = new SerializedObject(time);
            if (sunEuler.HasValue) so.FindProperty("sunEuler").vector3Value = sunEuler.Value;
            if (sunIntensity.HasValue) so.FindProperty("sunIntensity").floatValue = sunIntensity.Value;
            if (ambient.HasValue) so.FindProperty("ambientColor").colorValue = ambient.Value;
            if (background.HasValue) so.FindProperty("backgroundColor").colorValue = background.Value;
            if (fogColor.HasValue) so.FindProperty("fogColor").colorValue = fogColor.Value;
            if (fogDensity.HasValue) so.FindProperty("fogDensity").floatValue = fogDensity.Value;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(time);
        }

        // ------------------------------------------------------------------
        // Generator tekstur lantai (tileable: semua noise memakai periode bulat yang membungkus di tepi)
        // ------------------------------------------------------------------

        private static Color32[] GenerateFloor(FloorPattern pattern, int seed)
        {
            int n = FloorSize;
            Color32[] pixels = new Color32[n * n];
            Vector2[] cells = WorleyPoints(pattern == FloorPattern.CrackedEarth ? 5 : 6, seed + 100);
            int cellCount = pattern == FloorPattern.CrackedEarth ? 5 : 6;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n;
                    float v = (y + 0.5f) / n;
                    float fbm = Fbm(u, v, 4, 4, seed);
                    float g;
                    switch (pattern)
                    {
                        case FloorPattern.Meadow:
                        {
                            // Tanah berumput: fBm lembut + bintik rumput/kerikil per piksel.
                            g = 0.82f + 0.18f * fbm;
                            float speck = Hash01(x, y, seed + 7);
                            if (speck < 0.07f) g *= 0.84f;
                            else if (speck > 0.965f) g *= 1.06f;
                            g *= 0.94f + 0.06f * Fbm(u, v, 16, 2, seed + 3);
                            break;
                        }
                        case FloorPattern.CrackedEarth:
                        {
                            // Tanah kering retak: lempeng Worley; retakan = piksel dengan F2 − F1 kecil (dekat batas sel).
                            Worley(u, v, cells, cellCount, out float f1, out float f2);
                            float edge = f2 - f1;
                            g = 0.8f + 0.16f * fbm;
                            g *= 0.95f + 0.07f * Mathf.Clamp01(1f - f1 * cellCount);
                            float crack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 0.022f));
                            g *= Mathf.Lerp(0.5f, 1f, crack);
                            break;
                        }
                        case FloorPattern.Organic:
                        {
                            // Permukaan organik: sel menggembung (terang di tengah sel) + urat gelap di batas sel.
                            Worley(u, v, cells, cellCount, out float f1, out float f2);
                            float bulge = Mathf.Clamp01(1f - f1 * cellCount * 0.9f);
                            g = 0.72f + 0.22f * bulge + 0.08f * fbm;
                            float vein = Mathf.Clamp01((f2 - f1) / 0.03f);
                            g *= Mathf.Lerp(0.62f, 1f, vein);
                            break;
                        }
                        default:
                        {
                            // Pelat logam 2x2 per tekstur (1 pelat = 1 tile): garis sambungan gelap, bevel terang, paku keling.
                            float pu = Mathf.Repeat(u * 2f, 1f);
                            float pv = Mathf.Repeat(v * 2f, 1f);
                            float edgeDist = Mathf.Min(Mathf.Min(pu, 1f - pu), Mathf.Min(pv, 1f - pv));
                            g = 0.86f + 0.08f * Fbm(u * 0.25f + v, v, 8, 3, seed); // goresan halus
                            g *= 0.97f + 0.03f * fbm;
                            if (edgeDist < 0.012f) g *= 0.55f;
                            else if (edgeDist < 0.03f) g *= 1.07f;
                            float cu = Mathf.Min(pu, 1f - pu) - 0.07f;
                            float cv = Mathf.Min(pv, 1f - pv) - 0.07f;
                            float rivet = Mathf.Sqrt(cu * cu + cv * cv);
                            if (rivet < 0.016f) g = Mathf.Max(g, 0.98f);
                            else if (rivet < 0.024f) g *= 0.75f;
                            break;
                        }
                    }

                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255);
                    pixels[y * n + x] = new Color32(b, b, b, 255);
                }
            }

            return pixels;
        }

        // ------------------------------------------------------------------
        // Atlas decal 2x2 (grayscale + alpha). Sel: 0 kiri-bawah retakan, 1 kanan-bawah rumput, 2 kiri-atas lendir,
        // 3 kanan-atas noda. (Sesuai UV di MapBuilder: offset ((k mod 2)·0,5, (k div 2)·0,5).)
        // ------------------------------------------------------------------

        private static Color32[] GenerateDecalAtlas(int seed)
        {
            int n = AtlasSize;
            int cell = n / 2;
            Color32[] pixels = new Color32[n * n];
            float[] value = new float[cell * cell];
            float[] alpha = new float[cell * cell];

            for (int kind = 0; kind < 4; kind++)
            {
                System.Array.Clear(value, 0, value.Length);
                System.Array.Clear(alpha, 0, alpha.Length);
                System.Random random = new System.Random(seed + kind * 97);
                switch (kind)
                {
                    case 0: DrawCrack(value, alpha, cell, random); break;
                    case 1: DrawGrass(value, alpha, cell, random, seed); break;
                    case 2: DrawSlime(value, alpha, cell, random, seed); break;
                    default: DrawStain(value, alpha, cell, random, seed); break;
                }

                int ox = (kind % 2) * cell;
                int oy = (kind / 2) * cell;
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        int i = y * cell + x;
                        byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(value[i] * 255f), 0, 255);
                        byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha[i] * 255f), 0, 255);
                        pixels[(oy + y) * n + ox + x] = new Color32(g, g, g, a);
                    }
                }
            }

            return pixels;
        }

        /// <summary>Retakan bercabang: random walk dari tengah, cabang menipis (radius stempel mengecil).</summary>
        private static void DrawCrack(float[] value, float[] alpha, int size, System.Random random)
        {
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            int branches = 4;
            for (int b = 0; b < branches; b++)
            {
                float angle = b * Mathf.PI * 2f / branches + (float)random.NextDouble() * 0.9f;
                WalkCrack(value, alpha, size, random, center, angle, 3.2f, 34, 1);
            }
        }

        private static void WalkCrack(float[] value, float[] alpha, int size, System.Random random, Vector2 start, float angle,
            float radius, int steps, int depth)
        {
            Vector2 p = start;
            for (int s = 0; s < steps; s++)
            {
                angle += ((float)random.NextDouble() - 0.5f) * 0.7f;
                p += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 3f;
                float r = Mathf.Lerp(radius, 1.1f, s / (float)steps);
                Stamp(value, alpha, size, p, r, 0.35f);
                if (depth > 0 && random.NextDouble() < 0.06)
                {
                    WalkCrack(value, alpha, size, random, p, angle + (random.NextDouble() < 0.5 ? 0.9f : -0.9f), r * 0.8f, steps / 2, depth - 1);
                }
            }
        }

        /// <summary>Petak rumput/lumut: bercak dasar ber-noise + ratusan helai pendek.</summary>
        private static void DrawGrass(float[] value, float[] alpha, int size, System.Random random, int seed)
        {
            float radius = size * 0.36f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - size * 0.5f;
                    float dy = y - size * 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                    float noise = Fbm(x / (float)size, y / (float)size, 4, 3, seed + 5);
                    if (d < 0.55f + 0.45f * noise && Hash01(x, y, seed) > 0.35f)
                    {
                        int i = y * size + x;
                        alpha[i] = 1f;
                        value[i] = 0.65f + 0.25f * noise;
                    }
                }
            }

            for (int blade = 0; blade < 420; blade++)
            {
                float a = (float)random.NextDouble() * Mathf.PI * 2f;
                float r = Mathf.Sqrt((float)random.NextDouble()) * radius * 1.1f;
                Vector2 root = new Vector2(size * 0.5f + Mathf.Cos(a) * r, size * 0.5f + Mathf.Sin(a) * r);
                float bladeAngle = (float)random.NextDouble() * Mathf.PI * 2f;
                float length = 5f + (float)random.NextDouble() * 9f;
                float shade = 0.75f + (float)random.NextDouble() * 0.25f;
                for (float t = 0f; t <= length; t += 1f)
                {
                    Vector2 p = root + new Vector2(Mathf.Cos(bladeAngle), Mathf.Sin(bladeAngle)) * t;
                    Stamp(value, alpha, size, p, Mathf.Lerp(1.6f, 0.7f, t / length), shade);
                }
            }
        }

        /// <summary>Cipratan lendir: gumpalan utama dengan tepi bergelombang, tetesan satelit, kilau di kiri atas.</summary>
        private static void DrawSlime(float[] value, float[] alpha, int size, System.Random random, int seed)
        {
            float radius = size * 0.27f;
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center.x;
                    float dy = y - center.y;
                    float angle = Mathf.Atan2(dy, dx);
                    // Tepi bergelombang: radius dimodulasi sinus beberapa frekuensi (bentuk cipratan).
                    float wobble = 0.8f + 0.12f * Mathf.Sin(angle * 5f + seed) + 0.08f * Mathf.Sin(angle * 11f + seed * 0.3f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / (radius * wobble);
                    if (d < 1f)
                    {
                        int i = y * size + x;
                        alpha[i] = 1f;
                        value[i] = Mathf.Lerp(0.95f, 0.72f, d * d);
                        float hx = dx / radius + 0.35f;
                        float hy = dy / radius - 0.35f;
                        if (hx * hx + hy * hy < 0.05f)
                        {
                            value[i] = 1f; // kilau basah
                        }
                    }
                }
            }

            for (int drop = 0; drop < 10; drop++)
            {
                float a = (float)random.NextDouble() * Mathf.PI * 2f;
                float r = radius * (1.15f + (float)random.NextDouble() * 0.55f);
                Vector2 p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                Stamp(value, alpha, size, p, 3f + (float)random.NextDouble() * 6f, 0.85f);
            }
        }

        /// <summary>Noda/bekas bakar: gumpalan besar bertepi fBm sobek-sobek, gelap di tengah.</summary>
        private static void DrawStain(float[] value, float[] alpha, int size, System.Random random, int seed)
        {
            float radius = size * 0.4f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - size * 0.5f;
                    float dy = y - size * 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                    float noise = Fbm(x / (float)size, y / (float)size, 5, 4, seed + 13);
                    float limit = 0.6f + 0.5f * noise;
                    if (d < limit && !(d > limit * 0.75f && Hash01(x, y, seed + 2) < 0.25f))
                    {
                        int i = y * size + x;
                        alpha[i] = 1f;
                        value[i] = Mathf.Lerp(0.55f, 0.9f, d / limit);
                    }
                }
            }
        }

        /// <summary>Stempel lingkaran (radius r) dengan alpha penuh; nilai mengikuti stempel terakhir.</summary>
        private static void Stamp(float[] value, float[] alpha, int size, Vector2 p, float r, float shade)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(p.x - r - 1));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(p.x + r + 1));
            int minY = Mathf.Max(0, Mathf.FloorToInt(p.y - r - 1));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(p.y + r + 1));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = x + 0.5f - p.x;
                    float dy = y + 0.5f - p.y;
                    float coverage = Mathf.Clamp01(r + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)); // anti-alias 1 px
                    int i = y * size + x;
                    if (coverage > alpha[i])
                    {
                        alpha[i] = coverage;
                        value[i] = shade;
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Noise tileable
        // ------------------------------------------------------------------

        /// <summary>Hash integer → [0,1) (xorshift-multiply), deterministik lintas platform.</summary>
        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>
        /// Value noise tileable dengan periode bulat <paramref name="period"/>: lattice (i mod period, j mod period)
        /// sehingga nilai di u = 1 sama dengan u = 0 → tekstur menyambung tanpa sambungan.
        /// Interpolasi smoothstep 3t² − 2t³ antar 4 titik lattice.
        /// </summary>
        private static float ValueNoise(float u, float v, int period, int seed)
        {
            float x = u * period;
            float y = v * period;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int ix0 = Mod(x0, period);
            int iy0 = Mod(y0, period);
            int ix1 = Mod(x0 + 1, period);
            int iy1 = Mod(y0 + 1, period);
            float a = Hash01(ix0, iy0, seed);
            float b = Hash01(ix1, iy0, seed);
            float c = Hash01(ix0, iy1, seed);
            float d = Hash01(ix1, iy1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>fBm: jumlah oktaf value noise, periode ×2 dan amplitudo ×0,5 per oktaf, dinormalisasi ke [0,1].</summary>
        private static float Fbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float sum = 0f;
            float amplitude = 1f;
            float norm = 0f;
            int period = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(u, v, period, seed + o * 31) * amplitude;
                norm += amplitude;
                amplitude *= 0.5f;
                period *= 2;
            }

            return sum / norm;
        }

        /// <summary>Satu titik acak per sel grid count×count (koordinat UV 0..1).</summary>
        private static Vector2[] WorleyPoints(int count, int seed)
        {
            Vector2[] points = new Vector2[count * count];
            for (int y = 0; y < count; y++)
            {
                for (int x = 0; x < count; x++)
                {
                    points[y * count + x] = new Vector2((x + 0.15f + 0.7f * Hash01(x, y, seed)) / count,
                        (y + 0.15f + 0.7f * Hash01(x, y, seed + 1)) / count);
                }
            }

            return points;
        }

        /// <summary>
        /// Worley/cellular tileable: jarak ke titik sel terdekat (F1) dan kedua terdekat (F2), memeriksa 3x3 sel di sekitar
        /// dengan pembungkusan (titik sel tetangga di luar [0,1) digeser ±1 agar tekstur menyambung).
        /// </summary>
        private static void Worley(float u, float v, Vector2[] points, int count, out float f1, out float f2)
        {
            f1 = float.MaxValue;
            f2 = float.MaxValue;
            int cx = Mathf.FloorToInt(u * count);
            int cy = Mathf.FloorToInt(v * count);
            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    int gx = cx + ox;
                    int gy = cy + oy;
                    Vector2 shift = new Vector2(gx < 0 ? -1f : gx >= count ? 1f : 0f, gy < 0 ? -1f : gy >= count ? 1f : 0f);
                    Vector2 p = points[Mod(gy, count) * count + Mod(gx, count)] + shift;
                    float d = Vector2.Distance(new Vector2(u, v), p);
                    if (d < f1)
                    {
                        f2 = f1;
                        f1 = d;
                    }
                    else if (d < f2)
                    {
                        f2 = d;
                    }
                }
            }
        }

        private static int Mod(int a, int m) => ((a % m) + m) % m;
    }
}
