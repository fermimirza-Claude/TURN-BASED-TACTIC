using System.Collections;
using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Skill area (satu kelas data-driven untuk banyak skill):
    ///   - War Cry       : berpusat di diri (Self), status Intimidated (-2 AP) ke lawan dalam radius.
    ///   - Acid/Fire Barrage: damage api + tile api (tengah & sisi) + tile asam (diagonal) yang bertahan beberapa ronde.
    ///   - Cluster Bomb  : ledakan besar + menghancurkan obstacle/cover (Full Cover juga) dalam radius.
    ///   - Shredder Round: damage kecil + mengikis armor SEMUA bagian tubuh lawan di area.
    ///   - Mind Crush    : damage psikis menembus armor.
    ///
    /// Unit terkena bila jarak tile-nya ke pusat ≤ radius (Euclid, satuan tile). Damage memakai pipeline
    /// DamageResolver yang sama dengan peluru (Marked, Phalanx, imunitas, armor berlaku konsisten).
    /// </summary>
    [CreateAssetMenu(fileName = "AB_Area", menuName = "Turn Based Tactics/Abilities/Active - Area")]
    public class AreaAbility : ActiveAbilityDefinition
    {
        [Header("Damage")]
        [SerializeField, Min(0)] private int damage;
        [SerializeField] private DamageType damageType = DamageType.Explosive;
        [SerializeField] private bool ignoreArmor;

        [Tooltip("Fraksi damage yang juga mengenai SETIAP bagian tubuh (ledakan). 0 = hanya HP total.")]
        [SerializeField, Range(0f, 1f)] private float limbDamageFraction = 0.3f;

        [Tooltip("Kawan (dan diri sendiri) ikut terkena.")]
        [SerializeField] private bool friendlyFire;

        [Header("Efek tambahan")]
        [Tooltip("Armor yang dikikis dari semua bagian tubuh lawan di area.")]
        [SerializeField, Min(0)] private int armorShred;

        [SerializeField] private StatusEffectDefinition statusToOpponents;
        [SerializeField, Range(0f, 1f)] private float statusChance = 1f;

        [Header("Hazard tile")]
        [Tooltip("Hazard di tile pusat & 4 sisi.")]
        [SerializeField] private HazardType primaryHazard = HazardType.None;

        [Tooltip("Hazard di tile area lainnya (mis. diagonal).")]
        [SerializeField] private HazardType secondaryHazard = HazardType.None;

        [SerializeField, Min(1)] private int hazardRounds = 2;

        [Header("Hancurkan cover")]
        [Tooltip("Radius (tile) obstacle yang dihancurkan (0 = tidak ada).")]
        [SerializeField, Min(0f)] private float destroyCoverRadiusTiles;

        [Header("Visual")]
        [Tooltip("Animasi proyektil melengkung dari pemakai ke sasaran.")]
        [SerializeField] private bool lobProjectile = true;

        [SerializeField] private Color vfxColor = new Color(1f, 0.5f, 0.15f, 0.7f);

        private static readonly List<Unit> hitBuffer = new List<Unit>(8);
        private static readonly List<GridPosition> tileBuffer = new List<GridPosition>(32);
        private static readonly Collider[] overlapBuffer = new Collider[32];

        private bool IsSelfCentered => Targeting == AbilityTargeting.Self;

        public override string DescribePreview(Unit user, GridPosition tile)
        {
            CollectTargets(user, tile, hitBuffer);
            StringBuilder builder = new StringBuilder(128);
            builder.Append(DisplayName).Append(": ");
            if (hitBuffer.Count == 0)
            {
                builder.Append("no units");
            }

            for (int i = 0; i < hitBuffer.Count; i++)
            {
                if (i > 0) builder.Append(", ");
                Unit unit = hitBuffer[i];
                builder.Append(unit.ClassName);
                if (damage > 0) builder.Append(" -").Append(damage);
                if (unit.IsEnemy == user.IsEnemy) builder.Append(" (ALLY!)");
            }

            if (destroyCoverRadiusTiles > 0f) builder.Append(" | hancurkan cover");
            if (primaryHazard != HazardType.None) builder.Append(" | tile api/asam ").Append(hazardRounds).Append(" ronde");
            if (armorShred > 0) builder.Append(" | armor -").Append(armorShred);
            return builder.ToString();
        }

        /// <summary>Unit yang akan terkena bila skill dipusatkan di 'center'.</summary>
        private void CollectTargets(Unit user, GridPosition center, List<Unit> results)
        {
            results.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];
                if (unit.IsDead || AbilityUtil.TileDistance(center, unit.GridPosition) > AreaRadiusTiles + 0.01f)
                {
                    continue;
                }

                bool ally = unit.IsEnemy == user.IsEnemy;
                if (IsSelfCentered && unit == user)
                {
                    continue;
                }

                if (ally && !friendlyFire)
                {
                    continue;
                }

                results.Add(unit);
            }
        }

        public override IEnumerator Execute(AbilityContext context)
        {
            Unit user = context.User;
            GridPosition center = context.TargetTile;
            LevelGrid grid = LevelGrid.Instance;
            Vector3 centerWorld = grid.GetWorldPosition(center);
            float radiusMeters = Mathf.Max(0.6f, AreaRadiusTiles) * grid.CellSize;

            if (lobProjectile && !IsSelfCentered && CombatVfx.Instance != null)
            {
                yield return CombatVfx.Instance.LobRoutine(user.transform.position + Vector3.up * 0.5f, centerWorld + Vector3.up * 0.2f,
                    3f, 0.6f, vfxColor);
            }

            if (CombatVfx.Instance != null)
            {
                CombatVfx.Instance.Burst(centerWorld + Vector3.up * 0.5f, radiusMeters, vfxColor, 0.5f);
            }

            int destroyed = destroyCoverRadiusTiles > 0f ? DestroyCover(centerWorld, destroyCoverRadiusTiles * grid.CellSize) : 0;

            // Salin daftar korban: damage bisa membunuh unit (AllUnits berubah).
            CollectTargets(user, center, hitBuffer);
            int hits = 0;
            int statuses = 0;
            for (int i = 0; i < hitBuffer.Count; i++)
            {
                Unit unit = hitBuffer[i];
                if (unit.IsDead)
                {
                    continue;
                }

                hits++;
                bool opponent = unit.IsEnemy != user.IsEnemy;
                if (armorShred > 0 && opponent && unit.Limbs != null)
                {
                    unit.Limbs.ShredAllArmor(armorShred);
                }

                if (damage > 0)
                {
                    Vector3 direction = unit.transform.position - centerWorld;
                    direction.y = 0f;
                    DamageInfo info = new DamageInfo(damage, damageType, user, unit.transform.position,
                        direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.down, ignoreArmor);
                    if (unit.Limbs != null && unit.Limbs.HasBodyPlan && limbDamageFraction > 0f)
                    {
                        info.Point = centerWorld;
                        unit.Limbs.ApplyBlastDamage(info, Mathf.RoundToInt(damage * limbDamageFraction));
                    }
                    else
                    {
                        unit.TakeDamage(info);
                    }
                }

                if (statusToOpponents != null && opponent && !unit.IsDead && Random.value <= statusChance &&
                    unit.Abilities.ApplyStatus(statusToOpponents, user))
                {
                    statuses++;
                }
            }

            // Tahap 14: skill area yang memberi damage menggoyang kamera; damage ledakan juga mengenai barel/cover.
            if (damage > 0)
            {
                TurnBasedTactics.WorldObjects.Explosion.Notify(centerWorld, radiusMeters);
                if (damageType == DamageType.Explosive)
                {
                    TurnBasedTactics.WorldObjects.Explosion.DamageEnvironment(centerWorld, radiusMeters, damage, user);
                }
            }

            int hazards = 0;
            if (primaryHazard != HazardType.None && HazardSystem.Instance != null)
            {
                CollectAffectedTiles(user, center, tileBuffer);
                for (int i = 0; i < tileBuffer.Count; i++)
                {
                    GridPosition tile = tileBuffer[i];
                    bool primary = Mathf.Abs(tile.x - center.x) + Mathf.Abs(tile.z - center.z) <= 1;
                    HazardType type = primary ? primaryHazard : secondaryHazard;
                    if (type == HazardType.None || (grid.TryGetGridObject(tile, out GridObject gridObject) && gridObject.IsObstacle))
                    {
                        continue;
                    }

                    HazardSystem.Instance.CreateHazard(tile, type, hazardRounds, user);
                    hazards++;
                }

                // Unit yang sudah berdiri di area langsung terpapar.
                for (int i = 0; i < hitBuffer.Count; i++)
                {
                    if (!hitBuffer[i].IsDead)
                    {
                        HazardSystem.Instance.ExposeUnit(hitBuffer[i]);
                    }
                }
            }

            StringBuilder summary = new StringBuilder(96);
            summary.Append(user.ClassName).Append(' ').Append(DisplayName).Append(": ").Append(hits).Append(" units hit");
            if (statuses > 0 && statusToOpponents != null) summary.Append(", ").Append(statuses).Append("x ").Append(statusToOpponents.DisplayName);
            if (destroyed > 0) summary.Append(", ").Append(destroyed).Append(" cover destroyed");
            if (hazards > 0) summary.Append(", ").Append(hazards).Append(" tile hazard");
            if (armorShred > 0) summary.Append(", armor -").Append(armorShred);
            context.Summary = summary.ToString();
            yield return new WaitForSeconds(0.25f);
        }

        /// <summary>
        /// Hancurkan obstacle di radius: OverlapSphereNonAlloc (buffer tetap) pada layer Obstacle, objeknya
        /// dinonaktifkan, lalu grid dipindai ulang supaya cover/pathfinding ikut berubah. Dinding Bulwark dilewati.
        /// </summary>
        private int DestroyCover(Vector3 center, float radiusMeters)
        {
            AbilitySystem system = AbilitySystem.Instance;
            if (system == null)
            {
                return 0;
            }

            int count = Physics.OverlapSphereNonAlloc(center + Vector3.up * 0.75f, radiusMeters, overlapBuffer,
                system.ObstacleMask, QueryTriggerInteraction.Ignore);
            int destroyed = 0;
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlapBuffer[i];
                if (hit == null || !hit.gameObject.activeInHierarchy || hit.GetComponent<ShieldWall>() != null)
                {
                    continue;
                }

                hit.gameObject.SetActive(false);
                destroyed++;
            }

            if (destroyed > 0)
            {
                Physics.SyncTransforms();
                LevelGrid.Instance.ScanObstacles();
                AbilityStats.Record("Cover dihancurkan");
                Debug.Log($"[Skill] {DisplayName} menghancurkan {destroyed} obstacle.");
            }

            return destroyed;
        }

        public override float EvaluateForAI(AbilityAIQuery query, out GridPosition tile)
        {
            Unit user = query.User;
            tile = user.GridPosition;
            if (IsSelfCentered)
            {
                return Score(user, user.GridPosition);
            }

            float best = 0f;
            for (int i = 0; i < query.Opponents.Count; i++)
            {
                GridPosition candidate = query.Opponents[i].GridPosition;
                if (!IsValidTarget(user, candidate, out _))
                {
                    continue;
                }

                float value = Score(user, candidate);
                if (value > best)
                {
                    best = value;
                    tile = candidate;
                }
            }

            return best;
        }

        /// <summary>Nilai AI: damage ke lawan (perkiraan setelah armor) + nilai status/shred/hazard - 2x luka kawan.</summary>
        private float Score(Unit user, GridPosition center)
        {
            CollectTargets(user, center, hitBuffer);
            float value = 0f;
            int opponents = 0;
            for (int i = 0; i < hitBuffer.Count; i++)
            {
                Unit unit = hitBuffer[i];
                int armor = ignoreArmor || !DamageTypes.IsBlockedByArmor(damageType) || unit.Limbs == null ? 0 : unit.Limbs.GetArmor(BodyPartType.Torso);
                float dealt = Mathf.Max(0, damage - armor);
                if (unit.IsEnemy == user.IsEnemy)
                {
                    value -= dealt * 2f + 10f;
                    continue;
                }

                if (unit.Abilities != null && unit.Abilities.IsStealthed)
                {
                    continue;
                }

                opponents++;
                value += dealt;
                if (statusToOpponents != null && !unit.Abilities.HasStatus(statusToOpponents)) value += 14f * statusChance;
                if (armorShred > 0 && unit.Limbs != null) value += Mathf.Min(armorShred, unit.Limbs.AverageArmor) * 3f + 4f;
                if (primaryHazard != HazardType.None) value += 8f;
                if (destroyCoverRadiusTiles > 0f && CoverSystem.GetBestCover(LevelGrid.Instance, unit.GridPosition) != CoverType.None) value += 12f;
            }

            return opponents > 0 ? value : 0f;
        }
    }
}
