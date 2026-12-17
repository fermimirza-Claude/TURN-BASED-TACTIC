using System.Collections.Generic;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Grid;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Hasil MapGenerator: data murni (tanpa GameObject) supaya bisa divalidasi di Editor/tes tanpa Play.
    /// Disimpan sebagai array byte rata (index = x * height + z) agar hemat memori dan cepat dibaca.
    /// Implementasi IGridLayoutSource → LevelGrid mengisi obstacle langsung dari sini (tanpa physics scan).
    /// </summary>
    public sealed class MapLayout : IGridLayoutSource
    {
        private readonly TileKind[] kinds;
        private readonly ZoneMark[] zones;
        private readonly byte[] floorVariants;

        public int Width { get; }
        public int Height { get; }
        public int ChunkSize { get; }
        public int ChunkCount { get; }
        public int Seed { get; }

        public List<GridPosition> PlayerSpawnTiles { get; } = new List<GridPosition>(32);
        public List<GridPosition> EnemySpawnTiles { get; } = new List<GridPosition>(32);
        public List<GridPosition> ObjectiveTiles { get; } = new List<GridPosition>(16);

        public MapLayout(int chunkCount, int chunkSize, int seed)
        {
            ChunkCount = chunkCount;
            ChunkSize = chunkSize;
            Width = chunkCount * chunkSize;
            Height = chunkCount * chunkSize;
            Seed = seed;
            kinds = new TileKind[Width * Height];
            zones = new ZoneMark[Width * Height];
            floorVariants = new byte[Width * Height];
        }

        public bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Height;
        public int Index(int x, int z) => x * Height + z;

        public TileKind GetKind(int x, int z) => kinds[Index(x, z)];
        public void SetKind(int x, int z, TileKind kind) => kinds[Index(x, z)] = kind;
        public ZoneMark GetZone(int x, int z) => zones[Index(x, z)];
        public void SetZone(int x, int z, ZoneMark zone) => zones[Index(x, z)] = zone;
        public int GetFloorVariant(int x, int z) => floorVariants[Index(x, z)];
        public void SetFloorVariant(int x, int z, int variant) => floorVariants[Index(x, z)] = (byte)variant;

        public bool IsWalkable(int x, int z) => InBounds(x, z) && TileKinds.IsWalkable(kinds[Index(x, z)]);

        public bool GetObstacle(int x, int z, out CoverType cover)
        {
            switch (kinds[Index(x, z)])
            {
                case TileKind.HalfCover:
                case TileKind.Barrel:
                    cover = CoverType.Half;
                    return true;
                case TileKind.FullCover:
                case TileKind.Nest:
                case TileKind.Blocked:
                    cover = CoverType.Full;
                    return true;
                default:
                    cover = CoverType.None;
                    return false;
            }
        }

        /// <summary>Isi ulang daftar tile zona dari array zona (setelah perbaikan/carving).</summary>
        public void RebuildZoneLists()
        {
            PlayerSpawnTiles.Clear();
            EnemySpawnTiles.Clear();
            ObjectiveTiles.Clear();
            for (int x = 0; x < Width; x++)
            {
                for (int z = 0; z < Height; z++)
                {
                    if (!IsWalkable(x, z))
                    {
                        continue;
                    }

                    switch (zones[Index(x, z)])
                    {
                        case ZoneMark.PlayerSpawn: PlayerSpawnTiles.Add(new GridPosition(x, z)); break;
                        case ZoneMark.EnemySpawn: EnemySpawnTiles.Add(new GridPosition(x, z)); break;
                        case ZoneMark.Objective: ObjectiveTiles.Add(new GridPosition(x, z)); break;
                    }
                }
            }
        }

        public int CountKind(TileKind kind)
        {
            int count = 0;
            for (int i = 0; i < kinds.Length; i++)
            {
                if (kinds[i] == kind)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
