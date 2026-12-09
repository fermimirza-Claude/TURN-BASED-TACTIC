namespace TurnBasedTactics.Map
{
    /// <summary>Isi satu tile peta prosedural. Urutan dipakai sebagai byte di MapLayout.</summary>
    public enum TileKind : byte
    {
        Floor = 0,
        HalfCover = 1,
        FullCover = 2,
        Barrel = 3,
        Nest = 4,
        Blocked = 5
    }

    /// <summary>Peran chunk dalam peta (Tahap 18).</summary>
    public enum ChunkType
    {
        PlayerSpawn = 0,
        EnemySpawn = 1,
        Objective = 2,
        TacticalFiller = 3
    }

    /// <summary>Penanda zona per tile (bisa digabung dengan Floor).</summary>
    public enum ZoneMark : byte
    {
        None = 0,
        PlayerSpawn = 1,
        EnemySpawn = 2,
        Objective = 3
    }

    public static class TileKinds
    {
        public static bool IsWalkable(TileKind kind) => kind == TileKind.Floor;

        /// <summary>Menghalangi pandangan fog of war (cover penuh, sarang, batu). Half cover & barel tidak.</summary>
        public static bool BlocksSight(TileKind kind) => kind == TileKind.FullCover || kind == TileKind.Nest || kind == TileKind.Blocked;
    }
}
