using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Visual tile grid untuk gameplay (bukan sekadar debug).
    ///
    /// Pendekatan: tile digabung menjadi mesh per blok 16x16 (ChunkedTileMesh, Tahap 18) dengan warna per-vertex.
    /// Trade-off untuk Android:
    ///   - 1 GameObject + 1 draw call untuk seluruh grid (vs. ratusan quad = ratusan GameObject/draw call).
    ///   - Ganti warna tile = ubah array Color32 lalu upload sekali per frame (tanpa alokasi GC,
    ///     tanpa membuat instance Material baru).
    ///   - Kekurangan: tiap tile tidak bisa punya texture/animasi berbeda. Untuk efek khusus
    ///     (mis. marker target berdenyut) nanti pakai object pool terpisah.
    ///
    /// Shader yang dipakai harus membaca vertex color, mis. "Sprites/Default" (bawaan Unity).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GridSystemVisual : MonoBehaviour
    {
        public static GridSystemVisual Instance { get; private set; }

        [Header("Referensi")]
        [Tooltip("Kosongkan untuk memakai LevelGrid.Instance.")]
        [SerializeField] private LevelGrid levelGrid;

        [Tooltip("Material dengan shader yang mendukung vertex color (mis. Sprites/Default). Jika kosong, dibuat otomatis.")]
        [SerializeField] private Material tileMaterial;

        [Header("Bentuk Tile")]
        [Tooltip("Skala kotak relatif terhadap cellSize. < 1 memberi celah antar tile.")]
        [SerializeField, Range(0.5f, 1f)] private float tileScale = 0.92f;

        [Tooltip("Tinggi visual di atas lantai, mencegah z-fighting.")]
        [SerializeField] private float heightOffset = 0.02f;

        [Header("Warna Status")]
        [SerializeField] private Color walkableColor = new Color(1f, 1f, 1f, 0.12f);
        [SerializeField] private Color obstacleColor = new Color(1f, 0.2f, 0.2f, 0.45f);
        [SerializeField] private Color occupiedColor = new Color(1f, 0.85f, 0.2f, 0.45f);
        [SerializeField] private Color hoverColor = new Color(0.3f, 0.8f, 1f, 0.55f);
        [SerializeField] private Color selectedColor = new Color(0.2f, 1f, 0.4f, 0.7f);

        private ChunkedTileMesh tiles;

        // Overlay per tile (mis. jangkauan gerak). hasOverlay[i] = false berarti pakai warna status.
        private Color32[] overlayColors;
        private bool[] hasOverlay;

        private GridPosition? hoverPosition;
        private GridPosition? selectedPosition;
        private bool colorsDirty;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (levelGrid == null)
            {
                levelGrid = LevelGrid.Instance;
            }

            if (levelGrid == null)
            {
                Debug.LogError("GridSystemVisual: LevelGrid tidak ditemukan di Scene.", this);
                enabled = false;
                return;
            }

            BuildMesh();
            RefreshAllColors();

            levelGrid.OnGridObjectChanged += HandleGridObjectChanged;
        }

        private void OnDestroy()
        {
            if (levelGrid != null)
            {
                levelGrid.OnGridObjectChanged -= HandleGridObjectChanged;
            }

            tiles?.Destroy();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void LateUpdate()
        {
            // Semua perubahan warna dalam satu frame di-upload ke GPU sekali saja.
            if (colorsDirty)
            {
                tiles.Flush();
                colorsDirty = false;
            }
        }

        // ------------------------------------------------------------------
        // API publik
        // ------------------------------------------------------------------

        public void SetHover(GridPosition? gridPosition)
        {
            if (hoverPosition == gridPosition)
            {
                return;
            }

            GridPosition? previous = hoverPosition;
            hoverPosition = gridPosition;
            RefreshTile(previous);
            RefreshTile(hoverPosition);
        }

        public void SetSelected(GridPosition? gridPosition)
        {
            if (selectedPosition == gridPosition)
            {
                return;
            }

            GridPosition? previous = selectedPosition;
            selectedPosition = gridPosition;
            RefreshTile(previous);
            RefreshTile(selectedPosition);
        }

        /// <summary>Warnai sekumpulan tile (mis. jangkauan gerak/tembak). Dipakai di tahap berikutnya.</summary>
        public void ShowOverlay(IReadOnlyList<GridPosition> gridPositions, Color color)
        {
            Color32 color32 = color;
            for (int i = 0; i < gridPositions.Count; i++)
            {
                GridPosition gridPosition = gridPositions[i];
                if (!levelGrid.IsValidGridPosition(gridPosition))
                {
                    continue;
                }

                int index = ToIndex(gridPosition);
                overlayColors[index] = color32;
                hasOverlay[index] = true;
                RefreshTile(gridPosition);
            }
        }

        public void ClearOverlay()
        {
            for (int i = 0; i < hasOverlay.Length; i++)
            {
                hasOverlay[i] = false;
            }

            RefreshAllColors();
        }

        // ------------------------------------------------------------------
        // Mesh
        // ------------------------------------------------------------------

        private void BuildMesh()
        {
            int tileCount = levelGrid.Width * levelGrid.Height;
            overlayColors = new Color32[tileCount];
            hasOverlay = new bool[tileCount];

            if (tileMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                tileMaterial = new Material(shader) { name = "GridVisual (Runtime)" };
            }

            // Renderer di objek ini tidak dipakai lagi (Tahap 18): tile digambar per blok 16x16 di objek anak.
            MeshRenderer rootRenderer = GetComponent<MeshRenderer>();
            if (rootRenderer != null)
            {
                rootRenderer.enabled = false;
            }

            tiles = new ChunkedTileMesh(transform, "GridVisualBlock", levelGrid, tileMaterial, tileScale, heightOffset);
        }

        // ------------------------------------------------------------------
        // Warna
        // ------------------------------------------------------------------

        private void HandleGridObjectChanged(GridObject gridObject)
        {
            RefreshTile(gridObject.GridPosition);
        }

        /// <summary>
        /// Tahap 18: diisi FogOfWarSystem. true = occupant tile ini tertutup kabut → tile tidak diwarnai "terisi"
        /// (agar posisi musuh tidak bocor lewat warna grid).
        /// </summary>
        public static System.Func<IGridOccupant, bool> OccupantHiddenQuery { get; set; }

        public void RefreshAllColors()
        {
            for (int x = 0; x < levelGrid.Width; x++)
            {
                for (int z = 0; z < levelGrid.Height; z++)
                {
                    RefreshTile(new GridPosition(x, z));
                }
            }
        }

        private void RefreshTile(GridPosition? gridPosition)
        {
            if (!gridPosition.HasValue || tiles == null || !levelGrid.IsValidGridPosition(gridPosition.Value))
            {
                return;
            }

            GridPosition position = gridPosition.Value;
            tiles.SetTileColor(position.x, position.z, EvaluateColor(position));
            colorsDirty = true;
        }

        /// <summary>Prioritas warna: Selected > Hover > Overlay > Obstacle > Occupied > Walkable.</summary>
        private Color32 EvaluateColor(GridPosition gridPosition)
        {
            if (selectedPosition.HasValue && selectedPosition.Value == gridPosition)
            {
                return selectedColor;
            }

            if (hoverPosition.HasValue && hoverPosition.Value == gridPosition)
            {
                return hoverColor;
            }

            int index = ToIndex(gridPosition);
            if (hasOverlay[index])
            {
                return overlayColors[index];
            }

            levelGrid.TryGetGridObject(gridPosition, out GridObject gridObject);
            if (gridObject.IsObstacle)
            {
                return obstacleColor;
            }

            if (!gridObject.HasOccupant)
            {
                return walkableColor;
            }

            return OccupantHiddenQuery != null && OccupantHiddenQuery(gridObject.GetOccupant()) ? walkableColor : occupiedColor;
        }

        private int ToIndex(GridPosition gridPosition) => gridPosition.x * levelGrid.Height + gridPosition.z;
    }
}
