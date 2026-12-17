using System.IO;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 5: limb system.
    ///   - Asset BodyPlanDefinition "BP_Humanoid" (HP per bagian tubuh + debuff), dipasang ke UD_Assault & UD_Crabman.
    ///   - Tiap unit: capsule diganti 5 hitbox bagian tubuh (Kepala, Badan, 2 Tangan, Kaki) berupa primitive
    ///     dengan Collider di layer Unit + komponen BodyPart, dan komponen UnitLimbs di root.
    ///
    /// - Otomatis: berjalan sekali bila BP_Humanoid.asset belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 5 (Limb System). Aman dijalankan ulang.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage5SceneSetup
    {
        private const string BodyPlanPath = "Assets/_Project/ScriptableObjects/BodyPlans/BP_Humanoid.asset";
        private const string PlayerDefinitionPath = "Assets/_Project/ScriptableObjects/UnitClasses/UD_Assault.asset";
        private const string AutoRunSessionKey = "TBT_Stage5SetupAutoRunChecked";
        private const string BodyRootName = "Body";
        private const int UnitLayer = 8;

        static Stage5SceneSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += TryAutoRun;
        }

        private static void TryAutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                File.Exists(BodyPlanPath) || !File.Exists(Stage1SceneSetup.ScenePath))
            {
                return;
            }

            Debug.Log("[Stage5SceneSetup] Menambahkan limb system ke Battle_Test...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 5 (Limb System)")]
        private static void BuildFromMenu()
        {
            Build();
        }

        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // --- Body plan (nilai default diatur di BodyPlanDefinition)
            BodyPlanDefinition bodyPlan = AssetDatabase.LoadAssetAtPath<BodyPlanDefinition>(BodyPlanPath);
            if (bodyPlan == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BodyPlanPath));
                bodyPlan = ScriptableObject.CreateInstance<BodyPlanDefinition>();
                AssetDatabase.CreateAsset(bodyPlan, BodyPlanPath);
            }

            AssignBodyPlan(AssetDatabase.LoadAssetAtPath<UnitDefinition>(PlayerDefinitionPath), bodyPlan);
            AssignBodyPlan(AssetDatabase.LoadAssetAtPath<UnitDefinition>(Stage2SceneSetup.EnemyDefinitionPath), bodyPlan);
            AssetDatabase.SaveAssets();

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            int count = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Unit unit in root.GetComponentsInChildren<Unit>(true))
                {
                    BuildBody(unit);
                    count++;
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Stage5SceneSetup] Selesai: {count} unit punya 5 bagian tubuh. Play: bidik kepala/tangan/kaki musuh.");
        }

        private static void AssignBodyPlan(UnitDefinition definition, BodyPlanDefinition bodyPlan)
        {
            if (definition == null)
            {
                return;
            }

            SerializedObject so = new SerializedObject(definition);
            so.FindProperty("bodyPlan").objectReferenceValue = bodyPlan;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(definition);
        }

        /// <summary>
        /// Susun tubuh unit dari primitive. Ukuran dalam ruang lokal capsule (pivot di tengah, tinggi 2 m):
        /// y = -1 di kaki, y = +1 di puncak kepala.
        /// </summary>
        private static void BuildBody(Unit unit)
        {
            GameObject unitObject = unit.gameObject;

            // Hapus tubuh lama (supaya setup bisa diulang tanpa duplikat).
            Transform oldBody = unitObject.transform.Find(BodyRootName);
            if (oldBody != null)
            {
                Object.DestroyImmediate(oldBody.gameObject);
            }

            MeshRenderer capsuleRenderer = unitObject.GetComponent<MeshRenderer>();
            Material material = capsuleRenderer != null ? capsuleRenderer.sharedMaterial : null;

            // Capsule collider akan "menelan" semua raycast sebelum mencapai hitbox di dalamnya, jadi dihapus.
            // Visual capsule dimatikan dan diganti primitive bagian tubuh (bentuk humanoid sederhana).
            Collider rootCollider = unitObject.GetComponent<Collider>();
            if (rootCollider != null)
            {
                Object.DestroyImmediate(rootCollider);
            }

            if (capsuleRenderer != null)
            {
                capsuleRenderer.enabled = false;
            }

            if (unitObject.GetComponent<UnitLimbs>() == null)
            {
                unitObject.AddComponent<UnitLimbs>();
            }

            GameObject body = new GameObject(BodyRootName);
            body.transform.SetParent(unitObject.transform, false);
            body.layer = UnitLayer;

            CreatePart(body.transform, BodyPartType.Head, PrimitiveType.Sphere, new Vector3(0f, 0.72f, 0f), new Vector3(0.45f, 0.45f, 0.45f), material);
            CreatePart(body.transform, BodyPartType.Torso, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(0.62f, 0.6f, 0.4f), material);
            CreatePart(body.transform, BodyPartType.LeftArm, PrimitiveType.Cube, new Vector3(-0.44f, 0.17f, 0f), new Vector3(0.22f, 0.7f, 0.26f), material);
            CreatePart(body.transform, BodyPartType.RightArm, PrimitiveType.Cube, new Vector3(0.44f, 0.17f, 0f), new Vector3(0.22f, 0.7f, 0.26f), material);
            CreatePart(body.transform, BodyPartType.Legs, PrimitiveType.Cube, new Vector3(0f, -0.55f, 0f), new Vector3(0.5f, 0.9f, 0.34f), material);
        }

        private static void CreatePart(Transform parent, BodyPartType type, PrimitiveType primitive, Vector3 localPosition,
            Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = BodyPartTypes.DisplayName(type);
            part.layer = UnitLayer;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            if (material != null)
            {
                part.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            part.AddComponent<Units.BodyPart>().Configure(type);
        }
    }
}
