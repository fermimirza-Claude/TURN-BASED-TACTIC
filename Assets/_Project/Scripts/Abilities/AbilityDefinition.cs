using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Dasar semua skill (aktif & pasif). ScriptableObject → satu asset dibagi semua unit kelas yang sama.
    /// Skill TIDAK menyimpan state runtime (cooldown, jumlah pakai) di asset; state itu ada di UnitAbilities
    /// per unit, supaya asset tidak "kotor" saat Play dan aman dipakai banyak unit sekaligus.
    /// </summary>
    public abstract class AbilityDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Skill";

        [Tooltip("Teks tombol (pendek, muat di tombol HP).")]
        [SerializeField] private string buttonLabel = "SKILL";

        [TextArea(2, 4)]
        [SerializeField] private string description = string.Empty;

        [SerializeField] private Color color = new Color(0.35f, 0.4f, 0.55f, 1f);

        public string DisplayName => displayName;
        public string ButtonLabel => buttonLabel;
        public string Description => description;
        public Color Color => color;

        /// <summary>Kunci statistik pemakaian (simulasi).</summary>
        public string StatKey => displayName;
    }
}
