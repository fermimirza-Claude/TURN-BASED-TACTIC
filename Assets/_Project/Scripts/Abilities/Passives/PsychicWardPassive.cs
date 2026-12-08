using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Psychic Ward (Mind Controller): kawan dalam radius (termasuk diri sendiri) kebal status mental (Mind Control, Panic, Intimidated).</summary>
    [CreateAssetMenu(fileName = "PA_PsychicWard", menuName = "Turn Based Tactics/Abilities/Passive - Psychic Ward")]
    public class PsychicWardPassive : PassiveAbilityDefinition
    {
        [SerializeField, Min(0f)] private float radiusTiles = 3f;

        public override bool BlocksMentalStatus(UnitAbilities owner, Unit ally)
        {
            Unit unit = owner.Unit;
            return unit != null && !unit.IsDead && AbilityUtil.TileDistance(unit.GridPosition, ally.GridPosition) <= radiusTiles + 0.01f;
        }
    }
}
