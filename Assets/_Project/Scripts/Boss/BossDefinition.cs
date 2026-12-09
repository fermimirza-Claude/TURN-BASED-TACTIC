using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Boss
{
    /// <summary>
    /// Data boss alien multi-tile (Tahap 16). UnitDefinition di dalamnya memegang statistik inti
    /// (HP total, AP, senjata, footprint 2x2, immobile), sedangkan asset ini memegang organ-organ unik
    /// dan aturan khas boss (penetasan, sapuan cakar). Satu asset = satu jenis boss; balancing cukup di Inspector.
    /// Buat lewat: Create > Turn Based Tactics > Boss Definition.
    /// </summary>
    [CreateAssetMenu(fileName = "BOSS_New", menuName = "Turn Based Tactics/Boss Definition")]
    public class BossDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string bossTitle = "Ratu Induk";
        [Tooltip("Statistik inti (HP, AP, senjata, footprint 2x2, immobile).")]
        [SerializeField] private UnitDefinition unit;

        [Header("Organ (minimal 5)")]
        [SerializeField] private BossLimbStats[] limbs = new BossLimbStats[0];

        [Header("Kantung Telur (Spawn Sac)")]
        [Tooltip("Unit kecil yang ditetaskan.")]
        [SerializeField] private UnitDefinition minion;
        [Tooltip("Menetas tiap N giliran (di akhir fase musuh) selama kantung utuh.")]
        [SerializeField, Min(1)] private int spawnIntervalTurns = 2;
        [Tooltip("Batas jumlah minion hidup sekaligus.")]
        [SerializeField, Min(0)] private int maxMinions = 4;

        [Header("Organ lain")]
        [Tooltip("Damage sapuan cakar ke tiap prajurit yang menempel di awal fase musuh.")]
        [SerializeField, Min(0)] private int clawDamage = 25;
        [Tooltip("Spread tembakan boss dikali angka ini bila Mahkota hancur.")]
        [SerializeField, Min(1f)] private float crownBrokenSpreadMultiplier = 1.8f;
        [Tooltip("Damage organ lain yang diteruskan ke inti dikali angka ini bila karapas inti hancur.")]
        [SerializeField, Min(1f)] private float coreBrokenForwardMultiplier = 1.5f;

        public string BossTitle => bossTitle;
        public UnitDefinition Unit => unit;
        public BossLimbStats[] Limbs => limbs;
        public UnitDefinition Minion => minion;
        public int SpawnIntervalTurns => spawnIntervalTurns;
        public int MaxMinions => maxMinions;
        public int ClawDamage => clawDamage;
        public float CrownBrokenSpreadMultiplier => crownBrokenSpreadMultiplier;
        public float CoreBrokenForwardMultiplier => coreBrokenForwardMultiplier;

        /// <summary>Dipakai Editor setup (tanpa SerializedObject).</summary>
        public void Configure(string title, UnitDefinition coreUnit, BossLimbStats[] organs, UnitDefinition minionUnit,
            int interval, int minionCap, int claw, float crownSpread, float coreForward)
        {
            bossTitle = title;
            unit = coreUnit;
            limbs = organs;
            minion = minionUnit;
            spawnIntervalTurns = interval;
            maxMinions = minionCap;
            clawDamage = claw;
            crownBrokenSpreadMultiplier = crownSpread;
            coreBrokenForwardMultiplier = coreForward;
        }
    }
}
