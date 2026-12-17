using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Master Marksman (Marksman): bila belum bergerak giliran ini, spread mengecil (akurasi naik) dan
    /// peluru balistik mendapat bonus damage (crit). "Bergerak" = jalan, Dash, atau lompat.
    /// </summary>
    [CreateAssetMenu(fileName = "PA_MasterMarksman", menuName = "Turn Based Tactics/Abilities/Passive - Master Marksman")]
    public class MasterMarksmanPassive : PassiveAbilityDefinition
    {
        [SerializeField, Range(0.1f, 1f)] private float stationarySpreadMultiplier = 0.6f;
        [SerializeField, Min(1f)] private float stationaryDamageMultiplier = 1.25f;

        public override float GetSpreadMultiplier(UnitAbilities owner) => owner.MovedThisTurn ? 1f : stationarySpreadMultiplier;

        public override float GetOutgoingDamageMultiplier(UnitAbilities owner, Unit target, in DamageInfo info)
        {
            if (owner.MovedThisTurn || info.Type != DamageType.Ballistic)
            {
                return 1f;
            }

            AbilityStats.Record(DisplayName);
            return stationaryDamageMultiplier;
        }

        public override string GetStatusText(UnitAbilities owner) => owner.MovedThisTurn ? string.Empty : "Steady: accuracy + crit";
    }
}
