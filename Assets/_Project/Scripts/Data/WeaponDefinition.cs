using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Data senjata (ScriptableObject). Semua angka balistik di sini supaya bisa diseimbangkan di Inspector.
    /// Buat lewat: Create > Turn Based Tactics > Weapon Definition.
    /// </summary>
    [CreateAssetMenu(fileName = "WD_NewWeapon", menuName = "Turn Based Tactics/Weapon Definition")]
    public class WeaponDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Assault Rifle";

        [Header("Biaya")]
        [Tooltip("AP yang dibutuhkan untuk menembak (Phoenix Point: senapan serbu = 2 AP).")]
        [SerializeField, Min(1)] private int actionPointCost = 2;

        [Header("Pemakaian")]
        [Tooltip("Senjata berat (dua tangan wajib utuh). Satu tangan hancur = senjata ini tidak bisa dipakai.")]
        [SerializeField] private bool requiresBothArms;

        [Header("Tembakan")]
        [Tooltip("Jumlah peluru per tembakan (burst).")]
        [SerializeField, Min(1)] private int bulletsPerShot = 3;

        [Tooltip("Jeda antar peluru dalam satu burst (detik).")]
        [SerializeField, Min(0f)] private float timeBetweenBullets = 0.1f;

        [Tooltip("Damage per peluru yang mengenai target.")]
        [SerializeField, Min(0)] private int damagePerBullet = 30;

        [Tooltip("Jenis damage (Ballistic untuk senapan; armor target mengurangi damage per peluru).")]
        [SerializeField] private DamageType damageType = DamageType.Ballistic;

        [Header("Balistik")]
        [Tooltip("Setengah sudut kerucut sebaran (derajat). Lingkaran luar reticle = sudut ini; lingkaran dalam = setengahnya.")]
        [SerializeField, Range(0.1f, 20f)] private float spreadAngle = 2.5f;

        [Tooltip("Kecepatan proyektil (m/detik). Cukup lambat agar tracer terlihat, cukup cepat agar terasa seperti peluru.")]
        [SerializeField, Min(1f)] private float projectileSpeed = 70f;

        [Tooltip("Jarak tempuh maksimum proyektil (m).")]
        [SerializeField, Min(1f)] private float maxRange = 60f;

        public string DisplayName => displayName;
        public int ActionPointCost => actionPointCost;
        public bool RequiresBothArms => requiresBothArms;
        public int BulletsPerShot => bulletsPerShot;
        public float TimeBetweenBullets => timeBetweenBullets;
        public int DamagePerBullet => damagePerBullet;
        public DamageType DamageType => damageType;
        public float SpreadAngle => spreadAngle;
        public float ProjectileSpeed => projectileSpeed;
        public float MaxRange => maxRange;
    }
}
