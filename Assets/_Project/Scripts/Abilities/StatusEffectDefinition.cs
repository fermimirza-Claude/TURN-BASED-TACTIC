using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Data status effect (Burn, Acid, Bleed, Poison, Stealth, Mind Control, Stun, Marked, Quick Aim, ...).
    ///
    /// Desain "data-driven": SATU kelas berisi blok modifier generik (damage per giliran, penalti AP, pengali
    /// damage/spread, imunitas, dst.). Status baru cukup dibuat sebagai asset di Inspector tanpa kode baru.
    /// Trade-off: beberapa field tidak terpakai di tiap status (sedikit memori per asset, bukan per unit),
    /// tapi runtime hanya menjumlah angka di list kecil → murah di Android dan tanpa virtual call per status.
    /// Logika bersyarat yang rumit (mis. "bonus bila belum bergerak") ditaruh di PassiveAbilityDefinition.
    ///
    /// Durasi dihitung dalam "awal fase milik unit" (lihat UnitAbilities.TickPhaseStart):
    ///   0 = berlaku sampai awal fase unit berikutnya (giliran ini + giliran lawan).
    ///   N = efek per-giliran (DoT, penalti AP) terjadi N kali di awal fase unit, lalu status hilang.
    /// Buat lewat: Create > Turn Based Tactics > Abilities > Status Effect.
    /// </summary>
    [CreateAssetMenu(fileName = "SE_NewStatus", menuName = "Turn Based Tactics/Abilities/Status Effect")]
    public class StatusEffectDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Status";

        [Tooltip("Label pendek di atas unit (mis. BURN, STUN).")]
        [SerializeField] private string shortLabel = "STS";

        [SerializeField] private Color color = Color.white;

        [Tooltip("Status mental (Mind Control, Panic, Intimidated): diblok aura Psychic Ward.")]
        [SerializeField] private bool isMental;

        [Tooltip("Status negatif (dibersihkan Hazard Immunity / dihitung AI sebagai debuff).")]
        [SerializeField] private bool isHarmful = true;

        [Header("Durasi")]
        [SerializeField, Min(0)] private int durationTurns = 1;

        [Tooltip("Diterapkan lagi saat masih aktif: true = durasi di-refresh, false = diabaikan.")]
        [SerializeField] private bool refreshOnReapply = true;

        [Header("Efek tiap awal fase pemilik")]
        [SerializeField, Min(0)] private int damagePerTurn;
        [SerializeField] private DamageType damageType = DamageType.Fire;

        [Tooltip("Armor yang dikikis dari SEMUA bagian tubuh tiap giliran (asam).")]
        [SerializeField, Min(0)] private int armorShredPerTurn;

        [Tooltip("AP yang hilang di awal fase pertama setelah status diterapkan (Stun, Dazed, War Cry, Panic).")]
        [SerializeField, Min(0)] private int actionPointPenalty;

        [Header("Modifier selama aktif")]
        [Tooltip("Pengali damage yang DIBERIKAN unit ini.")]
        [SerializeField, Min(0f)] private float outgoingDamageMultiplier = 1f;

        [Tooltip("Pengali damage yang DITERIMA unit ini (Marked for Death = 1.5).")]
        [SerializeField, Min(0f)] private float incomingDamageMultiplier = 1f;

        [Tooltip("Pengali spread tembakan (Quick Aim = 0.6).")]
        [SerializeField, Min(0.05f)] private float spreadMultiplier = 1f;

        [Tooltip("Pengali biaya gerak.")]
        [SerializeField, Min(0.1f)] private float moveCostMultiplier = 1f;

        [Tooltip("Pengurangan AP tembakan berikutnya (Quick Aim = 1).")]
        [SerializeField, Min(0)] private int shotCostReduction;

        [Tooltip(">0: semua aksi non-gerak berbiaya tepat angka ini (Adrenaline Rush = 1).")]
        [SerializeField, Min(0)] private int fixedActionCost;

        [Tooltip("AP yang didapat setiap membunuh musuh (Rapid Clearance = 2).")]
        [SerializeField, Min(0)] private int actionPointsOnKill;

        [Tooltip("Serangan berikutnya menghancurkan armor bagian tubuh yang dikenai secara permanen (Armor Break).")]
        [SerializeField] private bool armorBreakOnHit;

        [Tooltip("Tidak bisa dijadikan sasaran / tidak memicu Overwatch (Stealth).")]
        [SerializeField] private bool grantsStealth;

        [Tooltip("Unit berpindah faksi selama status aktif (Mind Control).")]
        [SerializeField] private bool mindControl;

        [Tooltip("Tidak bisa menyerang (menembak, skill ofensif, granat) selama aktif (Panic).")]
        [SerializeField] private bool blocksAttacks;

        [Tooltip("Jenis damage yang tidak berpengaruh (Hazard Immunity: Fire|Acid|Poison).")]
        [SerializeField] private DamageTypeMask immunities;

        [Tooltip("Hilang setelah unit menyerang (Quick Aim, Armor Break, Stealth).")]
        [SerializeField] private bool consumedOnAttack;

        [Header("Rantai status")]
        [Tooltip("Status yang diterapkan saat status ini habis (Adrenaline Rush → Dazed).")]
        [SerializeField] private StatusEffectDefinition applyOnExpire;

        [Tooltip("Status lain yang mungkin ikut terpicu saat status ini diterapkan (Burn → Panic).")]
        [SerializeField] private StatusEffectDefinition triggeredStatus;

        [SerializeField, Range(0f, 1f)] private float triggeredChance;

        public string DisplayName => displayName;
        public string ShortLabel => shortLabel;
        public Color Color => color;
        public bool IsMental => isMental;
        public bool IsHarmful => isHarmful;
        public int DurationTurns => durationTurns;
        public bool RefreshOnReapply => refreshOnReapply;
        public int DamagePerTurn => damagePerTurn;
        public DamageType DamageType => damageType;
        public int ArmorShredPerTurn => armorShredPerTurn;
        public int ActionPointPenalty => actionPointPenalty;
        public float OutgoingDamageMultiplier => outgoingDamageMultiplier;
        public float IncomingDamageMultiplier => incomingDamageMultiplier;
        public float SpreadMultiplier => spreadMultiplier;
        public float MoveCostMultiplier => moveCostMultiplier;
        public int ShotCostReduction => shotCostReduction;
        public int FixedActionCost => fixedActionCost;
        public int ActionPointsOnKill => actionPointsOnKill;
        public bool ArmorBreakOnHit => armorBreakOnHit;
        public bool GrantsStealth => grantsStealth;
        public bool MindControl => mindControl;
        public bool BlocksAttacks => blocksAttacks;
        public DamageTypeMask Immunities => immunities;
        public bool ConsumedOnAttack => consumedOnAttack;
        public StatusEffectDefinition ApplyOnExpire => applyOnExpire;
        public StatusEffectDefinition TriggeredStatus => triggeredStatus;
        public float TriggeredChance => triggeredChance;

        /// <summary>Status yang secara alami dicegah oleh imunitas (Burn ditahan imun Fire).</summary>
        public bool IsBlockedBy(DamageTypeMask mask) =>
            damagePerTurn > 0 || armorShredPerTurn > 0 ? (mask & DamageTypes.ToMask(damageType)) != 0 : false;
    }
}
