using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Membuat squad acak saat pertempuran dimulai:
    ///   - Pemain: 'playerSquadSize' kelas BERBEDA dari pool 10 kelas, di baris z 0..2.
    ///   - Musuh : 'enemyBaseCount' unit dasar (Crabman) + 'enemyClassCount' kelas acak (berbeda), di baris z 7..9.
    ///   Unit kelas musuh bisa dikurangi satu item ('enemyClassRemovedItem') sebagai knob balancing.
    /// Tile dipilih acak dari tile walkable di baris tersebut; tile yang sudah dipakai dicatat sendiri karena
    /// unit baru mendaftar ke LevelGrid di Start (frame yang sama, tapi setelah spawner selesai).
    ///
    /// Squad dipilih ulang setiap scene dimuat (Play / MAIN LAGI / simulasi), jadi tiap pertempuran berbeda.
    /// LastComposition dipakai AutoBattleSimulator untuk laporan per pertempuran.
    /// </summary>
    /// <summary>
    /// Sumber squad dari luar (mis. MissionBridge: squad roster Geoscape). Bila terpasang dan TrySpawn
    /// mengembalikan true, squad acak tidak dibuat. Interface ini menjaga SquadSpawner tidak bergantung
    /// pada lapisan strategi (Dependency Inversion).
    /// </summary>
    public interface ISquadProvider
    {
        bool TrySpawn(SquadSpawner spawner, StringBuilder composition);
    }

    /// <summary>
    /// Zona spawn dari peta prosedural (Tahap 18, MapBuilder). Bila terpasang, tile spawn diambil dari daftar ini
    /// alih-alih baris z tetap.
    /// </summary>
    public interface ISpawnZones
    {
        IReadOnlyList<GridPosition> PlayerTiles { get; }
        IReadOnlyList<GridPosition> EnemyTiles { get; }
    }

    [DefaultExecutionOrder(-50)]
    public class SquadSpawner : MonoBehaviour
    {
        /// <summary>Diisi MapBuilder saat peta prosedural aktif; null = baris z tetap (peta uji 10x10).</summary>
        public static ISpawnZones Zones { get; set; }

        /// <summary>Diisi MissionBridge (Awake) saat misi Geoscape aktif; null = squad acak.</summary>
        public static ISquadProvider Provider { get; set; }

        /// <summary>true setelah semua unit dibuat (simulator & AI menunggu ini).</summary>
        public static bool IsReady { get; private set; }

        /// <summary>Ringkasan komposisi squad terakhir, mis. "P: Vanguard, Bastion | E: Crabman x2, Psionic".</summary>
        public static string LastComposition { get; private set; } = string.Empty;

        [Tooltip("Pool kelas (UnitDefinition per kelas, 10 buah).")]
        [SerializeField] private UnitDefinition[] classPool = new UnitDefinition[0];

        [Tooltip("Unit musuh dasar (Crabman).")]
        [SerializeField] private UnitDefinition enemyBaseUnit;

        [SerializeField, Range(1, 6)] private int playerSquadSize = 4;
        [SerializeField, Range(0, 6)] private int enemyBaseCount = 2;
        [SerializeField, Range(0, 6)] private int enemyClassCount = 2;

        [Tooltip("Knob balancing: item yang dikurangi 1 dari unit KELAS di pihak musuh (mis. granat). Kosong = tidak ada.")]
        [SerializeField] private ItemDefinition enemyClassRemovedItem;

        [Tooltip("Baris z (inklusif) untuk penempatan pemain dan musuh.")]
        [SerializeField] private Vector2Int playerRows = new Vector2Int(0, 2);
        [SerializeField] private Vector2Int enemyRows = new Vector2Int(7, 9);

        [Tooltip("0 = acak tiap pertempuran; selain 0 = seed tetap (untuk reproduksi bug).")]
        [SerializeField] private int fixedSeed;

        private readonly List<GridPosition> usedTiles = new List<GridPosition>(16);
        private readonly List<GridPosition> candidates = new List<GridPosition>(64);
        private readonly List<int> indices = new List<int>(16);
        private System.Random random;

        private void Awake()
        {
            IsReady = false;
        }

        private void Start()
        {
            LevelGrid grid = LevelGrid.Instance;
            if (grid == null || classPool == null || classPool.Length == 0)
            {
                Debug.LogError("[Squad] LevelGrid / pool kelas kosong; squad tidak dibuat.", this);
                IsReady = true;
                return;
            }

            random = new System.Random(fixedSeed != 0 ? fixedSeed : System.Environment.TickCount);
            usedTiles.Clear();
            StringBuilder composition = new StringBuilder(128);

            if (Provider != null && Provider.TrySpawn(this, composition))
            {
                LastComposition = composition.ToString();
                Debug.Log($"[Squad] (misi) {LastComposition}");
                IsReady = true;
                return;
            }

            composition.Clear();

            // --- Pemain
            composition.Append("P: ");
            PickDistinct(playerSquadSize, -1);
            for (int i = 0; i < indices.Count; i++)
            {
                UnitDefinition definition = classPool[indices[i]];
                Spawn(definition, false, playerRows, $"{ShortName(definition)}_P{i + 1}");
                composition.Append(i > 0 ? ", " : string.Empty).Append(ShortName(definition));
            }

            // --- Musuh
            composition.Append(" | E: ");
            int enemyNumber = 0;
            if (enemyBaseUnit != null)
            {
                for (int i = 0; i < enemyBaseCount; i++)
                {
                    Spawn(enemyBaseUnit, true, enemyRows, $"{enemyBaseUnit.DisplayName}_E{++enemyNumber}");
                }

                composition.Append(enemyBaseUnit.DisplayName).Append(" x").Append(enemyBaseCount);
            }

            PickDistinct(enemyClassCount, -1);
            for (int i = 0; i < indices.Count; i++)
            {
                UnitDefinition definition = classPool[indices[i]];
                Unit unit = Spawn(definition, true, enemyRows, $"{ShortName(definition)}_E{++enemyNumber}");
                if (unit != null && enemyClassRemovedItem != null)
                {
                    unit.Inventory.TryConsume(enemyClassRemovedItem);
                }

                composition.Append(", ").Append(ShortName(definition));
            }

            LastComposition = composition.ToString();
            Debug.Log($"[Squad] {LastComposition}");
            IsReady = true;
        }

        private void OnDestroy()
        {
            IsReady = false;
        }

        /// <summary>Isi 'indices' dengan 'count' indeks pool berbeda (Fisher-Yates parsial).</summary>
        private void PickDistinct(int count, int exclude)
        {
            indices.Clear();
            for (int i = 0; i < classPool.Length; i++)
            {
                if (i != exclude && classPool[i] != null)
                {
                    indices.Add(i);
                }
            }

            count = Mathf.Min(count, indices.Count);
            for (int i = 0; i < count; i++)
            {
                int j = random.Next(i, indices.Count);
                int swap = indices[i];
                indices[i] = indices[j];
                indices[j] = swap;
            }

            indices.RemoveRange(count, indices.Count - count);
        }

        /// <summary>
        /// Spawn satu unit di baris pemain/musuh (dipakai ISquadProvider). Unit kelas di pihak musuh
        /// kehilangan 'enemyClassRemovedItem' seperti squad acak, supaya balancing Tahap 10 tetap berlaku.
        /// Unit sudah Awake (komponen siap) tapi BELUM Start → HP awal masih bisa diatur.
        /// </summary>
        public Unit SpawnUnit(UnitDefinition definition, bool enemy, string unitName)
        {
            if (definition == null)
            {
                return null;
            }

            if (random == null)
            {
                random = new System.Random(fixedSeed != 0 ? fixedSeed : System.Environment.TickCount);
            }

            Unit unit = Spawn(definition, enemy, enemy ? enemyRows : playerRows, unitName);
            if (unit != null && enemy && definition.UnitClass != null && enemyClassRemovedItem != null)
            {
                unit.Inventory.TryConsume(enemyClassRemovedItem);
            }

            return unit;
        }

        /// <summary>Spawn di tile tertentu (lanjut dari auto-save). Tidak mengurangi item musuh (inventori dipulihkan terpisah).</summary>
        public Unit SpawnUnitAt(UnitDefinition definition, bool enemy, GridPosition tile, string unitName)
        {
            if (definition == null)
            {
                return null;
            }

            usedTiles.Add(tile);
            Unit unit = UnitFactory.CreateSoldier(definition, enemy, tile, unitName, transform);
            unit.transform.rotation = Quaternion.LookRotation(FacingFor(enemy, tile));
            return unit;
        }

        /// <summary>
        /// Cari kotak size x size tile walkable & belum terpakai di baris musuh/pemain (untuk boss 2x2), mulai dari
        /// tengah peta supaya boss mudah terlihat. Tile kotak langsung ditandai terpakai.
        /// </summary>
        public bool TryReserveBlock(int size, bool enemy, out GridPosition anchor)
        {
            LevelGrid grid = LevelGrid.Instance;
            IReadOnlyList<GridPosition> zone = Zones == null ? null : enemy ? Zones.EnemyTiles : Zones.PlayerTiles;
            if (zone != null && zone.Count > 0)
            {
                // Peta prosedural: coba tiap tile zona sebagai sudut kiri-bawah kotak.
                for (int i = 0; i < zone.Count; i++)
                {
                    if (IsBlockFree(grid, zone[i], size))
                    {
                        ReserveBlock(zone[i], size);
                        anchor = zone[i];
                        return true;
                    }
                }
            }

            Vector2Int rows = enemy ? enemyRows : playerRows;
            int centerX = grid.Width / 2 - size / 2;
            for (int offset = 0; offset < grid.Width; offset++)
            {
                // urutan x: tengah, tengah+1, tengah-1, tengah+2, ...
                int x = centerX + ((offset & 1) == 0 ? offset / 2 : -(offset / 2 + 1));
                for (int z = rows.y - size + 1; z >= rows.x; z--)
                {
                    GridPosition candidate = new GridPosition(x, z);
                    if (IsBlockFree(grid, candidate, size))
                    {
                        ReserveBlock(candidate, size);
                        anchor = candidate;
                        return true;
                    }
                }
            }

            anchor = default;
            return false;
        }

        private void ReserveBlock(GridPosition anchor, int size)
        {
            for (int dx = 0; dx < size; dx++)
            {
                for (int dz = 0; dz < size; dz++)
                {
                    usedTiles.Add(new GridPosition(anchor.x + dx, anchor.z + dz));
                }
            }
        }

        private bool IsBlockFree(LevelGrid grid, GridPosition anchor, int size)
        {
            for (int dx = 0; dx < size; dx++)
            {
                for (int dz = 0; dz < size; dz++)
                {
                    GridPosition tile = new GridPosition(anchor.x + dx, anchor.z + dz);
                    if (!grid.IsValidGridPosition(tile) || !grid.IsWalkable(tile) || usedTiles.Contains(tile))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private Unit Spawn(UnitDefinition definition, bool enemy, Vector2Int rows, string unitName)
        {
            if (!TryPickTile(enemy, rows, out GridPosition tile))
            {
                Debug.LogWarning($"[Squad] Tidak ada tile kosong untuk {unitName}.", this);
                return null;
            }

            usedTiles.Add(tile);
            Unit unit = UnitFactory.CreateSoldier(definition, enemy, tile, unitName, transform);

            // Hadap ke arah lawan supaya kamera & LoS awal masuk akal.
            unit.transform.rotation = Quaternion.LookRotation(FacingFor(enemy, tile));
            return unit;
        }

        /// <summary>Arah hadap awal: menuju pusat zona lawan (peta prosedural) atau lurus maju/mundur (peta uji).</summary>
        private static Vector3 FacingFor(bool enemy, GridPosition tile)
        {
            ISpawnZones zones = Zones;
            IReadOnlyList<GridPosition> opposite = zones == null ? null : enemy ? zones.PlayerTiles : zones.EnemyTiles;
            if (opposite == null || opposite.Count == 0)
            {
                return enemy ? Vector3.back : Vector3.forward;
            }

            float sx = 0f;
            float sz = 0f;
            for (int i = 0; i < opposite.Count; i++)
            {
                sx += opposite[i].x;
                sz += opposite[i].z;
            }

            Vector3 direction = new Vector3(sx / opposite.Count - tile.x, 0f, sz / opposite.Count - tile.z);
            return direction.sqrMagnitude > 0.01f ? direction.normalized : (enemy ? Vector3.back : Vector3.forward);
        }

        private bool TryPickTile(bool enemy, Vector2Int rows, out GridPosition tile)
        {
            LevelGrid grid = LevelGrid.Instance;
            candidates.Clear();
            IReadOnlyList<GridPosition> zone = Zones == null ? null : enemy ? Zones.EnemyTiles : Zones.PlayerTiles;
            if (zone != null && zone.Count > 0)
            {
                for (int i = 0; i < zone.Count; i++)
                {
                    if (grid.IsWalkable(zone[i]) && !usedTiles.Contains(zone[i]))
                    {
                        candidates.Add(zone[i]);
                    }
                }
            }
            else
            {
                for (int z = rows.x; z <= rows.y; z++)
                {
                    for (int x = 0; x < grid.Width; x++)
                    {
                        GridPosition candidate = new GridPosition(x, z);
                        if (grid.IsValidGridPosition(candidate) && grid.IsWalkable(candidate) && !usedTiles.Contains(candidate))
                        {
                            candidates.Add(candidate);
                        }
                    }
                }
            }

            if (candidates.Count == 0)
            {
                tile = default;
                return false;
            }

            tile = candidates[random.Next(candidates.Count)];
            return true;
        }

        private static string ShortName(UnitDefinition definition)
        {
            return definition.UnitClass != null ? definition.UnitClass.DisplayName : definition.DisplayName;
        }
    }
}
