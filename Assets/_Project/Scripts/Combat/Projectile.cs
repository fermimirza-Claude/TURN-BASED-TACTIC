using System;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>Hasil satu peluru: apa yang dikenai (atau null bila meleset sampai jarak maksimum).</summary>
    public readonly struct ProjectileHit
    {
        public readonly Collider Collider;
        public readonly IDamageable Damageable;
        public readonly Vector3 Point;

        public ProjectileHit(Collider collider, IDamageable damageable, Vector3 point)
        {
            Collider = collider;
            Damageable = damageable;
            Point = point;
        }

        public bool HitSomething => Collider != null;
    }

    /// <summary>
    /// Proyektil balistik "nyata" tanpa Rigidbody.
    ///
    /// Setiap frame peluru maju sejauh (kecepatan * dt). Sebelum maju, Physics.Raycast dilakukan sepanjang
    /// segmen itu, jadi peluru cepat tidak bisa "menembus" tembok tipis (continuous collision detection manual).
    /// Trade-off vs Rigidbody: lebih murah di mobile (tanpa simulasi fisika penuh), deterministik,
    /// dan tetap bisa ditambah gravitasi/drop nanti dengan mengubah 'velocity' per frame.
    /// Objek dipakai ulang lewat ProjectilePool (tidak ada Instantiate/Destroy per tembakan).
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        private Vector3 velocity;
        private float remainingRange;
        private DamageInfo damageTemplate;
        private LayerMask hitMask;
        private Transform ignoredRoot;
        private Action<Projectile, ProjectileHit> onFinished;
        private TrailRenderer trail;
        private bool isFlying;

        private void Awake()
        {
            trail = GetComponent<TrailRenderer>();
        }

        /// <summary>
        /// Luncurkan peluru. 'damage' = template DamageInfo (jumlah, jenis, penyerang); titik & arah kena diisi saat tabrakan.
        /// </summary>
        public void Launch(Vector3 origin, Vector3 direction, float speed, float range, DamageInfo damage, LayerMask mask,
            Transform ignore, Action<Projectile, ProjectileHit> finishedCallback)
        {
            transform.position = origin;
            transform.rotation = Quaternion.LookRotation(direction);
            velocity = direction.normalized * speed;
            remainingRange = range;
            damageTemplate = damage;
            hitMask = mask;
            ignoredRoot = ignore;
            onFinished = finishedCallback;
            isFlying = true;

            if (trail != null)
            {
                trail.Clear(); // buang jejak dari pemakaian sebelumnya di pool
            }
        }

        private void Update()
        {
            if (!isFlying)
            {
                return;
            }

            float step = velocity.magnitude * Time.deltaTime;
            if (step > remainingRange)
            {
                step = remainingRange;
            }

            Vector3 position = transform.position;
            Vector3 direction = velocity.normalized;

            // Raycast sepanjang langkah frame ini. Bila mengenai collider penembak sendiri (root atau hitbox
            // bagian tubuhnya), lanjutkan raycast dari titik itu (maks. 4 kali) supaya peluru tidak berhenti
            // di badan/tangan penembak.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (!Physics.Raycast(position, direction, out RaycastHit hit, step, hitMask, QueryTriggerInteraction.Ignore))
                {
                    break;
                }

                if (ignoredRoot != null && hit.collider.transform.IsChildOf(ignoredRoot))
                {
                    float travelled = hit.distance + 0.01f;
                    position += direction * travelled;
                    step -= travelled;
                    remainingRange -= travelled;
                    continue;
                }

                // GetComponentInParent hanya saat kena (sekali per peluru), bukan per frame.
                IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    DamageInfo info = damageTemplate;
                    info.Point = hit.point;
                    info.Direction = direction;
                    damageable.TakeDamage(info);
                }
                Finish(new ProjectileHit(hit.collider, damageable, hit.point), hit.point);
                return;
            }

            position += direction * step;
            remainingRange -= step;
            transform.position = position;

            if (remainingRange <= 0f)
            {
                Finish(default, position);
            }
        }

        private void Finish(ProjectileHit hit, Vector3 finalPosition)
        {
            transform.position = finalPosition;
            isFlying = false;
            Action<Projectile, ProjectileHit> callback = onFinished;
            onFinished = null;
            callback?.Invoke(this, hit);
        }
    }
}
