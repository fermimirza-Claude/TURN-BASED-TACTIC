using System;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Jenis damage. Menentukan apakah armor berlaku, imunitas status, dan efek pasif (mis. Return Fire hanya
    /// bereaksi terhadap serangan langsung, bukan damage-over-time).
    /// </summary>
    public enum DamageType
    {
        Ballistic = 0,
        Melee = 1,
        Explosive = 2,
        Fire = 3,
        Acid = 4,
        Psychic = 5,
        Bleed = 6,
        Poison = 7
    }

    /// <summary>Kumpulan DamageType sebagai bit flag (untuk imunitas di Inspector).</summary>
    [Flags]
    public enum DamageTypeMask
    {
        None = 0,
        Ballistic = 1 << 0,
        Melee = 1 << 1,
        Explosive = 1 << 2,
        Fire = 1 << 3,
        Acid = 1 << 4,
        Psychic = 1 << 5,
        Bleed = 1 << 6,
        Poison = 1 << 7
    }

    public static class DamageTypes
    {
        public static DamageTypeMask ToMask(DamageType type) => (DamageTypeMask)(1 << (int)type);

        /// <summary>Armor hanya menahan serangan fisik langsung. Api/asam/psikis/racun/pendarahan menembus armor.</summary>
        public static bool IsBlockedByArmor(DamageType type) =>
            type == DamageType.Ballistic || type == DamageType.Melee || type == DamageType.Explosive;

        /// <summary>Serangan langsung (memicu reaksi seperti Return Fire). DoT tidak termasuk.</summary>
        public static bool IsDirectAttack(DamageType type) =>
            type == DamageType.Ballistic || type == DamageType.Melee || type == DamageType.Explosive || type == DamageType.Psychic;
    }
}
