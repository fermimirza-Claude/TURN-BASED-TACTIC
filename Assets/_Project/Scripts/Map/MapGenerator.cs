using System;
using System.Collections.Generic;
using TurnBasedTactics.Grid;

namespace TurnBasedTactics.Map
{
    /// <summary>Parameter satu pembuatan peta.</summary>
    public sealed class MapGenerationSettings
    {
        public int seed;
        /// <summary>3 atau 4 chunk per sisi; 0 = acak.</summary>
        public int chunkCount;
        /// <summary>Ukuran chunk (10/12); 0 = acak dari ukuran yang tersedia lengkap.</summary>
        public int chunkSize;
        public BiomeThemeDefinition biome;
        public IReadOnlyList<MapChunkDefinition> library;
        public int minPlayerSpawnTiles = 6;
        public int minEnemySpawnTiles = 8;
        public int maxAttempts = 8;
    }

    /// <summary>Ringkasan proses (untuk log & validasi 10 peta).</summary>
    public sealed class MapGenerationReport
    {
        public int attempts;
        public bool repaired;
        public int playerPathSteps = -1;
        public int enemyPathSteps = -1;
        public int droppedSpawnTiles;
        public string error;
        public readonly List<string> chunks = new List<string>(16);

        public bool Valid => error == null && playerPathSteps > 0 && enemyPathSteps > 0;
    }

    /// <summary>
    /// Merangkai chunk buatan tangan menjadi peta (3x3 / 4x4 chunk → 30x30 .. 48x48 tile).
    ///  1. Slot: chunk spawn pemain di baris selatan, spawn musuh di baris utara, objektif di baris tengah, sisanya filler.
    ///  2. Tiap chunk dipilih berbobot lalu diputar acak 0/90/180/270°.
    ///  3. Modifier biome (barel, half→full cover, sarang ekstra) memakai RNG yang sama → seed sama = peta sama
    ///     (penting untuk auto-save: lanjut misi membangun peta identik).
    ///  4. Validasi A*: spawn pemain → objektif DAN spawn musuh → objektif harus tersambung. Gagal → coba seed turunan;
    ///     percobaan terakhir "menggali" koridor (obstacle di jalur lurus dijadikan lantai).
    /// Kelas C# murni tanpa UnityEngine.Random → bisa dipakai di Editor (validasi) maupun runtime.
    /// </summary>
    public static class MapGenerator
    {
        private static readonly MapPathCheck pathCheck = new MapPathCheck();

        public static MapLayout Generate(MapGenerationSettings settings, MapGenerationReport report)
        {
            MapLayout layout = null;
            for (int attempt = 0; attempt < Math.Max(1, settings.maxAttempts); attempt++)
            {
                report.attempts = attempt + 1;
                report.chunks.Clear();
                report.error = null;
                Random random = new Random(unchecked(settings.seed + attempt * 7919));
                layout = Build(settings, random, report);
                if (layout == null)
                {
                    return null; // error konfigurasi (library tidak lengkap) → tidak ada gunanya mengulang
                }

                if (Validate(layout, settings, report))
                {
                    return layout;
                }
            }

            // Percobaan habis: gali koridor pada layout terakhir.
            Repair(layout);
            report.repaired = true;
            report.error = null;
            Validate(layout, settings, report);
            if (!report.Valid)
            {
                report.error = "peta tidak tersambung walau sudah diperbaiki";
            }

            return layout;
        }

        // ------------------------------------------------------------------
        // Rangkai
        // ------------------------------------------------------------------

        private static MapLayout Build(MapGenerationSettings settings, Random random, MapGenerationReport report)
        {
            int size = PickChunkSize(settings, random);
            if (size <= 0)
            {
                report.error = "library chunk tidak punya ukuran dengan keempat tipe (PlayerSpawn, EnemySpawn, Objective, TacticalFiller)";
                return null;
            }

            int count = settings.chunkCount == 3 || settings.chunkCount == 4 ? settings.chunkCount : (random.Next(2) == 0 ? 3 : 4);
            MapLayout layout = new MapLayout(count, size, settings.seed);

            int playerX = random.Next(count);
            int enemyX = random.Next(count);
            int objectiveZ = count == 3 ? 1 : 1 + random.Next(2);
            int objectiveX = random.Next(count);
            MapChunkDefinition previous = null;

            for (int cz = 0; cz < count; cz++)
            {
                for (int cx = 0; cx < count; cx++)
                {
                    ChunkType type = cz == 0 && cx == playerX ? ChunkType.PlayerSpawn
                        : cz == count - 1 && cx == enemyX ? ChunkType.EnemySpawn
                        : cz == objectiveZ && cx == objectiveX ? ChunkType.Objective
                        : ChunkType.TacticalFiller;

                    MapChunkDefinition chunk = PickChunk(settings.library, type, size, previous, random);
                    int rotation = random.Next(4);
                    Stamp(layout, chunk, cx * size, cz * size, rotation, type, settings.biome, random);
                    report.chunks.Add($"{chunk.name}@{cx},{cz} r{rotation * 90}");
                    previous = chunk;
                }
            }

            AssignFloorVariants(layout, random, settings.biome);
            layout.RebuildZoneLists();
            return layout;
        }

        private static int PickChunkSize(MapGenerationSettings settings, Random random)
        {
            List<int> sizes = new List<int>(2);
            for (int i = 0; i < settings.library.Count; i++)
            {
                int size = settings.library[i] != null ? settings.library[i].Size : 0;
                if (size > 0 && !sizes.Contains(size) && HasAllTypes(settings.library, size))
                {
                    sizes.Add(size);
                }
            }

            if (sizes.Count == 0)
            {
                return -1;
            }

            if (settings.chunkSize > 0 && sizes.Contains(settings.chunkSize))
            {
                return settings.chunkSize;
            }

            sizes.Sort();
            return sizes[random.Next(sizes.Count)];
        }

        private static bool HasAllTypes(IReadOnlyList<MapChunkDefinition> library, int size)
        {
            bool p = false, e = false, o = false, f = false;
            for (int i = 0; i < library.Count; i++)
            {
                MapChunkDefinition chunk = library[i];
                if (chunk == null || chunk.Size != size || !chunk.IsValid(out _))
                {
                    continue;
                }

                p |= chunk.ChunkType == ChunkType.PlayerSpawn;
                e |= chunk.ChunkType == ChunkType.EnemySpawn;
                o |= chunk.ChunkType == ChunkType.Objective;
                f |= chunk.ChunkType == ChunkType.TacticalFiller;
            }

            return p && e && o && f;
        }

        /// <summary>Pilih berbobot; filler yang sama dengan chunk sebelumnya bobotnya dipotong supaya peta bervariasi.</summary>
        private static MapChunkDefinition PickChunk(IReadOnlyList<MapChunkDefinition> library, ChunkType type, int size,
            MapChunkDefinition previous, Random random)
        {
            double total = 0;
            for (int i = 0; i < library.Count; i++)
            {
                total += WeightOf(library[i], type, size, previous);
            }

            double roll = random.NextDouble() * total;
            MapChunkDefinition fallback = null;
            for (int i = 0; i < library.Count; i++)
            {
                double w = WeightOf(library[i], type, size, previous);
                if (w <= 0)
                {
                    continue;
                }

                fallback = library[i];
                roll -= w;
                if (roll <= 0)
                {
                    return library[i];
                }
            }

            return fallback;
        }

        private static double WeightOf(MapChunkDefinition chunk, ChunkType type, int size, MapChunkDefinition previous)
        {
            if (chunk == null || chunk.ChunkType != type || chunk.Size != size || !chunk.IsValid(out _))
            {
                return 0;
            }

            return chunk == previous ? chunk.Weight * 0.25 : chunk.Weight;
        }

        /// <summary>
        /// Salin chunk ke layout dengan rotasi. Rotasi r x 90° searah jarum jam (dilihat dari atas):
        ///   r0: (x, z)   r1: (z, S-1-x)   r2: (S-1-x, S-1-z)   r3: (S-1-z, x)
        /// </summary>
        private static void Stamp(MapLayout layout, MapChunkDefinition chunk, int originX, int originZ, int rotation,
            ChunkType type, BiomeThemeDefinition biome, Random random)
        {
            int s = chunk.Size;
            for (int x = 0; x < s; x++)
            {
                for (int z = 0; z < s; z++)
                {
                    int rx, rz;
                    switch (rotation)
                    {
                        case 1: rx = z; rz = s - 1 - x; break;
                        case 2: rx = s - 1 - x; rz = s - 1 - z; break;
                        case 3: rx = s - 1 - z; rz = x; break;
                        default: rx = x; rz = z; break;
                    }

                    int tx = originX + rx;
                    int tz = originZ + rz;
                    char c = chunk.GetChar(x, z);
                    TileKind kind = TileKind.Floor;
                    ZoneMark zone = ZoneMark.None;
                    switch (c)
                    {
                        case 'h':
                            kind = biome != null && random.NextDouble() < biome.HalfToFullChance ? TileKind.FullCover : TileKind.HalfCover;
                            break;
                        case 'F': kind = TileKind.FullCover; break;
                        case 'b':
                            kind = biome == null || random.NextDouble() < biome.BarrelKeepChance ? TileKind.Barrel : TileKind.Floor;
                            break;
                        case 'n': kind = TileKind.Nest; break;
                        case '#': kind = TileKind.Blocked; break;
                        case 'P': zone = ZoneMark.PlayerSpawn; break;
                        case 'E': zone = ZoneMark.EnemySpawn; break;
                        case 'O': zone = ZoneMark.Objective; break;
                        default:
                            // Sarang ekstra (biome Sarang Alien) hanya di luar chunk spawn pemain.
                            if (biome != null && type != ChunkType.PlayerSpawn && random.NextDouble() < biome.ExtraNestChance)
                            {
                                kind = TileKind.Nest;
                            }

                            break;
                    }

                    layout.SetKind(tx, tz, kind);
                    layout.SetZone(tx, tz, zone);
                }
            }
        }

        private static void AssignFloorVariants(MapLayout layout, Random random, BiomeThemeDefinition biome)
        {
            int variants = biome != null ? Math.Max(1, biome.FloorVariantCount) : 3;
            for (int x = 0; x < layout.Width; x++)
            {
                for (int z = 0; z < layout.Height; z++)
                {
                    // Varian A dominan (60%), B/C sebagai noise → lantai tidak terlihat seperti papan catur.
                    double roll = random.NextDouble();
                    int variant = roll < 0.6 ? 0 : roll < 0.85 ? 1 : 2;
                    layout.SetFloorVariant(x, z, Math.Min(variant, variants - 1));
                }
            }
        }

        // ------------------------------------------------------------------
        // Validasi & perbaikan
        // ------------------------------------------------------------------

        private static bool Validate(MapLayout layout, MapGenerationSettings settings, MapGenerationReport report)
        {
            report.playerPathSteps = -1;
            report.enemyPathSteps = -1;
            if (layout.PlayerSpawnTiles.Count < settings.minPlayerSpawnTiles)
            {
                report.error = $"tile spawn pemain {layout.PlayerSpawnTiles.Count} < {settings.minPlayerSpawnTiles}";
                return false;
            }

            if (layout.EnemySpawnTiles.Count < settings.minEnemySpawnTiles)
            {
                report.error = $"tile spawn musuh {layout.EnemySpawnTiles.Count} < {settings.minEnemySpawnTiles}";
                return false;
            }

            if (layout.ObjectiveTiles.Count == 0)
            {
                report.error = "tidak ada tile objektif";
                return false;
            }

            // Buang tile spawn yang tidak tersambung ke objektif (mis. terkurung batu setelah rotasi chunk).
            GridPosition objective = layout.ObjectiveTiles[0];
            bool[] reachable = new bool[layout.Width * layout.Height];
            pathCheck.FloodFill(layout, objective, reachable);
            report.droppedSpawnTiles = DropUnreachable(layout, reachable);
            if (layout.PlayerSpawnTiles.Count < settings.minPlayerSpawnTiles || layout.EnemySpawnTiles.Count < settings.minEnemySpawnTiles)
            {
                report.error = $"spawn tersambung kurang (P {layout.PlayerSpawnTiles.Count}, E {layout.EnemySpawnTiles.Count})";
                return false;
            }

            report.playerPathSteps = pathCheck.FindPathLength(layout, layout.PlayerSpawnTiles[0], objective);
            report.enemyPathSteps = pathCheck.FindPathLength(layout, layout.EnemySpawnTiles[0], objective);
            if (report.playerPathSteps < 0 || report.enemyPathSteps < 0)
            {
                report.error = "spawn tidak tersambung ke objektif";
                return false;
            }

            report.error = null;
            return true;
        }

        private static int DropUnreachable(MapLayout layout, bool[] reachable)
        {
            int dropped = 0;
            for (int x = 0; x < layout.Width; x++)
            {
                for (int z = 0; z < layout.Height; z++)
                {
                    ZoneMark zone = layout.GetZone(x, z);
                    if ((zone == ZoneMark.PlayerSpawn || zone == ZoneMark.EnemySpawn) && !reachable[layout.Index(x, z)])
                    {
                        layout.SetZone(x, z, ZoneMark.None);
                        dropped++;
                    }
                }
            }

            if (dropped > 0)
            {
                layout.RebuildZoneLists();
            }

            return dropped;
        }

        /// <summary>Gali koridor berbentuk L dari spawn pemain & musuh ke objektif (obstacle di jalur jadi lantai).</summary>
        private static void Repair(MapLayout layout)
        {
            layout.RebuildZoneLists();
            if (layout.ObjectiveTiles.Count == 0 || layout.PlayerSpawnTiles.Count == 0 || layout.EnemySpawnTiles.Count == 0)
            {
                return;
            }

            GridPosition objective = layout.ObjectiveTiles[0];
            Carve(layout, layout.PlayerSpawnTiles[0], objective);
            Carve(layout, layout.EnemySpawnTiles[0], objective);
            layout.RebuildZoneLists();
        }

        private static void Carve(MapLayout layout, GridPosition from, GridPosition to)
        {
            int x = from.x;
            int z = from.z;
            while (x != to.x)
            {
                layout.SetKind(x, z, TileKind.Floor);
                x += Math.Sign(to.x - x);
            }

            while (z != to.z)
            {
                layout.SetKind(x, z, TileKind.Floor);
                z += Math.Sign(to.z - z);
            }

            layout.SetKind(x, z, TileKind.Floor);
        }
    }
}
