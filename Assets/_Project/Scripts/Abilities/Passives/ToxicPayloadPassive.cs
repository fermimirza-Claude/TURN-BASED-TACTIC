using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Toxic Payload (Hazard Specialist): serangan langsung yang melukai punya peluang memberi Poison atau Bleed.</summary>
    [CreateAssetMenu(fileName = "PA_ToxicPayload", menuName = "Turn Based Tactics/Abilities/Passive - Toxic Payload")]
    public class ToxicPayloadPassive : PassiveAbilityDefinition
    {
        [SerializeField, Range(0f, 1f)] private float chance = 0.35f;
        [SerializeField] private StatusEffectDefinition poison;
        [SerializeField] private StatusEffectDefinition bleed;

        public override void OnDealtDamage(UnitAbilities owner, Unit target, in DamageInfo info)
        {
            if (!DamageTypes.IsDirectAttack(info.Type) || target.Abilities == null || Random.value > chance)
            {
                return;
            }

            StatusEffectDefinition status = Random.value < 0.5f ? poison : bleed;
            if (status != null && !target.Abilities.HasStatus(status) && target.Abilities.ApplyStatus(status, owner.Unit))
            {
                owner.ReportPassive(DisplayName, $"inflicts {status.DisplayName} on {target.ClassName}");
            }
        }
    }
}
