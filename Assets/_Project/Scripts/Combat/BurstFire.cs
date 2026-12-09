using System;
using System.Collections;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>Hasil satu burst (dipakai ulang oleh pemanggil supaya tidak alokasi tiap tembakan).</summary>
    public sealed class BurstResult
    {
        public int Fired;
        public int OnTarget;
        public int Pending;

        public void Reset()
        {
            Fired = 0;
            OnTarget = 0;
            Pending = 0;
        }
    }

    /// <summary>
    /// Logika tembakan yang dipakai bersama oleh pemain (FreeAimController), AI musuh, dan Overwatch.
    /// Satu tempat untuk matematika sebaran + penembakan proyektil, jadi semua penembak memakai
    /// aturan balistik yang sama persis (prinsip DRY / Single Source of Truth).
    /// </summary>
    public static class BurstFire
    {
        /// <summary>Batas spread supaya kerucut tidak absurd walau semua debuff menumpuk.</summary>
        public const float MaxSpreadAngle = 45f;

        /// <summary>
        /// Titik acak di dalam lingkaran satuan. Jari-jari r = u (linear, bukan sqrt(u)):
        /// distribusi ini memusat ke tengah sehingga P(r &lt; 0.5) = 50%, sesuai arti lingkaran dalam reticle
        /// ("setengah peluru jatuh di lingkaran dalam"). Dengan sqrt(u) (seragam per luas) hanya 25%.
        /// </summary>
        public static Vector2 RandomSpreadOffset(float u1, float u2)
        {
            float angle = u1 * Mathf.PI * 2f;
            float radius = u2;
            return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        /// <summary>
        /// Ubah offset 2D (dalam lingkaran satuan) menjadi arah 3D di dalam kerucut sebaran.
        /// Bayangkan bidang di jarak 1 m di depan moncong: lingkaran luar di bidang itu berjari-jari tan(sudut).
        /// Titik (x * tan, y * tan, 1) di ruang lokal arah tembak, dinormalisasi, adalah arah peluru.
        /// </summary>
        public static Vector3 SpreadDirection(Vector3 forward, Vector2 offset, float spreadAngle)
        {
            float tan = Mathf.Tan(spreadAngle * Mathf.Deg2Rad);
            Vector3 local = new Vector3(offset.x * tan, offset.y * tan, 1f);
            return (Quaternion.LookRotation(forward) * local).normalized;
        }

        /// <summary>
        /// Posisi moncong senjata: 0.3 m ke kanan bahu dan 0.7 m ke depan mata.
        /// 'right' = Cross(up, arah) = vektor kanan horizontal terhadap arah bidik.
        /// </summary>
        public static Vector3 GetMuzzlePosition(Vector3 eye, Vector3 aimDirection)
        {
            Vector3 right = Vector3.Cross(Vector3.up, aimDirection);
            right = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
            return eye + right * 0.3f + aimDirection * 0.7f;
        }

        /// <summary>
        /// Spread efektif = spread senjata x debuff limb penembak (tangan/kepala hancur)
        /// x modifier kelas/status (Quick Aim, Master Marksman, ...).
        /// </summary>
        public static float GetSpreadAngle(Unit shooter, WeaponDefinition weapon)
        {
            float multiplier = shooter != null && shooter.Limbs != null ? shooter.Limbs.SpreadMultiplier : 1f;
            if (shooter != null)
            {
                multiplier *= shooter.ExternalSpreadMultiplier; // organ boss (Tahap 16)
            }

            if (shooter != null && shooter.Abilities != null)
            {
                multiplier *= shooter.Abilities.GetSpreadMultiplier();
            }

            return Mathf.Min(weapon.SpreadAngle * multiplier, MaxSpreadAngle);
        }

        /// <summary>
        /// Tembakkan satu burst proyektil nyata dan tunggu sampai semua peluru selesai (kena/meleset).
        /// Dipakai dengan 'yield return' dari coroutine pemanggil. AP TIDAK dipotong di sini.
        /// </summary>
        public static IEnumerator Fire(Unit shooter, Unit target, WeaponDefinition weapon, Vector3 muzzle, Vector3 aimDirection,
            float spreadAngle, LayerMask hitMask, BurstResult result, Action<ProjectileHit> onEachHit = null)
        {
            result.Reset();
            if (ProjectilePool.Instance == null || weapon == null)
            {
                yield break;
            }

            int bullets = weapon.BulletsPerShot;
            DamageInfo damage = new DamageInfo(weapon.DamagePerBullet, weapon.DamageType, shooter, muzzle, aimDirection);

            // Menembak membuka penyamaran (Stealth) SETELAH burst: damage burst ini masih mendapat Sneak Attack.
            UnitAbilities shooterAbilities = shooter != null ? shooter.Abilities : null;
            WaitForSeconds interval = new WaitForSeconds(weapon.TimeBetweenBullets);

            // Satu closure per burst (bukan per frame): menghitung peluru yang masih terbang dan yang kena target.
            Action<ProjectileHit> handleHit = hit =>
            {
                result.Pending--;
                if (target != null && target.OwnsCollider(hit.Collider))
                {
                    result.OnTarget++;
                }

                onEachHit?.Invoke(hit);
            };

            for (int i = 0; i < bullets; i++)
            {
                Vector2 offset = RandomSpreadOffset(UnityEngine.Random.value, UnityEngine.Random.value);
                Vector3 direction = SpreadDirection(aimDirection, offset, spreadAngle);
                result.Pending++;
                result.Fired++;

                ProjectilePool.Instance.Fire(muzzle, direction, weapon.ProjectileSpeed, weapon.MaxRange,
                    damage, hitMask, shooter.transform, handleHit);

                if (i < bullets - 1)
                {
                    yield return interval;
                }
            }

            while (result.Pending > 0)
            {
                yield return null;
            }

            // Status "sekali pakai" (Quick Aim, Armor Break, Stealth) habis setelah serangan ini.
            if (shooterAbilities != null)
            {
                shooterAbilities.NotifyAttackPerformed();
            }

            // Reaksi yang dipicu burst ini (mis. Return Fire target) dijalankan berurutan sebelum giliran lanjut.
            yield return CombatReactions.ResolvePending();
        }
    }
}
