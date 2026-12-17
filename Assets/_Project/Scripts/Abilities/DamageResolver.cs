using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Satu-satunya tempat aturan damage dihitung (Single Source of Truth), dipakai peluru, melee, ledakan, skill:
    ///
    ///   1. Imunitas target (Hazard Immunity vs Fire/Acid/Poison) → 0.
    ///   2. Pengali penyerang: status (Adrenaline, ...) + pasif (Sneak Attack x2, Master Marksman, Bloodlust).
    ///   3. Pengali target: status (Marked for Death x1.5) + pasif (Phalanx: serangan dari depan x0.5).
    ///   4. Armor (hanya Ballistic/Melee/Explosive, kecuali IgnoreArmor):
    ///        - Armor Break penyerang menghancurkan armor bagian yang dikenai secara permanen dulu.
    ///        - armor = armor bagian tubuh + aura kawan (Electric Reinforcement).
    ///        - damage = max(0, damage - armor).
    ///
    /// Urutan "pengali dulu, baru armor" membuat buff damage lebih berguna melawan target berarmor (seperti
    /// Phoenix Point), dan armor tetap efektif melawan senjata banyak-peluru-kecil (shotgun).
    /// </summary>
    public static class DamageResolver
    {
        public static void Resolve(Unit target, ref DamageInfo info, BodyPartType? part)
        {
            if (info.Resolved)
            {
                return;
            }

            info.Resolved = true;
            UnitAbilities targetAbilities = target.Abilities;
            if (targetAbilities != null && (targetAbilities.Immunities & DamageTypes.ToMask(info.Type)) != 0)
            {
                info.Amount = 0;
                return;
            }

            Unit attacker = info.Attacker;
            UnitAbilities attackerAbilities = attacker != null ? attacker.Abilities : null;

            float amount = info.Amount;
            if (attackerAbilities != null)
            {
                amount *= attackerAbilities.GetOutgoingDamageMultiplier(target, info);
            }

            if (targetAbilities != null)
            {
                amount *= targetAbilities.GetIncomingDamageMultiplier(info);
            }

            if (!info.IgnoreArmor && DamageTypes.IsBlockedByArmor(info.Type))
            {
                int armor = 0;
                UnitLimbs limbs = target.Limbs;
                if (limbs != null && limbs.HasBodyPlan && part.HasValue)
                {
                    if (attackerAbilities != null && attackerAbilities.HasArmorBreak)
                    {
                        int destroyed = limbs.ShredArmor(part.Value, int.MaxValue);
                        if (destroyed > 0)
                        {
                            attackerAbilities.ReportPassive("Armor Break",
                                $"{target.ClassName} {BodyPartTypes.DisplayName(part.Value)} armor shredded (-{destroyed})");
                        }
                    }

                    armor = limbs.GetArmor(part.Value);
                }

                armor += GetAuraArmorBonus(target);
                amount -= armor;
            }

            info.Amount = Mathf.Max(0, Mathf.RoundToInt(amount));
        }

        /// <summary>Bonus armor dari aura kawan (Electric Reinforcement). Loop kecil atas UnitAbilities.All.</summary>
        public static int GetAuraArmorBonus(Unit target)
        {
            int bonus = 0;
            var all = UnitAbilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                UnitAbilities owner = all[i];
                Unit ownerUnit = owner.Unit;
                if (ownerUnit == null || ownerUnit.IsDead || ownerUnit.IsEnemy != target.IsEnemy)
                {
                    continue;
                }

                var passives = owner.Passives;
                for (int p = 0; p < passives.Count; p++)
                {
                    bonus += passives[p].GetAuraArmorBonus(owner, target);
                }
            }

            return bonus;
        }

        /// <summary>Hook setelah damage > 0 mendarat dan target masih hidup (Toxic Payload, Return Fire).</summary>
        public static void AfterDamage(Unit target, DamageInfo info)
        {
            Unit attacker = info.Attacker;
            if (attacker != null && !attacker.IsDead && attacker.Abilities != null && attacker != target)
            {
                var passives = attacker.Abilities.Passives;
                for (int i = 0; i < passives.Count; i++)
                {
                    passives[i].OnDealtDamage(attacker.Abilities, target, info);
                }
            }

            if (target.Abilities != null && !target.IsDead)
            {
                var passives = target.Abilities.Passives;
                for (int i = 0; i < passives.Count; i++)
                {
                    passives[i].OnDamaged(target.Abilities, info);
                }
            }
        }
    }
}
