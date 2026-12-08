using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Visual tile grid untuk gameplay (bukan sekadar debug).
    ///
    /// Pendekatan: SEMUA tile digabung menjadi SATU Mesh (4 vertex per tile) dengan warna per-vertex.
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

        private Mesh mesh;
        private Color32[] vertexColors;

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

            if (mesh != null)
            {
                Destroy(mesh);
            }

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
                mesh.colors32 = vertexColors;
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
            int width = levelGrid.Width;
            int height = levelGrid.Height;
            int tileCount = width * height;
            float half = levelGrid.CellSize * tileScale * 0.5f;

            Vector3[] vertices = new Vector3[tileCount * 4];
            Vector2[] uvs = new Vector2[tileCount * 4];
            int[] triangles = new int[tileCount * 6];
            vertexColors = new Color32[tileCount * 4];
            overlayColors = new Color32[tileCount];
            hasOverlay = new bool[tileCount];

            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    int tile = ToIndex(new GridPosition(x, z));
                    int v = tile * 4;
                    int t = tile * 6;

                    // Posisi tengah tile di dunia diubah ke ruang lokal GameObject ini,
                    // jadi GridSystemVisual boleh diletakkan di mana saja.
                    Vector3 center = transform.InverseTransformPoint(levelGrid.GetWorldPosition(new GridPosition(x, z)));
                    center.y += heightOffset;

                    // Urutan vertex: 0 = kiri-bawah, 1 = kiri-atas, 2 = kanan-atas, 3 = kanan-bawah (dilihat dari atas).
                    vertices[v + 0] = center + new Vector3(-half, 0f, -half);
                    vertices[v + 1] = center + new Vector3(-half, 0f, half);
                    vertices[v + 2] = center + new Vector3(half, 0f, half);
                    vertices[v + 3] = center + new Vector3(half, 0f, -half);

                    uvs[v + 0] = new Vector2(0f, 0f);
                    uvs[v + 1] = new Vector2(0f, 1f);
                    uvs[v + 2] = new Vector2(1f, 1f);
                    uvs[v + 3] = new Vector2(1f, 0f);

                    // Dua segitiga searah jarum jam (dilihat dari atas) agar normal menghadap ke atas
                    // (Unity memakai winding clockwise untuk front face).
                    triangles[t + 0] = v + 0;
                    triangles[t + 1] = v + 1;
                    triangles[t + 2] = v + 2;
                    triangles[t + 3] = v + 0;
                    triangles[t + 4] = v + 2;
                    triangles[t + 5] = v + 3;
                }
            }

            mesh = new Mesh { name = "GridVisualMesh" };

            // Index 16-bit hanya muat 65.535 vertex (~16k tile). Pakai 32-bit bila grid lebih besar.
            mesh.indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.MarkDynamic(); // warna sering berubah
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.colors32 = vertexColors;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GetComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            if (tileMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                tileMaterial = new Material(shader) { name = "GridVisual (Runtime)" };
            }

            meshRenderer.sharedMaterial = tileMaterial;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        // ------------------------------------------------------------------
        // Warna
        // ------------------------------------------------------------------

        private void HandleGridObjectChanged(GridObject gridObject)
        {
            RefreshTile(gridObject.GridPosition);
        }

        private void RefreshAllColors()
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
            if (!gridPosition.HasValue || vertexColors == null || !levelGrid.IsValidGridPosition(gridPosition.Value))
            {
                return;
            }

            GridPosition position = gridPosition.Value;
            Color32 color = EvaluateColor(position);
            int v = ToIndex(position) * 4;
            vertexColors[v + 0] = color;
            vertexColors[v + 1] = color;
            vertexColors[v + 2] = color;
            vertexColors[v + 3] = color;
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

            return gridObject.HasOccupant ? occupiedColor : walkableColor;
        }

        private int ToIndex(GridPosition gridPosition) => gridPosition.x * levelGrid.Height + gridPosition.z;
    }
}
