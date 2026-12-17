using TurnBasedTactics.Combat;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Sneak Attack (Shadow Recon): damage x2 saat menyerang dari Stealth (status Stealth habis setelah serangan).</summary>
    [CreateAssetMenu(fileName = "PA_SneakAttack", menuName = "Turn Based Tactics/Abilities/Passive - Sneak Attack")]
    public class SneakAttackPassive : PassiveAbilityDefinition
    {
        [SerializeField, Min(1f)] private float stealthDamageMultiplier = 2f;

        public override float GetOutgoingDamageMultiplier(UnitAbilities owner, Unit target, in DamageInfo info)
        {
            if (!owner.IsStealthed)
            {
                return 1f;
            }

            AbilityStats.Record(DisplayName);
            return stealthDamageMultiplier;
        }

        public override string GetStatusText(UnitAbilities owner) => owner.IsStealthed ? "Sneak Attack x2 ready" : string.Empty;
    }
}
