using System;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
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

        /// <summary>Satu bagian tubuh terkena serangan langsung (peluru/melee) setelah armor. Dipakai pelacak taktik Tahap 12.</summary>
        public static event Action<UnitLimbs, BodyPartType, DamageInfo> OnAnyPartHit;

        /// <summary>Armor bagian tubuh terkikis (Tahap 14: angka kuning). Parameter: limbs, bagian, jumlah kikisan.</summary>
        public static event Action<UnitLimbs, BodyPartType, int> OnAnyArmorShredded;

        /// <summary>Serangan habis ditahan armor (damage 0). Parameter: limbs, bagian.</summary>
        public static event Action<UnitLimbs, BodyPartType> OnAnyDamageBlocked;

        private Unit unit;
        private BodyPlanDefinition plan;
        private BodyPart[] parts;

        // Array dengan index = (int)BodyPartType. Ukuran tetap → nol alokasi saat runtime.
        private readonly int[] hitPoints = new int[BodyPartTypes.Count];
        private readonly int[] maxHitPoints = new int[BodyPartTypes.Count];
        private readonly bool[] hasPart = new bool[BodyPartTypes.Count];

        // Armor per bagian (dasar body plan + bonus kelas). Bisa dikikis permanen oleh asam/shred.
        private readonly int[] armor = new int[BodyPartTypes.Count];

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

            UnitClassDefinition unitClass = unit.Definition != null ? unit.Definition.UnitClass : null;
            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                if (plan != null && plan.TryGetStats((BodyPartType)i, out BodyPartStats stats))
                {
                    hasPart[i] = true;
                    maxHitPoints[i] = stats.maxHitPoints;
                    hitPoints[i] = stats.maxHitPoints;
                    armor[i] = stats.armor + (unitClass != null ? unitClass.Armor.Get((BodyPartType)i) : 0);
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

        /// <summary>Armor bagian tubuh saat ini (sudah termasuk kikisan).</summary>
        public int GetArmor(BodyPartType type) => hasPart[(int)type] ? armor[(int)type] : 0;

        /// <summary>Rata-rata armor semua bagian (untuk preview/AI).</summary>
        public int AverageArmor
        {
            get
            {
                int total = 0;
                int count = 0;
                for (int i = 0; i < BodyPartTypes.Count; i++)
                {
                    if (hasPart[i])
                    {
                        total += armor[i];
                        count++;
                    }
                }

                return count > 0 ? total / count : 0;
            }
        }

        /// <summary>Jumlah bagian tubuh yang hancur (Bloodlust, Field Repair, AI).</summary>
        public int DisabledPartCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < BodyPartTypes.Count; i++)
                {
                    if (hasPart[i] && hitPoints[i] <= 0)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>Set armor absolut satu bagian (restore auto-save, setelah pasif OnBattleStart).</summary>
        public void SetArmor(BodyPartType type, int value)
        {
            int index = (int)type;
            if (hasPart[index])
            {
                armor[index] = Mathf.Max(0, value);
                OnLimbsChanged?.Invoke(this);
            }
        }

        /// <summary>Tambah armor satu bagian (mutasi alien). Dipanggil setelah Awake.</summary>
        public void AddArmor(BodyPartType type, int amount)
        {
            int index = (int)type;
            if (hasPart[index] && amount > 0)
            {
                armor[index] += amount;
            }
        }

        /// <summary>Kikis armor satu bagian secara permanen (Armor Break, asam). Mengembalikan jumlah yang terkikis.</summary>
        public int ShredArmor(BodyPartType type, int amount)
        {
            int index = (int)type;
            if (!hasPart[index] || amount <= 0 || armor[index] <= 0)
            {
                return 0;
            }

            int shred = Mathf.Min(amount, armor[index]);
            armor[index] -= shred;
            OnLimbsChanged?.Invoke(this);
            OnAnyArmorShredded?.Invoke(this, type, shred);
            return shred;
        }

        /// <summary>Kikis armor semua bagian (Shredder Round, asam). Mengembalikan total yang terkikis.</summary>
        public int ShredAllArmor(int amount)
        {
            int total = 0;
            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                total += ShredArmor((BodyPartType)i, amount);
            }

            return total;
        }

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
        public void ApplyDamage(BodyPartType type, int amount, Vector3 hitPoint, Vector3 hitDirection) =>
            ApplyDamage(type, new DamageInfo(amount, DamageType.Ballistic, null, hitPoint, hitDirection));

        /// <summary>
        /// Pipeline damage per bagian tubuh:
        ///   1. DamageResolver: modifier penyerang & target (kelas/status) lalu armor bagian ini.
        ///   2. Pengali bagian (headshot x1.5).
        ///   3. HP bagian berkurang (bisa hancur → debuff), lalu HP total unit berkurang dengan angka yang sama.
        /// Damage yang habis ditahan armor (0) tidak melukai apa pun.
        /// </summary>
        public void ApplyDamage(BodyPartType type, DamageInfo info)
        {
            if (unit.IsDead)
            {
                return;
            }

            DamageResolver.Resolve(unit, ref info, type);
            int amount = info.Amount;
            if (amount <= 0)
            {
                OnAnyDamageBlocked?.Invoke(this, type);
                return;
            }

            int index = (int)type;
            int finalDamage = amount;
            OnAnyPartHit?.Invoke(this, type, info);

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
            info.Amount = finalDamage;
            unit.ApplyResolvedDamage(info);
        }

        /// <summary>
        /// Damage ledakan: SEMUA bagian tubuh kena 'limbDamage' (tanpa pengali headshot), lalu HP total kena
        /// 'unitDamage' sekali. Beda dengan peluru yang hanya mengenai satu bagian.
        /// </summary>
        public void ApplyBlastDamage(int unitDamage, int limbDamage, Vector3 center) =>
            ApplyBlastDamage(new DamageInfo(unitDamage, DamageType.Explosive, null, center, Vector3.down), limbDamage);

        /// <summary>
        /// Versi pipeline: modifier & armor BADAN diterapkan ke damage total (ledakan dari segala arah ditahan pelat badan),
        /// damage per bagian diskalakan sama lalu dikurangi armor bagian masing-masing.
        /// </summary>
        public void ApplyBlastDamage(DamageInfo info, int limbDamage)
        {
            if (unit.IsDead || info.Amount <= 0)
            {
                return;
            }

            int rawAmount = info.Amount;
            Vector3 center = info.Point;
            DamageResolver.Resolve(unit, ref info, BodyPartType.Torso);
            int unitDamage = info.Amount;
            if (unitDamage <= 0)
            {
                OnAnyDamageBlocked?.Invoke(this, BodyPartType.Torso);
                return;
            }

            // Skala limb damage mengikuti modifier (mis. Marked x1.5), sebelum armor bagian.
            float scale = rawAmount > 0 ? (float)(unitDamage + GetArmor(BodyPartType.Torso)) / rawAmount : 1f;
            limbDamage = Mathf.RoundToInt(limbDamage * scale);

            if (plan != null && limbDamage > 0)
            {
                bool anyDisabled = false;
                for (int i = 0; i < BodyPartTypes.Count; i++)
                {
                    if (!hasPart[i] || hitPoints[i] <= 0)
                    {
                        continue;
                    }

                    int partDamage = info.IgnoreArmor ? limbDamage : Mathf.Max(0, limbDamage - armor[i]);
                    if (partDamage <= 0)
                    {
                        continue;
                    }

                    hitPoints[i] = Mathf.Max(0, hitPoints[i] - partDamage);
                    OnAnyLimbDamaged?.Invoke(this, (BodyPartType)i, partDamage, hitPoints[i]);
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
            info.Point = transform.position;
            info.Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up;
            unit.ApplyResolvedDamage(info);
        }

        /// <summary>
        /// HP awal tiap bagian tubuh dari roster kampanye (index = BodyPartType). Nilai &lt; 0 = penuh.
        /// Debuff dihitung ulang di Start (RecalculateModifiers), jadi cukup dipanggil setelah Awake.
        /// </summary>
        public void SetStartingPartHitPoints(int[] values)
        {
            if (values == null)
            {
                return;
            }

            for (int i = 0; i < BodyPartTypes.Count && i < values.Length; i++)
            {
                if (hasPart[i] && values[i] >= 0)
                {
                    hitPoints[i] = Mathf.Min(values[i], maxHitPoints[i]);
                }
            }
        }

        /// <summary>Pulihkan semua bagian yang hancur ke sebagian HP-nya (Field Repair). Mengembalikan jumlah bagian yang pulih.</summary>
        public int RestoreDisabledParts(float fraction)
        {
            if (plan == null || unit.IsDead)
            {
                return 0;
            }

            int restored = 0;
            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                if (hasPart[i] && hitPoints[i] <= 0)
                {
                    hitPoints[i] = Mathf.Max(1, Mathf.RoundToInt(maxHitPoints[i] * fraction));
                    restored++;
                }
            }

            if (restored > 0)
            {
                RecalculateModifiers();
                OnLimbsChanged?.Invoke(this);
                OnAnyLimbsHealed?.Invoke(this);
            }

            return restored;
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
                unit.TakeDamage(DamageInfo.Environmental(plan.BrokenTorsoBleedPerTurn, DamageType.Bleed, transform.position));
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

            unit.LimbMoveCostMultiplier = IsDisabled(BodyPartType.Legs) ? plan.BrokenLegsMoveCostMultiplier : 1f;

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
