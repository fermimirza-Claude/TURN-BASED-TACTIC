using System;
using System.Collections;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.WorldObjects
{
    /// <summary>
    /// Barel peledak (Tahap 14). Obstacle Half cover di layer Obstacle yang bisa ditembak: peluru mengenai
    /// collider-nya → Projectile memanggil IDamageable.TakeDamage → HP habis → meledak setelah jeda singkat
    /// (memberi waktu animasi & membuat reaksi berantai terbaca), lalu:
    ///   damage area ke unit (falloff + cover), damage ke lingkungan (barel lain → berantai, cover → runtuh),
    ///   api di tile sekitar, objek nonaktif & grid dipindai ulang (tile jadi bisa dilewati).
    /// Penyerang yang menembak barel dicatat sebagai pelaku (kill & taktik "ledakan" ikut terhitung).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ExplosiveBarrel : MonoBehaviour, IDamageable
    {
        /// <summary>Parameter: barel, posisi.</summary>
        public static event Action<ExplosiveBarrel, Vector3> OnAnyBarrelExploded;

        [SerializeField, Min(1)] private int hitPoints = 15;

        [Header("Ledakan")]
        [SerializeField, Min(0)] private int damage = 35;
        [Tooltip("Radius ledakan (meter). 3 m ≈ tile ini + tetangga.")]
        [SerializeField, Min(0.5f)] private float radius = 3.2f;
        [SerializeField, Range(0f, 1f)] private float edgeFraction = 0.5f;
        [SerializeField, Range(0f, 1f)] private float limbFraction = 0.3f;
        [SerializeField, Range(0f, 1f)] private float coverMultiplier = 0.35f;
        [Tooltip("Damage ke objek lingkungan (barel lain, cover).")]
        [SerializeField, Min(0)] private int environmentDamage = 60;
        [SerializeField] private HazardType hazard = HazardType.Fire;
        [SerializeField, Min(1)] private int hazardRounds = 2;
        [Tooltip("Jeda sebelum meledak (detik, waktu game).")]
        [SerializeField, Min(0f)] private float fuseDelay = 0.15f;
        [SerializeField] private Color explosionColor = new Color(1f, 0.5f, 0.1f, 1f);

        private int currentHitPoints;
        private bool exploding;
        private Unit lastAttacker;

        public bool IsExploding => exploding;
        public int HitPoints => currentHitPoints;
        public string SaveKey => WorldObjectKeys.Of(transform);

        /// <summary>Pulihkan dari auto-save. Barel yang sudah meledak cukup dinonaktifkan (tanpa ledakan ulang).</summary>
        public void RestoreState(bool active, int hp)
        {
            if (!active)
            {
                exploding = true;
                gameObject.SetActive(false);
                return;
            }

            currentHitPoints = Mathf.Clamp(hp, 1, hitPoints);
        }

        private void Awake()
        {
            currentHitPoints = hitPoints;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (exploding || info.Amount <= 0)
            {
                return;
            }

            if (info.Attacker != null)
            {
                lastAttacker = info.Attacker;
            }

            currentHitPoints -= info.Amount;
            DestructibleCover.RaiseDamaged(transform.position, info.Amount, currentHitPoints <= 0);
            if (currentHitPoints <= 0)
            {
                exploding = true;
                StartCoroutine(Detonate());
            }
        }

        private IEnumerator Detonate()
        {
            if (fuseDelay > 0f)
            {
                yield return new WaitForSeconds(fuseDelay);
            }

            Vector3 center = transform.position;
            // Nonaktifkan dulu collider supaya ledakan ini tidak menghalangi dirinya sendiri (Linecast cover)
            // dan tidak terkena DamageEnvironment miliknya.
            gameObject.SetActive(false);
            Physics.SyncTransforms();
            if (LevelGrid.Instance != null)
            {
                LevelGrid.Instance.ScanObstacles(center, 0f); // hanya tile barel ini (Tahap 18: peta besar)
            }

            Debug.Log($"[Barel] '{name}' MELEDAK (pelaku: {(lastAttacker != null ? lastAttacker.name : "-")}).");
            AbilityStats.Record("Barel meledak");
            if (CombatVfx.Instance != null)
            {
                CombatVfx.Instance.Burst(center + Vector3.up * 0.5f, radius, explosionColor, 0.5f);
            }

            Explosion.Notify(center, radius);
            OnAnyBarrelExploded?.Invoke(this, center);
            Explosion.DamageUnits(center, radius, damage, limbFraction, edgeFraction, coverMultiplier, lastAttacker);
            Explosion.DamageEnvironment(center, radius, environmentDamage, lastAttacker);
            Explosion.SpawnHazard(center, hazard, hazardRounds, lastAttacker);
        }
    }
}
