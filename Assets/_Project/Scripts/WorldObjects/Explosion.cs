using System;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.WorldObjects
{
    /// <summary>
    /// Utilitas ledakan bersama (Tahap 14), statis & tanpa alokasi (buffer tetap):
    ///  - OnAnyExplosion: event untuk game feel (screen shake) — granat, skill area, barel.
    ///  - DamageEnvironment: damage ke objek lingkungan (barel, cover hancur, dinding Bulwark) dalam radius,
    ///    sehingga granat memicu barel berantai dan meruntuhkan cover.
    ///  - DamageUnits: damage ke unit dalam radius dengan falloff linear + pengurangan bila terhalang obstacle
    ///    (dipakai barel; granat tetap memakai jalurnya sendiri di ItemActionSystem).
    /// </summary>
    public static class Explosion
    {
        /// <summary>Parameter: pusat ledakan, radius (meter).</summary>
        public static event Action<Vector3, float> OnAnyExplosion;

        /// <summary>Layer collider lingkungan yang bisa rusak (Obstacle = 7).</summary>
        public static LayerMask EnvironmentMask = 1 << 7;

        /// <summary>Layer penghalang untuk cek "terlindung dari ledakan".</summary>
        public static LayerMask BlockingMask = 1 << 7;

        private static readonly Collider[] overlap = new Collider[48];
        private static readonly List<IDamageable> damaged = new List<IDamageable>(16);
        private static readonly List<Unit> unitBuffer = new List<Unit>(24);

        public static void Notify(Vector3 center, float radius) => OnAnyExplosion?.Invoke(center, radius);

        /// <summary>
        /// Damage objek lingkungan dalam radius. Damage menurun linear ke 'edgeFraction' di tepi.
        /// Satu objek dengan beberapa collider hanya kena sekali (daftar 'damaged').
        /// Mengembalikan jumlah objek yang kena.
        /// </summary>
        public static int DamageEnvironment(Vector3 center, float radius, int damage, Unit attacker, float edgeFraction = 0.5f, UnityEngine.Object ignore = null)
        {
            if (damage <= 0 || radius <= 0f)
            {
                return 0;
            }

            int count = Physics.OverlapSphereNonAlloc(center + Vector3.up * 0.5f, radius, overlap, EnvironmentMask, QueryTriggerInteraction.Ignore);
            damaged.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlap[i];
                if (hit == null || !hit.gameObject.activeInHierarchy)
                {
                    continue;
                }

                IDamageable target = hit.GetComponentInParent<IDamageable>();
                if (target == null || damaged.Contains(target) || ReferenceEquals(target, ignore))
                {
                    continue;
                }

                damaged.Add(target);
            }

            // Damage diberikan setelah pengumpulan selesai: TakeDamage bisa menonaktifkan objek lain (berantai).
            for (int i = 0; i < damaged.Count; i++)
            {
                Component component = damaged[i] as Component;
                Vector3 position = component != null ? component.transform.position : center;
                float t = Mathf.Clamp01(Vector3.Distance(Flat(position), Flat(center)) / radius);
                int amount = Mathf.RoundToInt(damage * Mathf.Lerp(1f, edgeFraction, t));
                Vector3 direction = position - center;
                direction.y = 0f;
                damaged[i].TakeDamage(new DamageInfo(amount, DamageType.Explosive, attacker, position,
                    direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up));
            }

            return damaged.Count;
        }

        /// <summary>
        /// Damage ledakan ke unit dalam radius (kedua pihak). Falloff linear ke edgeFraction; bila garis dari pusat ke
        /// badan target terhalang obstacle, damage dikali coverMultiplier. Mengembalikan jumlah unit yang kena.
        /// </summary>
        public static int DamageUnits(Vector3 center, float radius, int damage, float limbFraction, float edgeFraction,
            float coverMultiplier, Unit attacker)
        {
            unitBuffer.Clear();
            IReadOnlyList<Unit> all = Unit.AllUnits;
            for (int i = 0; i < all.Count; i++)
            {
                Unit unit = all[i];
                if (!unit.IsDead && Vector3.Distance(Flat(unit.transform.position), Flat(center)) <= radius)
                {
                    unitBuffer.Add(unit);
                }
            }

            for (int i = 0; i < unitBuffer.Count; i++)
            {
                Unit unit = unitBuffer[i];
                if (unit.IsDead)
                {
                    continue;
                }

                Vector3 body = unit.transform.position + Vector3.up * 1f;
                Vector3 origin = center + Vector3.up * 0.6f;
                float t = Mathf.Clamp01(Vector3.Distance(Flat(unit.transform.position), Flat(center)) / radius);
                float amount = damage * Mathf.Lerp(1f, edgeFraction, t);
                if (Physics.Linecast(origin, body, BlockingMask, QueryTriggerInteraction.Ignore))
                {
                    amount *= coverMultiplier;
                }

                int unitDamage = Mathf.RoundToInt(amount);
                if (unitDamage <= 0)
                {
                    continue;
                }

                Vector3 away = unit.transform.position - center;
                away.y = 0f;
                DamageInfo info = new DamageInfo(unitDamage, DamageType.Explosive, attacker, center,
                    away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.down);
                if (unit.Limbs != null && unit.Limbs.HasBodyPlan)
                {
                    unit.Limbs.ApplyBlastDamage(info, Mathf.RoundToInt(unitDamage * limbFraction));
                }
                else
                {
                    unit.TakeDamage(info);
                }
            }

            return unitBuffer.Count;
        }

        /// <summary>Pasang hazard (api) di tile pusat + 4 tetangga yang bukan obstacle.</summary>
        public static void SpawnHazard(Vector3 center, HazardType type, int rounds, Unit source)
        {
            LevelGrid grid = LevelGrid.Instance;
            if (type == HazardType.None || grid == null || HazardSystem.Instance == null)
            {
                return;
            }

            GridPosition tile = grid.GetGridPosition(center);
            HazardSystem.Instance.CreateHazard(tile, type, rounds, source);
            for (int i = 0; i < CoverSystem.CardinalOffsets.Length; i++)
            {
                GridPosition neighbour = tile + CoverSystem.CardinalOffsets[i];
                if (grid.TryGetGridObject(neighbour, out GridObject gridObject) && !gridObject.IsObstacle)
                {
                    HazardSystem.Instance.CreateHazard(neighbour, type, rounds, source);
                }
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
