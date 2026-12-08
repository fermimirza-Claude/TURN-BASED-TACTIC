using TurnBasedTactics.Units;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Satu status yang sedang aktif di satu unit. Kelas kecil (bukan struct) supaya bisa diubah di tempat
    /// di dalam List; dibuat hanya saat status diterapkan (event), tidak per frame.
    /// </summary>
    public sealed class StatusEffectInstance
    {
        public StatusEffectDefinition Definition;

        /// <summary>Sisa "awal fase" sebelum status hilang.</summary>
        public int Remaining;

        /// <summary>Berapa kali status sudah diproses di awal fase (penalti AP hanya di proses pertama).</summary>
        public int TicksProcessed;

        /// <summary>Unit yang menerapkan status (untuk kredit damage-over-time). Boleh null.</summary>
        public Unit Source;

        public StatusEffectInstance(StatusEffectDefinition definition, Unit source)
        {
            Definition = definition;
            Remaining = definition.DurationTurns;
            Source = source;
        }
    }
}
