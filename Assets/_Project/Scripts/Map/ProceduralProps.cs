using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Tahap 20 Pass 2: model low-poly prosedural pengganti primitive (semua &lt; 500 segitiga), dibuat SEKALI per
    /// jenis lalu dibagi semua objek → satu Mesh + satu Material = SRP Batcher / GPU instancing hemat draw call.
    ///
    /// Gaya: flat-shaded (vertex tidak dibagi antar sisi → normal per sisi, cocok cel-shading toon) dan warna lewat
    /// vertex color (material putih M_MapProp). Origin setiap mesh = tengah alas di lantai (y = 0), satuan meter,
    /// ukuran mengikuti cellSize (footprint ±0,9 tile).
    ///
    /// Jenis:
    ///  - Sandbag      : 3 baris karung (prisma oktagon dengan ujung meruncing), ±420 tris (half cover).
    ///  - Barrier      : penghalang beton profil "Jersey" diekstrusi + garis cat, ±60 tris (half cover).
    ///  - ConcreteWall : dinding beton bertulang dengan 2 pilar + besi beton mencuat, ±200 tris (full cover).
    ///  - Container    : potongan kontainer kargo bergelombang + palang pintu, ±260 tris (full cover).
    ///  - Barrel       : tong bahan bakar 12 sisi, 2 cincin rusuk, tutup + strip peringatan kuning-hitam, ±330 tris.
    ///  - Rock         : bongkah batu (bola low-poly dengan jitter radial), ±96 tris (blocked / sarang).
    /// </summary>
    public static class ProceduralProps
    {
        public enum Kind
        {
            Sandbag,
            Barrier,
            ConcreteWall,
            ContainerRed,
            ContainerTeal,
            Barrel,
            Rock,
            NestPod
        }

        private static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>(16);

        public static Mesh Get(Kind kind, float cellSize)
        {
            int key = (int)kind * 1000 + Mathf.RoundToInt(cellSize * 100f);
            if (Cache.TryGetValue(key, out Mesh mesh) && mesh != null)
            {
                return mesh;
            }

            MeshBuilder b = new MeshBuilder();
            float w = cellSize * 0.9f;
            switch (kind)
            {
                case Kind.Sandbag: BuildSandbags(b, w); break;
                case Kind.Barrier: BuildBarrier(b, w); break;
                case Kind.ConcreteWall: BuildWall(b, w); break;
                case Kind.ContainerRed: BuildContainer(b, w, new Color(0.62f, 0.2f, 0.14f)); break;
                case Kind.ContainerTeal: BuildContainer(b, w, new Color(0.16f, 0.42f, 0.45f)); break;
                case Kind.Barrel: BuildBarrel(b); break;
                case Kind.Rock: BuildRock(b, w * 0.55f, 1.25f, 0.18f, 17, new Color(1f, 1f, 1f)); break;
                default: BuildRock(b, w * 0.47f, 1f, 0.12f, 29, new Color(1f, 1f, 1f)); break;
            }

            mesh = b.ToMesh($"Prop_{kind}");
            Cache[key] = mesh;
            return mesh;
        }

        public static int TriangleCount(Kind kind, float cellSize) => Get(kind, cellSize).triangles.Length / 3;

        // ------------------------------------------------------------------
        // Model
        // ------------------------------------------------------------------

        private static void BuildSandbags(MeshBuilder b, float width)
        {
            Color burlap = new Color(0.72f, 0.64f, 0.46f);
            float bagLength = width / 3f;
            float bagHeight = 0.3f;
            float depth = width * 0.42f;
            // Baris bawah 3 karung, tengah 3 (digeser setengah), atas 2 → pola susun bata, tinggi total ±0,95 m.
            int[] counts = { 3, 3, 2 };
            for (int row = 0; row < counts.Length; row++)
            {
                float offset = row % 2 == 1 ? bagLength * 0.25f : 0f;
                float start = -counts[row] * bagLength * 0.5f + bagLength * 0.5f + offset;
                for (int i = 0; i < counts[row]; i++)
                {
                    float shade = 0.85f + 0.15f * Hash(row * 7 + i);
                    Vector3 center = new Vector3(Mathf.Clamp(start + i * bagLength, -width * 0.5f + bagLength * 0.5f, width * 0.5f - bagLength * 0.5f),
                        bagHeight * 0.5f + row * bagHeight * 0.92f, (Hash(row * 13 + i) - 0.5f) * 0.06f);
                    AddBag(b, center, bagLength * 0.98f, bagHeight, depth, burlap * shade);
                }
            }
        }

        /// <summary>
        /// Karung = prisma oktagon sepanjang X. Penampang oktagon di bidang YZ: titik ke-k = (cos θ·d/2, sin θ·h/2),
        /// θ = 2πk/8 + π/8. Ujung kiri/kanan meruncing: cincin 70% di ±(L/2), cincin penuh di ±(L/2 − 0,12·L).
        /// </summary>
        private static void AddBag(MeshBuilder b, Vector3 center, float length, float height, float depth, Color color)
        {
            const int sides = 8;
            b.Flip = true; // cincin ditulis berlawanan arah jarum jam dari luar
            float[] xs = { -length * 0.5f, -length * 0.38f, length * 0.38f, length * 0.5f };
            float[] scales = { 0.62f, 1f, 1f, 0.62f };
            Vector3[,] rings = new Vector3[xs.Length, sides];
            for (int r = 0; r < xs.Length; r++)
            {
                for (int k = 0; k < sides; k++)
                {
                    float angle = (k + 0.5f) * Mathf.PI * 2f / sides;
                    rings[r, k] = center + new Vector3(xs[r], Mathf.Sin(angle) * height * 0.5f * scales[r], Mathf.Cos(angle) * depth * 0.5f * scales[r]);
                }
            }

            for (int r = 0; r < xs.Length - 1; r++)
            {
                for (int k = 0; k < sides; k++)
                {
                    int n = (k + 1) % sides;
                    b.Quad(rings[r, k], rings[r, n], rings[r + 1, n], rings[r + 1, k], color);
                }
            }

            // Tutup ujung (kipas oktagon).
            for (int k = 1; k < sides - 1; k++)
            {
                b.Tri(rings[0, 0], rings[0, k + 1], rings[0, k], color * 0.92f);
                b.Tri(rings[xs.Length - 1, 0], rings[xs.Length - 1, k], rings[xs.Length - 1, k + 1], color * 0.92f);
            }

            b.Flip = false;
        }

        /// <summary>Profil Jersey barrier (setengah penampang, simetris), diekstrusi sepanjang X.</summary>
        private static void BuildBarrier(MeshBuilder b, float width)
        {
            Color concrete = new Color(0.68f, 0.68f, 0.65f);
            Color stripe = new Color(0.95f, 0.6f, 0.1f);
            Vector2[] profile =
            {
                new Vector2(-0.42f, 0f), new Vector2(-0.42f, 0.08f), new Vector2(-0.3f, 0.3f), new Vector2(-0.16f, 0.85f),
                new Vector2(-0.12f, 0.95f), new Vector2(0.12f, 0.95f), new Vector2(0.16f, 0.85f), new Vector2(0.3f, 0.3f),
                new Vector2(0.42f, 0.08f), new Vector2(0.42f, 0f)
            };
            float half = width * 0.5f;
            b.Flip = true; // profil ditulis dari sisi −z naik ke +z (berlawanan arah sisi depan)
            for (int i = 0; i < profile.Length - 1; i++)
            {
                Vector3 a0 = new Vector3(-half, profile[i].y, profile[i].x);
                Vector3 a1 = new Vector3(-half, profile[i + 1].y, profile[i + 1].x);
                Vector3 c0 = new Vector3(half, profile[i].y, profile[i].x);
                Vector3 c1 = new Vector3(half, profile[i + 1].y, profile[i + 1].x);
                // Pita cat oranye di lereng bawah (segmen 1 dan 7); sisi tegak utama tetap beton.
                Color color = (i == 1 || i == 7) ? Color.Lerp(concrete, stripe, 0.8f) : concrete * (0.9f + 0.1f * profile[i].y);
                b.Quad(a0, c0, c1, a1, color);
            }

            for (int i = 1; i < profile.Length - 2; i++)
            {
                b.Tri(new Vector3(-half, profile[0].y, profile[0].x), new Vector3(-half, profile[i].y, profile[i].x), new Vector3(-half, profile[i + 1].y, profile[i + 1].x), concrete * 0.85f);
                b.Tri(new Vector3(half, profile[0].y, profile[0].x), new Vector3(half, profile[i + 1].y, profile[i + 1].x), new Vector3(half, profile[i].y, profile[i].x), concrete * 0.85f);
            }

            b.Flip = false;
        }

        private static void BuildWall(MeshBuilder b, float width)
        {
            Color concrete = new Color(0.6f, 0.6f, 0.58f);
            Color dark = new Color(0.45f, 0.45f, 0.44f);
            Color rust = new Color(0.48f, 0.28f, 0.18f);
            float half = width * 0.5f;
            // Panel dinding utama (atas sedikit bergerigi: dua kotak tinggi berbeda), pilar di kedua ujung.
            b.Box(new Vector3(-half * 0.45f, 0.9f, 0f), new Vector3(width * 0.55f, 1.8f, 0.32f), concrete);
            b.Box(new Vector3(half * 0.55f, 0.82f, 0f), new Vector3(width * 0.45f, 1.64f, 0.32f), concrete * 0.95f);
            b.Box(new Vector3(-half + 0.12f, 1.0f, 0f), new Vector3(0.26f, 2.0f, 0.46f), dark);
            b.Box(new Vector3(half - 0.12f, 0.95f, 0f), new Vector3(0.26f, 1.9f, 0.46f), dark);
            b.Box(new Vector3(0f, 0.06f, 0f), new Vector3(width, 0.12f, 0.5f), dark * 0.9f); // plint dasar
            // Besi beton mencuat dari bagian yang patah.
            for (int i = 0; i < 4; i++)
            {
                float x = half * 0.1f + i * 0.14f;
                float h = 0.18f + 0.12f * Hash(i + 3);
                b.Box(new Vector3(x, 1.64f + h * 0.5f, (i % 2 == 0 ? 0.06f : -0.06f)), new Vector3(0.035f, h, 0.035f), rust);
            }
        }

        /// <summary>Kontainer: sisi panjang bergelombang (profil zigzag), atap rata, ujung dengan 2 palang pintu.</summary>
        private static void BuildContainer(MeshBuilder b, float width, Color paint)
        {
            float half = width * 0.5f;
            float height = 1.95f;
            float depth = width * 0.62f;
            const int ridges = 8;
            b.Flip = true; // dinding bergelombang ditulis dari dalam
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * depth * 0.5f;
                for (int i = 0; i < ridges; i++)
                {
                    float x0 = -half + i * width / ridges;
                    float x1 = x0 + width / ridges * 0.5f;
                    float x2 = x0 + width / ridges;
                    float zOut = z + side * 0.05f;
                    Color c0 = paint * 0.92f;
                    Color c1 = paint;
                    // Lereng gelombang: dari bidang dasar keluar lalu kembali (dua quad per gelombang).
                    if (side > 0)
                    {
                        b.Quad(new Vector3(x0, 0f, z), new Vector3(x0, height, z), new Vector3(x1, height, zOut), new Vector3(x1, 0f, zOut), c0);
                        b.Quad(new Vector3(x1, 0f, zOut), new Vector3(x1, height, zOut), new Vector3(x2, height, z), new Vector3(x2, 0f, z), c1);
                    }
                    else
                    {
                        b.Quad(new Vector3(x1, 0f, zOut), new Vector3(x1, height, zOut), new Vector3(x0, height, z), new Vector3(x0, 0f, z), c0);
                        b.Quad(new Vector3(x2, 0f, z), new Vector3(x2, height, z), new Vector3(x1, height, zOut), new Vector3(x1, 0f, zOut), c1);
                    }
                }
            }

            b.Flip = false;

            // Atap & ujung.
            b.Quad(new Vector3(-half, height, -depth * 0.5f), new Vector3(-half, height, depth * 0.5f), new Vector3(half, height, depth * 0.5f),
                new Vector3(half, height, -depth * 0.5f), paint * 1.1f);
            b.Box(new Vector3(-half + 0.03f, height * 0.5f, 0f), new Vector3(0.06f, height, depth), paint * 0.8f);
            b.Box(new Vector3(half - 0.03f, height * 0.5f, 0f), new Vector3(0.06f, height, depth), paint * 0.8f);
            // Rangka sudut (lebih gelap) + palang pintu di ujung kanan.
            Color frame = paint * 0.55f;
            b.Box(new Vector3(0f, height - 0.05f, depth * 0.5f), new Vector3(width, 0.1f, 0.1f), frame);
            b.Box(new Vector3(0f, height - 0.05f, -depth * 0.5f), new Vector3(width, 0.1f, 0.1f), frame);
            b.Box(new Vector3(half + 0.02f, height * 0.5f, depth * 0.15f), new Vector3(0.04f, height * 0.9f, 0.04f), new Color(0.75f, 0.75f, 0.72f));
            b.Box(new Vector3(half + 0.02f, height * 0.5f, -depth * 0.15f), new Vector3(0.04f, height * 0.9f, 0.04f), new Color(0.75f, 0.75f, 0.72f));
        }

        /// <summary>
        /// Tong: cincin-cincin silinder 12 sisi dari bawah ke atas. Rusuk = cincin dengan radius +0,035 m.
        /// Strip peringatan = cincin di 0,62–0,78 m dengan warna selang-seling kuning/hitam per sisi.
        /// </summary>
        private static void BuildBarrel(MeshBuilder b)
        {
            const int sides = 12;
            const float r = 0.36f;
            Color body = new Color(0.72f, 0.12f, 0.08f);
            Color rib = new Color(0.55f, 0.08f, 0.06f);
            Color yellow = new Color(1f, 0.78f, 0.05f);
            Color black = new Color(0.08f, 0.08f, 0.08f);
            // (tinggi, radius, jenis warna) — 0 badan, 1 rusuk, 2 strip
            (float y, float radius, int tint)[] rings =
            {
                (0f, r * 0.96f, 0), (0.05f, r, 0), (0.3f, r, 0), (0.3f, r + 0.035f, 1), (0.36f, r + 0.035f, 1), (0.36f, r, 0),
                (0.62f, r, 2), (0.78f, r, 0), (0.8f, r + 0.035f, 1), (0.86f, r + 0.035f, 1), (0.86f, r, 0), (1.12f, r, 0), (1.16f, r * 0.96f, 0)
            };

            for (int i = 0; i < rings.Length - 1; i++)
            {
                for (int k = 0; k < sides; k++)
                {
                    float a0 = k * Mathf.PI * 2f / sides;
                    float a1 = (k + 1) * Mathf.PI * 2f / sides;
                    Vector3 p00 = new Vector3(Mathf.Cos(a0) * rings[i].radius, rings[i].y, Mathf.Sin(a0) * rings[i].radius);
                    Vector3 p01 = new Vector3(Mathf.Cos(a1) * rings[i].radius, rings[i].y, Mathf.Sin(a1) * rings[i].radius);
                    Vector3 p10 = new Vector3(Mathf.Cos(a0) * rings[i + 1].radius, rings[i + 1].y, Mathf.Sin(a0) * rings[i + 1].radius);
                    Vector3 p11 = new Vector3(Mathf.Cos(a1) * rings[i + 1].radius, rings[i + 1].y, Mathf.Sin(a1) * rings[i + 1].radius);
                    if (Mathf.Approximately(p00.y, p10.y) && Mathf.Approximately(rings[i].radius, rings[i + 1].radius))
                    {
                        continue; // cincin berimpit (tepi rusuk) → tidak ada luas
                    }

                    int tint = rings[i].tint;
                    Color color = tint == 1 ? rib : tint == 2 ? (k % 2 == 0 ? yellow : black) : body;
                    b.Quad(p00, p10, p11, p01, color);
                }
            }

            // Tutup atas sedikit cekung + lubang isi (kotak kecil).
            Vector3 top = new Vector3(0f, 1.13f, 0f);
            float topY = rings[rings.Length - 1].y;
            float topR = rings[rings.Length - 1].radius;
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * Mathf.PI * 2f / sides;
                float a1 = (k + 1) * Mathf.PI * 2f / sides;
                b.Tri(top, new Vector3(Mathf.Cos(a1) * topR, topY, Mathf.Sin(a1) * topR), new Vector3(Mathf.Cos(a0) * topR, topY, Mathf.Sin(a0) * topR), body * 0.85f);
            }

            b.Box(new Vector3(0.16f, 1.15f, 0f), new Vector3(0.1f, 0.05f, 0.1f), new Color(0.3f, 0.3f, 0.3f));
        }

        /// <summary>
        /// Batu: bola lintang 5 × bujur 8 dengan jitter radial deterministik (seed), dipipihkan di bawah dan
        /// diskalakan tinggi. Alas dipotong di y = 0 (titik di bawah lantai dinaikkan ke 0).
        /// </summary>
        private static void BuildRock(MeshBuilder b, float radius, float heightScale, float jitter, int seed, Color color)
        {
            const int lat = 5;
            const int lon = 8;
            Vector3[,] points = new Vector3[lat + 1, lon];
            for (int i = 0; i <= lat; i++)
            {
                float phi = Mathf.PI * i / lat; // 0 = puncak, π = dasar
                for (int j = 0; j < lon; j++)
                {
                    float theta = Mathf.PI * 2f * j / lon + (i % 2) * 0.3f;
                    float rr = radius * (1f + (Hash(seed + i * 31 + j * 7) - 0.5f) * 2f * jitter);
                    float y = Mathf.Cos(phi) * rr * heightScale + rr * heightScale * 0.75f;
                    points[i, j] = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta) * rr, Mathf.Max(0f, y), Mathf.Sin(phi) * Mathf.Sin(theta) * rr);
                }
            }

            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int n = (j + 1) % lon;
                    float shade = 0.82f + 0.18f * Hash(seed + i * 5 + j);
                    b.Quad(points[i, j], points[i, n], points[i + 1, n], points[i + 1, j], color * shade);
                }
            }
        }

        private static float Hash(int n)
        {
            unchecked
            {
                uint h = (uint)n * 2654435761u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                return (h & 0xFFFF) / 65535f;
            }
        }

        // ------------------------------------------------------------------
        // Pembangun mesh flat-shaded
        // ------------------------------------------------------------------

        /// <summary>Mengumpulkan segitiga dengan vertex tidak dibagi (normal per sisi) + vertex color.</summary>
        public sealed class MeshBuilder
        {
            private readonly List<Vector3> vertices = new List<Vector3>(512);
            private readonly List<Vector3> normals = new List<Vector3>(512);
            private readonly List<Color32> colors = new List<Color32>(512);
            private readonly List<int> triangles = new List<int>(768);

            /// <summary>
            /// Bila true, urutan b/c ditukar: untuk geometri yang lebih mudah ditulis berlawanan arah. Sisi depan Unity =
            /// arah Cross(b − a, c − a); normal flat dihitung dari urutan final sehingga cahaya selalu cocok dengan sisi depan.
            /// </summary>
            public bool Flip;

            /// <summary>Segitiga a-b-c searah jarum jam dilihat dari luar (sisi depan Unity).</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                if (Flip)
                {
                    Vector3 swap = b;
                    b = c;
                    c = swap;
                }

                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-10f)
                {
                    return; // degenerate
                }

                normal.Normalize();
                Color32 c32 = new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), 1f);
                int start = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                for (int i = 0; i < 3; i++)
                {
                    normals.Add(normal);
                    colors.Add(c32);
                    triangles.Add(start + i);
                }
            }

            /// <summary>Quad a-b-c-d (urutan keliling, searah jarum jam dari luar).</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
            {
                Tri(a, b, c, color);
                Tri(a, c, d, color);
            }

            /// <summary>Kotak sejajar sumbu (pusat, ukuran penuh), 12 segitiga.</summary>
            public void Box(Vector3 center, Vector3 size, Color color)
            {
                Vector3 h = size * 0.5f;
                Vector3 p000 = center + new Vector3(-h.x, -h.y, -h.z);
                Vector3 p001 = center + new Vector3(-h.x, -h.y, h.z);
                Vector3 p010 = center + new Vector3(-h.x, h.y, -h.z);
                Vector3 p011 = center + new Vector3(-h.x, h.y, h.z);
                Vector3 p100 = center + new Vector3(h.x, -h.y, -h.z);
                Vector3 p101 = center + new Vector3(h.x, -h.y, h.z);
                Vector3 p110 = center + new Vector3(h.x, h.y, -h.z);
                Vector3 p111 = center + new Vector3(h.x, h.y, h.z);
                Quad(p010, p011, p111, p110, color * 1.08f);  // atas
                Quad(p000, p100, p101, p001, color * 0.7f);   // bawah
                Quad(p000, p010, p110, p100, color);          // -z
                Quad(p101, p111, p011, p001, color);          // +z
                Quad(p001, p011, p010, p000, color * 0.92f);  // -x
                Quad(p100, p110, p111, p101, color * 0.92f);  // +x
            }

            public Mesh ToMesh(string name)
            {
                Mesh mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true); // tidak diubah lagi → buang salinan CPU (hemat RAM di HP)
                return mesh;
            }
        }
    }
}
