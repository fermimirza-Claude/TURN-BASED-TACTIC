using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Data statis kelas unit (Assault, Sniper, Heavy, musuh...). Disimpan sebagai asset ScriptableObject
    /// supaya desainer bisa menyeimbangkan angka di Inspector tanpa menyentuh kode,
    /// dan banyak unit bisa berbagi satu asset (hemat memori).
    /// Buat lewat: klik kanan di Project > Create > Turn Based Tactics > Unit Definition.
    /// </summary>
    [CreateAssetMenu(fileName = "UD_NewUnit", menuName = "Turn Based Tactics/Unit Definition")]
    public class UnitDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Soldier";

        [Header("Action Points")]
        [Tooltip("AP maksimum per giliran (Phoenix Point: 4).")]
        [SerializeField, Min(1)] private int maxActionPoints = 4;

        [Tooltip("Berapa tile lurus yang bisa ditempuh dengan 1 AP. Gerak diagonal lebih mahal (x1.4).")]
        [SerializeField, Min(1)] private int tilesPerActionPoint = 3;

        [Header("Tempur")]
        [Tooltip("Hit point maksimum (HP total; HP per bagian tubuh ada di Body Plan).")]
        [SerializeField, Min(1)] private int maxHitPoints = 100;

        [Tooltip("Denah tubuh (HP per kepala/badan/tangan/kaki + debuff). Kosong = tanpa limb system.")]
        [SerializeField] private BodyPlanDefinition bodyPlan;

        [Tooltip("Senjata utama unit.")]
        [SerializeField] private WeaponDefinition primaryWeapon;

        [Tooltip("Item bawaan di awal pertempuran (granat, medkit, ...).")]
        [SerializeField] private ItemLoadout[] startingItems = new ItemLoadout[0];

        [Header("Gerak (visual)")]
        [Tooltip("Kecepatan jalan di dunia (unit/detik).")]
        [SerializeField, Min(0.1f)] private float moveSpeed = 5f;

        [Tooltip("Kecepatan putar menghadap arah jalan.")]
        [SerializeField, Min(0.1f)] private float turnSharpness = 15f;

        public string DisplayName => displayName;
        public int MaxActionPoints => maxActionPoints;
        public int TilesPerActionPoint => tilesPerActionPoint;
        public int MaxHitPoints => maxHitPoints;
        public WeaponDefinition PrimaryWeapon => primaryWeapon;
        public BodyPlanDefinition BodyPlan => bodyPlan;
        public ItemLoadout[] StartingItems => startingItems;
        public float MoveSpeed => moveSpeed;
        public float TurnSharpness => turnSharpness;
    }
}
