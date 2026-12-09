using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Paket informasi satu serangan yang mengalir lewat damage pipeline:
    /// Projectile/melee/ledakan → BodyPart → UnitLimbs → DamageResolver (modifier kelas, status, armor) → Unit.
    /// Struct (value type): dibuat di stack, tidak menambah sampah GC per peluru.
    /// </summary>
    public struct DamageInfo
    {
        public int Amount;
        public DamageType Type;

        /// <summary>Penyerang (boleh null untuk damage lingkungan, mis. api di tile atau pendarahan).</summary>
        public Unit Attacker;

        public Vector3 Point;
        public Vector3 Direction;

        /// <summary>true = abaikan armor (Mind Crush, damage-over-time).</summary>
        public bool IgnoreArmor;

        /// <summary>true = sudah melewati DamageResolver (mencegah modifier diterapkan dua kali).</summary>
        public bool Resolved;

        public DamageInfo(int amount, DamageType type, Unit attacker, Vector3 point, Vector3 direction, bool ignoreArmor = false)
        {
            Amount = amount;
            Type = type;
            Attacker = attacker;
            Point = point;
            Direction = direction;
            IgnoreArmor = ignoreArmor;
            Resolved = false;
        }

        /// <summary>Damage lingkungan/status tanpa penyerang, menembus armor.</summary>
        public static DamageInfo Environmental(int amount, DamageType type, Vector3 point) =>
            new DamageInfo(amount, type, null, point, Vector3.down, true);
    }
}
