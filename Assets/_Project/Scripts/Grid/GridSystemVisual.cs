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

        // Tahap 20: nama field baru (…Fill) supaya nilai default baru langsung berlaku di scene lama
        // (nilai serialized field lama yang pekat diabaikan Unity karena namanya tidak dipakai lagi).
        [Header("Warna Status (Tahap 20: tipis agar lantai biome tetap terlihat)")]
        [SerializeField] private Color walkableFill = new Color(1f, 1f, 1f, 0.05f);
        [SerializeField] private Color obstacleFill = new Color(1f, 0.3f, 0.25f, 0.14f);
        [SerializeField] private Color occupiedFill = new Color(1f, 0.85f, 0.25f, 0.2f);
        [SerializeField] private Color hoverFill = new Color(0.4f, 0.85f, 1f, 0.45f);
        [SerializeField] private Color selectedFill = new Color(0.35f, 1f, 0.55f, 0.4f);

        [Header("Overlay Area (jangkauan gerak / serang)")]
        [Tooltip("Alpha maksimum isian tile area. 0,25–0,3 = lantai biome tetap terbaca di bawahnya.")]
        [SerializeField, Range(0.1f, 0.6f)] private float areaFillAlpha = 0.28f;

        [Tooltip("Alpha garis tepi area (outline tegas di batas jangkauan).")]
        [SerializeField, Range(0.3f, 1f)] private float outlineAlpha = 0.95f;

        [Tooltip("Pencerah warna garis tepi (0 = sama dengan warna area, 1 = putih).")]
        [SerializeField, Range(0f, 1f)] private float outlineLighten = 0.25f;

        [Tooltip("Tebal garis tepi relatif cellSize.")]
        [SerializeField, Range(0.01f, 0.15f)] private float outlineThickness = 0.05f;

        [Tooltip("Jarak garis dari tepi tile relatif cellSize (supaya garis dua tile bertetangga tidak menumpuk).")]
        [SerializeField, Range(0f, 0.1f)] private float outlineInset = 0.025f;

        [Header("Tahap 20 Pass 2 — penanda sudut")]
        [Tooltip("Tanda + tipis di sudut tile (pengganti garis hitam tebal). Atur alpha 0,15–0,2 agar lantai tetap terbaca.")]
        [SerializeField] private bool cornerTicks = true;
        [SerializeField] private Color cornerTickColor = new Color(1f, 1f, 1f, 0.18f);
        [Tooltip("Panjang lengan tanda relatif cellSize.")]
        [SerializeField, Range(0.03f, 0.3f)] private float cornerTickLength = 0.11f;
        [SerializeField, Range(0.005f, 0.06f)] private float cornerTickThickness = 0.02f;

        /// <summary>Gaya overlay: Area = isian tipis + outline di batas grup; Path = isian apa adanya tanpa outline.</summary>
        public enum OverlayStyle
        {
            Area,
            Path
        }

        private ChunkedTileMesh tiles;
        private TileEdgeMesh edges;
        private GridCornerTicks ticks;

        // Overlay per tile (mis. jangkauan gerak). hasOverlay[i] = false berarti pakai warna status.
        private Color32[] overlayColors;
        private bool[] hasOverlay;

        // Tahap 20: grup area per tile (0 = tanpa area). Satu panggilan ShowOverlay(Area) = satu grup, sehingga
        // batas antara jangkauan gerak & dash juga mendapat garis (dua warna berdampingan).
        private byte[] overlayGroup;
        private readonly Color32[] groupOutlineColors = new Color32[256];
        private int nextGroup = 1;
        private bool edgesDirty;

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
            edges?.Destroy();
            ticks?.Destroy();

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

            if (edgesDirty)
            {
                RebuildEdges();
                edges.Flush();
                edgesDirty = false;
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

        /// <summary>Warnai sekumpulan tile sebagai area (jangkauan gerak/serang): isian tipis + outline di batas area.</summary>
        public void ShowOverlay(IReadOnlyList<GridPosition> gridPositions, Color color)
        {
            ShowOverlay(gridPositions, color, OverlayStyle.Area);
        }

        public void ShowOverlay(IReadOnlyList<GridPosition> gridPositions, Color color, OverlayStyle style)
        {
            if (overlayColors == null)
            {
                return;
            }

            Color fill = color;
            byte group = 0;
            if (style == OverlayStyle.Area)
            {
                // Isian dibatasi areaFillAlpha agar warna biome di bawahnya tetap terlihat.
                fill.a = Mathf.Min(color.a, areaFillAlpha);

                // Garis tepi: warna area dicerahkan sedikit ke putih, alpha tegas.
                Color outline = Color.Lerp(color, Color.white, outlineLighten);
                outline.a = outlineAlpha;
                group = (byte)nextGroup;
                groupOutlineColors[group] = outline;
                nextGroup = nextGroup >= 255 ? 1 : nextGroup + 1;
            }

            Color32 fill32 = fill;
            for (int i = 0; i < gridPositions.Count; i++)
            {
                GridPosition gridPosition = gridPositions[i];
                if (!levelGrid.IsValidGridPosition(gridPosition))
                {
                    continue;
                }

                int index = ToIndex(gridPosition);
                overlayColors[index] = fill32;
                hasOverlay[index] = true;
                if (style == OverlayStyle.Area)
                {
                    overlayGroup[index] = group; // Path tidak mengubah grup → outline area di bawahnya tetap ada
                }

                RefreshTile(gridPosition);
            }

            if (style == OverlayStyle.Area)
            {
                edgesDirty = true;
            }
        }

        public void ClearOverlay()
        {
            if (hasOverlay == null)
            {
                return;
            }

            for (int i = 0; i < hasOverlay.Length; i++)
            {
                hasOverlay[i] = false;
                overlayGroup[i] = 0;
            }

            nextGroup = 1;
            edgesDirty = true;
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
            overlayGroup = new byte[tileCount];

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

            // Outline sedikit di atas isian (hindari z-fighting dengan isian & lantai).
            float cell = levelGrid.CellSize;
            edges = new TileEdgeMesh(transform, "GridOutlineBlock", levelGrid, tileMaterial, outlineInset * cell,
                outlineThickness * cell, heightOffset + 0.005f);

            if (cornerTicks)
            {
                ticks = new GridCornerTicks(transform, levelGrid, tileMaterial, cornerTickColor, cornerTickLength, cornerTickThickness,
                    heightOffset - 0.004f);
            }
        }

        /// <summary>
        /// Sisi tile diberi garis bila tile punya grup area dan tetangga di sisi itu berbeda grup (atau di luar peta).
        /// Hanya dijalankan saat overlay berubah; SetEdgeColor melewati sisi yang tidak berubah (blok tidak di-upload).
        /// </summary>
        private void RebuildEdges()
        {
            Color32 clear = new Color32(0, 0, 0, 0);
            int w = levelGrid.Width;
            int h = levelGrid.Height;
            for (int x = 0; x < w; x++)
            {
                for (int z = 0; z < h; z++)
                {
                    byte group = overlayGroup[x * h + z];
                    if (group == 0)
                    {
                        edges.SetEdgeColor(x, z, TileEdgeMesh.North, clear);
                        edges.SetEdgeColor(x, z, TileEdgeMesh.East, clear);
                        edges.SetEdgeColor(x, z, TileEdgeMesh.South, clear);
                        edges.SetEdgeColor(x, z, TileEdgeMesh.West, clear);
                        continue;
                    }

                    Color32 line = groupOutlineColors[group];
                    edges.SetEdgeColor(x, z, TileEdgeMesh.North, GroupAt(x, z + 1, w, h) != group ? line : clear);
                    edges.SetEdgeColor(x, z, TileEdgeMesh.East, GroupAt(x + 1, z, w, h) != group ? line : clear);
                    edges.SetEdgeColor(x, z, TileEdgeMesh.South, GroupAt(x, z - 1, w, h) != group ? line : clear);
                    edges.SetEdgeColor(x, z, TileEdgeMesh.West, GroupAt(x - 1, z, w, h) != group ? line : clear);
                }
            }
        }

        private byte GroupAt(int x, int z, int w, int h)
        {
            return x < 0 || z < 0 || x >= w || z >= h ? (byte)0 : overlayGroup[x * h + z];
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
                return selectedFill;
            }

            if (hoverPosition.HasValue && hoverPosition.Value == gridPosition)
            {
                return hoverFill;
            }

            int index = ToIndex(gridPosition);
            if (hasOverlay[index])
            {
                return overlayColors[index];
            }

            levelGrid.TryGetGridObject(gridPosition, out GridObject gridObject);
            if (gridObject.IsObstacle)
            {
                return obstacleFill;
            }

            if (!gridObject.HasOccupant)
            {
                return walkableFill;
            }

            return OccupantHiddenQuery != null && OccupantHiddenQuery(gridObject.GetOccupant()) ? walkableFill : occupiedFill;
        }

        private int ToIndex(GridPosition gridPosition) => gridPosition.x * levelGrid.Height + gridPosition.z;
    }
}
