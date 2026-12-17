using System;
using TurnBasedTactics.Combat;
using UnityEngine;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Jembatan antara GridSystem (C# murni) dan Scene Unity.
    /// - Membuat GridSystem&lt;GridObject&gt; dari setting di Inspector.
    /// - Memindai obstacle (dan tingkat cover-nya) di Scene memakai Physics.OverlapBoxNonAlloc.
    /// - Menyediakan API untuk unit (tambah/hapus/pindah occupant).
    /// - Menyiarkan event saat tile berubah, sehingga visual/UI cukup subscribe.
    ///
    /// Satu Scene = satu LevelGrid, diakses lewat LevelGrid.Instance.
    /// </summary>
    /// <summary>
    /// Sumber layout peta prosedural (Tahap 18). Bila terpasang sebelum LevelGrid.Awake, ukuran grid diambil darinya
    /// dan obstacle diisi langsung dari data (tanpa ribuan OverlapBox).
    /// </summary>
    public interface IGridLayoutSource
    {
        int Width { get; }
        int Height { get; }

        /// <summary>true bila tile terhalang; 'cover' = tingkat cover obstacle itu.</summary>
        bool GetObstacle(int x, int z, out CoverType cover);
    }

    [DefaultExecutionOrder(-50)]
    public class LevelGrid : MonoBehaviour
    {
        /// <summary>Diisi MapBuilder (urutan eksekusi lebih awal) untuk peta prosedural; dikosongkan saat dipakai.</summary>
        public static IGridLayoutSource PendingLayout { get; set; }

        public static LevelGrid Instance { get; private set; }

        /// <summary>Dipanggil saat occupant/obstacle tile mana pun berubah.</summary>
        public event Action<GridObject> OnGridObjectChanged;

        [Header("Ukuran Grid")]
        [Tooltip("Jumlah tile di sumbu X.")]
        [SerializeField, Min(1)] private int width = 10;

        [Tooltip("Jumlah tile di sumbu Z.")]
        [SerializeField, Min(1)] private int height = 10;

        [Tooltip("Panjang sisi satu tile (unit dunia). 2 = cukup lega untuk model humanoid.")]
        [SerializeField, Min(0.1f)] private float cellSize = 2f;

        [Header("Obstacle")]
        [Tooltip("Layer collider yang dianggap menghalangi tile (mis. layer 'Obstacle').")]
        [SerializeField] private LayerMask obstacleLayerMask;

        [Tooltip("Tinggi kotak pengecekan obstacle di atas permukaan tile.")]
        [SerializeField, Min(0.1f)] private float obstacleCheckHeight = 1.5f;

        [Tooltip("Persentase lebar tile yang dicek (0.9 = 90%), supaya obstacle di tile tetangga tidak ikut terdeteksi.")]
        [SerializeField, Range(0.1f, 1f)] private float obstacleCheckFill = 0.8f;

        [Header("Debug")]
        [Tooltip("Tampilkan label koordinat & status di setiap tile (hanya untuk tes, matikan untuk build).")]
        [SerializeField] private bool showDebugLabels = true;

        [Tooltip("Prefab label debug (opsional). Jika kosong, label dibuat otomatis lewat kode.")]
        [SerializeField] private GridDebugObject debugObjectPrefab;

        [Tooltip("Label debug otomatis dimatikan bila jumlah tile melebihi ini (peta besar = ribuan TextMesh).")]
        [SerializeField, Min(0)] private int maxDebugLabelTiles = 400;

        [Tooltip("Gambar garis grid di Scene view (Gizmos), juga saat tidak Play.")]
        [SerializeField] private bool drawGizmos = true;

        [SerializeField] private Color gizmoColor = new Color(0f, 1f, 1f, 0.35f);

        private GridSystem<GridObject> gridSystem;

        // Buffer tetap untuk OverlapBoxNonAlloc (tanpa alokasi saat scan ulang).
        private readonly Collider[] overlapBuffer = new Collider[8];

        public GridSystem<GridObject> GridSystem => gridSystem;
        public int Width => width;
        public int Height => height;
        public float CellSize => cellSize;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError($"Ada lebih dari satu LevelGrid di Scene! '{name}' dihancurkan.", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;

            IGridLayoutSource layout = PendingLayout;
            PendingLayout = null;
            if (layout != null)
            {
                width = layout.Width;
                height = layout.Height;
            }

            // Origin grid = posisi GameObject LevelGrid (tengah tile 0,0).
            gridSystem = new GridSystem<GridObject>(width, height, cellSize, transform.position,
                (system, gridPosition) => new GridObject(system, gridPosition));

            // Forward event per-tile ke satu event global supaya subscriber cukup subscribe sekali.
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    gridSystem.GetGridObject(new GridPosition(x, z)).OnChanged += HandleGridObjectChanged;
                }
            }

            if (layout != null)
            {
                ApplyLayout(layout);
            }
            else
            {
                ScanObstacles();
            }

            // Tahap 20: label koordinat/OBSTACLE/HALF COVER hanya ada di Editor & build Development, dan default mati
            // (nyalakan lewat menu "Label Debug Dunia"). Build Release tidak berisi kode ini sama sekali.
#if UNITY_EDITOR || DEBUG
            if (showDebugLabels && Debugging.DebugWorldLabels.Enabled && width * height <= maxDebugLabelTiles)
            {
                CreateDebugObjects();
            }
#endif
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void HandleGridObjectChanged(GridObject gridObject)
        {
            OnGridObjectChanged?.Invoke(gridObject);
        }

        // ------------------------------------------------------------------
        // Obstacle
        // ------------------------------------------------------------------

        /// <summary>
        /// Cek setiap tile: adakah collider di layer obstacle di atas tile tersebut?
        /// OverlapBoxNonAlloc menulis ke buffer tetap (beda dengan OverlapBox yang membuat array baru), aman untuk mobile.
        /// Panggil ulang bila obstacle di Scene berubah (mis. tembok hancur).
        /// </summary>
        public void ScanObstacles()
        {
            ScanObstacleRange(0, width - 1, 0, height - 1);
        }

        private void ScanObstacleRange(int minX, int maxX, int minZ, int maxZ)
        {
            float halfXZ = cellSize * 0.5f * obstacleCheckFill;
            float halfY = obstacleCheckHeight * 0.5f;
            Vector3 halfExtents = new Vector3(halfXZ, halfY, halfXZ);

            // Kotak dinaikkan sedikit (0.05) supaya tidak menyentuh collider lantai yang tipis.
            Vector3 verticalOffset = Vector3.up * (halfY + 0.05f);

            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    GridPosition gridPosition = new GridPosition(x, z);
                    Vector3 center = gridSystem.GetWorldPosition(gridPosition) + verticalOffset;

                    int hitCount = obstacleLayerMask.value == 0
                        ? 0
                        : Physics.OverlapBoxNonAlloc(center, halfExtents, overlapBuffer, Quaternion.identity,
                            obstacleLayerMask, QueryTriggerInteraction.Ignore);

                    // Cover tile = cover tertinggi dari semua obstacle yang menyentuhnya.
                    // GetComponentInParent di sini aman: scan hanya saat load/perubahan map, bukan per frame.
                    CoverType cover = CoverType.None;
                    for (int i = 0; i < hitCount; i++)
                    {
                        CoverObject coverObject = overlapBuffer[i].GetComponentInParent<CoverObject>();
                        CoverType hitCover = coverObject != null ? coverObject.CoverType : CoverType.Full;
                        if (hitCover > cover)
                        {
                            cover = hitCover;
                        }
                    }

                    gridSystem.GetGridObject(gridPosition).SetObstacle(hitCount > 0, cover == CoverType.None ? CoverType.Full : cover);
                }
            }
        }

        /// <summary>Isi obstacle dari data peta (O(tile), tanpa physics). Dipakai saat Awake peta prosedural.</summary>
        private void ApplyLayout(IGridLayoutSource layout)
        {
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    bool blocked = layout.GetObstacle(x, z, out CoverType cover);
                    gridSystem.GetGridObject(new GridPosition(x, z)).SetObstacle(blocked, cover == CoverType.None ? CoverType.Full : cover);
                }
            }
        }

        /// <summary>
        /// Pindai ulang hanya tile di sekitar titik dunia (cover hancur, barel meledak). Pada peta 48x48 ini memeriksa
        /// ±(2r+1)² tile, bukan 2.304 tile seperti ScanObstacles() penuh.
        /// </summary>
        public void ScanObstacles(Vector3 worldCenter, float radiusWorld)
        {
            GridPosition center = GetGridPosition(worldCenter);
            int r = Mathf.CeilToInt(radiusWorld / cellSize) + 1;
            ScanObstacleRange(Mathf.Max(0, center.x - r), Mathf.Min(width - 1, center.x + r),
                Mathf.Max(0, center.z - r), Mathf.Min(height - 1, center.z + r));
        }

        public void SetObstacle(GridPosition gridPosition, bool isObstacle, CoverType cover = CoverType.Full)
        {
            if (gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject))
            {
                gridObject.SetObstacle(isObstacle, cover);
            }
        }

        // ------------------------------------------------------------------
        // Occupant (unit)
        // ------------------------------------------------------------------

        public void AddOccupantAtGridPosition(GridPosition gridPosition, IGridOccupant occupant)
        {
            if (gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject))
            {
                gridObject.AddOccupant(occupant);
            }
        }

        public void RemoveOccupantAtGridPosition(GridPosition gridPosition, IGridOccupant occupant)
        {
            if (gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject))
            {
                gridObject.RemoveOccupant(occupant);
            }
        }

        /// <summary>Pindahkan occupant dari satu tile ke tile lain (dipanggil saat unit selesai/sedang bergerak).</summary>
        public void MoveOccupant(IGridOccupant occupant, GridPosition from, GridPosition to)
        {
            if (from == to)
            {
                return;
            }

            RemoveOccupantAtGridPosition(from, occupant);
            AddOccupantAtGridPosition(to, occupant);
        }

        /// <summary>Minta subscriber (visual/label) me-refresh satu tile.</summary>
        public void NotifyGridObjectChanged(GridPosition gridPosition)
        {
            if (gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject))
            {
                gridObject.NotifyChanged();
            }
        }

        // ------------------------------------------------------------------
        // Query
        // ------------------------------------------------------------------

        public GridPosition GetGridPosition(Vector3 worldPosition) => gridSystem.GetGridPosition(worldPosition);

        public Vector3 GetWorldPosition(GridPosition gridPosition) => gridSystem.GetWorldPosition(gridPosition);

        public bool IsValidGridPosition(GridPosition gridPosition) => gridSystem.IsValidGridPosition(gridPosition);

        public bool TryGetGridObject(GridPosition gridPosition, out GridObject gridObject) =>
            gridSystem.TryGetGridObject(gridPosition, out gridObject);

        public bool IsWalkable(GridPosition gridPosition) =>
            gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject) && gridObject.IsWalkable;

        public bool HasAnyOccupant(GridPosition gridPosition) =>
            gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject) && gridObject.HasOccupant;

        public IGridOccupant GetOccupant(GridPosition gridPosition) =>
            gridSystem.TryGetGridObject(gridPosition, out GridObject gridObject) ? gridObject.GetOccupant() : null;

        /// <summary>Paskan posisi dunia ke tengah tile terdekat.</summary>
        public Vector3 SnapToGrid(Vector3 worldPosition) => gridSystem.GetWorldPosition(gridSystem.GetGridPosition(worldPosition));

        public bool TryGetGridPositionFromScreen(Camera camera, Vector2 screenPosition, out GridPosition gridPosition) =>
            gridSystem.TryGetGridPositionFromScreen(camera, screenPosition, out gridPosition);

        /// <summary>
        /// Batas dunia grid (dari tepi luar tile pertama sampai tepi luar tile terakhir).
        /// Dipakai CameraController untuk membatasi area geser kamera.
        /// </summary>
        public Bounds GetWorldBounds()
        {
            Vector3 min = transform.position - new Vector3(cellSize * 0.5f, 0f, cellSize * 0.5f);
            Vector3 size = new Vector3(width * cellSize, 0f, height * cellSize);
            return new Bounds(min + size * 0.5f, size);
        }

        // ------------------------------------------------------------------
        // Debug
        // ------------------------------------------------------------------

#if UNITY_EDITOR || DEBUG
        private void CreateDebugObjects()
        {
            Transform parent = new GameObject("GridDebugLabels").transform;
            parent.SetParent(transform, false);

            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    GridPosition gridPosition = new GridPosition(x, z);
                    Vector3 position = gridSystem.GetWorldPosition(gridPosition);

                    GridDebugObject debugObject = debugObjectPrefab != null
                        ? Instantiate(debugObjectPrefab, position, Quaternion.identity, parent)
                        : GridDebugObject.CreateRuntime(position, parent, cellSize);

                    debugObject.SetGridObject(gridSystem.GetGridObject(gridPosition));
                }
            }
        }

#endif

        private void OnDrawGizmos()
        {
            if (!drawGizmos)
            {
                return;
            }

            Gizmos.color = gizmoColor;

            // Garis digambar di tepi tile, jadi mulai dari origin - setengah cell.
            Vector3 start = transform.position - new Vector3(cellSize * 0.5f, 0f, cellSize * 0.5f);
            float totalX = width * cellSize;
            float totalZ = height * cellSize;

            for (int x = 0; x <= width; x++)
            {
                Vector3 from = start + new Vector3(x * cellSize, 0f, 0f);
                Gizmos.DrawLine(from, from + new Vector3(0f, 0f, totalZ));
            }

            for (int z = 0; z <= height; z++)
            {
                Vector3 from = start + new Vector3(0f, 0f, z * cellSize);
                Gizmos.DrawLine(from, from + new Vector3(totalX, 0f, 0f));
            }
        }
    }
}
