using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 19 — optimasi ukuran build Android.
    /// Menu: Tools > Turn Based Tactics > Optimasi Ukuran Android (Audit + Terapkan)
    ///   1. Audit: file terbesar di Assets + per kategori → Logs/SizeAudit.txt.
    ///   2. Re-import semua tekstur/model/audio di Assets/_Project supaya <see cref="AndroidImportRules"/> berlaku.
    ///   3. Player Settings: ARM64 + IL2CPP, Managed Stripping Medium (+ link.xml pengaman), Strip Engine Code,
    ///      buang komponen mesh yang tidak dipakai, IL2CPP "Optimize Size".
    /// Pemangkasan varian shader berjalan otomatis setiap build lewat <see cref="ShaderVariantStripper"/>.
    /// </summary>
    public static class Stage19bSizeOptimizer
    {
        private const string ReportPath = "Logs/SizeAudit.txt";
        private const string LinkXmlPath = "Assets/_Project/link.xml";

        [MenuItem("Tools/Turn Based Tactics/Optimasi Ukuran Android (Audit + Terapkan)")]
        public static void Run()
        {
            var report = new StringBuilder(8192);
            report.AppendLine("Audit & optimasi ukuran Android — " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            AuditAssets(report);
            int reimported = ReimportProjectAssets(report);
            ApplyPlayerSettings(report);
            EnsureLinkXml(report);

            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, report.ToString());
            Debug.Log($"[SizeOpt] SELESAI: {reimported} aset di-import ulang dengan aturan Android, Player Settings diperbarui. Detail: {ReportPath}");
        }

        // ------------------------------------------------------------------
        // 1. Audit
        // ------------------------------------------------------------------

        private static void AuditAssets(StringBuilder report)
        {
            var files = Directory.GetFiles("Assets", "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".meta"))
                .Select(f => new FileInfo(f))
                .ToList();
            long total = files.Sum(f => f.Length);
            report.AppendLine().AppendLine($"== Assets di disk: {files.Count} file, {total / 1024f:F0} KB (sebelum build)");

            report.AppendLine("-- Per folder (2 level di bawah Assets):");
            foreach (var group in files.GroupBy(f => FolderKey(f.FullName)).OrderByDescending(g => g.Sum(f => f.Length)).Take(12))
            {
                report.AppendLine($"  {group.Sum(f => f.Length) / 1024f,8:F1} KB  {group.Key}");
            }

            report.AppendLine("-- 15 file terbesar:");
            foreach (FileInfo file in files.OrderByDescending(f => f.Length).Take(15))
            {
                report.AppendLine($"  {file.Length / 1024f,8:F1} KB  {Relative(file.FullName)}");
            }

            // Ukuran di disk ≠ ukuran di build (PNG 2 KB bisa jadi 256 KB RGBA di build). Tampilkan ukuran runtime tekstur.
            report.AppendLine("-- Tekstur di _Project (ukuran setelah import, platform aktif):");
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null)
                {
                    long bytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
                    report.AppendLine($"  {bytes / 1024f,8:F1} KB  {path}  {texture.width}x{texture.height} {texture.format}");
                }
            }
        }

        private static string Relative(string fullPath)
        {
            string root = Path.GetFullPath(".") + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(root) ? fullPath.Substring(root.Length).Replace('\\', '/') : fullPath;
        }

        private static string FolderKey(string fullPath)
        {
            string[] parts = Relative(fullPath).Split('/');
            return parts.Length > 3 ? string.Join("/", parts, 0, 3) : string.Join("/", parts, 0, parts.Length - 1);
        }

        // ------------------------------------------------------------------
        // 2. Re-import dengan aturan Android
        // ------------------------------------------------------------------

        private static int ReimportProjectAssets(StringBuilder report)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture t:Model t:AudioClip", new[] { "Assets/_Project" });
            var paths = new HashSet<string>(guids.Select(AssetDatabase.GUIDToAssetPath));
            report.AppendLine().AppendLine($"== Re-import {paths.Count} aset (tekstur/model/audio) dengan AndroidImportRules:");
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in paths)
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            foreach (string path in paths.OrderBy(p => p))
            {
                report.AppendLine("  " + AndroidImportRules.Describe(path));
            }

            return paths.Count;
        }

        // ------------------------------------------------------------------
        // 3. Player Settings
        // ------------------------------------------------------------------

        private static void ApplyPlayerSettings(StringBuilder report)
        {
            NamedBuildTarget android = NamedBuildTarget.Android;
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;          // ARMv7 mati
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Medium);
            PlayerSettings.stripEngineCode = true;                                         // modul engine yang tak dipakai dibuang
            PlayerSettings.stripUnusedMeshComponents = true;                               // "Optimize Mesh Data"
            PlayerSettings.SetIl2CppCodeGeneration(android, Il2CppCodeGeneration.OptimizeSize);
            AssetDatabase.SaveAssets();

            report.AppendLine().AppendLine("== Player Settings Android:");
            report.AppendLine("  Scripting Backend IL2CPP, arsitektur ARM64 saja (ARMv7 nonaktif)");
            report.AppendLine("  Managed Stripping Level: Medium (+ link.xml menjaga Assembly-CSharp utuh)");
            report.AppendLine("  Strip Engine Code: ON, Optimize Mesh Data: ON, IL2CPP Code Generation: Optimize Size");
            report.AppendLine("  Varian shader: URP memangkas fitur yang mati di TBT_URP_Mobile (additional lights, soft shadow, HDR...);");
            report.AppendLine("  ShaderVariantStripper membuang varian DEBUG_DISPLAY (Rendering Debugger) di build Release.");
        }

        /// <summary>
        /// Stripping Medium memakai analisis statis; kode yang hanya dipanggil lewat refleksi (RuntimeInitializeOnLoadMethod,
        /// SerializeReference, JsonUtility pada tipe yang tak pernah di-new) bisa ikut terbuang. link.xml menjaga SELURUH
        /// assembly game (Assembly-CSharp) tetap utuh; stripping tetap berjalan pada UnityEngine/.NET yang memang besar.
        /// </summary>
        private static void EnsureLinkXml(StringBuilder report)
        {
            const string content =
                "<!-- Tahap 19: Managed Stripping Medium. Kode game dijaga utuh; hanya library engine/.NET yang dipangkas. -->\n" +
                "<linker>\n" +
                "  <assembly fullname=\"Assembly-CSharp\" preserve=\"all\"/>\n" +
                "  <assembly fullname=\"UnityEngine.UI\" preserve=\"all\"/>\n" +
                "</linker>\n";
            if (!File.Exists(LinkXmlPath) || File.ReadAllText(LinkXmlPath) != content)
            {
                File.WriteAllText(LinkXmlPath, content);
                AssetDatabase.ImportAsset(LinkXmlPath);
            }

            report.AppendLine("  link.xml: " + LinkXmlPath);
        }
    }

    /// <summary>
    /// Aturan import Android untuk aset di Assets/_Project (berlaku juga untuk aset baru yang Fermi tambahkan nanti).
    ///
    /// Tekstur (override platform Android):
    ///  - Palet warna (folder Palette): ASTC 4x4. Sel palet 16x16 px = tepat 4x4 blok ASTC 4x4 berwarna tunggal,
    ///    jadi warnanya identik dengan aslinya (blok 6x6/8x8 akan melintasi batas sel → warna tetangga bocor).
    ///  - UI / Sprite: ASTC 6x6, max 1024, mipmap OFF (UI selalu tampil 1:1, mip hanya buang 33% memori).
    ///  - Lingkungan (Environment/Terrain/Map/Tiles/Biome): ASTC 8x8, max 1024.
    ///  - Prop kecil / placeholder: ASTC 8x8, max 512.  VFX: ASTC 6x6, max 512 (gradasi alpha butuh blok lebih kecil).
    ///  - Lainnya (karakter, senjata, hero): ASTC 6x6, max 1024.
    ///  - Read/Write OFF (tidak ada script yang membaca piksel tekstur import saat runtime).
    /// Model: Mesh Compression Medium, Read/Write OFF (mesh prosedural dibuat lewat kode, bukan dari FBX),
    ///        Animation Compression Optimal, tanpa kamera/lampu dari FBX.
    /// Audio: Vorbis kualitas 60%. BGM (folder Music/BGM atau nama BGM_*) = Streaming (RAM kecil);
    ///        SFX = Decompress On Load (pendek, tanpa biaya CPU dekode saat diputar).
    /// </summary>
    public class AndroidImportRules : AssetPostprocessor
    {
        private const string Root = "Assets/_Project/";
        private const string Android = "Android";

        private static bool Applies(string path) => path.StartsWith(Root);

        private static bool PathHas(string path, params string[] folders)
        {
            string lower = path.ToLowerInvariant();
            return folders.Any(f => lower.Contains("/" + f + "/"));
        }

        private void OnPreprocessTexture()
        {
            if (!Applies(assetPath))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            Rule(assetPath, importer.textureType, out TextureImporterFormat format, out int maxSize, out bool noMips);
            importer.isReadable = false;
            if (noMips)
            {
                importer.mipmapEnabled = false;
            }

            TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(Android);
            settings.overridden = true;
            settings.format = format;
            settings.maxTextureSize = maxSize;
            settings.compressionQuality = 100; // kualitas encoder ASTC terbaik (waktu import lebih lama, ukuran sama)
            importer.SetPlatformTextureSettings(settings);
        }

        private static void Rule(string path, TextureImporterType type, out TextureImporterFormat format, out int maxSize, out bool noMips)
        {
            noMips = false;
            if (PathHas(path, "palette"))
            {
                format = TextureImporterFormat.ASTC_4x4;
                maxSize = 1024;
                noMips = true;
            }
            else if (type == TextureImporterType.Sprite || type == TextureImporterType.GUI || PathHas(path, "ui"))
            {
                format = TextureImporterFormat.ASTC_6x6;
                maxSize = 1024;
                noMips = true;
            }
            else if (PathHas(path, "environment", "terrain", "map", "tiles", "biome"))
            {
                format = TextureImporterFormat.ASTC_8x8;
                maxSize = 1024;
            }
            else if (PathHas(path, "props", "placeholder"))
            {
                format = TextureImporterFormat.ASTC_8x8;
                maxSize = 512;
            }
            else if (PathHas(path, "vfx"))
            {
                format = TextureImporterFormat.ASTC_6x6;
                maxSize = 512;
            }
            else
            {
                format = TextureImporterFormat.ASTC_6x6;
                maxSize = 1024;
            }
        }

        private void OnPreprocessModel()
        {
            if (!Applies(assetPath))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.isReadable = false;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
            importer.importCameras = false;
            importer.importLights = false;
        }

        private void OnPreprocessAudio()
        {
            if (!Applies(assetPath))
            {
                return;
            }

            var importer = (AudioImporter)assetImporter;
            bool bgm = PathHas(assetPath, "music", "bgm") || Path.GetFileName(assetPath).StartsWith("BGM_");
            AudioImporterSampleSettings settings = importer.GetOverrideSampleSettings(Android);
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.6f;
            settings.loadType = bgm ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            importer.SetOverrideSampleSettings(Android, settings);
            importer.defaultSampleSettings = settings; // Editor/Standalone ikut agar suara yang didengar saat uji sama
        }

        /// <summary>Ringkasan setting yang sekarang terpasang, untuk laporan audit.</summary>
        public static string Describe(string path)
        {
            AssetImporter importer = AssetImporter.GetAtPath(path);
            switch (importer)
            {
                case TextureImporter texture:
                    TextureImporterPlatformSettings s = texture.GetPlatformTextureSettings(Android);
                    return $"[Tekstur] {path}: {s.format}, max {s.maxTextureSize}, mip {(texture.mipmapEnabled ? "ON" : "OFF")}, R/W {(texture.isReadable ? "ON" : "OFF")}";
                case ModelImporter model:
                    return $"[Model]   {path}: mesh {model.meshCompression}, R/W {(model.isReadable ? "ON" : "OFF")}, anim {model.animationCompression}";
                case AudioImporter audio:
                    AudioImporterSampleSettings a = audio.GetOverrideSampleSettings(Android);
                    return $"[Audio]   {path}: {a.compressionFormat} q{a.quality:P0}, {a.loadType}";
                default:
                    return path;
            }
        }
    }

    /// <summary>
    /// Pemangkasan varian shader saat build (melengkapi stripping bawaan URP).
    ///  - DEBUG_DISPLAY: hanya untuk Rendering Debugger; dibuang di build non-Development.
    /// (_VERTEX_COLOR di TBT/Toon adalah shader_feature_local: Unity sudah hanya mengompilasi varian yang dipakai material.)
    /// Menulis jumlah varian sebelum/sesudah ke Console di akhir build.
    /// </summary>
    public class ShaderVariantStripper : IPreprocessShaders, IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private static readonly ShaderKeyword DebugDisplay = new ShaderKeyword("DEBUG_DISPLAY");

        private static bool developmentBuild;
        private static int before;
        private static int after;

        public int callbackOrder => 100; // setelah stripping URP

        public void OnPreprocessBuild(BuildReport report)
        {
            developmentBuild = (report.summary.options & BuildOptions.Development) != 0;
            before = 0;
            after = 0;
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            before += data.Count;
            for (int i = data.Count - 1; i >= 0; i--)
            {
                if (!developmentBuild && data[i].shaderKeywordSet.IsEnabled(DebugDisplay))
                {
                    data.RemoveAt(i);
                }
            }

            after += data.Count;
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (before > 0)
            {
                Debug.Log($"[SizeOpt] Varian shader: {before} → {after} (dipangkas {before - after}).");
            }
        }
    }
}
