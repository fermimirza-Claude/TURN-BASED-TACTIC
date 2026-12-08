namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Bagian tubuh yang bisa dibidik dan dihancurkan (limb system ala Phoenix Point).
    /// Nilai enum dipakai sebagai index array di UnitLimbs, jadi jangan ubah urutannya tanpa menyesuaikan Count.
    /// </summary>
    public enum BodyPartType
    {
        Head = 0,
        Torso = 1,
        LeftArm = 2,
        RightArm = 3,
        Legs = 4
    }

    public static class BodyPartTypes
    {
        /// <summary>Jumlah tipe bagian tubuh (ukuran array per unit).</summary>
        public const int Count = 5;

        // String statis: dipakai UI tanpa alokasi string baru.
        private static readonly string[] displayNames = { "Kepala", "Badan", "Tangan Kiri", "Tangan Kanan", "Kaki" };
        private static readonly string[] shortNames = { "Kpl", "Bdn", "TgnKi", "TgnKa", "Kaki" };

        public static string DisplayName(BodyPartType type) => displayNames[(int)type];
        public static string ShortName(BodyPartType type) => shortNames[(int)type];
    }
}
