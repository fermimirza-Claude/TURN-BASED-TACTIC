using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Medkit (ScriptableObject): memulihkan HP total dan HP tiap bagian tubuh, untuk diri sendiri atau kawan
    /// di tile sebelah. Bagian yang hancur bisa dipulihkan (debuffnya hilang) bila Restores Disabled Parts aktif.
    /// </summary>
    [CreateAssetMenu(fileName = "ID_Medkit", menuName = "Turn Based Tactics/Items/Medkit")]
    public class MedkitDefinition : ItemDefinition
    {
        [Header("Penyembuhan")]
        [SerializeField, Min(0)] private int healAmount = 40;

        [Tooltip("HP yang dipulihkan untuk TIAP bagian tubuh.")]
        [SerializeField, Min(0)] private int limbHealAmount = 25;

        [Tooltip("Bagian tubuh yang hancur (0 HP) ikut dipulihkan sehingga debuffnya hilang.")]
        [SerializeField] private bool restoresDisabledParts = true;

        public int HealAmount => healAmount;
        public int LimbHealAmount => limbHealAmount;
        public bool RestoresDisabledParts => restoresDisabledParts;

        public override ItemTargeting Targeting => ItemTargeting.FriendlyUnit;
        public override string Summary => $"+{healAmount} HP, +{limbHealAmount} per body part";
    }
}
