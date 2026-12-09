using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if TBT_URP
using UnityEngine.Rendering.Universal;
#endif

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Preset grafis Android (Tahap 19): RENDAH / SEDANG / TINGGI, disimpan di PlayerPrefs.
    ///
    /// | Preset  | Render scale | Bayangan      | HDR + Bloom | MSAA | FPS target |
    /// |---------|--------------|---------------|-------------|------|------------|
    /// | LOW     | 0.7          | mati          | mati        | mati | 30         |
    /// | MED     | 0.85         | 25 m          | aktif       | 2x   | 30         |
    /// | HIGH    | 1.0          | 40 m          | aktif       | 4x   | 60         |
    ///
    /// Game berbasis giliran: 30 FPS sudah mulus untuk kamera & animasi, dan menghemat baterai/panas. Render scale
    /// adalah tuas terbesar di GPU mobile (fill-rate), HUD uGUI tetap tajam karena dirender di resolusi penuh.
    ///
    /// Pertama kali dijalankan, preset dipilih dari RAM perangkat (≤3 GB rendah, ≤6 GB sedang, sisanya tinggi).
    /// Pipeline asset di-<see cref="UnityEngine.Object.Instantiate(UnityEngine.Object)"/> sekali saat runtime supaya
    /// perubahan tidak menulis balik ke file aset di Editor. Volume profile juga memakai salinan (Volume.profile).
    /// </summary>
    public static class GraphicsQuality
    {
        public const int Low = 0;
        public const int Medium = 1;
        public const int High = 2;
        private const string PrefsKey = "TBT_GraphicsQuality";
        private static readonly string[] Names = { "LOW", "MED", "HIGH" };

        private static readonly float[] RenderScales = { 0.7f, 0.85f, 1f };
        private static readonly float[] ShadowDistances = { 0f, 25f, 40f };
        private static readonly bool[] PostEffects = { false, true, true };
        private static readonly int[] FrameRates = { 30, 30, 60 };
        // Tahap 20 Pass 4: MSAA menghaluskan tepi bergerigi model low-poly (tampak "pecah" tanpa AA).
        // GPU tile-based Android me-resolve MSAA di memori on-chip → 4x di HIGH relatif murah; LOW tanpa AA.
        private static readonly int[] MsaaSamples = { 1, 2, 4 };

        private static int level = -1;
#if TBT_URP
        private static UniversalRenderPipelineAsset runtimeAsset;
#endif

        public static event Action<int> OnChanged;

        public static int Level => level;
        public static string LevelName => Names[Mathf.Clamp(level, 0, Names.Length - 1)];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            level = -1;
#if TBT_URP
            runtimeAsset = null;
#endif
            int saved = PlayerPrefs.GetInt(PrefsKey, -1);
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            Apply(saved >= 0 ? saved : DetectDefault(), false);
        }

        /// <summary>Preset awal dari RAM perangkat (MB). Di Editor selalu TINGGI.</summary>
        public static int DetectDefault()
        {
            if (Application.isEditor)
            {
                return High;
            }

            int memory = SystemInfo.systemMemorySize;
            return memory <= 3072 ? Low : memory <= 6144 ? Medium : High;
        }

        /// <summary>Ganti ke preset berikutnya (tombol GFX di HUD).</summary>
        public static void Cycle()
        {
            Apply((level + 1) % Names.Length, true);
        }

        public static void Apply(int newLevel, bool save)
        {
            level = Mathf.Clamp(newLevel, Low, High);
            Application.targetFrameRate = FrameRates[level];
            QualitySettings.vSyncCount = 0; // Android mengabaikan vSync; targetFrameRate yang berlaku

#if TBT_URP
            UniversalRenderPipelineAsset asset = RuntimeAsset();
            if (asset != null)
            {
                asset.renderScale = RenderScales[level];
                asset.shadowDistance = ShadowDistances[level];
                asset.supportsHDR = PostEffects[level];
                asset.msaaSampleCount = MsaaSamples[level];
                Debug.Log($"[GFX] {Names[level]}: render scale {asset.renderScale:0.##}, MSAA {asset.msaaSampleCount}x, " +
                          $"bayangan {asset.shadowDistance:0} m, HDR/bloom {(asset.supportsHDR ? "on" : "off")}, {FrameRates[level]} FPS.");
            }
#endif
            ApplyToScene();

            if (save)
            {
                PlayerPrefs.SetInt(PrefsKey, level);
                PlayerPrefs.Save();
            }

            OnChanged?.Invoke(level);
        }

#if TBT_URP
        private static UniversalRenderPipelineAsset RuntimeAsset()
        {
            if (runtimeAsset != null)
            {
                return runtimeAsset;
            }

            UniversalRenderPipelineAsset source = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (source == null)
            {
                return null;
            }

            runtimeAsset = UnityEngine.Object.Instantiate(source);
            runtimeAsset.name = source.name + " (Runtime)";
            RenderPipelineAsset original = QualitySettings.renderPipeline;
            QualitySettings.renderPipeline = runtimeAsset; // override level kualitas aktif; file aset tidak berubah
#if UNITY_EDITOR
            // Di Editor QualitySettings ikut tersimpan: kembalikan aset asli saat keluar Play Mode.
            Application.quitting += () => QualitySettings.renderPipeline = original;
#endif
            return runtimeAsset;
        }
#endif

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyToScene();
        }

        /// <summary>Nyalakan/matikan post-processing di Volume scene aktif dan kamera utama.</summary>
        private static void ApplyToScene()
        {
#if TBT_URP
            bool post = PostEffects[Mathf.Clamp(level, 0, PostEffects.Length - 1)];
            Volume volume = UnityEngine.Object.FindAnyObjectByType<Volume>();
            if (volume != null && volume.sharedProfile != null)
            {
                // Volume.profile membuat salinan per-instance → aset TBT_PostFX tidak ikut berubah.
                if (volume.profile.TryGet(out Bloom bloom))
                {
                    bloom.active = post;
                }

                if (volume.profile.TryGet(out Vignette vignette))
                {
                    vignette.active = post;
                }
            }

            Camera camera = Camera.main;
            if (camera != null)
            {
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true; // ACES tetap (murah)
            }
#endif
        }
    }
}
