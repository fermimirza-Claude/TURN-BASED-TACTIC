using System.Collections;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Aturan AI untuk buff diri (kapan buff ini bernilai).</summary>
    public enum SelfBuffAIRule
    {
        /// <summary>Quick Aim: sebelum menembak (diskon AP + akurasi).</summary>
        BeforeShot = 0,

        /// <summary>Rapid Clearance: sebelum tembakan yang kemungkinan membunuh.</summary>
        KillSecure = 1,

        /// <summary>Adrenaline Rush: saat AP banyak & ada target (lebih banyak tembakan).</summary>
        ActionBurst = 2,

        /// <summary>Armor Break: sebelum menembak target berarmor.</summary>
        ArmorBreak = 3,

        /// <summary>Vanish: setelah tidak bisa menembak lagi, di balik cover.</summary>
        Stealth = 4,

        /// <summary>Hazard Immunity: saat terkena/di dekat api & asam.</summary>
        HazardCleanse = 5
    }

    /// <summary>
    /// Buff diri: menerapkan status ke pemakai (Quick Aim, Rapid Clearance, Adrenaline Rush, Armor Break,
    /// Vanish, Hazard Immunity) dan opsional membersihkan status berbahaya. Semua angka efek ada di
    /// StatusEffectDefinition yang dirujuk, jadi satu kelas ini cukup untuk enam skill berbeda.
    /// </summary>
    [CreateAssetMenu(fileName = "AB_SelfBuff", menuName = "Turn Based Tactics/Abilities/Active - Self Buff")]
    public class SelfBuffAbility : ActiveAbilityDefinition
    {
        [SerializeField] private StatusEffectDefinition status;

        [Tooltip("Butuh berdiri di sebelah cover (Vanish).")]
        [SerializeField] private bool requiresCover;

        [Tooltip("Status berbahaya dengan jenis damage ini dihapus saat dipakai (Hazard Immunity).")]
        [SerializeField] private DamageTypeMask cleanse;

        [SerializeField] private SelfBuffAIRule aiRule = SelfBuffAIRule.BeforeShot;
        [SerializeField] private Color effectColor = new Color(0.4f, 0.8f, 1f, 0.6f);

        public StatusEffectDefinition Status => status;

        public override bool CanUseSpecific(Unit user, out string reason)
        {
            reason = string.Empty;
            if (status != null && user.Abilities.HasStatus(status))
            {
                reason = $"{status.DisplayName} already active";
                return false;
            }

            if (requiresCover && CoverSystem.GetBestCover(LevelGrid.Instance, user.GridPosition) == CoverType.None)
            {
                reason = "Must be next to cover";
                return false;
            }

            return true;
        }

        public override string DescribePreview(Unit user, GridPosition tile) =>
            status != null ? $"{DisplayName}: {status.DisplayName} ({Description})" : DisplayName;

        public override IEnumerator Execute(AbilityContext context)
        {
            Unit user = context.User;
            int cleansed = cleanse != DamageTypeMask.None ? user.Abilities.CleanseHarmful(cleanse) : 0;
            bool applied = status != null && user.Abilities.ApplyStatus(status, user);
            if (CombatVfx.Instance != null)
            {
                yield return CombatVfx.Instance.BurstRoutine(user.transform.position, 1.3f, effectColor, 0.4f);
            }

            context.Summary = cleansed > 0
                ? $"{user.ClassName}: {DisplayName} (+{status?.DisplayName}, {cleansed} effects cleansed)"
                : $"{user.ClassName}: {DisplayName}{(applied ? string.Empty : " (no effect)")}";
        }

        public override float EvaluateForAI(AbilityAIQuery query, out GridPosition tile)
        {
            Unit user = query.User;
            tile = user.GridPosition;
            int cost = user.Abilities.GetCost(user.Abilities.FindSlot(this));
            int apAfter = user.ActionPoints - cost;
            Unit target = query.ShotTarget;
            int shotCost = user.ShotCost;

            switch (aiRule)
            {
                case SelfBuffAIRule.BeforeShot:
                {
                    if (target == null || status == null)
                    {
                        return 0f;
                    }

                    int discounted = Mathf.Max(1, shotCost - status.ShotCostReduction);
                    if (apAfter < discounted)
                    {
                        return 0f;
                    }

                    // Membuka tembakan yang tadinya tidak terjangkau AP = bernilai satu tembakan penuh.
                    return user.ActionPoints < shotCost ? query.ShotValue : query.ShotValue * 0.45f;
                }
                case SelfBuffAIRule.KillSecure:
                    return target != null && apAfter >= shotCost && target.HitPoints <= query.ShotValue * 1.6f ? 18f : 0f;
                case SelfBuffAIRule.ActionBurst:
                {
                    if (target == null || shotCost <= 1 || apAfter < 2)
                    {
                        return 0f;
                    }

                    int shotsWithout = user.ActionPoints / shotCost;
                    int extraShots = apAfter - shotsWithout;
                    return extraShots * query.ShotValue * 0.6f - 12f;
                }
                case SelfBuffAIRule.ArmorBreak:
                {
                    if (target == null || apAfter < shotCost || target.Limbs == null || user.Weapon == null)
                    {
                        return 0f;
                    }

                    int armor = target.Limbs.AverageArmor;
                    return armor >= 3 ? armor * user.Weapon.BulletsPerShot * 0.6f + 6f : 0f;
                }
                case SelfBuffAIRule.Stealth:
                {
                    if (query.CanShootNow && target != null)
                    {
                        return 0f; // tembak dulu; Vanish dipakai dengan sisa AP
                    }

                    AbilityUtil.FindNearestOpponent(user, query.Opponents, out float distance);
                    if (distance > 12f)
                    {
                        return 0f;
                    }

                    return user.HitPoints < user.MaxHitPoints * 0.5f ? 24f : 14f;
                }
                case SelfBuffAIRule.HazardCleanse:
                {
                    var statuses = user.Abilities.Statuses;
                    for (int i = 0; i < statuses.Count; i++)
                    {
                        if (statuses[i].Definition.IsHarmful && statuses[i].Definition.IsBlockedBy(cleanse))
                        {
                            return 30f;
                        }
                    }

                    HazardSystem hazards = HazardSystem.Instance;
                    bool hazardNear = hazards != null && hazards.CountHazardsNear(user.GridPosition, 3) > 0;
                    return hazardNear && (!query.CanShootNow || target == null) ? 12f : 0f;
                }
                default:
                    return 0f;
            }
        }
    }
}
