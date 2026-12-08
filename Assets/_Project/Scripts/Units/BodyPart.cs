using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Units
{
    /// <summary>
    /// Hitbox satu bagian tubuh. Dipasang di child GameObject unit yang punya Collider (layer Unit).
    /// Proyektil mencari IDamageable lewat GetComponentInParent, jadi komponen ini yang pertama ditemukan
    /// dan meneruskan damage ke UnitLimbs beserta tipe bagian tubuhnya.
    ///
    /// Visual: warna bagian tubuh diganti lewat MaterialPropertyBlock saat hancur
    /// (tidak membuat Material baru, jadi tetap bisa di-batch dan tanpa alokasi).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BodyPart : MonoBehaviour, IDamageable
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private BodyPartType partType;

        [Tooltip("Warna bagian tubuh saat hancur.")]
        [SerializeField] private Color disabledColor = new Color(0.25f, 0.05f, 0.05f, 1f);

        private UnitLimbs owner;
        private Collider cachedCollider;
        private Renderer cachedRenderer;
        private MaterialPropertyBlock propertyBlock;

        public BodyPartType PartType => partType;
        public UnitLimbs Owner => owner;
        public Collider Collider => cachedCollider;

        private void Awake()
        {
            cachedCollider = GetComponent<Collider>();
            cachedRenderer = GetComponent<Renderer>();
            owner = GetComponentInParent<UnitLimbs>();
        }

        /// <summary>Dipakai Editor setup untuk mengisi tipe tanpa SerializedObject.</summary>
        public void Configure(BodyPartType type)
        {
            partType = type;
        }

        public void TakeDamage(int amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (owner != null)
            {
                owner.ApplyDamage(partType, amount, hitPoint, hitDirection);
            }
        }

        /// <summary>Ganti tampilan sesuai status hancur/utuh.</summary>
        public void SetDisabledVisual(bool disabled)
        {
            if (cachedRenderer == null)
            {
                return;
            }

            if (!disabled)
            {
                cachedRenderer.SetPropertyBlock(null);
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            propertyBlock.SetColor(ColorId, disabledColor);
            cachedRenderer.SetPropertyBlock(propertyBlock);
        }
    }
}
