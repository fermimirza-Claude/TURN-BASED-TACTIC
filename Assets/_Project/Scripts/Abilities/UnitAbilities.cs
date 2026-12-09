using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>State runtime satu skill aktif milik satu unit (cooldown & jumlah pakai tidak disimpan di asset).</summary>
    public sealed class ActiveAbilitySlot
    {
        public readonly ActiveAbilityDefinition Definition;
        public int Cooldown;
        public int Uses;

        public ActiveAbilitySlot(ActiveAbilityDefinition definition)
        {
            Definition = definition;
        }
    }

    /// <summary>
    /// Komponen per unit untuk kelas, skill, dan status effect. Dipasang otomatis oleh Unit.Awake.
    ///
    /// Tanggung jawab:
    ///   - Membaca skill tree kelas → daftar skill aktif (slot dengan cooldown) & pasif yang terbuka sesuai level.
    ///   - Menyimpan status effect aktif dan memprosesnya di awal fase pemilik (TickPhaseStart).
    ///   - Menjawab query modifier dari sistem tempur: spread, biaya AP, pengali damage, imunitas, stealth.
    ///   - Menjalankan skill aktif (Use) dengan aturan biaya yang sama untuk pemain dan AI.
    ///
    /// Performa: semua query adalah loop kecil (≤ 5 status, ≤ 3 pasif) tanpa alokasi; dipanggil per peluru
    /// atau per aksi, tidak per frame. Daftar dibuat sekali di Initialize.
    /// </summary>
    public class UnitAbilities : MonoBehaviour
    {
        private static readonly List<UnitAbilities> all = new List<UnitAbilities>(16);

        /// <summary>Semua UnitAbilities aktif (untuk aura: Electric Reinforcement, Psychic Ward).</summary>
        public static IReadOnlyList<UnitAbilities> All => all;

        /// <summary>Parameter: unit yang daftar statusnya berubah.</summary>
        public static event Action<Unit> OnAnyStatusChanged;

        /// <summary>Parameter: pemakai, skill, ringkasan hasil.</summary>
        public static event Action<Unit, ActiveAbilityDefinition, string> OnAnyAbilityUsed;

        /// <summary>Parameter: pemilik, nama pasif, keterangan (Return Fire, Toxic Payload, ...).</summary>
        public static event Action<Unit, string, string> OnAnyPassiveTriggered;

        /// <summary>Parameter: true saat skill sedang dieksekusi (HUD dikunci).</summary>
        public static event Action<bool> OnAnyAbilityExecuting;

        /// <summary>Pasif baru ditambahkan saat runtime (mutasi/perk). Dipakai UnitVisualController untuk bagian tubuh mutasi.</summary>
        public event Action<PassiveAbilityDefinition> OnPassiveAdded;

        private readonly List<ActiveAbilitySlot> actives = new List<ActiveAbilitySlot>(4);
        private readonly List<PassiveAbilityDefinition> passives = new List<PassiveAbilityDefinition>(2);
        private readonly List<StatusEffectInstance> statuses = new List<StatusEffectInstance>(4);
        private readonly AbilityContext context = new AbilityContext();
        private readonly StringBuilder labelBuilder = new StringBuilder(32);

        private Unit unit;
        private UnitClassDefinition unitClass;
        private UnitClassDefinition secondaryClass;
        private bool movedThisTurn;
        private bool reactionUsed;
        private bool battleStarted;
        private string statusLabel = string.Empty;

        public Unit Unit => unit;
        public UnitClassDefinition UnitClass => unitClass;
        public IReadOnlyList<ActiveAbilitySlot> Actives => actives;
        public IReadOnlyList<PassiveAbilityDefinition> Passives => passives;
        public IReadOnlyList<StatusEffectInstance> Statuses => statuses;

        /// <summary>Unit sudah bergerak giliran ini (Master Marksman).</summary>
        public bool MovedThisTurn => movedThisTurn;

        /// <summary>Reaksi (Return Fire) sudah dipakai di giliran lawan ini.</summary>
        public bool ReactionUsed
        {
            get => reactionUsed;
            set => reactionUsed = value;
        }

        /// <summary>Label status pendek untuk label grid (mis. "BURN STUN"). Dibangun ulang hanya saat status berubah.</summary>
        public string StatusLabel => statusLabel;

        // ------------------------------------------------------------------
        // Inisialisasi
        // ------------------------------------------------------------------

        /// <summary>Dipanggil Unit.Awake (setelah inventori dibuat).</summary>
        public void Initialize(Unit owner)
        {
            unit = owner;
            actives.Clear();
            passives.Clear();
            statuses.Clear();
            secondaryClass = null;

            UnitDefinition definition = owner.Definition;
            unitClass = definition != null ? definition.UnitClass : null;
            if (unitClass == null)
            {
                return;
            }

            AddTreeSkills(unitClass, definition.Level);
        }

        /// <summary>
        /// Progresi prajurit roster (Tahap 13). Membangun ulang daftar skill dari level prajurit (minimal level
        /// bawaan UnitDefinition supaya rekrut baru tidak lebih lemah dari unit simulasi), lalu menambah skill
        /// kelas kedua (dual-class) yang terbuka di 'secondaryLevel'. Harus dipanggil sebelum Start (sebelum
        /// pertempuran dimulai), sama seperti SetStartingHitPoints.
        /// </summary>
        public void ApplyProgression(int soldierLevel, UnitClassDefinition secondary, int secondaryLevel)
        {
            if (battleStarted)
            {
                Debug.LogWarning($"[Abilities] ApplyProgression dipanggil setelah pertempuran mulai ({name}); diabaikan.", this);
                return;
            }

            if (unit == null || unitClass == null)
            {
                return;
            }

            actives.Clear();
            passives.Clear();
            int baseLevel = unit.Definition != null ? unit.Definition.Level : 1;
            AddTreeSkills(unitClass, Mathf.Max(baseLevel, soldierLevel));

            if (secondary != null && secondary != unitClass && secondaryLevel > 0)
            {
                secondaryClass = secondary;
                AddTreeSkills(secondary, secondaryLevel);
            }
        }

        /// <summary>Kelas kedua (dual-class) bila ada; null untuk unit satu kelas.</summary>
        public UnitClassDefinition SecondaryClass => secondaryClass;

        /// <summary>Tambahkan semua node skill tree 'tree' yang terbuka di 'level'. Skill yang sudah dimiliki dilewati.</summary>
        private void AddTreeSkills(UnitClassDefinition classDefinition, int level)
        {
            SkillTreeNode[] tree = classDefinition.SkillTree;
            for (int i = 0; i < tree.Length; i++)
            {
                if (!classDefinition.IsUnlocked(i, level))
                {
                    continue;
                }

                if (tree[i].ability is ActiveAbilityDefinition active)
                {
                    if (!HasActive(active))
                    {
                        actives.Add(new ActiveAbilitySlot(active));
                    }
                }
                else if (tree[i].ability is PassiveAbilityDefinition passive && !passives.Contains(passive))
                {
                    passives.Add(passive);
                    ActiveAbilityDefinition[] granted = passive.GrantedAbilities;
                    for (int g = 0; g < granted.Length; g++)
                    {
                        if (granted[g] != null && !HasActive(granted[g]))
                        {
                            actives.Add(new ActiveAbilitySlot(granted[g]));
                        }
                    }
                }
            }
        }

        private bool HasActive(ActiveAbilityDefinition ability)
        {
            for (int i = 0; i < actives.Count; i++)
            {
                if (actives[i].Definition == ability)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Tambah pasif saat runtime (mutasi alien, perk). Panggil sebelum Start agar OnBattleStart pasif ikut berjalan.
        /// </summary>
        public void AddPassive(PassiveAbilityDefinition passive)
        {
            if (passive == null || passives.Contains(passive))
            {
                return;
            }

            passives.Add(passive);
            OnPassiveAdded?.Invoke(passive);
            ActiveAbilityDefinition[] granted = passive.GrantedAbilities;
            for (int g = 0; g < granted.Length; g++)
            {
                if (granted[g] != null)
                {
                    actives.Add(new ActiveAbilitySlot(granted[g]));
                }
            }

            if (battleStarted)
            {
                passive.OnBattleStart(this);
            }
        }

        private void OnEnable()
        {
            all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        private void Start()
        {
            if (unit == null)
            {
                return;
            }

            unit.OnMoveStarted += HandleMoveStarted;
            if (!battleStarted)
            {
                battleStarted = true;
                for (int i = 0; i < passives.Count; i++)
                {
                    passives[i].OnBattleStart(this);
                }
            }
        }

        private void OnDestroy()
        {
            if (unit != null)
            {
                unit.OnMoveStarted -= HandleMoveStarted;
            }
        }

        private void HandleMoveStarted(Unit movedUnit) => movedThisTurn = true;

        /// <summary>Dipanggil skill gerak non-jalan (Jet Jump) supaya Master Marksman tahu unit sudah berpindah.</summary>
        public void MarkMoved() => movedThisTurn = true;

        public bool HasPassive<T>() where T : PassiveAbilityDefinition
        {
            for (int i = 0; i < passives.Count; i++)
            {
                if (passives[i] is T)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------
        // Query modifier (dipanggil sistem tempur)
        // ------------------------------------------------------------------

        public float GetSpreadMultiplier()
        {
            float multiplier = 1f;
            for (int i = 0; i < statuses.Count; i++)
            {
                multiplier *= statuses[i].Definition.SpreadMultiplier;
            }

            for (int i = 0; i < passives.Count; i++)
            {
                multiplier *= passives[i].GetSpreadMultiplier(this);
            }

            return multiplier;
        }

        public float GetMoveCostMultiplier()
        {
            float multiplier = 1f;
            for (int i = 0; i < statuses.Count; i++)
            {
                multiplier *= statuses[i].Definition.MoveCostMultiplier;
            }

            for (int i = 0; i < passives.Count; i++)
            {
                multiplier *= passives[i].GetMoveCostMultiplier(this);
            }

            return multiplier;
        }

        /// <summary>
        /// Biaya AP setelah modifier. Urutan: pasif (Extra Pockets) → pengurangan status (Quick Aim)
        /// → biaya tetap status (Adrenaline Rush = 1 untuk semua aksi non-gerak).
        /// </summary>
        public int ModifyActionCost(ActionKind kind, int baseCost, ScriptableObject source)
        {
            int cost = baseCost;
            for (int i = 0; i < passives.Count; i++)
            {
                cost = passives[i].ModifyActionCost(this, kind, cost, source);
            }

            int fixedCost = 0;
            for (int i = 0; i < statuses.Count; i++)
            {
                StatusEffectDefinition status = statuses[i].Definition;
                if (kind == ActionKind.Shoot)
                {
                    cost -= status.ShotCostReduction;
                }

                if (status.FixedActionCost > 0 && kind != ActionKind.Move && kind != ActionKind.Overwatch)
                {
                    fixedCost = fixedCost == 0 ? status.FixedActionCost : Mathf.Min(fixedCost, status.FixedActionCost);
                }
            }

            if (fixedCost > 0 && baseCost > 0)
            {
                cost = Mathf.Min(cost, fixedCost);
            }

            return Mathf.Max(baseCost > 0 ? 1 : 0, cost);
        }

        public float GetOutgoingDamageMultiplier(Unit target, in DamageInfo info)
        {
            float multiplier = 1f;
            for (int i = 0; i < statuses.Count; i++)
            {
                multiplier *= statuses[i].Definition.OutgoingDamageMultiplier;
            }

            for (int i = 0; i < passives.Count; i++)
            {
                multiplier *= passives[i].GetOutgoingDamageMultiplier(this, target, info);
            }

            return multiplier;
        }

        public float GetIncomingDamageMultiplier(in DamageInfo info)
        {
            float multiplier = 1f;
            for (int i = 0; i < statuses.Count; i++)
            {
                multiplier *= statuses[i].Definition.IncomingDamageMultiplier;
            }

            for (int i = 0; i < passives.Count; i++)
            {
                multiplier *= passives[i].GetIncomingDamageMultiplier(this, info);
            }

            return multiplier;
        }

        public DamageTypeMask Immunities
        {
            get
            {
                DamageTypeMask mask = DamageTypeMask.None;
                for (int i = 0; i < statuses.Count; i++)
                {
                    mask |= statuses[i].Definition.Immunities;
                }

                return mask;
            }
        }

        public bool IsStealthed => HasFlag(s => s.GrantsStealth);
        public bool HasArmorBreak => HasFlag(s => s.ArmorBreakOnHit);

        /// <summary>False saat Panic: tidak boleh menembak / skill ofensif / granat.</summary>
        public bool CanAttack => !HasFlag(s => s.BlocksAttacks);

        // Predicate statis (lambda tanpa capture di-cache compiler) → tanpa alokasi per panggilan.
        private bool HasFlag(Func<StatusEffectDefinition, bool> predicate)
        {
            for (int i = 0; i < statuses.Count; i++)
            {
                if (predicate(statuses[i].Definition))
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasStatus(StatusEffectDefinition definition) => IndexOfStatus(definition) >= 0;

        /// <summary>Restore auto-save: pasang status lalu set sisa durasinya.</summary>
        public void RestoreStatus(StatusEffectDefinition definition, int remaining)
        {
            if (ApplyStatus(definition, null))
            {
                int index = IndexOfStatus(definition);
                if (index >= 0)
                {
                    statuses[index].Remaining = Mathf.Max(1, remaining);
                }
            }
        }

        /// <summary>Restore auto-save: cooldown & jumlah pakai skill aktif berdasarkan nama asset.</summary>
        public void RestoreCooldown(string abilityName, int cooldown, int uses)
        {
            for (int i = 0; i < actives.Count; i++)
            {
                if (actives[i].Definition != null && actives[i].Definition.name == abilityName)
                {
                    actives[i].Cooldown = cooldown;
                    actives[i].Uses = uses;
                    return;
                }
            }
        }

        private int IndexOfStatus(StatusEffectDefinition definition)
        {
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Definition == definition)
                {
                    return i;
                }
            }

            return -1;
        }

        // ------------------------------------------------------------------
        // Status effect
        // ------------------------------------------------------------------

        /// <summary>
        /// Terapkan status. Ditolak bila: imun (Hazard Immunity vs Burn), status mental & dilindungi Psychic Ward,
        /// atau Mind Control ke objek pasang. Mengembalikan true bila status benar-benar aktif.
        /// </summary>
        public bool ApplyStatus(StatusEffectDefinition definition, Unit source)
        {
            if (definition == null || unit == null || unit.IsDead)
            {
                return false;
            }

            if (definition.IsBlockedBy(Immunities))
            {
                return false;
            }

            if ((definition.MindControl || definition.IsMental) && unit.IsDeployable) // turret/decoy tidak punya mental
            {
                return false;
            }

            if (definition.MindControl && unit.IsImmobile) // boss berakar: kehendak terlalu kuat untuk dikendalikan
            {
                OnAnyPassiveTriggered?.Invoke(unit, "Kehendak Induk", $"{unit.name} kebal Mind Control");
                return false;
            }

            if (definition.IsMental && IsProtectedFromMental())
            {
                AbilityStats.Record("Psychic Ward (blok)");
                OnAnyPassiveTriggered?.Invoke(unit, "Psychic Ward", $"melindungi {unit.name} dari {definition.DisplayName}");
                return false;
            }

            int existing = IndexOfStatus(definition);
            if (existing >= 0)
            {
                if (definition.RefreshOnReapply)
                {
                    statuses[existing].Remaining = Mathf.Max(statuses[existing].Remaining, definition.DurationTurns);
                    statuses[existing].Source = source;
                }

                return definition.RefreshOnReapply;
            }

            statuses.Add(new StatusEffectInstance(definition, source));
            Debug.Log($"[Status] '{unit.name}' terkena {definition.DisplayName} ({definition.DurationTurns} giliran).");
            AbilityStats.Record($"Status: {definition.DisplayName}");

            if (definition.MindControl)
            {
                unit.SetFactionFlipped(true);
                unit.ResetActionPoints(); // pengendali baru langsung bisa memakai unit ini
            }

            if (definition.TriggeredStatus != null && UnityEngine.Random.value < definition.TriggeredChance)
            {
                ApplyStatus(definition.TriggeredStatus, source);
            }

            RebuildLabel();
            return true;
        }

        public void RemoveStatus(StatusEffectDefinition definition)
        {
            int index = IndexOfStatus(definition);
            if (index >= 0)
            {
                RemoveStatusAt(index, false);
                RebuildLabel();
            }
        }

        /// <summary>Hapus semua status berbahaya yang jenis damage-nya ada di mask (Hazard Immunity membersihkan Burn/Acid/Poison).</summary>
        public int CleanseHarmful(DamageTypeMask mask)
        {
            int removed = 0;
            for (int i = statuses.Count - 1; i >= 0; i--)
            {
                StatusEffectDefinition status = statuses[i].Definition;
                if (status.IsHarmful && status.IsBlockedBy(mask))
                {
                    RemoveStatusAt(i, false);
                    removed++;
                }
            }

            if (removed > 0)
            {
                RebuildLabel();
            }

            return removed;
        }

        private void RemoveStatusAt(int index, bool expired)
        {
            StatusEffectInstance instance = statuses[index];
            statuses.RemoveAt(index);
            if (instance.Definition.MindControl && unit != null)
            {
                unit.SetFactionFlipped(false);
            }

            Debug.Log($"[Status] '{unit.name}': {instance.Definition.DisplayName} {(expired ? "habis" : "dihapus")}.");
            if (expired && instance.Definition.ApplyOnExpire != null)
            {
                ApplyStatus(instance.Definition.ApplyOnExpire, instance.Source);
            }
        }

        /// <summary>Apakah kawan di sekitar punya aura anti-mental (Psychic Ward).</summary>
        private bool IsProtectedFromMental()
        {
            for (int i = 0; i < all.Count; i++)
            {
                UnitAbilities other = all[i];
                if (other.unit == null || other.unit.IsDead || other.unit.IsEnemy != unit.IsEnemy)
                {
                    continue;
                }

                for (int p = 0; p < other.passives.Count; p++)
                {
                    if (other.passives[p].BlocksMentalStatus(other, unit))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Proses awal fase faksi unit ini (dipanggil AbilitySystem setelah AP diisi ulang):
        ///   - cooldown skill berkurang, flag "sudah bergerak" & reaksi di-reset;
        ///   - tiap status: bila sisa 0 → hilang (dan rantai ApplyOnExpire diproses di loop yang sama);
        ///     bila tidak → damage per giliran, kikis armor, penalti AP (hanya proses pertama), sisa - 1.
        /// Loop memakai index (bukan foreach) karena list bisa bertambah (Dazed dari Adrenaline) di tengah proses.
        /// </summary>
        public void TickPhaseStart()
        {
            if (unit == null || unit.IsDead)
            {
                return;
            }

            movedThisTurn = false;
            reactionUsed = false;
            for (int i = 0; i < actives.Count; i++)
            {
                if (actives[i].Cooldown > 0)
                {
                    actives[i].Cooldown--;
                }
            }

            bool changed = false;
            int apPenalty = 0;
            for (int i = 0; i < statuses.Count && i < 16; i++)
            {
                StatusEffectInstance instance = statuses[i];
                StatusEffectDefinition status = instance.Definition;
                if (instance.Remaining <= 0)
                {
                    RemoveStatusAt(i, true);
                    i--;
                    changed = true;
                    continue;
                }

                if (instance.TicksProcessed == 0)
                {
                    apPenalty += status.ActionPointPenalty;
                }

                instance.TicksProcessed++;
                instance.Remaining--;

                if (status.ArmorShredPerTurn > 0 && unit.Limbs != null)
                {
                    unit.Limbs.ShredAllArmor(status.ArmorShredPerTurn);
                }

                if (status.DamagePerTurn > 0)
                {
                    // DoT menembus armor dan tidak memakai modifier penyerang; kredit kill tetap ke sumber status.
                    DamageInfo dot = DamageInfo.Environmental(status.DamagePerTurn, status.DamageType, unit.transform.position);
                    dot.Attacker = instance.Source != null && !instance.Source.IsDead ? instance.Source : null;
                    dot.Resolved = true;
                    Debug.Log($"[Status] '{unit.name}' {status.DisplayName}: -{status.DamagePerTurn} HP.");
                    unit.ApplyResolvedDamage(dot);
                    if (unit.IsDead)
                    {
                        return;
                    }
                }

                changed = true;
            }

            if (apPenalty > 0)
            {
                Debug.Log($"[Status] '{unit.name}' kehilangan {apPenalty} AP (status).");
                unit.ModifyActionPoints(-apPenalty);
            }

            if (changed)
            {
                RebuildLabel();
            }
        }

        /// <summary>Unit baru saja menyerang: status "sekali serang" (Quick Aim, Armor Break, Stealth) habis.</summary>
        public void NotifyAttackPerformed()
        {
            bool changed = false;
            for (int i = statuses.Count - 1; i >= 0; i--)
            {
                if (statuses[i].Definition.ConsumedOnAttack)
                {
                    RemoveStatusAt(i, false);
                    changed = true;
                }
            }

            if (changed)
            {
                RebuildLabel();
            }
        }

        /// <summary>Unit ini membunuh 'victim': bonus AP dari status (Rapid Clearance).</summary>
        public void NotifyKill(Unit victim)
        {
            int bonus = 0;
            for (int i = 0; i < statuses.Count; i++)
            {
                bonus += statuses[i].Definition.ActionPointsOnKill;
            }

            if (bonus > 0 && unit != null && !unit.IsDead)
            {
                unit.ModifyActionPoints(bonus);
                AbilityStats.Record("Rapid Clearance (+AP)");
                OnAnyPassiveTriggered?.Invoke(unit, "Rapid Clearance", $"+{bonus} AP setelah menumbangkan {victim.name}");
            }
        }

        /// <summary>Laporkan pemicu pasif (statistik + toast).</summary>
        public void ReportPassive(string passiveName, string detail)
        {
            AbilityStats.Record(passiveName);
            Debug.Log($"[Pasif] '{unit.name}' {passiveName}: {detail}");
            OnAnyPassiveTriggered?.Invoke(unit, passiveName, detail);
        }

        private void RebuildLabel()
        {
            labelBuilder.Clear();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (labelBuilder.Length > 0)
                {
                    labelBuilder.Append(' ');
                }

                labelBuilder.Append(statuses[i].Definition.ShortLabel);
            }

            statusLabel = labelBuilder.ToString();
            OnAnyStatusChanged?.Invoke(unit);
            if (LevelGrid.Instance != null && !unit.IsDead)
            {
                LevelGrid.Instance.NotifyGridObjectChanged(unit.GridPosition);
            }
        }

        /// <summary>Teks status lengkap untuk panel unit (dibangun saat diminta UI, bukan tiap frame).</summary>
        public string BuildStatusDescription()
        {
            StringBuilder builder = new StringBuilder(64);
            for (int i = 0; i < statuses.Count; i++)
            {
                if (builder.Length > 0) builder.Append(", ");
                builder.Append(statuses[i].Definition.DisplayName);
            }

            for (int i = 0; i < passives.Count; i++)
            {
                string text = passives[i].GetStatusText(this);
                if (text.Length > 0)
                {
                    if (builder.Length > 0) builder.Append(", ");
                    builder.Append(text);
                }
            }

            return builder.ToString();
        }

        // ------------------------------------------------------------------
        // Skill aktif
        // ------------------------------------------------------------------

        /// <summary>Biaya AP skill setelah modifier (Adrenaline Rush membuat semua skill 1 AP).</summary>
        public int GetCost(ActiveAbilitySlot slot) =>
            unit.GetActionCost(ActionKind.Ability, slot.Definition.ActionPointCost, slot.Definition);

        public bool CanUse(ActiveAbilitySlot slot, out string reason)
        {
            reason = string.Empty;
            if (slot == null || unit == null || unit.IsDead)
            {
                reason = "Tidak ada unit";
                return false;
            }

            ActiveAbilityDefinition ability = slot.Definition;
            if (slot.Cooldown > 0)
            {
                reason = $"{ability.DisplayName} cooldown {slot.Cooldown} giliran";
                return false;
            }

            if (ability.MaxUsesPerBattle > 0 && slot.Uses >= ability.MaxUsesPerBattle)
            {
                reason = $"{ability.DisplayName} sudah habis dipakai";
                return false;
            }

            int cost = GetCost(slot);
            if (!unit.CanSpendActionPoints(cost))
            {
                reason = $"AP kurang ({cost} AP)";
                return false;
            }

            if (ability.IsOffensive && !CanAttack)
            {
                reason = "Panik: tidak bisa menyerang";
                return false;
            }

            return ability.CanUseSpecific(unit, out reason);
        }

        public ActiveAbilitySlot FindSlot(ActiveAbilityDefinition ability)
        {
            for (int i = 0; i < actives.Count; i++)
            {
                if (actives[i].Definition == ability)
                {
                    return actives[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Pakai skill ke tile (pemain & AI). Coroutine selesai setelah efek & reaksi selesai.
        /// AP dipotong dan cooldown diset SEBELUM efek berjalan (satu tempat untuk aturan biaya).
        /// </summary>
        public IEnumerator Use(ActiveAbilitySlot slot, GridPosition tile)
        {
            if (!CanUse(slot, out string reason) || !slot.Definition.IsValidTarget(unit, tile, out reason))
            {
                Debug.Log($"[Skill] '{(unit != null ? unit.name : "-")}' gagal memakai {slot?.Definition?.DisplayName}: {reason}.");
                yield break;
            }

            ActiveAbilityDefinition ability = slot.Definition;
            int cost = GetCost(slot);
            if (!unit.TrySpendActionPoints(cost))
            {
                yield break;
            }

            slot.Cooldown = ability.CooldownTurns;
            slot.Uses++;

            context.User = unit;
            context.TargetTile = tile;
            context.TargetUnit = LevelGrid.Instance.GetOccupant(tile) as Unit;
            context.Summary = string.Empty;

            if (tile != unit.GridPosition)
            {
                AbilityUtil.Face(unit, LevelGrid.Instance.GetWorldPosition(tile));
            }

            AbilityStats.Record(ability.StatKey);
            Debug.Log($"[Skill] '{unit.name}' memakai {ability.DisplayName} ke {tile} ({cost} AP).");
            OnAnyAbilityExecuting?.Invoke(true);
            yield return ability.Execute(context);

            if (ability.IsOffensive && !unit.IsDead)
            {
                NotifyAttackPerformed();
            }

            yield return CombatReactions.ResolvePending();
            OnAnyAbilityExecuting?.Invoke(false);

            string summary = context.Summary.Length > 0 ? context.Summary : $"{unit.name}: {ability.DisplayName}";
            Debug.Log($"[Skill] {summary}");
            OnAnyAbilityUsed?.Invoke(unit, ability, summary);
        }
    }
}
