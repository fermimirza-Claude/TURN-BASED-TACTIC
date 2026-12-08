using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Brawler (Juggernaut): memberi aksi Bash (lihat Granted Abilities: MeleeAbility dengan Stun) dan
    /// memperkuat semua serangan melee unit ini.
    /// </summary>
    [CreateAssetMenu(fileName = "PA_Brawler", menuName = "Turn Based Tactics/Abilities/Passive - Brawler")]
    public class BrawlerPassive : PassiveAbilityDefinition
    {
        [SerializeField, Min(1f)] private float meleeDamageMultiplier = 1.25f;

        public override float GetOutgoingDamageMultiplier(UnitAbilities owner, Unit target, in DamageInfo info) =>
            info.Type == DamageType.Melee ? meleeDamageMultiplier : 1f;
    }
}
