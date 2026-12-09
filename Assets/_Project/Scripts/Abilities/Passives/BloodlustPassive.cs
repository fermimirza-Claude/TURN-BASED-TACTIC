using TurnBasedTactics.Combat;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Bloodlust (Shock Trooper): makin terluka makin buas.
    ///   hilang = 1 - HP/HPmax (0..1), patah = jumlah bagian tubuh hancur.
    ///   damage x (1 + hilang * damagePerHpLost + patah * damagePerBrokenLimb)
    ///   biaya gerak x 1 / (1 + hilang * movePerHpLost)  → jangkauan gerak naik saat sekarat.
    /// </summary>
    [CreateAssetMenu(fileName = "PA_Bloodlust", menuName = "Turn Based Tactics/Abilities/Passive - Bloodlust")]
    public class BloodlustPassive : PassiveAbilityDefinition
    {
        [SerializeField, Min(0f)] private float damagePerHpLost = 0.6f;
        [SerializeField, Min(0f)] private float damagePerBrokenLimb = 0.1f;
        [SerializeField, Min(0f)] private float movePerHpLost = 0.6f;

        private static float HpLost(Unit unit) => unit.MaxHitPoints > 0 ? 1f - (float)unit.HitPoints / unit.MaxHitPoints : 0f;

        private float DamageMultiplier(UnitAbilities owner)
        {
            Unit unit = owner.Unit;
            int broken = unit.Limbs != null ? unit.Limbs.DisabledPartCount : 0;
            return 1f + HpLost(unit) * damagePerHpLost + broken * damagePerBrokenLimb;
        }

        public override float GetOutgoingDamageMultiplier(UnitAbilities owner, Unit target, in DamageInfo info)
        {
            float multiplier = DamageMultiplier(owner);
            if (multiplier > 1.01f)
            {
                AbilityStats.Record(DisplayName);
            }

            return multiplier;
        }

        public override float GetMoveCostMultiplier(UnitAbilities owner) => 1f / (1f + HpLost(owner.Unit) * movePerHpLost);

        public override string GetStatusText(UnitAbilities owner)
        {
            float bonus = DamageMultiplier(owner) - 1f;
            return bonus > 0.01f ? $"Bloodlust +{bonus * 100f:0}%" : string.Empty;
        }
    }
}
