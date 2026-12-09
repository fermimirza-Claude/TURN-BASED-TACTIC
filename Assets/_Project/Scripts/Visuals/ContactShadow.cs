using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Tahap 20 Pass 2: bayangan kontak ("blob shadow") murah untuk unit dan alas cover.
    ///
    /// Kenapa bukan hanya shadow map? Di Android shadow map URP beresolusi rendah dan jarak pendek, sehingga
    /// unit sering tampak "melayang". Blob = 1 quad transparan bertekstur radial (gradasi gelap di tengah) yang
    /// menempel tepat di lantai → kaki/alas terasa menapak. Biaya: 1 draw call untuk SEMUA blob cover (mesh gabungan)
    /// dan 1 quad per unit (material & mesh bersama → SRP Batcher / dynamic batching).
    ///
    /// Tekstur radial dibuat sekali di runtime (64×64, alpha = (1 − r²)², r = jarak ke pusat / jari-jari),
    /// shader "Sprites/Default" (sudah dipakai GridSystemVisual sehingga pasti ikut build).
    /// </summary>
    public static class ContactShadow
    {
        public const string ChildName = "ContactShadow";
        private const float FloorOffset = 0.025f; // di atas lantai & decal (0,01–0,02), di bawah overlay grid

        private static Texture2D texture;
        private static Material material;
        private static Mesh unitQuad;

        /// <summary>Material bersama (hitam, alpha dari tekstur radial × <paramref name="strength"/> default 0,55).</summary>
        public static Material SharedMaterial
        {
            get
            {
                if (material != null)
                {
                    return material;
                }

                Shader shader = Shader.Find("Sprites/Default");
                material = new Material(shader)
                {
                    name = "M_ContactShadow (runtime)",
                    mainTexture = Texture,
                    color = new Color(0f, 0f, 0f, 0.55f),
                    renderQueue = (int)RenderQueue.Transparent - 10 // sebelum overlay grid (Transparent)
                };
                return material;
            }
        }

        private static Texture2D Texture
        {
            get
            {
                if (texture != null)
                {
                    return texture;
                }

                const int size = 64;
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "T_ContactShadow (runtime)",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                Color32[] pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        // r = jarak ternormalisasi dari pusat piksel ke pusat tekstur (0 di tengah, 1 di tepi lingkaran).
                        float dx = (x + 0.5f) / size * 2f - 1f;
                        float dy = (y + 0.5f) / size * 2f - 1f;
                        float r2 = Mathf.Clamp01(dx * dx + dy * dy);
                        float falloff = (1f - r2) * (1f - r2); // turun halus, 0 tepat di tepi → tanpa garis keras
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(falloff * 255f));
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply(false, true); // tidak dibaca lagi dari CPU → hemat RAM
                return texture;
            }
        }

        /// <summary>Quad datar 1×1 m menghadap atas (pusat di origin).</summary>
        private static Mesh UnitQuad
        {
            get
            {
                if (unitQuad != null)
                {
                    return unitQuad;
                }

                unitQuad = new Mesh { name = "ContactShadowQuad" };
                unitQuad.SetVertices(new List<Vector3>
                {
                    new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f)
                });
                unitQuad.SetUVs(0, new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
                unitQuad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
                unitQuad.RecalculateBounds();
                unitQuad.UploadMeshData(true);
                return unitQuad;
            }
        }

        /// <summary>
        /// Pasang blob di bawah unit. <paramref name="feetLocalY"/> = posisi lantai dalam ruang lokal root
        /// (root unit berpivot di tengah badan, y = 1 → kaki di −1). Idempoten: tidak menambah dua kali.
        /// </summary>
        public static void AttachTo(Transform unitRoot, float diameter, float feetLocalY = -1f)
        {
            if (unitRoot == null || unitRoot.Find(ChildName) != null)
            {
                return;
            }

            GameObject blob = new GameObject(ChildName);
            blob.transform.SetParent(unitRoot, false);
            blob.transform.localPosition = new Vector3(0f, feetLocalY + FloorOffset, 0f);
            blob.transform.localScale = new Vector3(diameter, 1f, diameter);
            blob.AddComponent<MeshFilter>().sharedMesh = UnitQuad;
            MeshRenderer renderer = blob.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = SharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>
        /// Satu mesh berisi banyak blob (x, z = pusat dunia, w = diameter) → 1 draw call untuk seluruh cover peta.
        /// Pemanggil memiliki mesh yang dikembalikan (Destroy saat scene selesai).
        /// </summary>
        public static Mesh BuildCombined(List<Vector4> blobs, float floorY)
        {
            int count = blobs.Count;
            List<Vector3> vertices = new List<Vector3>(count * 4);
            List<Vector2> uvs = new List<Vector2>(count * 4);
            int[] triangles = new int[count * 6];
            float y = floorY + FloorOffset * 0.6f;
            for (int i = 0; i < count; i++)
            {
                Vector4 b = blobs[i];
                float h = b.w * 0.5f;
                int v = i * 4;
                vertices.Add(new Vector3(b.x - h, y, b.z - h));
                vertices.Add(new Vector3(b.x - h, y, b.z + h));
                vertices.Add(new Vector3(b.x + h, y, b.z + h));
                vertices.Add(new Vector3(b.x + h, y, b.z - h));
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(1f, 0f));
                int t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }

            Mesh mesh = new Mesh { name = "CoverContactShadows" };
            if (vertices.Count > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Renderer untuk mesh gabungan (dipanggil MapBuilder).</summary>
        public static GameObject CreateCombinedRenderer(Transform parent, Mesh mesh)
        {
            GameObject go = new GameObject("CoverContactShadows");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = SharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
    }
}
