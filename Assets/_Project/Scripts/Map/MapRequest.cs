namespace TurnBasedTactics.Map
{
    /// <summary>Biome peta (index ke MapBuilder.biomes).</summary>
    public enum MapBiome
    {
        Haven = 0,
        Wasteland = 1,
        AlienNest = 2,
        PlayerBase = 3
    }

    /// <summary>
    /// Permintaan peta prosedural untuk pertempuran berikutnya. Diisi MissionBridge (misi kampanye, seed misi →
    /// peta identik saat lanjut dari auto-save) atau menu uji Editor. Nilai -1 = acak dari seed.
    /// </summary>
    public sealed class MapRequest
    {
        public int seed;
        public int biome = -1;
        public int timeOfDay = -1;
        public int chunkCount;
        public int chunkSize;
    }
}
