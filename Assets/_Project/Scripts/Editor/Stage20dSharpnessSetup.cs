using System.IO;
using UnityEditor;
using UnityEngine;
#if TBT_URP
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#endif
using Object = UnityEngine.Object;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 20 Pass 4 — ketajaman 3D:
    ///  1. Aset pipeline TBT_URP_Mobile (nilai dasar sebelum preset GFX diterapkan saat runtime): Render Scale 1.0,
    ///     MSAA 4x. Preset GFX (GraphicsQuality) tetap mengatur LOW 0.7/tanpa MSAA, MED 0.85/2x, HIGH 1.0/4x.
    ///  2. Bloom TBT_PostFX lebih lembut (threshold 1.0, intensity 0.2, scatter 0.5): hanya rim/emisi yang menyala,
    ///     karakter & cover tidak lagi tampak berkabut.
    /// Menu: "Setup Tahap 20d (Ketajaman 3D)". Auto-run sekali bila marker belum ada.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage20dSharpnessSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage20d_done";
        private const string AutoRunSessionKey = "TBT_Stage20dAutoRunChecked";
        private const string PipelinePath = "Assets/_Project/Settings/URP/TBT_URP_Mobile.asset";
        private const string ProfilePath = "Assets/_Project/Settings/URP/TBT_PostFX.asset";

        static Stage20dSharpnessSetup()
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
                    Apply();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 20d (Ketajaman 3D)")]
        private static void Apply()
        {
            string result = "pipeline tidak ditemukan";
            Object pipeline = AssetDatabase.LoadMainAssetAtPath(PipelinePath);
            if (pipeline != null)
            {
                SerializedObject so = new SerializedObject(pipeline);
                SerializedProperty scale = so.FindProperty("m_RenderScale");
                SerializedProperty msaa = so.FindProperty("m_MSAA");
                if (scale != null)
                {
                    scale.floatValue = 1f;
                }

                if (msaa != null)
                {
                    msaa.intValue = 4;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pipeline);
                result = $"render scale {(scale != null ? scale.floatValue.ToString("0.##") : "?")}, MSAA {(msaa != null ? msaa.intValue.ToString() : "?")}x";
            }

#if TBT_URP
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile != null && profile.TryGet(out Bloom bloom))
            {
                bloom.threshold.Override(1f);
                bloom.intensity.Override(0.2f);
                bloom.scatter.Override(0.5f);
                EditorUtility.SetDirty(bloom);
                EditorUtility.SetDirty(profile);
                result += ", bloom 1.0/0.2";
            }
#endif
            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 20d selesai.");
            Debug.Log($"[Stage20d] Selesai: {result}.");
        }
    }
}
