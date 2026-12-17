using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 17b, langkah 1 — memasang paket URP lalu menyalakan scripting define <c>TBT_URP</c>.
    ///
    /// Kenapa dua langkah: kode yang memakai tipe URP (UniversalRenderPipelineAsset, Volume, Bloom, ...)
    /// tidak bisa dikompilasi sebelum paketnya ada. Kode itu dibungkus <c>#if TBT_URP</c> (Stage17bUrpSetup),
    /// dan define baru dinyalakan setelah paket terpasang → recompile → setup URP berjalan otomatis.
    ///
    /// Versi paket tidak dipaku: Package Manager memilih versi URP yang direkomendasikan untuk versi Editor ini.
    /// Otomatis sekali per sesi Editor; manual lewat menu.
    /// </summary>
    [InitializeOnLoad]
    public static class UrpInstaller
    {
        public const string PackageName = "com.unity.render-pipelines.universal";
        public const string Define = "TBT_URP";
        private const string AutoRunSessionKey = "TBT_UrpInstallerChecked";

        private static AddRequest addRequest;
        private static ListRequest listRequest;

        static UrpInstaller()
        {
            // Setelah Client.Add selesai, Unity melakukan domain reload sehingga callback PollAdd hilang.
            // Karena itu setiap load: jika paket sudah ada, pastikan define menyala (murah, hanya baca string).
            if (IsPackageInManifest())
            {
                EditorApplication.delayCall += EnsureDefine;
                return;
            }

            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EnsureInstalled();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Pasang URP (Tahap 17b)")]
        public static void EnsureInstalled()
        {
            if (IsPackageInManifest())
            {
                // Paket sudah ada → cukup pastikan define menyala.
                EnsureDefine();
                return;
            }

            Debug.Log("[URP] Memasang paket " + PackageName + " (versi rekomendasi Editor)...");
            addRequest = Client.Add(PackageName);
            EditorApplication.update += PollAdd;
        }

        private static void PollAdd()
        {
            if (addRequest == null || !addRequest.IsCompleted)
            {
                return;
            }

            EditorApplication.update -= PollAdd;
            if (addRequest.Status == StatusCode.Success)
            {
                Debug.Log($"[URP] Paket terpasang: {addRequest.Result.name} {addRequest.Result.version}");
                EnsureDefine();
            }
            else
            {
                Debug.LogError("[URP] Gagal memasang paket: " + (addRequest.Error != null ? addRequest.Error.message : "tidak diketahui"));
            }

            addRequest = null;
        }

        private static bool IsPackageInManifest()
        {
            const string manifest = "Packages/manifest.json";
            return File.Exists(manifest) && File.ReadAllText(manifest).Contains("\"" + PackageName + "\"");
        }

        /// <summary>Tambahkan TBT_URP ke define Standalone, Android, dan target aktif (Editor memakai target aktif).</summary>
        private static void EnsureDefine()
        {
            List<NamedBuildTarget> targets = new List<NamedBuildTarget>
            {
                NamedBuildTarget.Standalone,
                NamedBuildTarget.Android,
                NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup)
            };

            bool changed = false;
            foreach (NamedBuildTarget target in targets)
            {
                string defines = PlayerSettings.GetScriptingDefineSymbols(target);
                List<string> list = new List<string>(defines.Split(';'));
                list.RemoveAll(string.IsNullOrWhiteSpace);
                if (list.Contains(Define))
                {
                    continue;
                }

                list.Add(Define);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", list));
                changed = true;
            }

            if (changed)
            {
                Debug.Log("[URP] Define " + Define + " dinyalakan → recompile, lalu Setup Tahap 17b berjalan otomatis.");
            }
        }
    }
}
