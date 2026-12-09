using System.Collections;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    public enum TargetUnitAIRule
    {
        /// <summary>Marked for Death: tandai musuh terkuat yang terlihat.</summary>
        MarkTarget = 0,

        /// <summary>Mind Control: ambil alih musuh paling berbahaya.</summary>
        MindControl = 1,

        /// <summary>Field Repair: pulihkan kawan dengan bagian tubuh hancur / HP rendah.</summary>
        Repair = 2
    }

    /// <summary>
    /// Skill ke satu unit (kawan atau lawan): terapkan status (Marked for Death, Mind Control) dan/atau
    /// pemulihan (Field Repair: HP + memulihkan bagian tubuh yang hancur).
    /// </summary>
    [CreateAssetMenu(fileName = "AB_TargetUnit", menuName = "Turn Based Tactics/Abilities/Active - Target Unit")]
    public class TargetUnitAbility : ActiveAbilityDefinition
    {
        [SerializeField] private StatusEffectDefinition status;

        [Header("Pemulihan")]
        [SerializeField, Min(0)] private int healAmount;
        [SerializeField, Min(0)] private int limbHealAmount;

        [Tooltip("Bagian tubuh yang hancur dipulihkan ke fraksi HP-nya (0 = tidak dipulihkan).")]
        [SerializeField, Range(0f, 1f)] private float restoreDisabledFraction;

        [SerializeField] private TargetUnitAIRule aiRule = TargetUnitAIRule.MarkTarget;
        [SerializeField] private Color beamColor = new Color(1f, 0.3f, 0.3f, 0.9f);

        public override bool IsValidTarget(Unit user, GridPosition tile, out string reason)
        {
            if (!base.IsValidTarget(user, tile, out reason))
            {
                return false;
            }

            Unit target = LevelGrid.Instance.GetOccupant(tile) as Unit;
            if (status != null && status.MindControl && (target == null || target.IsDeployable || target.IsMindControlled))
            {
                reason = "Cannot be controlled";
                return false;
            }

            if (target != null && status != null && !status.RefreshOnReapply && target.Abilities.HasStatus(status))
            {
                reason = $"Already {status.DisplayName}";
                return false;
            }

            return true;
        }

        public override string DescribePreview(Unit user, GridPosition tile)
        {
            Unit target = LevelGrid.Instance.GetOccupant(tile) as Unit;
            if (target == null)
            {
                return DisplayName;
            }

            if (restoreDisabledFraction > 0f || healAmount > 0)
            {
                int broken = target.Limbs != null ? target.Limbs.DisabledPartCount : 0;
                return $"{DisplayName} → {target.ClassName}: +{Mathf.Min(healAmount, target.MaxHitPoints - target.HitPoints)} HP, restores {broken} body parts";
            }

            return $"{DisplayName} → {target.ClassName} ({target.HitPoints} HP)";
        }

        public override IEnumerator Execute(AbilityContext context)
        {
            Unit user = context.User;
            Unit target = context.TargetUnit;
            if (target == null || target.IsDead)
            {
                yield break;
            }

            if (CombatVfx.Instance != null)
            {
                yield return CombatVfx.Instance.BeamRoutine(user.transform.position + Vector3.up * 0.6f,
                    target.transform.position + Vector3.up * 0.6f, beamColor, 0.35f);
            }

            int healed = healAmount > 0 ? target.Heal(healAmount) : 0;
            int restored = 0;
            if (target.Limbs != null)
            {
                if (restoreDisabledFraction > 0f)
                {
                    restored = target.Limbs.RestoreDisabledParts(restoreDisabledFraction);
                }

                if (limbHealAmount > 0)
                {
                    target.Limbs.HealAll(limbHealAmount, false);
                }
            }

            bool applied = status != null && target.Abilities.ApplyStatus(status, user);
            if (CombatVfx.Instance != null)
            {
                CombatVfx.Instance.Burst(target.transform.position, 1.2f, beamColor, 0.4f);
            }

            if (healAmount > 0 || restoreDisabledFraction > 0f)
            {
                context.Summary = $"{user.ClassName} {DisplayName} → {target.ClassName}: +{healed} HP, {restored} body parts restored";
            }
            else
            {
                context.Summary = applied
                    ? $"{user.ClassName} {DisplayName} → {target.ClassName} ({status.DisplayName})"
                    : $"{user.ClassName} {DisplayName} → {target.ClassName}: RESISTED (immune / Psychic Ward)";
            }
        }

        public override float EvaluateForAI(AbilityAIQuery query, out GridPosition tile)
        {
            Unit user = query.User;
            tile = user.GridPosition;
            float best = 0f;

            if (aiRule == TargetUnitAIRule.Repair)
            {
                for (int i = 0; i < query.Allies.Count; i++)
                {
                    Unit ally = query.Allies[i];
                    if (ally.IsDeployable || !IsValidTarget(user, ally.GridPosition, out _))
                    {
                        continue;
                    }

                    int broken = ally.Limbs != null ? ally.Limbs.DisabledPartCount : 0;
                    int missing = ally.MaxHitPoints - ally.HitPoints;
                    float value = broken * 30f + Mathf.Min(missing, healAmount);
                    if (value > best)
                    {
                        best = value;
                        tile = ally.GridPosition;
                    }
                }

                return best >= 15f ? best : 0f;
            }

            int allies = 0;
            for (int i = 0; i < query.Allies.Count; i++)
            {
                if (!query.Allies[i].IsDeployable && query.Allies[i] != user)
                {
                    allies++;
                }
            }

            for (int i = 0; i < query.Opponents.Count; i++)
            {
                Unit opponent = query.Opponents[i];
                if (!IsValidTarget(user, opponent.GridPosition, out _))
                {
                    continue;
                }

                float value;
                if (aiRule == TargetUnitAIRule.MindControl)
                {
                    if (opponent.IsDeployable)
                    {
                        continue;
                    }

                    value = 30f + opponent.HitPoints * 0.3f;
                }
                else
                {
                    if (opponent.IsDeployable || (status != null && opponent.Abilities.HasStatus(status)))
                    {
                        continue;
                    }

                    value = allies > 0 ? 10f + opponent.HitPoints * 0.12f * Mathf.Min(allies, 3) : 0f;
                }

                if (value > best)
                {
                    best = value;
                    tile = opponent.GridPosition;
                }
            }

            return best;
        }
    }
}
