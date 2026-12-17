using System;
using UnityEngine;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Grid generik berbasis kotak di bidang XZ (sumbu Y = tinggi).
    /// Class C# murni: tidak tahu soal MonoBehaviour, rendering, atau input, sehingga
    /// bisa dipakai ulang untuk data lain (mis. GridSystem&lt;PathNode&gt; untuk A* nanti).
    ///
    /// Konvensi koordinat:
    ///   - origin = posisi dunia TENGAH tile (0, 0).
    ///   - Tengah tile (x, z) = origin + (x * cellSize, 0, z * cellSize).
    ///   - Tile (x, z) mencakup area [tengah - cellSize/2, tengah + cellSize/2) di X dan Z.
    /// </summary>
    public class GridSystem<TGridObject>
    {
        private readonly int width;
        private readonly int height;
        private readonly float cellSize;
        private readonly Vector3 origin;
        private readonly TGridObject[,] gridObjects;

        /// <param name="width">Jumlah tile di sumbu X.</param>
        /// <param name="height">Jumlah tile di sumbu Z.</param>
        /// <param name="cellSize">Panjang sisi satu tile dalam unit dunia.</param>
        /// <param name="origin">Posisi dunia tengah tile (0, 0).</param>
        /// <param name="createGridObject">Factory untuk membuat isi setiap tile.</param>
        public GridSystem(int width, int height, float cellSize, Vector3 origin,
            Func<GridSystem<TGridObject>, GridPosition, TGridObject> createGridObject)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentException("Grid width dan height harus > 0.");
            }

            if (cellSize <= 0f)
            {
                throw new ArgumentException("Grid cellSize harus > 0.");
            }

            this.width = width;
            this.height = height;
            this.cellSize = cellSize;
            this.origin = origin;

            gridObjects = new TGridObject[width, height];
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    gridObjects[x, z] = createGridObject(this, new GridPosition(x, z));
                }
            }
        }

        public int Width => width;
        public int Height => height;
        public float CellSize => cellSize;
        public Vector3 Origin => origin;

        /// <summary>
        /// Grid -> World: posisi dunia di TENGAH tile.
        /// </summary>
        public Vector3 GetWorldPosition(GridPosition gridPosition)
        {
            return origin + new Vector3(gridPosition.x * cellSize, 0f, gridPosition.z * cellSize);
        }

        /// <summary>
        /// World -> Grid.
        /// Matematika: geser titik ke ruang lokal grid (kurangi origin), bagi dengan cellSize
        /// sehingga 1 unit = 1 tile, lalu bulatkan ke integer terdekat.
        /// Karena origin adalah TENGAH tile (0,0), pembulatan (RoundToInt) memetakan
        /// rentang [-0.5, 0.5) ke tile 0, [0.5, 1.5) ke tile 1, dst.
        /// Hasilnya BISA di luar grid; cek dengan IsValidGridPosition.
        /// </summary>
        public GridPosition GetGridPosition(Vector3 worldPosition)
        {
            Vector3 local = worldPosition - origin;
            return new GridPosition(
                Mathf.RoundToInt(local.x / cellSize),
                Mathf.RoundToInt(local.z / cellSize));
        }

        /// <summary>
        /// Sudut kiri-bawah (min X, min Z) tile di dunia. Dipakai untuk menggambar garis/mesh grid.
        /// </summary>
        public Vector3 GetCellCornerWorldPosition(GridPosition gridPosition)
        {
            float half = cellSize * 0.5f;
            return GetWorldPosition(gridPosition) - new Vector3(half, 0f, half);
        }

        public bool IsValidGridPosition(GridPosition gridPosition)
        {
            return gridPosition.x >= 0 && gridPosition.z >= 0 &&
                   gridPosition.x < width && gridPosition.z < height;
        }

        /// <summary>Ambil isi tile. Melempar exception jika di luar grid; pakai TryGetGridObject bila ragu.</summary>
        public TGridObject GetGridObject(GridPosition gridPosition)
        {
            if (!IsValidGridPosition(gridPosition))
            {
                throw new ArgumentOutOfRangeException(nameof(gridPosition), $"GridPosition {gridPosition} di luar grid {width}x{height}.");
            }

            return gridObjects[gridPosition.x, gridPosition.z];
        }

        public bool TryGetGridObject(GridPosition gridPosition, out TGridObject gridObject)
        {
            if (IsValidGridPosition(gridPosition))
            {
                gridObject = gridObjects[gridPosition.x, gridPosition.z];
                return true;
            }

            gridObject = default;
            return false;
        }

        /// <summary>
        /// Raycast dari layar ke bidang datar grid (Y = origin.y) tanpa Physics.
        /// Lebih murah dari Physics.Raycast dan tidak butuh collider; cocok selama map datar.
        /// Saat nanti ada map bertingkat, ganti dengan Physics.Raycast ke layer Ground.
        /// </summary>
        public bool TryGetGridPositionFromScreen(Camera camera, Vector2 screenPosition, out GridPosition gridPosition)
        {
            gridPosition = default;
            if (camera == null)
            {
                return false;
            }

            Ray ray = camera.ScreenPointToRay(screenPosition);
            Plane groundPlane = new Plane(Vector3.up, origin);

            // Plane.Raycast mengembalikan jarak 'enter' sepanjang ray tempat ray memotong bidang.
            if (!groundPlane.Raycast(ray, out float enter))
            {
                return false;
            }

            gridPosition = GetGridPosition(ray.GetPoint(enter));
            return IsValidGridPosition(gridPosition);
        }
    }
}
