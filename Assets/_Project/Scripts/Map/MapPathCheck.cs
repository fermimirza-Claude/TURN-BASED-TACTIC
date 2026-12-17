using System;
using TurnBasedTactics.Grid;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// A* di atas MapLayout untuk validasi peta sebelum dibangun (aturan sama dengan GridPathfinder:
    /// 8 arah, biaya 10/14, diagonal tidak boleh memotong sudut). Array kerja dipakai ulang antar panggilan.
    /// </summary>
    public sealed class MapPathCheck
    {
        private static readonly int[] dxs = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] dzs = { 0, 0, 1, -1, 1, -1, 1, -1 };

        private int[] gCost = new int[0];
        private int[] heap = new int[0];
        private int[] heapF = new int[0];
        private bool[] closed = new bool[0];
        private int heapCount;

        /// <summary>Panjang jalur (jumlah langkah) dari 'from' ke 'to', atau -1 bila tidak tersambung.</summary>
        public int FindPathLength(MapLayout layout, GridPosition from, GridPosition to)
        {
            int count = layout.Width * layout.Height;
            if (gCost.Length < count)
            {
                gCost = new int[count];
                closed = new bool[count];
                heap = new int[count * 8];
                heapF = new int[count * 8];
            }

            for (int i = 0; i < count; i++)
            {
                gCost[i] = int.MaxValue;
                closed[i] = false;
            }

            if (!layout.IsWalkable(from.x, from.z) || !layout.IsWalkable(to.x, to.z))
            {
                return -1;
            }

            heapCount = 0;
            int start = layout.Index(from.x, from.z);
            gCost[start] = 0;
            Push(start, Heuristic(from.x, from.z, to.x, to.z));
            int[] steps = new int[count]; // jumlah langkah per node (alokasi kecil: hanya saat validasi)
            int goal = layout.Index(to.x, to.z);

            while (heapCount > 0)
            {
                int current = Pop();
                if (closed[current])
                {
                    continue; // entri usang (decrease-key malas)
                }

                if (current == goal)
                {
                    return steps[current];
                }

                closed[current] = true;
                int cx = current / layout.Height;
                int cz = current % layout.Height;
                for (int i = 0; i < 8; i++)
                {
                    int nx = cx + dxs[i];
                    int nz = cz + dzs[i];
                    if (!layout.IsWalkable(nx, nz))
                    {
                        continue;
                    }

                    bool diagonal = i >= 4;
                    if (diagonal && (!layout.IsWalkable(cx + dxs[i], cz) || !layout.IsWalkable(cx, cz + dzs[i])))
                    {
                        continue; // larangan memotong sudut
                    }

                    int next = layout.Index(nx, nz);
                    if (closed[next])
                    {
                        continue;
                    }

                    int cost = gCost[current] + (diagonal ? 14 : 10);
                    if (cost < gCost[next])
                    {
                        gCost[next] = cost;
                        steps[next] = steps[current] + 1;
                        Push(next, cost + Heuristic(nx, nz, to.x, to.z));
                    }
                }
            }

            return -1;
        }

        /// <summary>
        /// Flood fill (aturan gerak sama) dari 'from'. reachable[index] = true untuk tile yang bisa dicapai.
        /// Dipakai membuang tile spawn yang terkurung (unit di sana tidak akan bisa bergerak).
        /// </summary>
        public void FloodFill(MapLayout layout, GridPosition from, bool[] reachable)
        {
            int count = layout.Width * layout.Height;
            for (int i = 0; i < count; i++)
            {
                reachable[i] = false;
            }

            if (!layout.IsWalkable(from.x, from.z))
            {
                return;
            }

            int[] queue = new int[count];
            int head = 0;
            int tail = 0;
            int start = layout.Index(from.x, from.z);
            reachable[start] = true;
            queue[tail++] = start;
            while (head < tail)
            {
                int current = queue[head++];
                int cx = current / layout.Height;
                int cz = current % layout.Height;
                for (int i = 0; i < 8; i++)
                {
                    int nx = cx + dxs[i];
                    int nz = cz + dzs[i];
                    if (!layout.IsWalkable(nx, nz))
                    {
                        continue;
                    }

                    if (i >= 4 && (!layout.IsWalkable(cx + dxs[i], cz) || !layout.IsWalkable(cx, cz + dzs[i])))
                    {
                        continue;
                    }

                    int next = layout.Index(nx, nz);
                    if (!reachable[next])
                    {
                        reachable[next] = true;
                        queue[tail++] = next;
                    }
                }
            }
        }

        private static int Heuristic(int ax, int az, int bx, int bz)
        {
            int dx = Math.Abs(ax - bx);
            int dz = Math.Abs(az - bz);
            return 10 * (dx + dz) - 6 * Math.Min(dx, dz);
        }

        // Binary min-heap pada fScore.
        private void Push(int node, int f)
        {
            int i = heapCount++;
            heap[i] = node;
            heapF[i] = f;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heapF[parent] <= heapF[i])
                {
                    break;
                }

                Swap(i, parent);
                i = parent;
            }
        }

        private int Pop()
        {
            int top = heap[0];
            heapCount--;
            heap[0] = heap[heapCount];
            heapF[0] = heapF[heapCount];
            int i = 0;
            while (true)
            {
                int left = i * 2 + 1;
                int right = left + 1;
                int smallest = i;
                if (left < heapCount && heapF[left] < heapF[smallest])
                {
                    smallest = left;
                }

                if (right < heapCount && heapF[right] < heapF[smallest])
                {
                    smallest = right;
                }

                if (smallest == i)
                {
                    break;
                }

                Swap(i, smallest);
                i = smallest;
            }

            return top;
        }

        private void Swap(int a, int b)
        {
            int node = heap[a];
            int f = heapF[a];
            heap[a] = heap[b];
            heapF[a] = heapF[b];
            heap[b] = node;
            heapF[b] = f;
        }
    }
}
