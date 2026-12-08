using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Return Fire (Vanguard): saat terkena serangan langsung di giliran lawan, balas menembak penyerang sekali
    /// per giliran lawan (bila senjata bisa dipakai, penyerang dalam jangkauan & terlihat).
    /// Tembakan dijalankan lewat antrian CombatReactions setelah serangan lawan selesai.
    /// </summary>
    [CreateAssetMenu(fileName = "PA_ReturnFire", menuName = "Turn Based Tactics/Abilities/Passive - Return Fire")]
    public class ReturnFirePassive : PassiveAbilityDefinition
    {
        public override void OnDamaged(UnitAbilities owner, in DamageInfo info)
        {
            var unit = owner.Unit;
            var attacker = info.Attacker;
            if (owner.ReactionUsed || attacker == null || attacker.IsDead || !DamageTypes.IsDirectAttack(info.Type) ||
                !AbilityUtil.AreOpponents(unit, attacker))
            {
                return;
            }

            // Hanya di giliran lawan (bukan saat unit sendiri yang sedang beraksi).
            TurnSystem turns = TurnSystem.Instance;
            bool ownersPhase = turns != null && (turns.Phase == TurnPhase.Enemy) == unit.IsEnemy;
            if (ownersPhase || unit.Weapon == null || !owner.CanAttack ||
                (unit.Limbs != null && !unit.Limbs.CanUseWeapon(unit.Weapon, out _)))
            {
                return;
            }

            if ((attacker.transform.position - unit.transform.position).sqrMagnitude > unit.Weapon.MaxRange * unit.Weapon.MaxRange ||
                !AbilityUtil.HasLineOfSight(unit, attacker))
            {
                return;
            }

            owner.ReactionUsed = true;
            owner.ReportPassive(DisplayName, $"membalas tembakan '{attacker.name}'");
            CombatReactions.RequestReturnFire(unit, attacker);
        }
    }
}
