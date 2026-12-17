using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Tahap 20 Pass 2: penanda grid gaya "taktis" — tanda silang kecil (+) di setiap titik sudut antar tile,
    /// menggantikan garis hitam tebal (celah antar isian tile). Dilihat per tile, tiap sudut tampak sebagai siku
    /// (bracket) tipis; lantai tetap terbaca utuh.
    ///
    /// Geometri: untuk titik sudut (i, j) di dunia = origin + ((i − 0,5)·cell, y, (j − 0,5)·cell),
    /// 2 quad: lengan X (panjang 2L, tebal t) dan lengan Z (tebal t, panjang 2L), L = tickLength·cell.
    /// Titik sudut yang keempat tile di sekitarnya obstacle/di luar peta dilewati (tidak ada gunanya di bawah batu).
    ///
    /// Mesh statis, dipecah blok 16×16 titik (frustum culling per blok), vertex color putih dengan alpha tetap
    /// (default 18%) → 1 material bersama dengan overlay grid, tanpa biaya CPU per frame.
    /// </summary>
    public class GridCornerTicks
    {
        private readonly List<GameObject> blockObjects = new List<GameObject>(16);
        private readonly List<Mesh> meshes = new List<Mesh>(16);

        public GridCornerTicks(Transform parent, LevelGrid grid, Material material, Color color, float tickLength, float thickness,
            float heightOffset, int blockSize = 16)
        {
            int pointsX = grid.Width + 1;
            int pointsZ = grid.Height + 1;
            float cell = grid.CellSize;
            float arm = tickLength * cell;
            float half = thickness * cell * 0.5f;
            Color32 c32 = color;
            Vector3 origin = grid.GetWorldPosition(new GridPosition(0, 0)) + new Vector3(-cell * 0.5f, heightOffset, -cell * 0.5f);

            List<Vector3> vertices = new List<Vector3>(blockSize * blockSize * 8);
            List<Color32> colors = new List<Color32>(blockSize * blockSize * 8);
            List<int> triangles = new List<int>(blockSize * blockSize * 12);

            for (int bx = 0; bx < pointsX; bx += blockSize)
            {
                for (int bz = 0; bz < pointsZ; bz += blockSize)
                {
                    vertices.Clear();
                    colors.Clear();
                    triangles.Clear();
                    for (int i = bx; i < Mathf.Min(bx + blockSize, pointsX); i++)
                    {
                        for (int j = bz; j < Mathf.Min(bz + blockSize, pointsZ); j++)
                        {
                            if (!TouchesWalkable(grid, i, j))
                            {
                                continue;
                            }

                            Vector3 p = parent.InverseTransformPoint(origin + new Vector3(i * cell, 0f, j * cell));
                            // Lengan X: persegi panjang [p.x − L, p.x + L] × [p.z − t/2, p.z + t/2].
                            AddQuad(vertices, colors, triangles, p, arm, half, c32);
                            // Lengan Z.
                            AddQuad(vertices, colors, triangles, p, half, arm, c32);
                        }
                    }

                    if (vertices.Count == 0)
                    {
                        continue;
                    }

                    Mesh mesh = new Mesh { name = $"GridTicks_{bx}_{bz}" };
                    mesh.SetVertices(vertices);
                    mesh.SetColors(colors);
                    mesh.SetTriangles(triangles, 0);
                    mesh.RecalculateBounds();
                    mesh.UploadMeshData(true);
                    meshes.Add(mesh);

                    GameObject go = new GameObject(mesh.name);
                    go.layer = parent.gameObject.layer;
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    blockObjects.Add(go);
                }
            }
        }

        public void SetVisible(bool visible)
        {
            for (int i = 0; i < blockObjects.Count; i++)
            {
                if (blockObjects[i] != null)
                {
                    blockObjects[i].SetActive(visible);
                }
            }
        }

        public void Destroy()
        {
            for (int i = 0; i < blockObjects.Count; i++)
            {
                if (blockObjects[i] != null)
                {
                    Object.Destroy(blockObjects[i]);
                }
            }

            for (int i = 0; i < meshes.Count; i++)
            {
                if (meshes[i] != null)
                {
                    Object.Destroy(meshes[i]);
                }
            }

            blockObjects.Clear();
            meshes.Clear();
        }

        /// <summary>Titik sudut (i, j) dibagi tile (i−1..i, j−1..j); ditampilkan bila salah satunya dapat dilalui.</summary>
        private static bool TouchesWalkable(LevelGrid grid, int i, int j)
        {
            for (int dx = -1; dx <= 0; dx++)
            {
                for (int dz = -1; dz <= 0; dz++)
                {
                    GridPosition tile = new GridPosition(i + dx, j + dz);
                    if (grid.IsValidGridPosition(tile) && grid.IsWalkable(tile))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Quad datar menghadap atas, pusat p, setengah lebar hx (sumbu X) dan hz (sumbu Z).</summary>
        private static void AddQuad(List<Vector3> vertices, List<Color32> colors, List<int> triangles, Vector3 p, float hx, float hz, Color32 color)
        {
            int start = vertices.Count;
            vertices.Add(p + new Vector3(-hx, 0f, -hz));
            vertices.Add(p + new Vector3(-hx, 0f, hz));
            vertices.Add(p + new Vector3(hx, 0f, hz));
            vertices.Add(p + new Vector3(hx, 0f, -hz));
            for (int k = 0; k < 4; k++)
            {
                colors.Add(color);
            }

            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }
    }
}
