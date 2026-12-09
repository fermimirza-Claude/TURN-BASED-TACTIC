using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Extra Pockets (Ordnance Expert): granat tambahan di awal pertempuran, dan melempar granat 1 AP lebih murah.</summary>
    [CreateAssetMenu(fileName = "PA_ExtraPockets", menuName = "Turn Based Tactics/Abilities/Passive - Extra Pockets")]
    public class ExtraPocketsPassive : PassiveAbilityDefinition
    {
        [SerializeField] private ItemDefinition bonusItem;
        [SerializeField, Min(0)] private int bonusCount = 1;
        [SerializeField, Min(0)] private int grenadeCostReduction = 1;

        public override void OnBattleStart(UnitAbilities owner)
        {
            if (bonusItem != null && bonusCount > 0)
            {
                owner.Unit.Inventory.AddCharges(bonusItem, bonusCount);
                AbilityStats.Record(DisplayName);
            }
        }

        public override int ModifyActionCost(UnitAbilities owner, ActionKind kind, int cost, ScriptableObject source) =>
            kind == ActionKind.Item && source is GrenadeDefinition ? cost - grenadeCostReduction : cost;
    }
}
