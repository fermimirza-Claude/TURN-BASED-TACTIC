using System.Collections.Generic;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Data satu pemakaian skill aktif (pemakai, tile sasaran, unit di tile itu, ringkasan hasil).</summary>
    public sealed class AbilityContext
    {
        public Unit User;
        public GridPosition TargetTile;

        /// <summary>Unit di tile sasaran saat skill dipakai (boleh null).</summary>
        public Unit TargetUnit;

        /// <summary>Diisi skill: ringkasan untuk toast/log (mis. "War Cry: 2 musuh kehilangan 2 AP").</summary>
        public string Summary = string.Empty;
    }

    /// <summary>
    /// Data untuk AI menilai skill (dibuat sekali per EnemyAI, diisi ulang tiap keputusan → tanpa alokasi).
    /// Nilai (value) yang dikembalikan skill memakai satuan "perkiraan damage" supaya bisa dibandingkan
    /// langsung dengan nilai menembak (peluru x damage x peluang kena).
    /// </summary>
    public sealed class AbilityAIQuery
    {
        public Unit User;
        public readonly List<Unit> Opponents = new List<Unit>(8);
        public readonly List<Unit> Allies = new List<Unit>(8);

        /// <summary>Target tembak terbaik dari posisi sekarang (null = tidak ada yang bisa ditembak).</summary>
        public Unit ShotTarget;

        /// <summary>Perkiraan damage satu tembakan ke ShotTarget.</summary>
        public float ShotValue;

        /// <summary>true bila unit masih bisa menembak dengan AP sekarang.</summary>
        public bool CanShootNow;
    }
}
