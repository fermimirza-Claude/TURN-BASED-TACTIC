using System;
using System.Text;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Units
{
    /// <summary>
    /// Limb system per unit: menyimpan HP tiap bagian tubuh, menentukan bagian mana yang hancur,
    /// dan menerjemahkannya menjadi debuff taktis:
    ///   - Kaki hancur    : Unit.MoveCostMultiplier naik (gerak lebih mahal AP).
    ///   - Tangan hancur  : spread senjata membesar; senjata berat (RequiresBothArms) tidak bisa dipakai;
    ///                      kedua tangan hancur = tidak bisa menembak sama sekali.
    ///   - Kepala hancur  : spread membesar (fokus/penglihatan terganggu).
    ///   - Badan hancur   : pendarahan, HP total berkurang tiap awal giliran.
    ///
    /// Data angka dari BodyPlanDefinition (ScriptableObject di UnitDefinition). Komponen lain (UI, AI, FreeAim)
    /// cukup membaca properti/ event di sini, tidak perlu tahu detail aturannya (Single Responsibility).
    /// </summary>
    [RequireComponent(typeof(Unit))]
    public class UnitLimbs : MonoBehaviour
    {
        /// <summary>Parameter: limbs, bagian, damage (setelah pengali), sisa HP bagian.</summary>
        public static event Action<UnitLimbs, BodyPartType, int, int> OnAnyLimbDamaged;

        /// <summary>Parameter: limbs, bagian yang baru saja hancur.</summary>
        public static event Action<UnitLimbs, BodyPartType> OnAnyLimbDisabled;

        /// <summary>Parameter: limbs yang dipulihkan (medkit).</summary>
        public static event Action<UnitLimbs> OnAnyLimbsHealed;

        public event Action<UnitLimbs> OnLimbsChanged;

        private Unit unit;
        private BodyPlanDefinition plan;
        private BodyPart[] parts;

        // Array dengan index = (int)BodyPartType. Ukuran tetap → nol alokasi saat runtime.
        private readonly int[] hitPoints = new int[BodyPartTypes.Count];
        private readonly int[] maxHitPoints = new int[BodyPartTypes.Count];
        private readonly bool[] hasPart = new bool[BodyPartTypes.Count];

        private string statusText = string.Empty;
        private bool subscribedToTurns;

        public Unit Unit => unit;
        public bool HasBodyPlan => plan != null;

        /// <summary>Pengali sebaran peluru akibat tangan/kepala hancur (1 = normal).</summary>
        public float SpreadMultiplier { get; private set; } = 1f;

        /// <summary>Ringkasan pendek bagian yang hancur, untuk label grid. Kosong bila semua utuh.</summary>
        public string StatusText => statusText;

        private void Awake()
        {
            unit = GetComponent<Unit>();
            plan = unit.Definition != null ? unit.Definition.BodyPlan : null;
            parts = GetComponentsInChildren<BodyPart>(true);

            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                if (plan != null && plan.TryGetStats((BodyPartType)i, out BodyPartStats stats))
                {
                    hasPart[i] = true;
                    maxHitPoints[i] = stats.maxHitPoints;
                    hitPoints[i] = stats.maxHitPoints;
                }
            }
        }

        private void Start()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnTurnChanged += HandleTurnChanged;
                subscribedToTurns = true;
            }

            RecalculateModifiers();
        }

        private void OnDestroy()
        {
            if (subscribedToTurns && TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnTurnChanged -= HandleTurnChanged;
            }
        }

        // ------------------------------------------------------------------
        // Query
        // ------------------------------------------------------------------

        public bool HasPart(BodyPartType type) => hasPart[(int)type];
        public int GetHitPoints(BodyPartType type) => hitPoints[(int)type];
        public int GetMaxHitPoints(BodyPartType type) => maxHitPoints[(int)type];

        /// <summary>Bagian tubuh hancur = HP-nya 0 (bagian yang tidak ada di denah tidak dianggap hancur).</summary>
        public bool IsDisabled(BodyPartType type) => hasPart[(int)type] && hitPoints[(int)type] <= 0;

        /// <summary>Jumlah tangan yang masih berfungsi (0-2).</summary>
        public int FunctionalArms =>
            (IsDisabled(BodyPartType.LeftArm) ? 0 : 1) + (IsDisabled(BodyPartType.RightArm) ? 0 : 1);

        /// <summary>Apakah senjata bisa dipakai dengan kondisi tangan saat ini. reason diisi untuk UI/log.</summary>
        public bool CanUseWeapon(WeaponDefinition weapon, out string reason)
        {
            reason = null;
            if (weapon == null || plan == null)
            {
                return weapon != null;
            }

            int arms = FunctionalArms;
            if (arms == 0)
            {
                reason = "Kedua tangan hancur";
                return false;
            }

            if (weapon.RequiresBothArms && arms < 2)
            {
                reason = "Senjata berat butuh dua tangan";
                return false;
            }

            return true;
        }

        /// <summary>Cari BodyPart milik unit ini dari collider (linear search kecil, tanpa GetComponent).</summary>
        public bool TryGetPart(Collider hitCollider, out BodyPart part)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Collider == hitCollider)
                {
                    part = parts[i];
                    return true;
                }
            }

            part = null;
            return false;
        }

        // ------------------------------------------------------------------
        // Damage
        // ------------------------------------------------------------------

        /// <summary>
        /// Damage ke bagian tubuh tertentu. Pengali bagian (mis. headshot) diterapkan dulu,
        /// lalu damage yang sama diteruskan ke HP total unit.
        /// </summary>
        public void ApplyDamage(BodyPartType type, int amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (unit.IsDead || amount <= 0)
            {
                return;
            }

            int index = (int)type;
            int finalDamage = amount;

            if (hasPart[index] && plan.TryGetStats(type, out BodyPartStats stats))
            {
                finalDamage = Mathf.Max(1, Mathf.RoundToInt(amount * stats.damageMultiplier));

                bool wasIntact = hitPoints[index] > 0;
                hitPoints[index] = Mathf.Max(0, hitPoints[index] - finalDamage);
                Debug.Log($"[Limb] '{name}' {BodyPartTypes.DisplayName(type)} kena {finalDamage}, " +
                          $"sisa {hitPoints[index]}/{maxHitPoints[index]}.");
                OnAnyLimbDamaged?.Invoke(this, type, finalDamage, hitPoints[index]);

                if (wasIntact && hitPoints[index] == 0)
                {
                    Debug.Log($"[Limb] '{name}' {BodyPartTypes.DisplayName(type)} HANCUR! {DescribeDebuff(type)}");
                    RecalculateModifiers();
                    OnAnyLimbDisabled?.Invoke(this, type);
                }

                OnLimbsChanged?.Invoke(this);
            }

            // Ke HP total (bisa membuat unit mati). Dipanggil terakhir karena unit bisa nonaktif setelahnya.
            unit.TakeDamage(finalDamage, hitPoint, hitDirection);
        }

        /// <summary>
        /// Damage ledakan: SEMUA bagian tubuh kena 'limbDamage' (tanpa pengali headshot), lalu HP total kena
        /// 'unitDamage' sekali. Beda dengan peluru yang hanya mengenai satu bagian.
        /// </summary>
        public void ApplyBlastDamage(int unitDamage, int limbDamage, Vector3 center)
        {
            if (unit.IsDead || unitDamage <= 0)
            {
                return;
            }

            if (plan != null && limbDamage > 0)
            {
                bool anyDisabled = false;
                for (int i = 0; i < BodyPartTypes.Count; i++)
                {
                    if (!hasPart[i] || hitPoints[i] <= 0)
                    {
                        continue;
                    }

                    hitPoints[i] = Mathf.Max(0, hitPoints[i] - limbDamage);
                    OnAnyLimbDamaged?.Invoke(this, (BodyPartType)i, limbDamage, hitPoints[i]);
                    if (hitPoints[i] == 0)
                    {
                        anyDisabled = true;
                        Debug.Log($"[Limb] '{name}' {BodyPartTypes.DisplayName((BodyPartType)i)} HANCUR kena ledakan! {DescribeDebuff((BodyPartType)i)}");
                    }
                }

                if (anyDisabled)
                {
                    RecalculateModifiers();
                    for (int i = 0; i < BodyPartTypes.Count; i++)
                    {
                        if (hasPart[i] && hitPoints[i] == 0)
                        {
                            OnAnyLimbDisabled?.Invoke(this, (BodyPartType)i);
                        }
                    }
                }

                OnLimbsChanged?.Invoke(this);
            }

            Vector3 direction = transform.position - center;
            unit.TakeDamage(unitDamage, transform.position, direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up);
        }

        /// <summary>
        /// Pulihkan tiap bagian tubuh sebanyak 'amount'. Bagian yang hancur hanya pulih bila restoreDisabled,
        /// dan debuff dihitung ulang (mis. kaki pulih → biaya gerak normal lagi).
        /// </summary>
        public void HealAll(int amount, bool restoreDisabled)
        {
            if (plan == null || amount <= 0 || unit.IsDead)
            {
                return;
            }

            bool disabledChanged = false;
            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                if (!hasPart[i] || (hitPoints[i] <= 0 && !restoreDisabled))
                {
                    continue;
                }

                bool wasDisabled = hitPoints[i] <= 0;
                hitPoints[i] = Mathf.Min(maxHitPoints[i], hitPoints[i] + amount);
                disabledChanged |= wasDisabled && hitPoints[i] > 0;
            }

            if (disabledChanged)
            {
                RecalculateModifiers();
            }

            OnLimbsChanged?.Invoke(this);
            OnAnyLimbsHealed?.Invoke(this);
        }

        private void HandleTurnChanged(int turn)
        {
            if (!unit.IsDead && plan != null && IsDisabled(BodyPartType.Torso) && plan.BrokenTorsoBleedPerTurn > 0)
            {
                Debug.Log($"[Limb] '{name}' berdarah (badan hancur): -{plan.BrokenTorsoBleedPerTurn} HP.");
                unit.TakeDamage(plan.BrokenTorsoBleedPerTurn, transform.position, Vector3.down);
            }
        }

        // ------------------------------------------------------------------
        // Debuff
        // ------------------------------------------------------------------

        /// <summary>
        /// Hitung ulang semua debuff dari kondisi bagian tubuh. Hanya dipanggil saat ada bagian yang hancur
        /// (event), bukan tiap frame.
        /// </summary>
        private void RecalculateModifiers()
        {
            if (plan == null)
            {
                return;
            }

            unit.MoveCostMultiplier = IsDisabled(BodyPartType.Legs) ? plan.BrokenLegsMoveCostMultiplier : 1f;

            // Pengali spread dikalikan berantai: dua tangan hancur = 1.5 * 1.5 (walau saat itu tidak bisa menembak).
            float spread = 1f;
            if (IsDisabled(BodyPartType.LeftArm)) spread *= plan.BrokenArmSpreadMultiplier;
            if (IsDisabled(BodyPartType.RightArm)) spread *= plan.BrokenArmSpreadMultiplier;
            if (IsDisabled(BodyPartType.Head)) spread *= plan.BrokenHeadSpreadMultiplier;
            SpreadMultiplier = spread;

            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].SetDisabledVisual(IsDisabled(parts[i].PartType));
            }

            // String status hanya dibangun ulang saat kondisi berubah (bukan tiap frame/OnGUI).
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                if (IsDisabled((BodyPartType)i))
                {
                    builder.Append(builder.Length == 0 ? "X " : ", ").Append(BodyPartTypes.ShortName((BodyPartType)i));
                }
            }

            statusText = builder.ToString();
        }

        private string DescribeDebuff(BodyPartType type)
        {
            switch (type)
            {
                case BodyPartType.Legs:
                    return $"Biaya gerak x{plan.BrokenLegsMoveCostMultiplier:0.##}.";
                case BodyPartType.LeftArm:
                case BodyPartType.RightArm:
                    return FunctionalArms == 0
                        ? "Kedua tangan hancur: tidak bisa menembak."
                        : $"Spread x{plan.BrokenArmSpreadMultiplier:0.##}, senjata berat tidak bisa dipakai.";
                case BodyPartType.Head:
                    return $"Spread x{plan.BrokenHeadSpreadMultiplier:0.##}.";
                case BodyPartType.Torso:
                    return $"Pendarahan {plan.BrokenTorsoBleedPerTurn} HP per giliran.";
                default:
                    return string.Empty;
            }
        }
    }
}
