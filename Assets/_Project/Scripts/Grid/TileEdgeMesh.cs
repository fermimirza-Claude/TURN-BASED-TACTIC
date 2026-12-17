using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Tahap 20: garis tepi (outline) area overlay grid, digambar sebagai 4 strip tipis per tile.
    ///
    /// Geometri per tile (dilihat dari atas), strip berada DI DALAM batas tile:
    /// <code>
    ///   +--------------------+  ← outer = half (tepi tile, sedikit di dalam supaya tidak menyentuh tetangga)
    ///   |####### N ##########|
    ///   |#|              |#|
    ///   |W|              |E|   ← tebal strip = thickness
    ///   |#|              |#|
    ///   |####### S ##########|
    ///   +--------------------+
    /// </code>
    /// Sisi tile hanya diberi warna (alpha &gt; 0) bila tetangga di sisi itu berada di grup overlay lain → garis muncul
    /// tepat di batas area. Sisi lain alpha 0 (tidak terlihat, tapi tetap ada di mesh; tanpa rebuild topologi).
    ///
    /// Trade-off Android: 16 vertex per tile (peta 48x48 = 36.864 vertex, dipecah blok 16x16 seperti ChunkedTileMesh)
    /// vs. shader outline berbasis tekstur data. Mesh vertex-color lebih sederhana, jalan di GPU mobile mana pun,
    /// 1 draw call per blok, dan hanya blok yang berubah yang di-upload ulang (tanpa alokasi GC saat runtime).
    /// </summary>
    public class TileEdgeMesh
    {
        public const int North = 0; // +z
        public const int East = 1;  // +x
        public const int South = 2; // -z
        public const int West = 3;  // -x

        private struct Block
        {
            public Mesh mesh;
            public Color32[] colors;
            public bool dirty;
            public int originX;
            public int originZ;
            public int sizeX;
            public int sizeZ;
        }

        private readonly int width;
        private readonly int height;
        private readonly int blockSize;
        private readonly int blocksZ;
        private readonly Block[] blocks;
        private readonly GameObject[] blockObjects;

        public TileEdgeMesh(Transform parent, string name, LevelGrid grid, Material material, float edgeInset, float thickness,
            float heightOffset, int blockSize = 16)
        {
            width = grid.Width;
            height = grid.Height;
            this.blockSize = Mathf.Max(4, blockSize);
            int blocksX = Mathf.CeilToInt(width / (float)this.blockSize);
            blocksZ = Mathf.CeilToInt(height / (float)this.blockSize);
            blocks = new Block[blocksX * blocksZ];
            blockObjects = new GameObject[blocks.Length];

            // outer: jarak tepi luar strip dari pusat tile; inner: tepi dalam.
            float outer = grid.CellSize * 0.5f - edgeInset;
            float inner = Mathf.Max(0.01f, outer - thickness);

            for (int bx = 0; bx < blocksX; bx++)
            {
                for (int bz = 0; bz < blocksZ; bz++)
                {
                    int index = bx * blocksZ + bz;
                    Block block = new Block
                    {
                        originX = bx * this.blockSize,
                        originZ = bz * this.blockSize,
                        sizeX = Mathf.Min(this.blockSize, width - bx * this.blockSize),
                        sizeZ = Mathf.Min(this.blockSize, height - bz * this.blockSize)
                    };

                    GameObject go = new GameObject($"{name}_{bx}_{bz}");
                    go.transform.SetParent(parent, false);
                    go.layer = parent.gameObject.layer;
                    block.mesh = BuildBlockMesh(go.transform, grid, block, outer, inner, heightOffset);
                    block.colors = new Color32[block.sizeX * block.sizeZ * 16];
                    block.mesh.colors32 = block.colors;

                    go.AddComponent<MeshFilter>().sharedMesh = block.mesh;
                    MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;

                    blocks[index] = block;
                    blockObjects[index] = go;
                }
            }
        }

        /// <summary>Warna satu sisi tile (alpha 0 = tidak tampak). Upload ditunda sampai Flush.</summary>
        public void SetEdgeColor(int x, int z, int side, Color32 color)
        {
            if (x < 0 || z < 0 || x >= width || z >= height)
            {
                return;
            }

            ref Block block = ref blocks[x / blockSize * blocksZ + z / blockSize];
            int local = (((x - block.originX) * block.sizeZ + (z - block.originZ)) * 4 + side) * 4;
            Color32[] colors = block.colors;
            Color32 current = colors[local];
            if (current.r == color.r && current.g == color.g && current.b == color.b && current.a == color.a)
            {
                return;
            }

            colors[local] = color;
            colors[local + 1] = color;
            colors[local + 2] = color;
            colors[local + 3] = color;
            block.dirty = true;
        }

        public void Flush()
        {
            for (int i = 0; i < blocks.Length; i++)
            {
                if (!blocks[i].dirty)
                {
                    continue;
                }

                blocks[i].mesh.colors32 = blocks[i].colors;
                blocks[i].dirty = false;
            }
        }

        public void Destroy()
        {
            for (int i = 0; i < blocks.Length; i++)
            {
                if (blocks[i].mesh != null)
                {
                    Object.Destroy(blocks[i].mesh);
                }

                if (blockObjects[i] != null)
                {
                    Object.Destroy(blockObjects[i]);
                }
            }
        }

        private static Mesh BuildBlockMesh(Transform owner, LevelGrid grid, Block block, float outer, float inner, float heightOffset)
        {
            int tiles = block.sizeX * block.sizeZ;
            Vector3[] vertices = new Vector3[tiles * 16];
            int[] triangles = new int[tiles * 24];

            for (int lx = 0; lx < block.sizeX; lx++)
            {
                for (int lz = 0; lz < block.sizeZ; lz++)
                {
                    int tile = lx * block.sizeZ + lz;
                    Vector3 c = owner.InverseTransformPoint(grid.GetWorldPosition(new GridPosition(block.originX + lx, block.originZ + lz)));
                    c.y += heightOffset;

                    // Setiap strip = persegi panjang (minX, minZ) - (maxX, maxZ) relatif pusat tile.
                    // Strip N/S selebar penuh; strip E/W hanya di antara N dan S supaya sudut tidak menumpuk (alpha ganda).
                    AddStrip(vertices, triangles, tile, North, c, -outer, inner, outer, outer);
                    AddStrip(vertices, triangles, tile, East, c, inner, -inner, outer, inner);
                    AddStrip(vertices, triangles, tile, South, c, -outer, -outer, outer, -inner);
                    AddStrip(vertices, triangles, tile, West, c, -outer, -inner, -inner, inner);
                }
            }

            Mesh mesh = new Mesh { name = owner.name };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddStrip(Vector3[] vertices, int[] triangles, int tile, int side, Vector3 c,
            float minX, float minZ, float maxX, float maxZ)
        {
            int v = (tile * 4 + side) * 4;
            int t = (tile * 4 + side) * 6;
            vertices[v + 0] = c + new Vector3(minX, 0f, minZ);
            vertices[v + 1] = c + new Vector3(minX, 0f, maxZ);
            vertices[v + 2] = c + new Vector3(maxX, 0f, maxZ);
            vertices[v + 3] = c + new Vector3(maxX, 0f, minZ);
            triangles[t + 0] = v + 0;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v + 0;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }
    }
}
