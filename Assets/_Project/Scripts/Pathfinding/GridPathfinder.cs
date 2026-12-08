using System;
using System.Collections.Generic;
using TurnBasedTactics.Grid;

namespace TurnBasedTactics.Pathfinding
{
    /// <summary>
    /// A* (cari jalur) dan Dijkstra flood fill (jangkauan gerak) di atas LevelGrid, gerak 8 arah.
    ///
    /// Biaya gerak memakai integer supaya cepat dan deterministik:
    ///   lurus    = 10
    ///   diagonal = 14  (≈ 10 * √2)
    /// Unit dengan 3 tile/AP punya 30 "movement point" per AP.
    ///
    /// Optimasi mobile:
    ///   - Semua buffer (gCost, parent, heap) dialokasikan sekali di constructor, lalu dipakai ulang.
    ///   - Tidak perlu membersihkan array tiap pencarian: setiap pencarian menaikkan 'searchId',
    ///     dan sebuah tile dianggap "belum dikunjungi" bila stamp-nya != searchId (trik generation stamp).
    ///   - Open list memakai binary min-heap (O(log n)), bukan List yang dicari linear (O(n)).
    ///   - Hasil ditulis ke List milik pemanggil, jadi pemanggil bisa memakai ulang List-nya (0 alokasi).
    /// </summary>
    public sealed class GridPathfinder
    {
        public const int StraightCost = 10;
        public const int DiagonalCost = 14;

        // 8 tetangga: 4 lurus dulu, lalu 4 diagonal.
        private static readonly int[] NeighbourDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] NeighbourDz = { 0, 0, 1, -1, 1, -1, 1, -1 };

        private readonly LevelGrid levelGrid;
        private readonly int width;
        private readonly int height;

        private readonly int[] gCost;
        private readonly int[] parent;
        private readonly int[] visitStamp;
        private readonly int[] closedStamp;
        private int searchId;

        // Binary min-heap berisi (prioritas, index tile). Memakai "lazy deletion":
        // tile boleh masuk heap beberapa kali; entri usang dilewati saat di-pop.
        private int[] heapPriority;
        private int[] heapTile;
        private int heapCount;

        public GridPathfinder(LevelGrid levelGrid)
        {
            this.levelGrid = levelGrid ?? throw new ArgumentNullException(nameof(levelGrid));
            width = levelGrid.Width;
            height = levelGrid.Height;

            int tileCount = width * height;
            gCost = new int[tileCount];
            parent = new int[tileCount];
            visitStamp = new int[tileCount];
            closedStamp = new int[tileCount];
            heapPriority = new int[tileCount * 2];
            heapTile = new int[tileCount * 2];
        }

        /// <summary>
        /// Cari jalur terpendek dari start ke end (termasuk keduanya) dengan A*.
        /// mover = unit yang bergerak; tile yang ia tempati sendiri tidak dianggap penghalang.
        /// maxCost &lt; 0 berarti tanpa batas.
        /// </summary>
        public bool TryFindPath(GridPosition start, GridPosition end, IGridOccupant mover, List<GridPosition> resultPath,
            out int pathCost, int maxCost = -1)
        {
            resultPath.Clear();
            pathCost = 0;

            if (!levelGrid.IsValidGridPosition(start) || !levelGrid.IsValidGridPosition(end) || !IsEnterable(end, mover))
            {
                return false;
            }

            if (start == end)
            {
                resultPath.Add(start);
                return true;
            }

            BeginSearch();
            int startIndex = ToIndex(start);
            int endIndex = ToIndex(end);
            Visit(startIndex, 0, -1);
            HeapPush(Heuristic(start, end), startIndex);

            while (heapCount > 0)
            {
                HeapPop(out int currentIndex);
                if (closedStamp[currentIndex] == searchId)
                {
                    continue; // entri usang (lazy deletion)
                }

                closedStamp[currentIndex] = searchId;

                if (currentIndex == endIndex)
                {
                    pathCost = gCost[endIndex];
                    BuildPath(endIndex, resultPath);
                    return true;
                }

                ExpandNeighbours(currentIndex, mover, maxCost, end, true);
            }

            return false;
        }

        /// <summary>
        /// Dijkstra flood fill: semua tile yang bisa dicapai dari start dengan biaya &lt;= maxCost.
        /// Tile start TIDAK dimasukkan ke hasil. Biaya tiap tile bisa dibaca dengan GetCostFromLastSearch.
        /// </summary>
        public void GetReachablePositions(GridPosition start, int maxCost, IGridOccupant mover, List<GridPosition> results)
        {
            results.Clear();
            if (!levelGrid.IsValidGridPosition(start))
            {
                return;
            }

            BeginSearch();
            int startIndex = ToIndex(start);
            Visit(startIndex, 0, -1);
            HeapPush(0, startIndex);

            while (heapCount > 0)
            {
                HeapPop(out int currentIndex);
                if (closedStamp[currentIndex] == searchId)
                {
                    continue;
                }

                closedStamp[currentIndex] = searchId;

                if (currentIndex != startIndex)
                {
                    results.Add(FromIndex(currentIndex));
                }

                ExpandNeighbours(currentIndex, mover, maxCost, default, false);
            }
        }

        /// <summary>Biaya ke tile pada pencarian terakhir, atau -1 bila tidak tercapai.</summary>
        public int GetCostFromLastSearch(GridPosition gridPosition)
        {
            if (!levelGrid.IsValidGridPosition(gridPosition))
            {
                return -1;
            }

            int index = ToIndex(gridPosition);
            return closedStamp[index] == searchId ? gCost[index] : -1;
        }

        // ------------------------------------------------------------------
        // Inti algoritma
        // ------------------------------------------------------------------

        private void ExpandNeighbours(int currentIndex, IGridOccupant mover, int maxCost, GridPosition goal, bool useHeuristic)
        {
            int cx = currentIndex / height;
            int cz = currentIndex % height;
            int currentCost = gCost[currentIndex];

            for (int i = 0; i < 8; i++)
            {
                int nx = cx + NeighbourDx[i];
                int nz = cz + NeighbourDz[i];
                if (nx < 0 || nz < 0 || nx >= width || nz >= height)
                {
                    continue;
                }

                GridPosition neighbour = new GridPosition(nx, nz);
                if (!IsEnterable(neighbour, mover))
                {
                    continue;
                }

                bool isDiagonal = i >= 4;
                if (isDiagonal)
                {
                    // Larangan "memotong sudut": gerak diagonal hanya boleh bila kedua tile ortogonal
                    // yang diapit (cx+dx, cz) dan (cx, cz+dz) bukan obstacle. Tanpa ini unit bisa
                    // menyelip di antara dua tembok yang hanya bersentuhan di sudut.
                    if (IsObstacle(new GridPosition(nx, cz)) || IsObstacle(new GridPosition(cx, nz)))
                    {
                        continue;
                    }
                }

                int newCost = currentCost + (isDiagonal ? DiagonalCost : StraightCost);
                if (maxCost >= 0 && newCost > maxCost)
                {
                    continue;
                }

                int neighbourIndex = nx * height + nz;
                if (closedStamp[neighbourIndex] == searchId)
                {
                    continue;
                }

                // Relaksasi: simpan bila tile belum pernah dikunjungi pencarian ini atau jalur baru lebih murah.
                if (visitStamp[neighbourIndex] != searchId || newCost < gCost[neighbourIndex])
                {
                    Visit(neighbourIndex, newCost, currentIndex);
                    int priority = useHeuristic ? newCost + Heuristic(neighbour, goal) : newCost;
                    HeapPush(priority, neighbourIndex);
                }
            }
        }

        /// <summary>
        /// Heuristik "octile distance": jarak minimum di grid 8 arah tanpa penghalang.
        /// Ambil sebanyak mungkin langkah diagonal (min(dx,dz) * 14), sisanya lurus ((max-min) * 10).
        /// Ditulis ulang: 10*(dx+dz) + (14 - 2*10)*min(dx,dz). Admissible (tidak pernah melebihi biaya asli),
        /// jadi A* dijamin menemukan jalur terpendek.
        /// </summary>
        private static int Heuristic(GridPosition a, GridPosition b)
        {
            int dx = Math.Abs(a.x - b.x);
            int dz = Math.Abs(a.z - b.z);
            return StraightCost * (dx + dz) + (DiagonalCost - 2 * StraightCost) * Math.Min(dx, dz);
        }

        private bool IsEnterable(GridPosition gridPosition, IGridOccupant mover)
        {
            if (!levelGrid.TryGetGridObject(gridPosition, out GridObject gridObject) || gridObject.IsObstacle)
            {
                return false;
            }

            if (!gridObject.HasOccupant)
            {
                return true;
            }

            // Tile milik unit itu sendiri tetap boleh dilewati (titik awal).
            IReadOnlyList<IGridOccupant> occupants = gridObject.Occupants;
            for (int i = 0; i < occupants.Count; i++)
            {
                if (!ReferenceEquals(occupants[i], mover))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsObstacle(GridPosition gridPosition)
        {
            return levelGrid.TryGetGridObject(gridPosition, out GridObject gridObject) && gridObject.IsObstacle;
        }

        private void BuildPath(int endIndex, List<GridPosition> resultPath)
        {
            // Telusuri parent dari tujuan ke awal, lalu balik urutannya.
            for (int index = endIndex; index != -1; index = parent[index])
            {
                resultPath.Add(FromIndex(index));
            }

            resultPath.Reverse();
        }

        private void BeginSearch()
        {
            heapCount = 0;
            searchId++;
            if (searchId == int.MaxValue)
            {
                // Sangat jarang terjadi; reset stamp supaya tidak bentrok setelah overflow.
                Array.Clear(visitStamp, 0, visitStamp.Length);
                Array.Clear(closedStamp, 0, closedStamp.Length);
                searchId = 1;
            }
        }

        private void Visit(int index, int cost, int parentIndex)
        {
            visitStamp[index] = searchId;
            gCost[index] = cost;
            parent[index] = parentIndex;
        }

        private int ToIndex(GridPosition gridPosition) => gridPosition.x * height + gridPosition.z;

        private GridPosition FromIndex(int index) => new GridPosition(index / height, index % height);

        // ------------------------------------------------------------------
        // Binary min-heap
        // ------------------------------------------------------------------

        private void HeapPush(int priority, int tile)
        {
            if (heapCount == heapPriority.Length)
            {
                // Jarang terjadi (banyak entri usang). Gandakan kapasitas sekali, lalu dipakai ulang selamanya.
                Array.Resize(ref heapPriority, heapPriority.Length * 2);
                Array.Resize(ref heapTile, heapTile.Length * 2);
            }

            // Sisipkan di ujung, lalu "naikkan" selama prioritasnya lebih kecil dari parent.
            int i = heapCount++;
            while (i > 0)
            {
                int parentIndex = (i - 1) >> 1;
                if (heapPriority[parentIndex] <= priority)
                {
                    break;
                }

                heapPriority[i] = heapPriority[parentIndex];
                heapTile[i] = heapTile[parentIndex];
                i = parentIndex;
            }

            heapPriority[i] = priority;
            heapTile[i] = tile;
        }

        private void HeapPop(out int tile)
        {
            tile = heapTile[0];
            heapCount--;
            if (heapCount == 0)
            {
                return;
            }

            // Pindahkan elemen terakhir ke akar, lalu "turunkan" ke anak yang lebih kecil.
            int lastPriority = heapPriority[heapCount];
            int lastTile = heapTile[heapCount];
            int i = 0;
            while (true)
            {
                int child = (i << 1) + 1;
                if (child >= heapCount)
                {
                    break;
                }

                if (child + 1 < heapCount && heapPriority[child + 1] < heapPriority[child])
                {
                    child++;
                }

                if (heapPriority[child] >= lastPriority)
                {
                    break;
                }

                heapPriority[i] = heapPriority[child];
                heapTile[i] = heapTile[child];
                i = child;
            }

            heapPriority[i] = lastPriority;
            heapTile[i] = lastTile;
        }
    }
}
