using TurnBasedTactics.Visuals;
using System.Collections.Generic;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Membuat unit saat runtime (squad acak, Auto-Turret, Decoy) dengan susunan yang sama seperti
    /// unit buatan Editor setup Tahap 5: root di layer Unit, 5 hitbox bagian tubuh (BodyPart) bila punya Body Plan.
    ///
    /// Urutan penting: GameObject dibuat NONAKTIF → komponen ditambah & definisi diisi → SetActive(true).
    /// Dengan begitu Awake (Unit, UnitLimbs, BodyPart) membaca data yang sudah lengkap.
    ///
    /// Material dibuat sekali per warna lalu dibagi (cache) → unit berwarna sama tetap bisa di-batch.
    /// Trade-off: primitive + Material Standard cukup untuk prototipe; versi produksi memakai Prefab model
    /// (factory tinggal diganti Instantiate prefab dari UnitDefinition).
    /// </summary>
    public static class UnitFactory
    {
        public const int UnitLayer = 8;

        public static readonly Color PlayerTeamColor = new Color(0.2f, 0.45f, 0.9f);
        public static readonly Color EnemyTeamColor = new Color(0.85f, 0.2f, 0.2f);

        private static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();

        /// <summary>Material bersama per warna (Standard shader).</summary>
        public static Material GetMaterial(Color color)
        {
            if (materials.TryGetValue(color, out Material material) && material != null)
            {
                return material;
            }

            // RenderShaders memilih TBT/Toon (URP) atau Standard (Built-in).
            material = RenderShaders.CreateLit(color, $"Unit_{ColorUtility.ToHtmlStringRGB(color)} (Runtime)");
            materials[color] = material;
            return material;
        }

        /// <summary>Prajurit humanoid. Kepala berwarna kelas, badan berwarna tim.</summary>
        public static Unit CreateSoldier(UnitDefinition definition, bool enemy, GridPosition tile, string unitName, Transform parent)
        {
            GameObject root = CreateRoot(unitName, tile, parent);
            Unit unit = root.AddComponent<Unit>();
            unit.InitializeRuntime(definition, enemy);

            Color team = enemy ? EnemyTeamColor : PlayerTeamColor;
            Color classColor = definition.UnitClass != null ? definition.UnitClass.Color : team;
            Material teamMaterial = GetMaterial(team);
            Material classMaterial = GetMaterial(classColor);

            if (definition.BodyPlan != null)
            {
                root.AddComponent<UnitLimbs>();
                GameObject body = new GameObject("Body") { layer = UnitLayer };
                body.transform.SetParent(root.transform, false);

                // Ukuran dalam ruang lokal (pivot di tengah badan, tinggi 2 m): y = -1 kaki, +1 puncak kepala.
                CreatePart(body.transform, BodyPartType.Head, PrimitiveType.Sphere, new Vector3(0f, 0.72f, 0f), new Vector3(0.45f, 0.45f, 0.45f), classMaterial);
                CreatePart(body.transform, BodyPartType.Torso, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(0.62f, 0.6f, 0.4f), teamMaterial);
                CreatePart(body.transform, BodyPartType.LeftArm, PrimitiveType.Cube, new Vector3(-0.44f, 0.17f, 0f), new Vector3(0.22f, 0.7f, 0.26f), teamMaterial);
                CreatePart(body.transform, BodyPartType.RightArm, PrimitiveType.Cube, new Vector3(0.44f, 0.17f, 0f), new Vector3(0.22f, 0.7f, 0.26f), classMaterial);
                CreatePart(body.transform, BodyPartType.Legs, PrimitiveType.Cube, new Vector3(0f, -0.55f, 0f), new Vector3(0.5f, 0.9f, 0.34f), teamMaterial);
            }
            else
            {
                CreateVisual(root.transform, PrimitiveType.Capsule, Vector3.zero, new Vector3(0.8f, 1f, 0.8f), teamMaterial, true);
            }

            // Tahap 17: model/aksesori/palet. Tanpa profil unit tetap primitive (perilaku lama).
            if (definition.VisualProfile != null)
            {
                root.AddComponent<TurnBasedTactics.Visuals.UnitVisualController>().Configure(definition.VisualProfile);
            }
            else
            {
                // Tahap 20: unit primitive tanpa profil tetap mendapat rim light tim (profil: diterapkan controller).
                UnitRimStyle.Apply(root, enemy);
            }

            // Tahap 20 Pass 2: bayangan kontak di kaki (root berpivot di tengah badan → lantai di y lokal −1).
            ContactShadow.AttachTo(root.transform, 1.35f);

            root.SetActive(true);
            return unit;
        }

        /// <summary>Auto-Turret: alas silinder + kepala senjata. Tanpa limb (damage langsung ke HP).</summary>
        public static Unit CreateTurret(UnitDefinition definition, bool enemy, GridPosition tile, string unitName)
        {
            GameObject root = CreateRoot(unitName, tile, null);
            Unit unit = root.AddComponent<Unit>();
            unit.InitializeRuntime(definition, enemy);
            Material team = GetMaterial(enemy ? EnemyTeamColor : PlayerTeamColor);
            Material metal = GetMaterial(new Color(0.55f, 0.58f, 0.6f));
            GameObject baseHitbox = CreateVisual(root.transform, PrimitiveType.Cylinder, new Vector3(0f, -0.65f, 0f), new Vector3(0.9f, 0.35f, 0.9f), metal, true);
            GameObject headHitbox = CreateVisual(root.transform, PrimitiveType.Cube, new Vector3(0f, -0.05f, 0f), new Vector3(0.55f, 0.45f, 0.55f), team, true);
            GameObject barrel = CreateVisual(root.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.45f), new Vector3(0.12f, 0.12f, 0.6f), metal, false);

            // Tahap 17d: model Blender (DEP_AutoTurret) bila profil visual turret diisi. Primitive tetap jadi hitbox
            // (collider), hanya renderer-nya dimatikan; laras primitive (tanpa collider) dibuang.
            TurnBasedTactics.Visuals.UnitVisualProfile profile = definition.VisualProfile;
            if (profile != null && profile.ModelPrefab != null)
            {
                GameObject model = Object.Instantiate(profile.ModelPrefab, root.transform);
                model.name = "Model";
                model.transform.localPosition = new Vector3(0f, -1f, 0f); // kaki model di origin, pivot unit 1 m di atas lantai
                model.transform.localRotation = Quaternion.identity;
                int row = profile.Palette != null ? profile.Palette.GetRow(definition.UnitClass, enemy) : 0;
                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].gameObject.layer = UnitLayer;
                    TurnBasedTactics.Visuals.PaletteMaterialCache.Apply(renderers[i], profile.Palette, row);
                }

                baseHitbox.GetComponent<MeshRenderer>().enabled = false;
                headHitbox.GetComponent<MeshRenderer>().enabled = false;
                Object.Destroy(barrel);
                ContactShadow.AttachTo(root.transform, 1.2f);
            }

            root.SetActive(true);
            return unit;
        }

        /// <summary>Decoy: hologram (kapsul warna terang) dengan HP rendah.</summary>
        public static Unit CreateDecoy(UnitDefinition definition, bool enemy, GridPosition tile, string unitName)
        {
            GameObject root = CreateRoot(unitName, tile, null);
            Unit unit = root.AddComponent<Unit>();
            unit.InitializeRuntime(definition, enemy);
            Color holo = enemy ? new Color(1f, 0.55f, 0.55f) : new Color(0.45f, 0.95f, 1f);
            CreateVisual(root.transform, PrimitiveType.Capsule, Vector3.zero, new Vector3(0.75f, 1f, 0.75f), GetMaterial(holo), true);
            root.SetActive(true);
            return unit;
        }

        private static GameObject CreateRoot(string unitName, GridPosition tile, Transform parent)
        {
            GameObject root = new GameObject(unitName) { layer = UnitLayer };
            root.SetActive(false);
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            Vector3 world = LevelGrid.Instance.GetWorldPosition(tile);
            root.transform.position = new Vector3(world.x, 1f, world.z); // pivot di tengah badan (tinggi 2 m)
            return root;
        }

        private static void CreatePart(Transform parent, BodyPartType type, PrimitiveType primitive, Vector3 localPosition,
            Vector3 localScale, Material material)
        {
            GameObject part = CreateVisual(parent, primitive, localPosition, localScale, material, true);
            part.name = BodyPartTypes.DisplayName(type);
            part.AddComponent<BodyPart>().Configure(type);
        }

        private static GameObject CreateVisual(Transform parent, PrimitiveType primitive, Vector3 localPosition, Vector3 localScale,
            Material material, bool keepCollider)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.layer = UnitLayer;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!keepCollider)
            {
                Object.Destroy(part.GetComponent<Collider>());
            }

            return part;
        }
    }
}
