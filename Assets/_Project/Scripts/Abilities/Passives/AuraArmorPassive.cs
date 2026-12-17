using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Electric Reinforcement (Combat Engineer): aura armor. Kawan (termasuk diri sendiri dan turret) dalam
    /// radius mendapat bonus armor di semua bagian tubuh. Dihitung di DamageResolver per peluru (loop kecil).
    /// </summary>
    [CreateAssetMenu(fileName = "PA_AuraArmor", menuName = "Turn Based Tactics/Abilities/Passive - Aura Armor")]
    public class AuraArmorPassive : PassiveAbilityDefinition
    {
        [SerializeField, Min(0f)] private float radiusTiles = 2f;
        [SerializeField, Min(0)] private int armorBonus = 5;

        public override int GetAuraArmorBonus(UnitAbilities owner, Unit ally)
        {
            Unit unit = owner.Unit;
            if (unit == null || unit.IsDead || AbilityUtil.TileDistance(unit.GridPosition, ally.GridPosition) > radiusTiles + 0.01f)
            {
                return 0;
            }

            AbilityStats.Record(DisplayName);
            return armorBonus;
        }
    }
}
