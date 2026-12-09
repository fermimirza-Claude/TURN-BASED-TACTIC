using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Mesh kotak-kotak tile berwarna per-vertex yang dipecah per blok (default 16x16 tile).
    /// Dipakai GridSystemVisual (warna status/jangkauan) dan FogOfWarSystem (kabut).
    ///
    /// Kenapa dipecah (Tahap 18, peta 40x40+):
    ///  - Satu mesh 48x48 = 9.216 vertex; setiap perubahan satu tile meng-upload SEMUA warna (±37 KB) ke GPU.
    ///    Dengan blok 16x16, hanya blok yang berubah yang di-upload (±4 KB).
    ///  - Blok di luar layar ikut di-cull kamera (frustum culling per renderer).
    ///  - Tetap sedikit draw call: 9 blok untuk 48x48, material sama → bisa di-batch.
    /// Tanpa alokasi saat runtime: array warna per blok dibuat sekali di Build.
    /// </summary>
    public class ChunkedTileMesh
    {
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
        private readonly int blocksX;
        private readonly int blocksZ;
        private readonly Block[] blocks;
        private readonly GameObject[] blockObjects;

        public ChunkedTileMesh(Transform parent, string name, LevelGrid grid, Material material, float tileScale, float heightOffset,
            int blockSize = 16)
        {
            width = grid.Width;
            height = grid.Height;
            this.blockSize = Mathf.Max(4, blockSize);
            blocksX = Mathf.CeilToInt(width / (float)this.blockSize);
            blocksZ = Mathf.CeilToInt(height / (float)this.blockSize);
            blocks = new Block[blocksX * blocksZ];
            blockObjects = new GameObject[blocks.Length];

            float half = grid.CellSize * tileScale * 0.5f;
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
                    block.mesh = BuildBlockMesh(go.transform, grid, block, half, heightOffset);
                    block.colors = new Color32[block.sizeX * block.sizeZ * 4];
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

        public void SetActive(bool active)
        {
            for (int i = 0; i < blockObjects.Length; i++)
            {
                if (blockObjects[i] != null)
                {
                    blockObjects[i].SetActive(active);
                }
            }
        }

        /// <summary>Tulis warna satu tile (4 vertex). Upload ke GPU ditunda sampai Flush.</summary>
        public void SetTileColor(int x, int z, Color32 color)
        {
            if (x < 0 || z < 0 || x >= width || z >= height)
            {
                return;
            }

            int bx = x / blockSize;
            int bz = z / blockSize;
            ref Block block = ref blocks[bx * blocksZ + bz];
            int local = ((x - block.originX) * block.sizeZ + (z - block.originZ)) * 4;
            Color32[] colors = block.colors;
            if (colors[local].r == color.r && colors[local].g == color.g && colors[local].b == color.b && colors[local].a == color.a)
            {
                return; // tidak berubah → blok tidak perlu di-upload
            }

            colors[local] = color;
            colors[local + 1] = color;
            colors[local + 2] = color;
            colors[local + 3] = color;
            block.dirty = true;
        }

        /// <summary>Upload warna blok yang berubah (panggil sekali per frame, mis. di LateUpdate).</summary>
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

        private static Mesh BuildBlockMesh(Transform owner, LevelGrid grid, Block block, float half, float heightOffset)
        {
            int tiles = block.sizeX * block.sizeZ;
            Vector3[] vertices = new Vector3[tiles * 4];
            Vector2[] uvs = new Vector2[tiles * 4];
            int[] triangles = new int[tiles * 6];

            for (int lx = 0; lx < block.sizeX; lx++)
            {
                for (int lz = 0; lz < block.sizeZ; lz++)
                {
                    int tile = lx * block.sizeZ + lz;
                    int v = tile * 4;
                    int t = tile * 6;
                    Vector3 center = owner.InverseTransformPoint(
                        grid.GetWorldPosition(new GridPosition(block.originX + lx, block.originZ + lz)));
                    center.y += heightOffset;

                    // 0 kiri-bawah, 1 kiri-atas, 2 kanan-atas, 3 kanan-bawah (dilihat dari atas); winding searah jarum jam.
                    vertices[v + 0] = center + new Vector3(-half, 0f, -half);
                    vertices[v + 1] = center + new Vector3(-half, 0f, half);
                    vertices[v + 2] = center + new Vector3(half, 0f, half);
                    vertices[v + 3] = center + new Vector3(half, 0f, -half);
                    uvs[v + 0] = new Vector2(0f, 0f);
                    uvs[v + 1] = new Vector2(0f, 1f);
                    uvs[v + 2] = new Vector2(1f, 1f);
                    uvs[v + 3] = new Vector2(1f, 0f);
                    triangles[t + 0] = v + 0;
                    triangles[t + 1] = v + 1;
                    triangles[t + 2] = v + 2;
                    triangles[t + 3] = v + 0;
                    triangles[t + 4] = v + 2;
                    triangles[t + 5] = v + 3;
                }
            }

            Mesh mesh = new Mesh { name = owner.name };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
