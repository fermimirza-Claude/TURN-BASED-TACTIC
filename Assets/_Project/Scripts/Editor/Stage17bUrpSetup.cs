#if TBT_URP
using System.Collections.Generic;
using System.IO;
using TurnBasedTactics.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 17b, langkah 2 — migrasi ke URP + gaya toon + post-processing Android.
    /// Hanya dikompilasi setelah UrpInstaller memasang paket URP dan menyalakan define TBT_URP.
    ///
    /// Yang dikerjakan:
    ///  1. Settings/URP: UniversalRendererData (Forward) + UniversalRenderPipelineAsset profil mobile
    ///     (HDR R11G11B10, MSAA off, 1 cascade, shadow distance 40, soft shadow off, SRP Batcher on).
    ///  2. GraphicsSettings.defaultRenderPipeline + setiap Quality level memakai aset itu.
    ///  3. Konversi semua material di Assets/_Project: Standard/Diffuse → TBT/Toon (warna, tekstur, tiling/offset ikut),
    ///     partikel → URP Particles/Unlit. Material Sprites/Default dibiarkan (sudah jalan di URP).
    ///  4. VolumeProfile TBT_PostFX: Tonemapping ACES, Bloom ringan (quarter-res), Color Adjustments, Vignette tipis.
    ///  5. Battle_Test & Geoscape: Global Volume + post-processing di kamera utama.
    ///  6. TBT/Toon dimasukkan ke Always Included Shaders (material runtime dibuat lewat Shader.Find).
    /// Otomatis sekali (penanda .stage17b_done); manual lewat menu.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage17bUrpSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage17b_done";
        private const string AutoRunSessionKey = "TBT_Stage17bAutoRunChecked";
        private const string SettingsFolder = "Assets/_Project/Settings/URP";
        private const string RendererPath = SettingsFolder + "/TBT_URP_Renderer.asset";
        private const string PipelinePath = SettingsFolder + "/TBT_URP_Mobile.asset";
        private const string ProfilePath = SettingsFolder + "/TBT_PostFX.asset";
        private const string MaterialRoot = "Assets/_Project";
        private const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        static Stage17bUrpSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath))
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 17b (URP Toon)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Shader toon = Shader.Find(RenderShaders.ToonShaderName);
            if (toon == null)
            {
                Debug.LogError("[Stage17b] Shader TBT/Toon tidak ditemukan (Assets/_Project/Shaders/TBT_Toon.shader).");
                return;
            }

            EnsureFolder(SettingsFolder);
            UniversalRenderPipelineAsset pipeline = CreatePipeline();
            AssignPipeline(pipeline);
            RenderShaders.ResetCache();

            int converted = ConvertMaterials(toon, out int particles);
            VolumeProfile profile = CreateProfile();
            AddAlwaysIncluded(toon);
            AssetDatabase.SaveAssets();

            string activeScene = SceneManager.GetActiveScene().path;
            int scenes = 0;
            scenes += SetupScene(Stage1SceneSetup.ScenePath, profile) ? 1 : 0;
            scenes += SetupScene(Stage11GeoscapeSetup.GeoscapeScenePath, profile) ? 1 : 0;
            if (!string.IsNullOrEmpty(activeScene) && File.Exists(activeScene))
            {
                EditorSceneManager.OpenScene(activeScene, OpenSceneMode.Single);
            }

            File.WriteAllText(MarkerPath, "Tahap 17b selesai");
            AssetDatabase.Refresh();
            Debug.Log($"[Stage17b] Selesai: URP aktif ({pipeline.name}), {converted} material → TBT/Toon, {particles} material partikel, " +
                      $"PostFX (ACES + Bloom) di {scenes} scene.");
        }

        // ------------------------------------------------------------------
        // Pipeline asset
        // ------------------------------------------------------------------

        private static UniversalRenderPipelineAsset CreatePipeline()
        {
            UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
            }

            SerializedObject rendererSo = new SerializedObject(renderer);
            SetInt(rendererSo, "m_RenderingMode", 0); // 0 = Forward: paling murah untuk 1 cahaya matahari di mobile.
            SerializedProperty post = rendererSo.FindProperty("postProcessData") ?? rendererSo.FindProperty("m_PostProcessData");
            if (post != null && post.objectReferenceValue == null)
            {
                post.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Object>(PostProcessDataPath);
            }

            rendererSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);

            UniversalRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            // Profil mobile. Nama field = nama serialized URP 17 (diset lewat SerializedObject karena sebagian setter internal).
            SerializedObject so = new SerializedObject(pipeline);
            SetBool(so, "m_SupportsHDR", true);              // bloom butuh nilai >1; R11G11B10 = 32-bit, murah.
            SetInt(so, "m_MSAA", 1);                         // tanpa MSAA: hemat bandwidth tile-GPU.
            SetFloat(so, "m_RenderScale", 1f);
            SetBool(so, "m_UseSRPBatcher", true);
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetInt(so, "m_MainLightShadowmapResolution", 1024);
            SetFloat(so, "m_ShadowDistance", 40f);           // kamera taktis ±25-35 m; lebih jauh = shadow map buram.
            SetInt(so, "m_ShadowCascadeCount", 1);
            SetBool(so, "m_SoftShadowsSupported", false);    // bayangan keras cocok gaya toon & lebih murah.
            SetInt(so, "m_AdditionalLightsRenderingMode", 0); // 0 = disabled: game hanya pakai matahari.
            SetBool(so, "m_RequireDepthTexture", false);
            SetBool(so, "m_RequireOpaqueTexture", false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            return pipeline;
        }

        private static void AssignPipeline(UniversalRenderPipelineAsset pipeline)
        {
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }

            QualitySettings.SetQualityLevel(current, false);
        }

        // ------------------------------------------------------------------
        // Material
        // ------------------------------------------------------------------

        private static int ConvertMaterials(Shader toon, out int particles)
        {
            Shader particleShader = Shader.Find(RenderShaders.UrpParticlesUnlitName);
            int converted = 0;
            particles = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MaterialRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader == null)
                {
                    continue;
                }

                string shaderName = material.shader.name;
                if (shaderName == "Standard" || shaderName == "Diffuse" || shaderName == "Legacy Shaders/Diffuse")
                {
                    // Baca properti Built-in SEBELUM mengganti shader (nama properti berbeda: _Color/_MainTex → _BaseColor/_BaseMap).
                    Color color = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                    Texture texture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
                    Vector2 scale = material.HasProperty("_MainTex") ? material.GetTextureScale("_MainTex") : Vector2.one;
                    Vector2 offset = material.HasProperty("_MainTex") ? material.GetTextureOffset("_MainTex") : Vector2.zero;

                    material.shader = toon;
                    material.SetColor("_BaseColor", color);
                    material.SetTexture("_BaseMap", texture);
                    material.SetTextureScale("_BaseMap", scale);
                    material.SetTextureOffset("_BaseMap", offset);
                    material.enableInstancing = true;
                    EditorUtility.SetDirty(material);
                    converted++;
                }
                else if (particleShader != null && (shaderName == "Particles/Standard Unlit" || shaderName == "Unlit/Color"))
                {
                    Color color = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                    material.shader = particleShader;
                    material.SetColor("_BaseColor", color);
                    EditorUtility.SetDirty(material);
                    particles++;
                }
            }

            return converted;
        }

        // ------------------------------------------------------------------
        // Post-processing
        // ------------------------------------------------------------------

        private static VolumeProfile CreateProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            // ACES: kontras filmis + highlight tidak "terbakar" — penting setelah bloom.
            Tonemapping tonemapping = GetOrAdd<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            // Bloom ringan: hanya piksel > ~1.1 (rim/emisi terang), resolusi seperempat = murah di Android.
            Bloom bloom = GetOrAdd<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.55f);
            bloom.highQualityFiltering.Override(false);
            bloom.downscale.Override(BloomDownscaleMode.Quarter);

            // ACES menggelapkan & menurunkan saturasi → kompensasi sedikit agar warna palet tetap "cartoon".
            ColorAdjustments adjustments = GetOrAdd<ColorAdjustments>(profile);
            adjustments.postExposure.Override(0.15f);
            adjustments.saturation.Override(12f);
            adjustments.contrast.Override(5f);

            Vignette vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.4f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component))
            {
                return component;
            }

            component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            // Komponen harus jadi sub-aset profil, kalau tidak hilang saat Editor ditutup.
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        private static bool SetupScene(string scenePath, VolumeProfile profile)
        {
            if (!File.Exists(scenePath))
            {
                return false;
            }

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath); // referensi baru setelah OpenScene.

            Volume volume = null;
            List<Camera> cameras = new List<Camera>(2);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                volume = volume != null ? volume : root.GetComponentInChildren<Volume>(true);
                cameras.AddRange(root.GetComponentsInChildren<Camera>(true));
            }

            if (volume == null)
            {
                volume = new GameObject("PostFX Volume").AddComponent<Volume>();
            }

            volume.isGlobal = true;
            volume.priority = 0f;
            volume.sharedProfile = profile;

            foreach (Camera camera in cameras)
            {
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.None; // FXAA bisa dinyalakan di HP kelas atas.
                data.renderShadows = true;
                EditorUtility.SetDirty(data);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return true;
        }

        // ------------------------------------------------------------------
        // Utilitas
        // ------------------------------------------------------------------

        private static void AddAlwaysIncluded(Shader shader)
        {
            Object[] settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (settings == null || settings.Length == 0)
            {
                return;
            }

            SerializedObject so = new SerializedObject(settings[0]);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null)
            {
                return;
            }

            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                {
                    return;
                }
            }

            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBool(SerializedObject so, string name, bool value)
        {
            SerializedProperty property = so.FindProperty(name);
            if (property != null)
            {
                property.boolValue = value;
            }
            else
            {
                Debug.LogWarning("[Stage17b] Field URP tidak ditemukan: " + name);
            }
        }

        private static void SetInt(SerializedObject so, string name, int value)
        {
            SerializedProperty property = so.FindProperty(name);
            if (property != null)
            {
                property.intValue = value;
            }
            else
            {
                Debug.LogWarning("[Stage17b] Field URP tidak ditemukan: " + name);
            }
        }

        private static void SetFloat(SerializedObject so, string name, float value)
        {
            SerializedProperty property = so.FindProperty(name);
            if (property != null)
            {
                property.floatValue = value;
            }
            else
            {
                Debug.LogWarning("[Stage17b] Field URP tidak ditemukan: " + name);
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
#endif
