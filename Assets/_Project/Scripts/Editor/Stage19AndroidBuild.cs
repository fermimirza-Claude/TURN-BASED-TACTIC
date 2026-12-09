using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 19 — build Android.
    ///
    /// Menu:
    ///  - "Setup Tahap 19 (Android)": Player Settings Android + daftar scene build, lalu cek modul Android Build Support.
    ///  - "Build APK (Development)": APK dengan Development Build + Autoconnect Profiler (overlay FPS/RAM aktif).
    ///  - "Build APK (Release)": APK rilis (debug keystore bawaan Unity; ganti keystore sendiri sebelum Play Store).
    /// Hasil di &lt;proyek&gt;/Builds/Android/, ringkasan di Logs/BuildReport.txt.
    ///
    /// Pilihan setting (trade-off Android):
    ///  - IL2CPP + ARM64 saja: wajib Play Store (64-bit), lebih cepat dari Mono; build lebih lama.
    ///  - Vulkan dulu, fallback OpenGLES3: Vulkan lebih hemat CPU di HP baru, GLES3 untuk HP lama/driver bermasalah.
    ///  - Landscape kiri/kanan saja: HUD dirancang 1920x1080 landscape.
    ///  - minSdk 26 (Android 8): >97% perangkat aktif, Vulkan stabil.
    ///  - Managed stripping Medium + Strip Engine Code; link.xml menjaga Assembly-CSharp utuh (Tahap 19 optimasi ukuran).
    /// </summary>
    public static class Stage19AndroidBuild
    {
        private const string OutputFolder = "Builds/Android";
        private const string ReportPath = "Logs/BuildReport.txt";
        private const string ApplicationId = "com.tbt.turnbasedtactics";
        private static readonly string[] Scenes =
        {
            Stage11GeoscapeSetup.GeoscapeScenePath, // index 0: layar awal kampanye
            Stage1SceneSetup.ScenePath
        };

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 19 (Android)")]
        public static void Setup()
        {
            NamedBuildTarget android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "TBT";
            PlayerSettings.productName = "Turn Based Tactics";
            PlayerSettings.SetApplicationIdentifier(android, ApplicationId);
            PlayerSettings.bundleVersion = "0.19.0";
            PlayerSettings.Android.bundleVersionCode = 19;

            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)26;
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Medium); // + link.xml (Stage19bSizeOptimizer)
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.SetIl2CppCodeGeneration(android, Il2CppCodeGeneration.OptimizeSize);

            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.Android.renderOutsideSafeArea = true; // SafeAreaFitter menjaga HUD dari notch
            PlayerSettings.runInBackground = false;              // hemat baterai saat app di belakang

            EditorBuildSettings.scenes = System.Array.ConvertAll(Scenes, path => new EditorBuildSettingsScene(path, true));
            AssetDatabase.SaveAssets();

            bool supported = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android);
            Debug.Log($"[Stage19] Player Settings Android diterapkan ({ApplicationId}, IL2CPP ARM64, Vulkan+GLES3, minSdk 26, landscape). " +
                      $"Scene build: {Scenes.Length}. Modul Android Build Support: {(supported ? "TERPASANG" : "BELUM ADA — pasang lewat Unity Hub > Installs > Add Modules > Android Build Support (+ SDK/NDK, OpenJDK)")}.");
        }

        [MenuItem("Tools/Turn Based Tactics/Build APK (Development)")]
        private static void BuildDevelopment()
        {
            Build(true);
        }

        [MenuItem("Tools/Turn Based Tactics/Build APK (Release)")]
        private static void BuildRelease()
        {
            Build(false);
        }

        private static void Build(bool development)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Debug.LogError("[Build] Modul Android Build Support belum terpasang (Unity Hub > Installs > Add Modules).");
                return;
            }

            Setup();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                // Pindah target sekali (impor ulang tekstur ke ASTC); build berikutnya jauh lebih cepat.
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }

            EditorUserBuildSettings.buildAppBundle = false; // APK untuk dipasang langsung; AAB nanti untuk Play Store
            Directory.CreateDirectory(OutputFolder);
            string path = $"{OutputFolder}/TBT_{(development ? "dev" : "release")}.apk";

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = path,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = development ? BuildOptions.Development | BuildOptions.ConnectWithProfiler : BuildOptions.None
            };

            Debug.Log($"[Build] Mulai build {(development ? "Development" : "Release")} → {path} (build IL2CPP pertama bisa 10-20 menit).");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            WriteReport(report, path);
        }

        private static void WriteReport(BuildReport report, string path)
        {
            BuildSummary summary = report.summary;
            // summary.totalSize = total data SEBELUM dikemas (termasuk simbol native IL2CPP yang tidak masuk APK),
            // jadi bisa ratusan MB. Ukuran yang dipasang di HP = ukuran file APK di disk.
            float apkMb = File.Exists(path) ? new FileInfo(path).Length / (1024f * 1024f) : 0f;
            StringBuilder text = new StringBuilder(1024);
            text.AppendLine($"Hasil: {summary.result}");
            text.AppendLine($"File: {path}");
            text.AppendLine($"Ukuran APK: {apkMb:F1} MB (data build sebelum dikemas: {summary.totalSize / (1024f * 1024f):F1} MB)");
            text.AppendLine($"Waktu: {summary.totalTime.TotalMinutes:F1} menit");
            text.AppendLine($"Error: {summary.totalErrors}, Warning: {summary.totalWarnings}");
            text.AppendLine();
            text.AppendLine("Langkah:");
            foreach (BuildStep step in report.steps)
            {
                text.AppendLine($"  {step.duration.TotalSeconds,7:F1} s  {step.name}");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, text.ToString());

            string line = $"[Build] SELESAI: {summary.result}, APK {apkMb:F1} MB, {summary.totalTime.TotalMinutes:F1} menit, error {summary.totalErrors}. Detail: {ReportPath}";
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(line);
            }
            else
            {
                Debug.LogError(line);
            }
        }
    }
}
