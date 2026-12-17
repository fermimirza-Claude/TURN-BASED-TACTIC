using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Phalanx (Bastion): damage dari DEPAN berkurang besar.
    /// "Dari depan" = sudut antara arah hadap unit dan arah datangnya serangan (−arah peluru) ≤ frontalAngle.
    /// Diuji dengan dot product: dot(forward, −dir) ≥ cos(frontalAngle) — tanpa trigonometri per peluru
    /// karena cos dihitung sekali (lazy) dari nilai Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "PA_Phalanx", menuName = "Turn Based Tactics/Abilities/Passive - Phalanx")]
    public class PhalanxPassive : PassiveAbilityDefinition
    {
        [SerializeField, Range(10f, 90f)] private float frontalAngle = 60f;
        [SerializeField, Range(0f, 1f)] private float frontalDamageMultiplier = 0.5f;

        public override float GetIncomingDamageMultiplier(UnitAbilities owner, in DamageInfo info)
        {
            if (!DamageTypes.IsDirectAttack(info.Type) || info.Type == DamageType.Psychic || info.Direction.sqrMagnitude < 0.0001f)
            {
                return 1f;
            }

            Vector3 forward = owner.transform.forward;
            Vector3 incoming = -info.Direction;
            forward.y = 0f;
            incoming.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || incoming.sqrMagnitude < 0.0001f)
            {
                return 1f;
            }

            float dot = Vector3.Dot(forward.normalized, incoming.normalized);
            if (dot < Mathf.Cos(frontalAngle * Mathf.Deg2Rad))
            {
                return 1f;
            }

            AbilityStats.Record(DisplayName);
            return frontalDamageMultiplier;
        }
    }
}
