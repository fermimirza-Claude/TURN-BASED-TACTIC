using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Perk personal prajurit (Tahap 13): sifat bawaan acak (Quarterback, Hati-hati, Nekat, ...) yang dipasang
    /// ke unit lewat UnitAbilities.AddPassive saat misi dimulai. Satu kelas data-driven untuk semua perk
    /// (menambah perk baru = membuat asset baru, tanpa kode baru). Perk dengan exclusiveGroup sama
    /// (mis. Hati-hati vs Nekat) tidak akan muncul bersamaan di satu prajurit.
    /// </summary>
    [CreateAssetMenu(fileName = "PK_Perk", menuName = "Turn Based Tactics/Abilities/Personal Perk")]
    public class PerkPassive : PassiveAbilityDefinition
    {
        [Header("Pengacakan")]
        [Tooltip("0 = bebas. Perk dengan grup sama (> 0) saling eksklusif.")]
        [SerializeField, Min(0)] private int exclusiveGroup;

        [Tooltip("Bobot peluang muncul saat rekrut.")]
        [SerializeField, Min(0.01f)] private float weight = 1f;

        [Header("Efek")]
        [SerializeField, Min(0.05f)] private float spreadMultiplier = 1f;

        [Tooltip("Bila true, spreadMultiplier hanya berlaku jika unit BELUM bergerak giliran ini (perk 'Tenang').")]
        [SerializeField] private bool spreadOnlyWhenStationary;

        [SerializeField, Min(0.1f)] private float moveCostMultiplier = 1f;
        [SerializeField, Min(0.1f)] private float outgoingDamageMultiplier = 1f;
        [SerializeField, Min(0.1f)] private float incomingDamageMultiplier = 1f;
        [SerializeField, Min(0)] private int allArmorBonus;

        [Header("Item bawaan")]
        [SerializeField] private ItemDefinition bonusItem;
        [SerializeField, Min(0)] private int bonusItemCount;

        public int ExclusiveGroup => exclusiveGroup;
        public float Weight => weight;

        public override void OnBattleStart(UnitAbilities owner)
        {
            Unit unit = owner.Unit;
            if (allArmorBonus > 0 && unit.Limbs != null)
            {
                for (int i = 0; i < BodyPartTypes.Count; i++)
                {
                    unit.Limbs.AddArmor((BodyPartType)i, allArmorBonus);
                }
            }

            if (bonusItem != null && bonusItemCount > 0 && unit.Inventory != null)
            {
                unit.Inventory.AddCharges(bonusItem, bonusItemCount);
            }
        }

        public override float GetSpreadMultiplier(UnitAbilities owner)
        {
            if (spreadOnlyWhenStationary && owner.MovedThisTurn)
            {
                return 1f;
            }

            return spreadMultiplier;
        }

        public override float GetMoveCostMultiplier(UnitAbilities owner) => moveCostMultiplier;

        public override float GetOutgoingDamageMultiplier(UnitAbilities owner, Unit target, in DamageInfo info) => outgoingDamageMultiplier;

        public override float GetIncomingDamageMultiplier(UnitAbilities owner, in DamageInfo info) => incomingDamageMultiplier;
    }
}
