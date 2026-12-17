using System.Collections.Generic;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Dinding perisai Deploy Bulwark: Full Cover yang BERGERAK bersama Shieldbearer.
    /// Collider di layer Obstacle di tepi tile depan unit, jadi peluru & LoS (Linecast) benar-benar terhalang
    /// untuk unit dan kawan di belakangnya, tanpa mengubah data grid (tile tetap bisa dilewati).
    /// Menerima peluru (IDamageable) tanpa meneruskan damage ke pemilik.
    /// Hilang di awal fase pemiliknya berikutnya, atau saat pemilik tumbang.
    ///
    /// Posisi hanya dihitung ulang bila pemilik berpindah (cek murah di LateUpdate, tanpa alokasi).
    /// </summary>
    public class ShieldWall : MonoBehaviour, IDamageable
    {
        private static readonly List<ShieldWall> all = new List<ShieldWall>(4);

        private Unit owner;
        private int directionIndex;
        private Vector3 lastOwnerPosition;

        public Unit Owner => owner;

        /// <summary>Buat dinding untuk pemilik ke arah cardinal dirIndex (0=Utara,1=Timur,2=Selatan,3=Barat).</summary>
        public static ShieldWall Create(Unit owner, int dirIndex, Material material)
        {
            // Satu dinding per pemilik: pasang ulang = pindah arah.
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i].owner == owner)
                {
                    all[i].Remove();
                }
            }

            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = $"Bulwark_{owner.name}";
            wall.layer = 7; // Obstacle
            if (material != null)
            {
                wall.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            ShieldWall shield = wall.AddComponent<ShieldWall>();
            shield.owner = owner;
            shield.directionIndex = dirIndex;
            float cell = LevelGrid.Instance != null ? LevelGrid.Instance.CellSize : 2f;
            wall.transform.localScale = new Vector3(cell * 0.95f, 1.9f, 0.2f);
            shield.Follow();
            all.Add(shield);
            Physics.SyncTransforms(); // collider langsung berlaku untuk Linecast di frame yang sama
            return shield;
        }

        /// <summary>Hapus dinding milik faksi yang fasenya baru dimulai.</summary>
        public static void RemoveForFaction(bool enemies)
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i].owner == null || all[i].owner.IsDead || all[i].owner.IsEnemy == enemies)
                {
                    all[i].Remove();
                }
            }
        }

        public static bool HasWall(Unit owner)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].owner == owner)
                {
                    return true;
                }
            }

            return false;
        }

        private void LateUpdate()
        {
            if (owner == null || owner.IsDead)
            {
                Remove();
                return;
            }

            if ((owner.transform.position - lastOwnerPosition).sqrMagnitude > 0.0001f)
            {
                Follow();
            }
        }

        /// <summary>
        /// Tengah dinding = posisi pemilik + arah * (setengah tile - 0.15 m), di permukaan tanah + 0.95 m.
        /// Dinding diputar menghadap arah itu sehingga sisi lebarnya menutup tepi tile.
        /// </summary>
        private void Follow()
        {
            GridPosition offset = CoverSystem.CardinalOffsets[directionIndex];
            Vector3 direction = new Vector3(offset.x, 0f, offset.z);
            float cell = LevelGrid.Instance != null ? LevelGrid.Instance.CellSize : 2f;
            Vector3 ownerPosition = owner.transform.position;
            lastOwnerPosition = ownerPosition;
            transform.position = new Vector3(ownerPosition.x, 0.95f, ownerPosition.z) + direction * (cell * 0.5f - 0.15f);
            transform.rotation = Quaternion.LookRotation(direction);
        }

        public void TakeDamage(DamageInfo info)
        {
            // Perisai menyerap peluru sepenuhnya.
        }

        private void Remove()
        {
            all.Remove(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            all.Remove(this);
        }
    }
}
