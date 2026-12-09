using System.Collections;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Serangan jarak dekat ke unit lawan di sebelah (termasuk diagonal):
    ///   - Bash (dari pasif Brawler Juggernaut): damage besar + Stun.
    ///   - Shield Bash (Bastion): damage + dorong lawan 1-2 tile + batalkan Overwatch-nya.
    /// Damage lewat pipeline yang sama (armor bagian tubuh yang dipukul berlaku, Armor Break bisa memecahkannya).
    /// </summary>
    [CreateAssetMenu(fileName = "AB_Melee", menuName = "Turn Based Tactics/Abilities/Active - Melee")]
    public class MeleeAbility : ActiveAbilityDefinition
    {
        [SerializeField, Min(0)] private int damage = 40;

        [Tooltip("Bagian tubuh yang dipukul.")]
        [SerializeField] private BodyPartType hitPart = BodyPartType.Torso;

        [SerializeField] private StatusEffectDefinition statusOnHit;

        [Tooltip("Dorong lawan menjauh sejauh ini (tile), berhenti di obstacle/unit.")]
        [SerializeField, Range(0, 3)] private int knockbackTiles;

        [SerializeField] private bool cancelsOverwatch;
        [SerializeField] private Color vfxColor = new Color(1f, 0.85f, 0.3f, 0.7f);

        public override string DescribePreview(Unit user, GridPosition tile)
        {
            Unit target = LevelGrid.Instance.GetOccupant(tile) as Unit;
            if (target == null)
            {
                return DisplayName;
            }

            int armor = target.Limbs != null ? target.Limbs.GetArmor(hitPart) : 0;
            string extra = knockbackTiles > 0 ? $", knockback {knockbackTiles} tiles" : string.Empty;
            if (cancelsOverwatch && target.IsOnOverwatch) extra += ", cancels Overwatch";
            if (statusOnHit != null) extra += $", {statusOnHit.DisplayName}";
            return $"{DisplayName} → {target.ClassName}: ~{Mathf.Max(0, damage - armor)} damage{extra}";
        }

        public override IEnumerator Execute(AbilityContext context)
        {
            Unit user = context.User;
            Unit target = context.TargetUnit;
            if (target == null || target.IsDead)
            {
                yield break;
            }

            // Animasi tusukan: maju 0.7 m ke arah target lalu kembali.
            Vector3 start = user.transform.position;
            Vector3 toward = target.transform.position - start;
            toward.y = 0f;
            Vector3 lunge = start + toward.normalized * 0.7f;
            yield return Slide(user.transform, start, lunge, 0.1f);

            DamageInfo info = new DamageInfo(damage, DamageType.Melee, user, target.transform.position, toward.normalized);
            if (target.Limbs != null && target.Limbs.HasBodyPlan)
            {
                target.Limbs.ApplyDamage(hitPart, info);
            }
            else
            {
                target.TakeDamage(info);
            }

            if (CombatVfx.Instance != null)
            {
                CombatVfx.Instance.Burst(target.transform.position, 0.9f, vfxColor, 0.3f);
            }

            yield return Slide(user.transform, lunge, start, 0.12f);

            string extra = string.Empty;
            if (!target.IsDead)
            {
                if (cancelsOverwatch && target.IsOnOverwatch && OverwatchSystem.Instance != null)
                {
                    OverwatchSystem.Instance.CancelOverwatch(target);
                    extra += ", Overwatch cancelled";
                }

                if (statusOnHit != null && target.Abilities.ApplyStatus(statusOnHit, user))
                {
                    extra += $", {statusOnHit.DisplayName}";
                }

                if (knockbackTiles > 0)
                {
                    int pushed = 0;
                    yield return Knockback(user, target, result => pushed = result);
                    if (pushed > 0)
                    {
                        extra += $", pushed {pushed} tiles";
                    }
                }
            }

            context.Summary = $"{user.ClassName} {DisplayName} → {target.ClassName}{(target.IsDead ? " (DOWN)" : string.Empty)}{extra}";
        }

        /// <summary>
        /// Dorong target menjauhi pemakai: arah = tanda (sign) selisih posisi grid per sumbu, jadi diagonal tetap diagonal.
        /// Tiap langkah dicek tile kosong; berhenti di obstacle/unit/tepi peta.
        /// </summary>
        private IEnumerator Knockback(Unit user, Unit target, System.Action<int> report)
        {
            GridPosition delta = target.GridPosition - user.GridPosition;
            GridPosition step = new GridPosition(System.Math.Sign(delta.x), System.Math.Sign(delta.z));
            GridPosition destination = target.GridPosition;
            int pushed = 0;
            for (int i = 0; i < knockbackTiles; i++)
            {
                GridPosition next = destination + step;
                if (!AbilityUtil.IsFreeTile(next))
                {
                    break;
                }

                destination = next;
                pushed++;
            }

            if (pushed > 0)
            {
                Vector3 from = target.transform.position;
                Vector3 world = LevelGrid.Instance.GetWorldPosition(destination);
                Vector3 to = new Vector3(world.x, from.y, world.z);
                yield return Slide(target.transform, from, to, 0.2f);
                target.PlaceAt(destination, false);
                if (HazardSystem.Instance != null)
                {
                    HazardSystem.Instance.ExposeUnit(target); // didorong ke api/asam = terkena
                }
            }

            report(pushed);
        }

        private static IEnumerator Slide(Transform subject, Vector3 from, Vector3 to, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration && subject != null)
            {
                elapsed += Time.deltaTime;
                subject.position = Vector3.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
        }

        public override float EvaluateForAI(AbilityAIQuery query, out GridPosition tile)
        {
            Unit user = query.User;
            tile = user.GridPosition;
            float best = 0f;
            for (int i = 0; i < query.Opponents.Count; i++)
            {
                Unit opponent = query.Opponents[i];
                if (!IsValidTarget(user, opponent.GridPosition, out _))
                {
                    continue;
                }

                int armor = opponent.Limbs != null ? opponent.Limbs.GetArmor(hitPart) : 0;
                float value = Mathf.Max(0, damage - armor);
                if (statusOnHit != null && !opponent.Abilities.HasStatus(statusOnHit)) value += 20f;
                if (cancelsOverwatch && opponent.IsOnOverwatch) value += 15f;
                if (knockbackTiles > 0) value += 5f;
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
