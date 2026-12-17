using System.IO;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 15 (QoL mobile): pasang BattleQoLHud (SPEED 1x/2x, UNDO GERAK, info "bisa ditembak dari tujuan")
    /// di canvas BattleHUD, dan isi daftar status effect di UnitRegistry supaya auto-save giliran bisa memulihkan status.
    /// Otomatis sekali (penanda .stage15_done); manual: Tools > Turn Based Tactics > Setup Tahap 15 (QoL Mobile).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage15QoLSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage15_done";
        private const string AutoRunSessionKey = "TBT_Stage15SetupAutoRunChecked";
        private const string RegistryPath = "Assets/_Project/ScriptableObjects/Strategy/UnitRegistry.asset";

        static Stage15QoLSetup()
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

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 15 (QoL Mobile)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // --- Daftar status effect untuk auto-save
            string[] guids = AssetDatabase.FindAssets("t:StatusEffectDefinition");
            UnitRegistry registry = AssetDatabase.LoadAssetAtPath<UnitRegistry>(RegistryPath);
            if (registry != null)
            {
                SerializedObject so = new SerializedObject(registry);
                SerializedProperty list = so.FindProperty("statusEffects");
                list.arraySize = guids.Length;
                for (int i = 0; i < guids.Length; i++)
                {
                    list.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(AssetDatabase.GUIDToAssetPath(guids[i]));
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }

            // --- HUD
            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            BattleHud hud = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                hud = hud != null ? hud : root.GetComponentInChildren<BattleHud>(true);
            }

            if (hud == null)
            {
                Debug.LogError("[Stage15] BattleHud tidak ditemukan. Jalankan Setup Tahap 7 dulu.");
                return;
            }

            if (hud.GetComponent<BattleQoLHud>() == null)
            {
                hud.gameObject.AddComponent<BattleQoLHud>();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, "Tahap 15 setup selesai.");
            Debug.Log($"[Stage15] Selesai: BattleQoLHud di '{hud.name}', {guids.Length} status effect di UnitRegistry.");
        }
    }
}
