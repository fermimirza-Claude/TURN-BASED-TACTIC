using System.IO;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Map;
using TurnBasedTactics.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if TBT_URP
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#endif
using Object = UnityEngine.Object;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 20 Pass 2 — tampilan siap rilis (UI gelap taktis, aset low-poly, grid & cahaya):
    ///  1. Material aset M_MapProp (TBT/Toon + vertex color, putih, GPU instancing) untuk model prosedural & tebing.
    ///  2. Color grading per biome (data BiomeThemeDefinition → Volume runtime di MapBuilder).
    ///  3. Battle_Test: MapBuilder.propMaterial; GridSystemVisual: isian tile penuh (tileScale 1) & transparan
    ///     (tanpa garis hitam tebal), penanda sudut 18%; matahari Soft Shadows.
    ///  4. URP: soft shadow aktif (kualitas rendah = 4 tap PCF, murah di mobile); bloom TBT_PostFX threshold 0,9 / 0,45.
    /// Menu: "Setup Tahap 20b (UI & Aset)". Auto-run sekali bila marker belum ada.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage20bCommercialSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage20b_done";
        private const string AutoRunSessionKey = "TBT_Stage20bSetupAutoRunChecked";
        private const string MaterialPath = "Assets/_Project/Art/Materials/Map/M_MapProp.mat";
        private const string MapFolder = "Assets/_Project/ScriptableObjects/Map";
        private const string PipelinePath = "Assets/_Project/Settings/URP/TBT_URP_Mobile.asset";
        private const string ProfilePath = "Assets/_Project/Settings/URP/TBT_PostFX.asset";

        static Stage20bCommercialSetup()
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

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 20b (UI & Aset)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));

            // 1. Material prop
            Material prop = CreatePropMaterial();
            string propPath = AssetDatabase.GetAssetPath(prop);

            // 2. Color grading per biome: (filter, saturasi, kontras, eksposur). Nilai dasar profil = sat 12, kontras 5, eksp 0,15.
            ConfigureGrading("BIO_Haven", new Color(1f, 0.98f, 0.93f), 14f, 8f, 0.18f);       // hangat, segar
            ConfigureGrading("BIO_Wasteland", new Color(1f, 0.92f, 0.8f), 2f, 10f, 0.28f);    // debu oranye, sedikit pudar
            ConfigureGrading("BIO_AlienNest", new Color(0.94f, 0.88f, 1f), 18f, 12f, 0.25f);  // ungu asing, kontras tinggi
            ConfigureGrading("BIO_PlayerBase", new Color(0.92f, 0.97f, 1f), 6f, 7f, 0.15f);   // biru dingin militer
            AssetDatabase.SaveAssets();

            // 3. URP & post
            string urp = ConfigureUrp();

            // 4. Scene
            Scene battle = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            prop = AssetDatabase.LoadAssetAtPath<Material>(propPath); // referensi baru setelah OpenScene

            MapBuilder builder = null;
            GridSystemVisual grid = null;
            Light sun = null;
            foreach (GameObject root in battle.GetRootGameObjects())
            {
                builder = builder != null ? builder : root.GetComponentInChildren<MapBuilder>(true);
                grid = grid != null ? grid : root.GetComponentInChildren<GridSystemVisual>(true);
                if (sun == null)
                {
                    foreach (Light light in root.GetComponentsInChildren<Light>(true))
                    {
                        if (light.type == LightType.Directional)
                        {
                            sun = light;
                            break;
                        }
                    }
                }
            }

            if (builder != null)
            {
                SerializedObject so = new SerializedObject(builder);
                so.FindProperty("propMaterial").objectReferenceValue = prop;
                so.FindProperty("proceduralProps").boolValue = true;
                so.FindProperty("buildCliffs").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (grid != null)
            {
                // Garis hitam tebal = celah antar isian (tileScale 0,92) di atas lantai. Isian penuh + transparan,
                // batas tile cukup ditandai tanda sudut tipis (GridCornerTicks).
                SerializedObject so = new SerializedObject(grid);
                so.FindProperty("tileScale").floatValue = 1f;
                SetAlpha(so, "walkableFill", 0f);
                SetAlpha(so, "obstacleFill", 0f);
                SetAlpha(so, "occupiedFill", 0.12f);
                so.FindProperty("cornerTicks").boolValue = true;
                so.FindProperty("cornerTickColor").colorValue = new Color(1f, 1f, 1f, 0.18f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (sun != null)
            {
                sun.shadows = LightShadows.Soft;
                EditorUtility.SetDirty(sun);
            }

            EditorSceneManager.MarkSceneDirty(battle);
            EditorSceneManager.SaveScene(battle);
            File.WriteAllText(MarkerPath, "Tahap 20b setup selesai.");
            AssetDatabase.Refresh();

            Debug.Log($"[Stage20b] Selesai: M_MapProp, grading 4 biome, {urp}, MapBuilder {(builder != null ? "OK" : "TIDAK ADA")}, " +
                      $"grid {(grid != null ? "OK" : "TIDAK ADA")}, matahari {(sun != null ? "Soft" : "TIDAK ADA")}. " +
                      $"Tris prop: karung {ProceduralProps.TriangleCount(ProceduralProps.Kind.Sandbag, 2f)}, " +
                      $"barrier {ProceduralProps.TriangleCount(ProceduralProps.Kind.Barrier, 2f)}, " +
                      $"dinding {ProceduralProps.TriangleCount(ProceduralProps.Kind.ConcreteWall, 2f)}, " +
                      $"kontainer {ProceduralProps.TriangleCount(ProceduralProps.Kind.ContainerRed, 2f)}, " +
                      $"tong {ProceduralProps.TriangleCount(ProceduralProps.Kind.Barrel, 2f)}, " +
                      $"batu {ProceduralProps.TriangleCount(ProceduralProps.Kind.Rock, 2f)}.");
        }

        private static Material CreatePropMaterial()
        {
            Shader shader = Shader.Find(RenderShaders.ToonShaderName);
            if (shader == null)
            {
                shader = RenderShaders.Lit;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            SetIfPresent(material, "_UseVertexColor", 1f);
            material.EnableKeyword("_VERTEX_COLOR");
            SetIfPresent(material, "_RimStrength", 0.18f);
            SetIfPresent(material, "_AmbientStrength", 0.5f);
            SetIfPresent(material, "_AlphaClip", 0f);
            material.DisableKeyword("_ALPHATEST_ON");
            material.enableInstancing = true; // semua prop berbagi mesh per jenis → GPU instancing bila SRP Batcher mati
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

        private static void SetAlpha(SerializedObject so, string property, float alpha)
        {
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                return;
            }

            Color c = p.colorValue;
            c.a = alpha;
            p.colorValue = c;
        }

        private static void ConfigureGrading(string asset, Color filter, float saturation, float contrast, float exposure)
        {
            BiomeThemeDefinition biome = AssetDatabase.LoadAssetAtPath<BiomeThemeDefinition>($"{MapFolder}/{asset}.asset");
            if (biome == null)
            {
                Debug.LogWarning($"[Stage20b] {asset} tidak ditemukan.");
                return;
            }

            biome.ConfigureGrading(filter, saturation, contrast, exposure);
            EditorUtility.SetDirty(biome);
        }

        /// <summary>Soft shadow URP (kualitas rendah) + bloom ringan. Mengembalikan ringkasan untuk log.</summary>
        private static string ConfigureUrp()
        {
#if TBT_URP
            string result = "URP";
            // Dimuat sebagai Object biasa: field soft shadow URP bersifat internal/serialized, cukup lewat SerializedObject.
            Object pipeline = AssetDatabase.LoadMainAssetAtPath(PipelinePath);
            if (pipeline != null)
            {
                SerializedObject so = new SerializedObject(pipeline);
                SerializedProperty soft = so.FindProperty("m_SoftShadowsSupported");
                if (soft != null)
                {
                    soft.boolValue = true;
                }

                // 1 = Low (4 tap) — cukup halus pada resolusi HP, jauh lebih murah dari Medium/High.
                SerializedProperty quality = so.FindProperty("m_SoftShadowQuality");
                if (quality != null)
                {
                    quality.intValue = 1;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pipeline);
                result += soft != null ? " soft shadow ON" : " (properti soft shadow tidak ditemukan)";
            }

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile != null && profile.TryGet(out Bloom bloom))
            {
                bloom.threshold.Override(0.9f);
                bloom.intensity.Override(0.45f);
                bloom.scatter.Override(0.6f);
                EditorUtility.SetDirty(bloom);
                EditorUtility.SetDirty(profile);
                result += ", bloom 0,9/0,45";
            }

            AssetDatabase.SaveAssets();
            return result;
#else
            return "URP tidak aktif (lewati soft shadow/bloom)";
#endif
        }
    }
}
