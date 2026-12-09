using TurnBasedTactics.Combat;
using UnityEngine;

namespace TurnBasedTactics.Boss
{
    /// <summary>
    /// Hitbox satu organ boss (child berCollider di layer Unit). Projectile mencari IDamageable lewat
    /// GetComponentInParent → komponen ini ditemukan lebih dulu daripada Unit di root, lalu meneruskan damage
    /// ke BossAnatomy beserta index organnya. Visual hancur lewat MaterialPropertyBlock (tanpa Material baru).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BossLimb : MonoBehaviour, IDamageable
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color DestroyedColor = new Color(0.18f, 0.08f, 0.1f, 1f);

        private BossAnatomy anatomy;
        private int index;
        private Renderer cachedRenderer;
        private MaterialPropertyBlock block;

        public int Index => index;
        public BossAnatomy Anatomy => anatomy;

        /// <summary>Dipanggil BossFactory saat objek masih nonaktif.</summary>
        public void Bind(BossAnatomy owner, int limbIndex)
        {
            anatomy = owner;
            index = limbIndex;
        }

        private void Awake()
        {
            cachedRenderer = GetComponent<Renderer>();
        }

        public void TakeDamage(DamageInfo info)
        {
            if (anatomy != null)
            {
                anatomy.ApplyLimbDamage(index, info);
            }
        }

        /// <summary>Organ hancur: warna gelap + mengecil (siluet berubah jelas di layar kecil).</summary>
        public void SetDestroyedVisual()
        {
            if (cachedRenderer != null)
            {
                block ??= new MaterialPropertyBlock();
                block.SetColor(ColorId, DestroyedColor);
                cachedRenderer.SetPropertyBlock(block);
            }

            transform.localScale *= 0.7f;
        }
    }
}
