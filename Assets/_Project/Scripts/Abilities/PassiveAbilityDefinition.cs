using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Skill pasif: tidak punya tombol, bekerja lewat "hook" virtual yang dipanggil sistem tempur
    /// (DamageResolver, BurstFire, biaya AP, giliran). Tiap pasif cukup override hook yang relevan
    /// (Open/Closed Principle: menambah pasif baru tidak mengubah sistem tempur).
    ///
    /// Semua hook murah (aritmetika + loop kecil) karena dipanggil per peluru / per perhitungan biaya,
    /// bukan per frame.
    /// </summary>
    public abstract class PassiveAbilityDefinition : AbilityDefinition
    {
        [Tooltip("Skill aktif tambahan yang diberikan pasif ini (mis. Brawler memberi aksi Bash).")]
        [SerializeField] private ActiveAbilityDefinition[] grantedAbilities = new ActiveAbilityDefinition[0];

        public ActiveAbilityDefinition[] GrantedAbilities => grantedAbilities;

        /// <summary>Sekali di awal pertempuran (Extra Pockets menambah granat).</summary>
        public virtual void OnBattleStart(UnitAbilities owner) { }

        public virtual float GetSpreadMultiplier(UnitAbilities owner) => 1f;

        public virtual float GetMoveCostMultiplier(UnitAbilities owner) => 1f;

        public virtual int ModifyActionCost(UnitAbilities owner, ActionKind kind, int cost, ScriptableObject source) => cost;

        /// <summary>Pengali damage yang diberikan pemilik ke 'target'.</summary>
        public virtual float GetOutgoingDamageMultiplier(UnitAbilities owner, Unit target, in DamageInfo info) => 1f;

        /// <summary>Pengali damage yang diterima pemilik.</summary>
        public virtual float GetIncomingDamageMultiplier(UnitAbilities owner, in DamageInfo info) => 1f;

        /// <summary>Aura: bonus armor yang diberikan pemilik ke kawan 'ally' (termasuk diri sendiri).</summary>
        public virtual int GetAuraArmorBonus(UnitAbilities owner, Unit ally) => 0;

        /// <summary>Aura: apakah pemilik melindungi 'ally' dari status mental.</summary>
        public virtual bool BlocksMentalStatus(UnitAbilities owner, Unit ally) => false;

        /// <summary>Setelah pemilik memberi damage > 0 ke target yang masih hidup (Toxic Payload).</summary>
        public virtual void OnDealtDamage(UnitAbilities owner, Unit target, in DamageInfo info) { }

        /// <summary>Setelah pemilik menerima damage > 0 dan masih hidup (Return Fire).</summary>
        public virtual void OnDamaged(UnitAbilities owner, in DamageInfo info) { }

        /// <summary>Teks status singkat untuk panel unit (mis. "Bloodlust +30%"). Kosong = tidak ditampilkan.</summary>
        public virtual string GetStatusText(UnitAbilities owner) => string.Empty;
    }
}
