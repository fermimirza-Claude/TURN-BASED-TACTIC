using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Pool;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Pool proyektil + efek tumbukan. Peluru dibuat lewat kode (bola kecil + TrailRenderer sebagai tracer),
    /// jadi tidak perlu Prefab untuk tahap ini; bisa diganti Prefab di Inspector nanti.
    /// Proyektil tetap aktif sebentar setelah kena supaya ekor tracer sempat memudar, lalu dikembalikan ke pool.
    /// </summary>
    public class ProjectilePool : MonoBehaviour
    {
        public static ProjectilePool Instance { get; private set; }

        [Tooltip("Prefab opsional (harus punya komponen Projectile). Kosongkan untuk tracer bawaan.")]
        [SerializeField] private Projectile projectilePrefab;

        [SerializeField] private Color tracerColor = new Color(1f, 0.85f, 0.4f, 1f);
        [SerializeField, Min(0.01f)] private float tracerWidth = 0.06f;
        [SerializeField, Min(0.01f)] private float tracerTime = 0.08f;
        [SerializeField, Min(1)] private int prewarmCount = 12;

        private ObjectPool<Projectile> pool;
        private Material tracerMaterial;
        private WaitForSeconds releaseDelay;

        private void Awake()
        {
            Instance = this;
            tracerMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Tracer (Runtime)" };
            releaseDelay = new WaitForSeconds(tracerTime);

            pool = new ObjectPool<Projectile>(Create,
                p => p.gameObject.SetActive(true),
                p => p.gameObject.SetActive(false),
                p => { if (p != null) Destroy(p.gameObject); },
                false, prewarmCount, 128);

            // Prewarm: buat beberapa peluru di awal supaya tembakan pertama tidak memicu alokasi/hiccup.
            Projectile[] warm = new Projectile[prewarmCount];
            for (int i = 0; i < prewarmCount; i++) warm[i] = pool.Get();
            for (int i = 0; i < prewarmCount; i++) pool.Release(warm[i]);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (tracerMaterial != null)
            {
                Destroy(tracerMaterial);
            }
        }

        /// <summary>Tembakkan satu proyektil. ignore = root penembak (semua collider di bawahnya diabaikan). onHit dipanggil saat peluru kena/meleset.</summary>
        public void Fire(Vector3 origin, Vector3 direction, float speed, float range, DamageInfo damage, LayerMask mask,
            Transform ignore, Action<ProjectileHit> onHit)
        {
            Projectile projectile = pool.Get();
            projectile.Launch(origin, direction, speed, range, damage, mask, ignore, (p, hit) =>
            {
                onHit?.Invoke(hit);
                StartCoroutine(ReleaseAfterTrail(p));
            });
        }

        private IEnumerator ReleaseAfterTrail(Projectile projectile)
        {
            yield return releaseDelay;
            pool.Release(projectile);
        }

        private Projectile Create()
        {
            if (projectilePrefab != null)
            {
                Projectile instance = Instantiate(projectilePrefab, transform);
                instance.gameObject.SetActive(false);
                return instance;
            }

            GameObject bullet = new GameObject("Projectile");
            bullet.transform.SetParent(transform, false);

            TrailRenderer trail = bullet.AddComponent<TrailRenderer>();
            trail.sharedMaterial = tracerMaterial;
            trail.time = tracerTime;
            trail.startWidth = tracerWidth;
            trail.endWidth = 0f;
            trail.startColor = tracerColor;
            trail.endColor = new Color(tracerColor.r, tracerColor.g, tracerColor.b, 0f);
            trail.minVertexDistance = 0.2f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;

            Projectile projectile = bullet.AddComponent<Projectile>();
            bullet.SetActive(false);
            return projectile;
        }
    }
}
