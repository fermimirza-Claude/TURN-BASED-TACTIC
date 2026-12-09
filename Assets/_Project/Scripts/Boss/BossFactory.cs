using TurnBasedTactics.Abilities;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Boss
{
    /// <summary>
    /// Membuat boss saat runtime dengan urutan yang sama seperti UnitFactory: root NONAKTIF → Unit + BossAnatomy
    /// + organ (primitive berCollider + BossLimb) → SetActive(true). Root diletakkan di TENGAH kotak 2x2;
    /// Unit.Start menghitung tile jangkar dari situ dan mendaftarkan keempat tile ke LevelGrid.
    ///
    /// Trade-off: organ = primitive Standard (prototipe). Tahap 17 mengganti ini dengan Prefab model Blender
    /// yang punya socket per organ; BossLimb/BossAnatomy tetap sama.
    /// </summary>
    public static class BossFactory
    {
        public static Unit CreateBoss(BossDefinition boss, bool enemy, GridPosition anchor, string unitName, Transform parent)
        {
            if (boss == null || boss.Unit == null)
            {
                Debug.LogError("[Boss] BossDefinition/UnitDefinition kosong.");
                return null;
            }

            LevelGrid grid = LevelGrid.Instance;
            int size = boss.Unit.FootprintSize;
            Vector3 center = grid.GetWorldPosition(anchor) + Unit.FootprintCenterOffset(size, grid.CellSize);

            GameObject root = new GameObject(unitName) { layer = UnitFactory.UnitLayer };
            root.SetActive(false);
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            root.transform.position = new Vector3(center.x, 1f, center.z);
            root.transform.rotation = Quaternion.LookRotation(enemy ? Vector3.back : Vector3.forward);

            Unit unit = root.AddComponent<Unit>();
            unit.InitializeRuntime(boss.Unit, enemy);

            BossLimbStats[] stats = boss.Limbs;
            BossLimb[] views = new BossLimb[stats.Length];
            for (int i = 0; i < stats.Length; i++)
            {
                GameObject part = GameObject.CreatePrimitive(ToPrimitive(stats[i].shape));
                part.name = stats[i].displayName;
                part.layer = UnitFactory.UnitLayer;
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = stats[i].localPosition;
                part.transform.localScale = stats[i].localScale;
                part.GetComponent<MeshRenderer>().sharedMaterial = UnitFactory.GetMaterial(stats[i].color);
                views[i] = part.AddComponent<BossLimb>();

                // Model organ (Tahap 17): ditempel sebagai anak root (bukan anak hitbox, agar skala hitbox tidak ikut),
                // collider-nya dibuang. Hitbox primitive tetap menerima peluru tapi tidak digambar.
                if (stats[i].visualPrefab != null)
                {
                    GameObject organModel = Object.Instantiate(stats[i].visualPrefab, root.transform);
                    organModel.transform.localPosition = stats[i].localPosition;
                    Collider[] modelColliders = organModel.GetComponentsInChildren<Collider>(true);
                    for (int c = 0; c < modelColliders.Length; c++)
                    {
                        Object.Destroy(modelColliders[c]);
                    }

                    part.GetComponent<MeshRenderer>().enabled = false;
                    views[i].SetModel(organModel);
                }
            }

            BossAnatomy anatomy = root.AddComponent<BossAnatomy>();
            anatomy.Initialize(boss, views);
            for (int i = 0; i < views.Length; i++)
            {
                views[i].Bind(anatomy, i);
            }

            // Tahap 20 Pass 2: bayangan kontak selebar footprint (2x2 tile).
            TurnBasedTactics.Visuals.ContactShadow.AttachTo(root.transform, size * grid.CellSize * 1.1f);

            root.SetActive(true);
            return unit;
        }

        private static PrimitiveType ToPrimitive(BossLimbShape shape)
        {
            switch (shape)
            {
                case BossLimbShape.Sphere: return PrimitiveType.Sphere;
                case BossLimbShape.Capsule: return PrimitiveType.Capsule;
                case BossLimbShape.Cylinder: return PrimitiveType.Cylinder;
                default: return PrimitiveType.Cube;
            }
        }
    }
}
