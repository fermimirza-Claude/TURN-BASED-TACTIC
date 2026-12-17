using System;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using UnityEngine;

namespace TurnBasedTactics.WorldObjects
{
    /// <summary>
    /// Cover yang bisa hancur (Tahap 14). Dipasang di obstacle bersama CoverObject.
    ///  - Peluru yang meleset ke cover mengikisnya (damage ballistic x ballisticMultiplier), ledakan penuh.
    ///  - Full cover yang HP-nya habis "runtuh" jadi Half cover (tinggi dipotong separuh, HP diisi ulang ke halfHitPoints).
    ///  - Half cover yang habis hilang: tile jadi kosong & bisa dilewati.
    /// Setiap perubahan bentuk → LevelGrid.ScanObstacles() (cover, pathfinding, LoS ikut berubah). Itu operasi
    /// O(lebar x tinggi) tapi hanya terjadi saat cover berubah bentuk, bukan per peluru.
    /// Warna digelapkan sesuai sisa HP lewat MaterialPropertyBlock (tanpa membuat instance material baru).
    /// </summary>
    [RequireComponent(typeof(CoverObject))]
    public class DestructibleCover : MonoBehaviour, IDamageable
    {
        /// <summary>Parameter: posisi, jumlah damage, hancur/berubah bentuk.</summary>
        public static event Action<Vector3, int, bool> OnAnyEnvironmentDamaged;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField, Min(1)] private int fullHitPoints = 100;
        [SerializeField, Min(1)] private int halfHitPoints = 50;
        [Tooltip("Pengali damage peluru ke cover (ledakan tidak dikurangi).")]
        [SerializeField, Range(0f, 1f)] private float ballisticMultiplier = 0.5f;
        [SerializeField] private Color damagedTint = new Color(0.35f, 0.3f, 0.28f, 1f);

        private CoverObject cover;
        private Renderer[] renderers;
        private MaterialPropertyBlock block;
        private Color baseColor = Color.gray;
        private int currentHitPoints;
        private int maxForStage;

        public int HitPoints => currentHitPoints;

        /// <summary>Kunci stabil untuk auto-save (nama parent/objek + urutan sibling).</summary>
        public string SaveKey => WorldObjectKeys.Of(transform);

        /// <summary>
        /// Pulihkan kondisi dari auto-save: aktif/tidak, jenis cover, HP. Full→Half memotong tinggi seperti saat runtuh.
        /// Pemanggil menjalankan LevelGrid.ScanObstacles sekali setelah semua objek dipulihkan.
        /// </summary>
        public void RestoreState(bool active, CoverType type, int hp)
        {
            // Bisa dipanggil sebelum Awake (cover di bawah induk yang belum aktif saat resume) → inisialisasi dulu.
            EnsureInitialized();
            if (!active)
            {
                gameObject.SetActive(false);
                return;
            }

            if (type == CoverType.Half && cover.CoverType == CoverType.Full)
            {
                Vector3 scale = transform.localScale;
                float oldHeight = scale.y;
                scale.y = oldHeight * 0.5f;
                transform.localScale = scale;
                transform.position -= new Vector3(0f, oldHeight * 0.25f, 0f);
                cover.SetCoverType(CoverType.Half);
                maxForStage = halfHitPoints;
            }

            currentHitPoints = Mathf.Clamp(hp, 1, maxForStage);
            ApplyTint();
        }
        public CoverType CoverType => cover != null ? cover.CoverType : CoverType.None;

        internal static void RaiseDamaged(Vector3 position, int amount, bool destroyed) =>
            OnAnyEnvironmentDamaged?.Invoke(position, amount, destroyed);

        private bool initialized;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized)
            {
                return; // jangan reset HP yang sudah dipulihkan dari auto-save
            }

            initialized = true;
            cover = GetComponent<CoverObject>();
            renderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            if (renderers.Length > 0 && renderers[0].sharedMaterial != null && renderers[0].sharedMaterial.HasProperty(ColorId))
            {
                baseColor = renderers[0].sharedMaterial.color;
            }

            maxForStage = cover.CoverType == CoverType.Full ? fullHitPoints : halfHitPoints;
            currentHitPoints = maxForStage;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (!isActiveAndEnabled || info.Amount <= 0)
            {
                return;
            }

            int amount = info.Type == DamageType.Ballistic ? Mathf.Max(1, Mathf.RoundToInt(info.Amount * ballisticMultiplier)) : info.Amount;
            currentHitPoints -= amount;
            bool changed = currentHitPoints <= 0;
            RaiseDamaged(transform.position + Vector3.up * 0.8f, amount, changed);

            if (!changed)
            {
                ApplyTint();
                return;
            }

            if (cover.CoverType == CoverType.Full)
            {
                // Runtuh jadi Half: tinggi separuh, alas tetap di lantai (posisi turun seperempat tinggi lama
                // karena pivot kubus di tengah: tinggi h → h/2, pusat turun h/4).
                Vector3 scale = transform.localScale;
                float oldHeight = scale.y;
                scale.y = oldHeight * 0.5f;
                transform.localScale = scale;
                transform.position -= new Vector3(0f, oldHeight * 0.25f, 0f);
                cover.SetCoverType(CoverType.Half);
                maxForStage = halfHitPoints;
                currentHitPoints = halfHitPoints;
                ApplyTint();
                Debug.Log($"[Cover] '{name}' runtuh: Full → Half.");
                AbilityStats.Record("Cover runtuh");
            }
            else
            {
                gameObject.SetActive(false);
                Debug.Log($"[Cover] '{name}' hancur.");
                AbilityStats.Record("Cover dihancurkan");
            }

            Physics.SyncTransforms();
            if (LevelGrid.Instance != null)
            {
                // Hanya area sekitar cover ini (Tahap 18): pada peta 48x48 scan penuh = 2.304 OverlapBox.
                LevelGrid.Instance.ScanObstacles(transform.position, LevelGrid.Instance.CellSize);
            }
        }

        /// <summary>Gelapkan warna sesuai kerusakan: lerp(warnaAsli, tint, 1 - hp/max).</summary>
        private void ApplyTint()
        {
            float damage01 = 1f - Mathf.Clamp01((float)currentHitPoints / Mathf.Max(1, maxForStage));
            Color color = Color.Lerp(baseColor, damagedTint, damage01 * 0.8f);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].GetPropertyBlock(block);
                block.SetColor(ColorId, color);
                renderers[i].SetPropertyBlock(block);
            }
        }
    }
}
