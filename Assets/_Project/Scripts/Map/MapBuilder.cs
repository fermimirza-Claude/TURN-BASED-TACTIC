using TurnBasedTactics.Visuals;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Grid;
using TurnBasedTactics.WorldObjects;
using UnityEngine;
using UnityEngine.Rendering;
#if TBT_URP
using UnityEngine.Rendering.Universal;
#endif

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Membangun peta prosedural di scene pertempuran (Tahap 18). Urutan eksekusi -55: setelah MissionBridge (-60)
    /// mengisi PendingRequest, sebelum LevelGrid (-50) & SquadSpawner (-50) membaca ukuran grid dan zona spawn.
    ///
    /// Langkah Awake:
    ///  1. MapGenerator → MapLayout (data murni, sudah divalidasi A*).
    ///  2. Sembunyikan level uji buatan tangan (legacyRoots).
    ///  3. Lantai = satu mesh, satu material (Tahap 20): tekstur detail biome (UV ruang dunia) × vertex color varian A/B/C
    ///     + variasi Perlin; decal permukaan (retakan/rumput/lendir/noda) = satu mesh alpha-clip.
    ///     Cover/barel/sarang = primitive ber-collider (layer Obstacle) + CoverObject (+ DestructibleCover / ExplosiveBarrel).
    ///     Prefab model biome dipasang sebagai visual saja.
    ///  4. LevelGrid.PendingLayout = layout (obstacle diisi dari data, tanpa physics scan), SquadSpawner.Zones = zona spawn.
    ///  5. Cahaya, ambient, kabut, warna langit sesuai waktu (+ penguat biome, _TBT_MinLightGlobal, _TBT_RimBoost);
    ///     kamera mulai di atas zona pemain.
    /// Tidak aktif bila tidak ada permintaan → Battle_Test tetap peta uji 10x10 (simulasi & tes lama tidak berubah).
    /// </summary>
    [DefaultExecutionOrder(-55)]
    public class MapBuilder : MonoBehaviour, ISpawnZones
    {
        public const string SessionKey = "TBT_ProcMap";
        public const string ComboSessionKey = "TBT_ProcMapCombo";

        /// <summary>Diisi MissionBridge / menu uji sebelum scene pertempuran dimuat.</summary>
        public static MapRequest PendingRequest { get; set; }

        /// <summary>Peta yang sedang aktif (null = peta uji buatan tangan).</summary>
        public static MapBuilder Current { get; private set; }

        [Header("Data")]
        [SerializeField] private MapChunkDefinition[] chunkLibrary = new MapChunkDefinition[0];
        [Tooltip("Urutan sesuai enum MapBiome: Haven, Wasteland, AlienNest, PlayerBase.")]
        [SerializeField] private BiomeThemeDefinition[] biomes = new BiomeThemeDefinition[0];
        [Tooltip("Siang, Senja, Malam.")]
        [SerializeField] private TimeOfDayDefinition[] timesOfDay = new TimeOfDayDefinition[0];

        [Header("Material peta (Tahap 20, aset agar varian shader ikut build)")]
        [Tooltip("M_MapFloor: TBT/Toon dengan Vertex Color menyala. _BaseMap diganti tekstur detail biome saat runtime.")]
        [SerializeField] private Material floorMaterial;
        [Tooltip("M_MapDecal: TBT/Toon dengan Vertex Color + Alpha Clip menyala. _BaseMap diganti atlas decal biome.")]
        [SerializeField] private Material decalMaterial;

        [Header("Tahap 20 Pass 2 — aset prosedural")]
        [Tooltip("Material prop low-poly: TBT/Toon dengan Use Vertex Color menyala, warna dasar putih. Kosong = primitive lama.")]
        [SerializeField] private Material propMaterial;
        [Tooltip("Ganti kotak/silinder cover, barel, batu & sarang dengan model prosedural (< 500 tris) bila biome tidak punya prefab.")]
        [SerializeField] private bool proceduralProps = true;
        [Tooltip("Tebing batu di sekeliling peta + dasar jurang gelap, agar peta tidak tampak melayang.")]
        [SerializeField] private bool buildCliffs = true;
        [SerializeField, Min(1f)] private float cliffDepth = 6f;

        [Header("Scene")]
        [SerializeField] private LevelGrid levelGrid;
        [SerializeField] private Light sun;
        [SerializeField] private Transform cameraRig;
        [SerializeField] private Renderer ground;
        [Tooltip("Objek peta uji (Obstacles, HalfCovers, Barrels) yang dimatikan saat peta prosedural aktif.")]
        [SerializeField] private GameObject[] legacyRoots = new GameObject[0];

        [Header("Uji")]
        [Tooltip("Selalu buat peta prosedural saat Play (tanpa menu/misi).")]
        [SerializeField] private bool alwaysGenerate;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MinLightGlobalId = Shader.PropertyToID("_TBT_MinLightGlobal");
        private static readonly int RimBoostId = Shader.PropertyToID("_TBT_RimBoost");

        private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        private readonly List<Material> ownedMaterials = new List<Material>(4);
        private readonly List<Mesh> ownedMeshes = new List<Mesh>(2);
        private readonly Dictionary<Color, Material> propMaterials = new Dictionary<Color, Material>();
        private readonly List<Vector4> coverBlobs = new List<Vector4>(128);
        private readonly List<GridPosition> playerTiles = new List<GridPosition>(32);
        private readonly List<GridPosition> enemyTiles = new List<GridPosition>(32);
        private MapLayout layout;
        private BiomeThemeDefinition biome;
        private ScriptableObject gradeProfile;
        private TimeOfDayDefinition timeOfDay;
        private Transform root;

        public MapLayout Layout => layout;
        public BiomeThemeDefinition Biome => biome;
        public TimeOfDayDefinition TimeOfDay => timeOfDay;
        public int SightRangeTiles => timeOfDay != null ? timeOfDay.SightRangeTiles : 12;
        public IReadOnlyList<GridPosition> PlayerTiles => playerTiles;
        public IReadOnlyList<GridPosition> EnemyTiles => enemyTiles;

        private void Awake()
        {
            MapRequest request = PendingRequest;
            PendingRequest = null;
#if UNITY_EDITOR
            if (request == null && UnityEditor.SessionState.GetBool(SessionKey, false))
            {
                UnityEditor.SessionState.SetBool(SessionKey, false); // sekali pakai
                request = new MapRequest { seed = System.Environment.TickCount };

                // Menu "Uji Peta: Biome & Waktu Berikutnya" memaksa kombinasi tertentu (indeks 0..11).
                int combo = UnityEditor.SessionState.GetInt(ComboSessionKey, -1);
                UnityEditor.SessionState.SetInt(ComboSessionKey, -1);
                if (combo >= 0)
                {
                    request.biome = combo % 4;     // 4 biome
                    request.timeOfDay = combo % 3; // 3 waktu; 4 dan 3 koprima → 12 kombinasi unik berurutan
                }
            }
#endif
            if (request == null && alwaysGenerate)
            {
                request = new MapRequest { seed = System.Environment.TickCount };
            }

            if (request == null || levelGrid == null || chunkLibrary.Length == 0)
            {
                // Tahap 20 Pass 4: peta uji buatan tangan (Play langsung, simulasi balancing) tetap memakai primitive
                // ber-collider yang sama (gameplay & hasil simulasi identik), tetapi tampilannya ikut model low-poly.
                SkinLegacyCovers();
                return;
            }

            System.Random pick = new System.Random(request.seed);
            biome = Pick(biomes, request.biome, pick);
            timeOfDay = Pick(timesOfDay, request.timeOfDay, pick);

            MapGenerationReport report = new MapGenerationReport();
            layout = MapGenerator.Generate(new MapGenerationSettings
            {
                seed = request.seed,
                chunkCount = request.chunkCount,
                chunkSize = request.chunkSize,
                biome = biome,
                library = chunkLibrary
            }, report);

            if (layout == null || !report.Valid)
            {
                Debug.LogError($"[Map] Gagal membuat peta (seed {request.seed}): {report.error}. Memakai peta uji.");
                layout = null;
                return;
            }

            Current = this;
            playerTiles.AddRange(layout.PlayerSpawnTiles);
            enemyTiles.AddRange(layout.EnemySpawnTiles);
            for (int i = 0; i < legacyRoots.Length; i++)
            {
                if (legacyRoots[i] != null)
                {
                    legacyRoots[i].SetActive(false);
                }
            }

            BuildScene();
            ApplyLighting();
            Physics.SyncTransforms();

            LevelGrid.PendingLayout = layout;
            SquadSpawner.Zones = this;

            Debug.Log($"[Map] Peta {layout.Width}x{layout.Height} ({layout.ChunkCount}x{layout.ChunkCount} chunk {layout.ChunkSize}), " +
                      $"biome {biome?.DisplayName}, {timeOfDay?.DisplayName} (pandang {SightRangeTiles} tile), seed {request.seed}, " +
                      $"percobaan {report.attempts}{(report.repaired ? " + perbaikan" : string.Empty)}, " +
                      $"jalur P→O {report.playerPathSteps} / E→O {report.enemyPathSteps} langkah.");
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
                SquadSpawner.Zones = null;

                // Global shader kembali netral agar scene lain (Geoscape, peta uji) tidak ikut terang/rim kuat.
                Shader.SetGlobalFloat(MinLightGlobalId, 0f);
                Shader.SetGlobalFloat(RimBoostId, 0f);
            }

            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] != null)
                {
                    Destroy(ownedMaterials[i]);
                }
            }

            if (gradeProfile != null)
            {
#if TBT_URP
                VolumeProfile profile = (VolumeProfile)gradeProfile;
                for (int i = 0; i < profile.components.Count; i++)
                {
                    Destroy(profile.components[i]);
                }
#endif
                Destroy(gradeProfile);
            }

            for (int i = 0; i < ownedMeshes.Count; i++)
            {
                if (ownedMeshes[i] != null)
                {
                    Destroy(ownedMeshes[i]);
                }
            }
        }

        private static T Pick<T>(T[] options, int index, System.Random random) where T : Object
        {
            if (options == null || options.Length == 0)
            {
                return null;
            }

            return index >= 0 && index < options.Length && options[index] != null ? options[index] : options[random.Next(options.Length)];
        }

        // ------------------------------------------------------------------
        // Bangun scene
        // ------------------------------------------------------------------

        private Vector3 TileToWorld(int x, int z)
        {
            return levelGrid.transform.position + new Vector3(x * levelGrid.CellSize, 0f, z * levelGrid.CellSize);
        }

        private void BuildScene()
        {
            root = new GameObject("ProcMap").transform;
            Transform covers = new GameObject("Covers").transform;
            covers.SetParent(root, false);
            Transform barrels = new GameObject("Barrels").transform;
            barrels.SetParent(root, false);

            BuildFloor();
            BuildDecals();
            float cell = levelGrid.CellSize;
            System.Random visualRandom = new System.Random(layout.Seed ^ 0x5bd1e995);

            for (int x = 0; x < layout.Width; x++)
            {
                for (int z = 0; z < layout.Height; z++)
                {
                    Vector3 tile = TileToWorld(x, z);
                    switch (layout.GetKind(x, z))
                    {
                        case TileKind.HalfCover:
                            CreateCover(covers, $"Half_{x}_{z}", PrimitiveType.Cube, tile + new Vector3(0f, 0.5f, 0f),
                                new Vector3(cell * 0.9f, 1f, cell * 0.9f), biome.HalfCoverColor, CoverType.Half, biome.DestructibleCover,
                                PickPrefab(biome.HalfCoverPrefabs, visualRandom),
                                new PropChoice(visualRandom.Next(3) == 0 ? ProceduralProps.Kind.Barrier : ProceduralProps.Kind.Sandbag,
                                    Color.white, LineYaw(x, z, visualRandom)));
                            break;
                        case TileKind.FullCover:
                            CreateCover(covers, $"Full_{x}_{z}", PrimitiveType.Cube, tile + new Vector3(0f, 1f, 0f),
                                new Vector3(cell * 0.9f, 2f, cell * 0.9f), biome.FullCoverColor, CoverType.Full, biome.DestructibleCover,
                                PickPrefab(biome.FullCoverPrefabs, visualRandom),
                                new PropChoice(PickFullCoverKind(visualRandom), Color.white, LineYaw(x, z, visualRandom)));
                            break;
                        case TileKind.Blocked:
                            CreateCover(covers, $"Rock_{x}_{z}", PrimitiveType.Cube, tile + new Vector3(0f, 1.2f, 0f),
                                new Vector3(cell * 0.98f, 2.4f, cell * 0.98f), biome.BlockedColor, CoverType.Full, false, null,
                                new PropChoice(ProceduralProps.Kind.Rock, biome.BlockedColor, (float)visualRandom.NextDouble() * 360f));
                            break;
                        case TileKind.Nest:
                            CreateCover(covers, $"Nest_{x}_{z}", PrimitiveType.Sphere, tile + new Vector3(0f, 1f, 0f),
                                new Vector3(cell * 0.85f, 2f, cell * 0.85f), biome.NestColor, CoverType.Full, true, biome.NestPrefab,
                                new PropChoice(ProceduralProps.Kind.NestPod, biome.NestColor, (float)visualRandom.NextDouble() * 360f));
                            break;
                        case TileKind.Barrel:
                            CreateBarrel(barrels, x, z, tile);
                            break;
                    }
                }
            }

            CreateObjectiveMarker();
            BuildCoverContactShadows();
            FitGround();
            BuildCliffs();
        }

        /// <summary>
        /// Tahap 20: lantai seluruh peta = 1 Mesh + 1 material → 1 draw call untuk 2.304 tile (48x48).
        ///
        /// Warna akhir piksel = tekstur detail biome (grayscale, UV ruang dunia) × vertex color, di mana
        ///   vertex color = warnaVarian[tile] × shade(sudut),
        ///   shade(sudut) = 1 + variasi × (2·Perlin(sudut·skala) − 1).
        /// - Varian A/B/C (dari MapLayout, sudah ber-noise) dipakai per TILE → tampak seperti ubin berbeda.
        /// - Shade dihitung di posisi SUDUT dunia (dibagi tetangga) → gradasi halus melintasi tile, bukan kotak-kotak.
        /// - UV = posisiDunia.xz / (cellSize × floorTilesPerTexture) → tekstur tileable menyambung mulus antar tile.
        /// Trade-off Android: vertex color + 1 tekstur 256 px (ASTC) jauh lebih hemat daripada 3 material / prefab per tile.
        /// Bila biome punya prefab lantai, tile diisi prefab lalu di-static-batch (jalur lama).
        /// </summary>
        private void BuildFloor()
        {
            int variants = Mathf.Max(1, biome.FloorVariantCount);
            if (biome.FloorPrefabs != null && biome.FloorPrefabs.Length > 0)
            {
                Transform floorRoot = new GameObject("FloorTiles").transform;
                floorRoot.SetParent(root, false);
                for (int x = 0; x < layout.Width; x++)
                {
                    for (int z = 0; z < layout.Height; z++)
                    {
                        GameObject prefab = biome.FloorPrefabs[layout.GetFloorVariant(x, z) % biome.FloorPrefabs.Length];
                        if (prefab != null)
                        {
                            Instantiate(prefab, TileToWorld(x, z), Quaternion.identity, floorRoot);
                        }
                    }
                }

                StaticBatchingUtility.Combine(floorRoot.gameObject);
                return;
            }

            float cell = levelGrid.CellSize;
            float half = cell * 0.5f;
            float uvScale = 1f / (cell * Mathf.Max(0.5f, biome.FloorTilesPerTexture));
            float variation = biome.FloorShadeVariation;
            float noiseScale = biome.FloorShadeScale;
            // Offset Perlin dari seed → peta berbeda punya pola gelap-terang berbeda (Perlin di koordinat bulat = 0,5 konstan,
            // jadi ditambah pecahan agar tidak jatuh tepat di titik lattice).
            float noiseOffsetX = (layout.Seed & 0xFFF) * 0.137f + 0.31f;
            float noiseOffsetZ = ((layout.Seed >> 12) & 0xFFF) * 0.173f + 0.57f;

            int tiles = layout.Width * layout.Height;
            Vector3[] vertices = new Vector3[tiles * 4];
            Vector3[] normals = new Vector3[tiles * 4];
            Vector2[] uvs = new Vector2[tiles * 4];
            Color32[] colors = new Color32[tiles * 4];
            int[] triangles = new int[tiles * 6];

            int vertex = 0;
            int index = 0;
            for (int x = 0; x < layout.Width; x++)
            {
                for (int z = 0; z < layout.Height; z++)
                {
                    Vector3 c = TileToWorld(x, z) + new Vector3(0f, 0.005f, 0f);
                    vertices[vertex + 0] = c + new Vector3(-half, 0f, -half);
                    vertices[vertex + 1] = c + new Vector3(-half, 0f, half);
                    vertices[vertex + 2] = c + new Vector3(half, 0f, half);
                    vertices[vertex + 3] = c + new Vector3(half, 0f, -half);

                    Color variant = biome.GetFloorColor(Mathf.Min(layout.GetFloorVariant(x, z), variants - 1));
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 p = vertices[vertex + k];
                        normals[vertex + k] = Vector3.up;
                        uvs[vertex + k] = new Vector2(p.x * uvScale, p.z * uvScale);

                        // Shade di sudut (posisi dunia dibagi cellSize → koordinat sudut grid, sama untuk tile tetangga).
                        float n = Mathf.PerlinNoise(p.x / cell * noiseScale + noiseOffsetX, p.z / cell * noiseScale + noiseOffsetZ);
                        float shade = 1f + variation * (n * 2f - 1f);
                        Color tinted = variant * shade;
                        tinted.a = 1f;
                        colors[vertex + k] = tinted;
                    }

                    triangles[index + 0] = vertex;
                    triangles[index + 1] = vertex + 1;
                    triangles[index + 2] = vertex + 2;
                    triangles[index + 3] = vertex;
                    triangles[index + 4] = vertex + 2;
                    triangles[index + 5] = vertex + 3;
                    vertex += 4;
                    index += 6;
                }
            }

            Mesh mesh = new Mesh { name = "ProcFloor", indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);

            GameObject floor = new GameObject("Floor");
            floor.transform.SetParent(root, false);
            floor.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = floor.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CreateTexturedMaterial(floorMaterial, biome.FloorDetail, "Map_Floor", false);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>
        /// Tahap 20: decal permukaan = quad kecil berputar acak di atas lantai, semuanya digabung ke SATU mesh
        /// (1 draw call, alpha clip). Jenis decal dipilih per biome dengan bobot (retakan/rumput/lendir/noda);
        /// UV menunjuk sel atlas 2x2: sel k → offset ((k mod 2)·0,5, (k div 2)·0,5), ukuran 0,5.
        /// Deterministik dari seed peta (peta yang sama = decal sama setelah resume).
        /// Dibanding URP Decal Projector: projector butuh depth/normal buffer + pass tambahan (mahal di GPU mobile);
        /// quad datar cukup karena lantai benar-benar datar.
        /// </summary>
        private void BuildDecals()
        {
            if (decalMaterial == null || biome.DecalAtlas == null || biome.DecalDensity <= 0f)
            {
                return;
            }

            Vector4 weights = biome.DecalWeights;
            float totalWeight = weights.x + weights.y + weights.z + weights.w;
            if (totalWeight <= 0f)
            {
                return;
            }

            System.Random random = new System.Random(layout.Seed ^ 0x2f6b3c1d);
            float cell = levelGrid.CellSize;
            Vector2 sizeRange = biome.DecalSize;

            // Hitung dulu jumlah decal agar array dibuat sekali (tanpa List yang tumbuh).
            int capacity = 0;
            for (int x = 0; x < layout.Width; x++)
            {
                for (int z = 0; z < layout.Height; z++)
                {
                    if (layout.IsWalkable(x, z))
                    {
                        capacity++;
                    }
                }
            }

            capacity = Mathf.CeilToInt(capacity * biome.DecalDensity) + 8;
            Vector3[] vertices = new Vector3[capacity * 4];
            Vector3[] normals = new Vector3[capacity * 4];
            Vector2[] uvs = new Vector2[capacity * 4];
            Color32[] colors = new Color32[capacity * 4];
            int count = 0;

            for (int x = 0; x < layout.Width && count < capacity; x++)
            {
                for (int z = 0; z < layout.Height && count < capacity; z++)
                {
                    if (!layout.IsWalkable(x, z) || random.NextDouble() >= biome.DecalDensity)
                    {
                        continue;
                    }

                    int kind = PickDecalKind(weights, totalWeight, (float)random.NextDouble());
                    float size = Mathf.Lerp(sizeRange.x, sizeRange.y, (float)random.NextDouble()) * cell * 0.5f;
                    float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                    float jitter = cell * 0.25f;
                    // Tiap decal sedikit lebih tinggi dari sebelumnya → decal yang tumpang tindih tidak z-fighting.
                    Vector3 center = TileToWorld(x, z) + new Vector3(
                        ((float)random.NextDouble() * 2f - 1f) * jitter,
                        0.011f + (count % 16) * 0.0004f,
                        ((float)random.NextDouble() * 2f - 1f) * jitter);

                    // Sudut quad diputar θ: (±s, ±s) → (s·cosθ − s·sinθ, s·sinθ + s·cosθ).
                    float cos = Mathf.Cos(angle) * size;
                    float sin = Mathf.Sin(angle) * size;
                    Vector3 axisX = new Vector3(cos, 0f, sin);
                    Vector3 axisZ = new Vector3(-sin, 0f, cos);
                    int v = count * 4;
                    vertices[v + 0] = center - axisX - axisZ;
                    vertices[v + 1] = center - axisX + axisZ;
                    vertices[v + 2] = center + axisX + axisZ;
                    vertices[v + 3] = center + axisX - axisZ;

                    // Sel atlas dengan inset kecil supaya mip map tidak "bocor" dari sel tetangga.
                    const float inset = 0.01f;
                    float u0 = (kind % 2) * 0.5f + inset;
                    float v0 = (kind / 2) * 0.5f + inset;
                    float u1 = u0 + 0.5f - inset * 2f;
                    float v1 = v0 + 0.5f - inset * 2f;
                    uvs[v + 0] = new Vector2(u0, v0);
                    uvs[v + 1] = new Vector2(u0, v1);
                    uvs[v + 2] = new Vector2(u1, v1);
                    uvs[v + 3] = new Vector2(u1, v0);

                    Color tint = biome.GetDecalColor(kind) * Mathf.Lerp(0.85f, 1.1f, (float)random.NextDouble());
                    tint.a = 1f;
                    Color32 tint32 = tint;
                    for (int k = 0; k < 4; k++)
                    {
                        normals[v + k] = Vector3.up;
                        colors[v + k] = tint32;
                    }

                    count++;
                }
            }

            if (count == 0)
            {
                return;
            }

            int[] triangles = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                int v = i * 4;
                int t = i * 6;
                triangles[t + 0] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }

            Mesh mesh = new Mesh { name = "ProcDecals", indexFormat = count * 4 > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            // Array berukuran kapasitas; hanya count*4 vertex pertama yang dipakai segitiga (sisa = titik nol tak terpakai).
            mesh.SetVertices(vertices, 0, count * 4);
            mesh.SetNormals(normals, 0, count * 4);
            mesh.SetUVs(0, uvs, 0, count * 4);
            mesh.SetColors(colors, 0, count * 4);
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);

            GameObject decals = new GameObject("FloorDecals");
            decals.transform.SetParent(root, false);
            decals.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = decals.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CreateTexturedMaterial(decalMaterial, biome.DecalAtlas, "Map_Decals", true);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static int PickDecalKind(Vector4 weights, float total, float roll)
        {
            float r = roll * total;
            if ((r -= weights.x) < 0f) return 0;
            if ((r -= weights.y) < 0f) return 1;
            if ((r -= weights.z) < 0f) return 2;
            return 3;
        }

        /// <summary>
        /// Salinan material aset (keyword shader ikut tersalin, jadi varian _VERTEX_COLOR/_ALPHATEST_ON yang ada di build
        /// tetap dipakai) dengan tekstur biome. Tanpa aset (scene belum di-setup Tahap 20) → material toon runtime
        /// dengan keyword dinyalakan (jalan di Editor; di build varian bisa saja terbuang → jalankan Setup Tahap 20).
        /// </summary>
        private Material CreateTexturedMaterial(Material template, Texture2D texture, string materialName, bool alphaClip)
        {
            Material material;
            if (template != null)
            {
                material = new Material(template) { name = materialName };
            }
            else
            {
                material = RenderShaders.CreateLit(Color.white, materialName);
                material.EnableKeyword("_VERTEX_COLOR");
                if (material.HasProperty("_UseVertexColor"))
                {
                    material.SetFloat("_UseVertexColor", 1f);
                }

                if (alphaClip)
                {
                    material.EnableKeyword("_ALPHATEST_ON");
                    if (material.HasProperty("_AlphaClip"))
                    {
                        material.SetFloat("_AlphaClip", 1f);
                    }

                    material.renderQueue = (int)RenderQueue.AlphaTest;
                }
            }

            if (texture != null && material.HasProperty(BaseMapId))
            {
                material.SetTexture(BaseMapId, texture);
                material.SetTextureScale(BaseMapId, Vector2.one);
                material.SetTextureOffset(BaseMapId, Vector2.zero);
            }

            ownedMaterials.Add(material);
            return material;
        }

        /// <summary>Pilihan model prosedural untuk satu tile (jenis, warna material, rotasi Y dalam derajat).</summary>
        private readonly struct PropChoice
        {
            public readonly ProceduralProps.Kind kind;
            public readonly Color tint;
            public readonly float yaw;

            public PropChoice(ProceduralProps.Kind kind, Color tint, float yaw)
            {
                this.kind = kind;
                this.tint = tint;
                this.yaw = yaw;
            }
        }

        private void CreateCover(Transform parent, string objectName, PrimitiveType primitive, Vector3 position, Vector3 scale, Color color,
            CoverType coverType, bool destructible, GameObject visualPrefab, PropChoice prop)
        {
            GameObject cover = GameObject.CreatePrimitive(primitive);
            cover.name = objectName;
            cover.layer = 7; // Obstacle
            cover.transform.SetParent(parent, false);
            cover.transform.position = position;
            cover.transform.localScale = scale;
            MeshRenderer renderer = cover.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetMaterial(color);
            cover.AddComponent<CoverObject>().SetCoverType(coverType);
            if (visualPrefab != null)
            {
                AttachVisual(cover, renderer, visualPrefab, position.y);
            }
            else
            {
                AttachProcedural(cover, renderer, prop, position.y);
            }

            coverBlobs.Add(new Vector4(position.x, 0f, position.z, Mathf.Max(scale.x, scale.z) * 1.35f));
            if (destructible)
            {
                cover.AddComponent<DestructibleCover>();
            }
        }

        private void CreateBarrel(Transform parent, int x, int z, Vector3 tile)
        {
            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = $"ExplosiveBarrel_{x}_{z}";
            barrel.layer = 7;
            barrel.transform.SetParent(parent, false);
            barrel.transform.position = tile + new Vector3(0f, 0.6f, 0f);
            barrel.transform.localScale = new Vector3(0.8f, 0.6f, 0.8f);
            MeshRenderer renderer = barrel.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetMaterial(biome.BarrelColor);
            barrel.AddComponent<CoverObject>().SetCoverType(CoverType.Half);
            if (biome.BarrelPrefab != null)
            {
                AttachVisual(barrel, renderer, biome.BarrelPrefab, 0.6f);
            }
            else
            {
                // Tong prosedural: rusuk + tutup + strip kuning-hitam (warnanya dari vertex color, bukan biome).
                AttachProcedural(barrel, renderer, new PropChoice(ProceduralProps.Kind.Barrel, Color.white, (x * 73 + z * 37) % 360), 0.6f);
            }

            coverBlobs.Add(new Vector4(barrel.transform.position.x, 0f, barrel.transform.position.z, 1.2f));
            barrel.AddComponent<ExplosiveBarrel>();
        }

        /// <summary>Model biome sebagai anak primitive (skala dinetralkan); collider model dibuang, primitive tidak digambar.</summary>
        private static void AttachVisual(GameObject host, Renderer hostRenderer, GameObject prefab, float hostHeight)
        {
            if (prefab == null)
            {
                return;
            }

            GameObject visual = Instantiate(prefab);
            visual.transform.position = host.transform.position - new Vector3(0f, hostHeight, 0f); // origin model di lantai
            visual.transform.SetParent(host.transform, true);
            Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Destroy(colliders[i]);
            }

            hostRenderer.enabled = false;
        }

        /// <summary>
        /// Tahap 20 Pass 2: model low-poly prosedural sebagai anak primitive. Collider & CoverObject tetap pada primitive
        /// (gameplay tidak berubah); renderer primitive dimatikan. Material host diganti material prop yang sama agar
        /// DestructibleCover membaca warna dasar yang benar (putih / tint biome) untuk efek gelap saat rusak.
        /// </summary>
        private void AttachProcedural(GameObject host, MeshRenderer hostRenderer, PropChoice prop, float hostHeight)
        {
            if (!proceduralProps || propMaterial == null)
            {
                return;
            }

            Material material = GetPropMaterial(prop.tint);
            hostRenderer.sharedMaterial = material;

            GameObject visual = new GameObject("Model");
            visual.layer = host.layer;
            // Origin model = tengah alas di lantai; rotasi hanya sumbu Y (skala X = Z pada host → aman dengan worldPositionStays).
            visual.transform.SetPositionAndRotation(host.transform.position - new Vector3(0f, hostHeight, 0f), Quaternion.Euler(0f, prop.yaw, 0f));
            visual.transform.SetParent(host.transform, true);
            visual.AddComponent<MeshFilter>().sharedMesh = ProceduralProps.Get(prop.kind, levelGrid.CellSize);
            MeshRenderer renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            hostRenderer.enabled = false;
        }

        /// <summary>Material prop per warna (putih = 1 material untuk hampir semua prop → batching maksimal).</summary>
        private Material GetPropMaterial(Color tint)
        {
            if (propMaterials.TryGetValue(tint, out Material material))
            {
                return material;
            }

            if (tint == Color.white)
            {
                material = propMaterial; // aset dipakai langsung (tidak diinstansiasi)
            }
            else
            {
                material = new Material(propMaterial) { name = $"Prop_{ColorUtility.ToHtmlStringRGB(tint)}", color = tint };
                // Batu & sarang: vertex color putih ber-shade, warna dari _BaseColor material.
                ownedMaterials.Add(material);
            }

            propMaterials[tint] = material;
            return material;
        }

        /// <summary>Kontainer (merah/teal) atau dinding beton; biome sarang/markas lebih sering dinding.</summary>
        private static ProceduralProps.Kind PickFullCoverKind(System.Random random)
        {
            int roll = random.Next(4);
            return roll == 0 ? ProceduralProps.Kind.ContainerRed : roll == 1 ? ProceduralProps.Kind.ContainerTeal : ProceduralProps.Kind.ConcreteWall;
        }

        /// <summary>
        /// Arah memanjang cover mengikuti tetangga: bila tile cover lain lebih banyak di utara/selatan daripada
        /// timur/barat, model diputar 90° → deretan karung/dinding tampak menyambung, bukan acak. Plus 0/180° acak.
        /// </summary>
        private float LineYaw(int x, int z, System.Random random)
        {
            int horizontal = (IsCoverTile(x - 1, z) ? 1 : 0) + (IsCoverTile(x + 1, z) ? 1 : 0);
            int vertical = (IsCoverTile(x, z - 1) ? 1 : 0) + (IsCoverTile(x, z + 1) ? 1 : 0);
            float yaw = vertical > horizontal ? 90f : 0f;
            return yaw + (random.Next(2) == 0 ? 0f : 180f);
        }

        private bool IsCoverTile(int x, int z)
        {
            if (x < 0 || z < 0 || x >= layout.Width || z >= layout.Height)
            {
                return false;
            }

            TileKind kind = layout.GetKind(x, z);
            return kind == TileKind.HalfCover || kind == TileKind.FullCover;
        }

        /// <summary>
        /// Peta uji Battle_Test: setiap CoverObject primitive (kubus/silinder) diberi model prosedural yang
        /// diskalakan ke ukuran kotak aslinya (bounds renderer), sehingga bentuk/ukuran hitbox tidak berubah.
        /// Jenis model: ExplosiveBarrel → tong; Half → karung pasir/barrier; Full → dinding/kontainer.
        /// </summary>
        private void SkinLegacyCovers()
        {
            if (!proceduralProps || propMaterial == null)
            {
                return;
            }

#if UNITY_6000_6_OR_NEWER
            CoverObject[] covers = FindObjectsByType<CoverObject>(FindObjectsInactive.Exclude);
#else
            CoverObject[] covers = FindObjectsByType<CoverObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
#endif
            System.Random random = new System.Random(12345); // deterministik: tampilan peta uji selalu sama
            List<Vector4> blobs = new List<Vector4>(covers.Length);
            int skinned = 0;
            for (int i = 0; i < covers.Length; i++)
            {
                CoverObject cover = covers[i];
                MeshRenderer hostRenderer = cover.GetComponent<MeshRenderer>();
                MeshFilter filter = cover.GetComponent<MeshFilter>();
                if (hostRenderer == null || filter == null || !hostRenderer.enabled || cover.transform.Find("Model") != null)
                {
                    continue; // sudah punya model / bukan primitive
                }

                Bounds bounds = hostRenderer.bounds;
                ProceduralProps.Kind kind;
                if (cover.GetComponent<ExplosiveBarrel>() != null)
                {
                    kind = ProceduralProps.Kind.Barrel;
                }
                else if (cover.CoverType == CoverType.Full)
                {
                    kind = PickFullCoverKind(random);
                }
                else
                {
                    kind = random.Next(3) == 0 ? ProceduralProps.Kind.Barrier : ProceduralProps.Kind.Sandbag;
                }

                Mesh mesh = ProceduralProps.Get(kind, levelGrid != null ? levelGrid.CellSize : 2f);
                Vector3 meshSize = mesh.bounds.size;
                // Model memanjang di sumbu X. Bila kotak asli lebih panjang di Z, putar 90°.
                bool alongZ = bounds.size.z > bounds.size.x * 1.15f;
                float targetX = alongZ ? bounds.size.z : bounds.size.x;
                float targetZ = alongZ ? bounds.size.x : bounds.size.z;

                GameObject visual = new GameObject("Model");
                visual.layer = cover.gameObject.layer;
                visual.transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z),
                    Quaternion.Euler(0f, alongZ ? 90f : 0f, 0f));
                visual.transform.localScale = new Vector3(
                    targetX / Mathf.Max(0.01f, meshSize.x),
                    bounds.size.y / Mathf.Max(0.01f, meshSize.y),
                    targetZ / Mathf.Max(0.01f, meshSize.z));
                visual.transform.SetParent(cover.transform, true);
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = propMaterial;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

                // Warna dasar DestructibleCover dibaca dari renderer pertama (host) → putih agar tint rusak benar.
                hostRenderer.sharedMaterial = propMaterial;
                hostRenderer.enabled = false;
                blobs.Add(new Vector4(bounds.center.x, 0f, bounds.center.z, Mathf.Max(bounds.size.x, bounds.size.z) * 1.3f));
                skinned++;
            }

            if (blobs.Count > 0)
            {
                Mesh shadowMesh = ContactShadow.BuildCombined(blobs, levelGrid != null ? levelGrid.transform.position.y : 0f);
                ownedMeshes.Add(shadowMesh);
                ContactShadow.CreateCombinedRenderer(transform, shadowMesh);
            }

            Debug.Log($"[Map] Peta uji: {skinned} cover/tong primitive diberi model low-poly.");
        }

        /// <summary>Semua bayangan kontak cover/barel/batu → 1 mesh, 1 draw call.</summary>
        private void BuildCoverContactShadows()
        {
            if (coverBlobs.Count == 0)
            {
                return;
            }

            Mesh mesh = ContactShadow.BuildCombined(coverBlobs, levelGrid.transform.position.y);
            ownedMeshes.Add(mesh);
            ContactShadow.CreateCombinedRenderer(root, mesh);
        }

        /// <summary>
        /// Tebing di sekeliling peta. Keliling persegi panjang peta (tepi luar tile) dijalani titik per titik dengan
        /// normal keluar n (di sudut: normal diagonal, sehingga loop menutup tanpa celah). Tiap titik p menghasilkan
        /// "cincin" profil tebing:
        ///   p (y = 0, tepi lantai) → bibir p + n·0,5 (y = +0,15..0,45, batu menyembul) →
        ///   p + n·(0,8 + j₁) (y = −0,35·D) → p + n·(1,4 + j₂) (y = −D),  D = cliffDepth, j = jitter deterministik.
        /// Titik berurutan disambung quad flat-shaded (normal per sisi → tampak pahatan batu low-poly).
        /// Tanpa collider: murni visual, tidak mempengaruhi LoS/peluru/grid.
        /// </summary>
        private void BuildCliffs()
        {
            if (!buildCliffs || propMaterial == null)
            {
                return;
            }

            float cell = levelGrid.CellSize;
            Vector3 min = TileToWorld(0, 0) - new Vector3(cell * 0.5f, 0f, cell * 0.5f);
            Vector3 max = TileToWorld(layout.Width - 1, layout.Height - 1) + new Vector3(cell * 0.5f, 0f, cell * 0.5f);
            float floorY = levelGrid.transform.position.y;
            const float step = 1.25f;

            // Kumpulkan titik keliling searah jarum jam dilihat dari atas: kiri-bawah → kiri-atas → kanan-atas → kanan-bawah.
            List<Vector3> points = new List<Vector3>(256);
            List<Vector3> normals = new List<Vector3>(256);
            Vector3[] corners = { new Vector3(min.x, floorY, min.z), new Vector3(min.x, floorY, max.z), new Vector3(max.x, floorY, max.z), new Vector3(max.x, floorY, min.z) };
            Vector3[] sideNormals = { Vector3.left, Vector3.forward, Vector3.right, Vector3.back };
            for (int side = 0; side < 4; side++)
            {
                Vector3 a = corners[side];
                Vector3 b = corners[(side + 1) % 4];
                // Sudut: normal diagonal (rata-rata normal dua sisi yang bertemu).
                points.Add(a);
                normals.Add((sideNormals[side] + sideNormals[(side + 3) % 4]).normalized);
                int segments = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / step));
                for (int i = 1; i < segments; i++)
                {
                    points.Add(Vector3.Lerp(a, b, (float)i / segments));
                    normals.Add(sideNormals[side]);
                }
            }

            Color rock = biome != null ? biome.BlockedColor : new Color(0.4f, 0.38f, 0.35f);
            Color lip = rock * 1.05f;
            Color face = rock * 0.8f;
            Color deep = rock * 0.45f;
            int count = points.Count;
            Vector3[,] ring = new Vector3[count, 4];
            int seed = layout.Seed;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = points[i];
                Vector3 n = normals[i];
                float j1 = Jitter(seed, i, 1) * 0.35f;
                float j2 = Jitter(seed, i, 2) * 0.6f;
                float lipHeight = 0.15f + 0.3f * (Jitter(seed, i, 3) * 0.5f + 0.5f);
                ring[i, 0] = p;
                ring[i, 1] = p + n * 0.5f + Vector3.up * lipHeight;
                ring[i, 2] = p + n * (0.8f + j1) + Vector3.down * (cliffDepth * 0.35f);
                ring[i, 3] = p + n * (1.4f + j2) + Vector3.down * cliffDepth;
            }

            // Urutan (i, next) di loop searah jarum jam menghasilkan Cross(b − a, c − a) mengarah ke dalam/bawah → dibalik.
            ProceduralProps.MeshBuilder builder = new ProceduralProps.MeshBuilder { Flip = true };
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                builder.Quad(ring[i, 0], ring[next, 0], ring[next, 1], ring[i, 1], lip);
                builder.Quad(ring[i, 1], ring[next, 1], ring[next, 2], ring[i, 2], face);
                builder.Quad(ring[i, 2], ring[next, 2], ring[next, 3], ring[i, 3], deep);
            }

            Mesh mesh = builder.ToMesh("MapCliffs");
            ownedMeshes.Add(mesh);
            GameObject cliffs = new GameObject("Cliffs");
            cliffs.transform.SetParent(root, false);
            cliffs.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = cliffs.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = propMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off; // tebing di luar area main: bayangannya tidak berguna
            renderer.lightProbeUsage = LightProbeUsage.Off;

            // Dasar jurang: plane gelap jauh di bawah (tanpa collider), kabut waktu membuatnya memudar.
            GameObject abyss = GameObject.CreatePrimitive(PrimitiveType.Plane);
            abyss.name = "AbyssFloor";
            Destroy(abyss.GetComponent<Collider>());
            abyss.transform.SetParent(root, false);
            Vector3 center = (min + max) * 0.5f;
            abyss.transform.position = new Vector3(center.x, floorY - cliffDepth - 0.05f, center.z);
            abyss.transform.localScale = new Vector3((max.x - min.x + 120f) / 10f, 1f, (max.z - min.z + 120f) / 10f);
            MeshRenderer abyssRenderer = abyss.GetComponent<MeshRenderer>();
            abyssRenderer.sharedMaterial = GetMaterial(deep * 0.6f);
            abyssRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static float Jitter(int seed, int index, int channel)
        {
            unchecked
            {
                uint h = (uint)(seed * 73856093 ^ index * 19349663 ^ channel * 83492791);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFF) / 32767.5f - 1f; // −1..1
            }
        }

        private static GameObject PickPrefab(GameObject[] prefabs, System.Random random)
        {
            return prefabs == null || prefabs.Length == 0 ? null : prefabs[random.Next(prefabs.Length)];
        }

        private void CreateObjectiveMarker()
        {
            if (layout.ObjectiveTiles.Count == 0)
            {
                return;
            }

            GridPosition objective = layout.ObjectiveTiles[0];
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.name = "ObjectiveBeacon";
            Destroy(beacon.GetComponent<Collider>()); // hiasan: tidak menghalangi peluru / grid
            beacon.transform.SetParent(root, false);
            beacon.transform.position = TileToWorld(objective.x, objective.z) + new Vector3(0f, 0.04f, 0f);
            beacon.transform.localScale = new Vector3(1.6f, 0.03f, 1.6f);
            beacon.GetComponent<MeshRenderer>().sharedMaterial = GetMaterial(new Color(1f, 0.85f, 0.2f));
        }

        private void FitGround()
        {
            if (ground == null)
            {
                return;
            }

            Vector3 center = (TileToWorld(0, 0) + TileToWorld(layout.Width - 1, layout.Height - 1)) * 0.5f;
            // Dengan tebing (Pass 2): plane Ground hanya seluas peta (collider-nya tetap menahan peluru meleset di
            // atas lantai) dan tidak digambar — lantai mesh menutupinya; di luar peta terlihat tebing + jurang.
            bool cliffs = buildCliffs && propMaterial != null;
            float margin = cliffs ? 0f : 20f;
            ground.enabled = !cliffs;
            ground.transform.position = new Vector3(center.x, ground.transform.position.y, center.z);
            ground.transform.localScale = new Vector3((layout.Width * levelGrid.CellSize + margin) / 10f, 1f,
                (layout.Height * levelGrid.CellSize + margin) / 10f);
            ground.sharedMaterial = GetMaterial(biome.GroundColor);
        }

        // ------------------------------------------------------------------
        // Cahaya & kamera
        // ------------------------------------------------------------------

        private void ApplyLighting()
        {
            if (timeOfDay == null)
            {
                return;
            }

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(timeOfDay.SunEuler);
                sun.color = timeOfDay.SunColor;
                sun.intensity = timeOfDay.SunIntensity;
                sun.shadowStrength = timeOfDay.ShadowStrength;
            }

            RenderSettings.ambientMode = AmbientMode.Flat;
            // Tahap 20: biome gelap (Wasteland, Sarang) menambah ambient; batas bawah cahaya = maks(waktu, biome).
            Color ambient = timeOfDay.AmbientColor + (biome != null ? biome.AmbientBoost : Color.black);
            RenderSettings.ambientLight = ambient;
            float minLight = Mathf.Max(timeOfDay.MinLight, biome != null ? biome.MinLight : 0f);
            Shader.SetGlobalFloat(MinLightGlobalId, minLight);
            Shader.SetGlobalFloat(RimBoostId, timeOfDay.RimBoost);
            RenderSettings.fog = timeOfDay.Fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = timeOfDay.FogColor;
            RenderSettings.fogDensity = timeOfDay.FogDensity;

            ApplyColorGrading();

            Camera main = Camera.main;
            if (main != null)
            {
                main.clearFlags = CameraClearFlags.SolidColor;
                main.backgroundColor = timeOfDay.BackgroundColor;
            }

            // Kamera mulai di atas pusat zona pemain (CameraController membaca posisi rig di Awake-nya, urutan 0).
            if (cameraRig != null && playerTiles.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < playerTiles.Count; i++)
                {
                    sum += TileToWorld(playerTiles[i].x, playerTiles[i].z);
                }

                Vector3 focus = sum / playerTiles.Count;
                cameraRig.position = new Vector3(focus.x, cameraRig.position.y, focus.z);
            }
        }

        /// <summary>
        /// Tahap 20 Pass 2: color grading per biome. Volume global kedua (prioritas 5) dengan profil runtime berisi
        /// Color Adjustments saja → menimpa nilai profil dasar TBT_PostFX tanpa mengubah file asetnya.
        /// Biaya GPU nol tambahan: Color Adjustments dipanggang ke LUT grading yang sudah dipakai tonemapping ACES.
        /// </summary>
        private void ApplyColorGrading()
        {
#if TBT_URP
            if (biome == null)
            {
                return;
            }

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = $"BiomeGrade_{biome.DisplayName}";
            ColorAdjustments adjustments = profile.Add<ColorAdjustments>(true);
            adjustments.colorFilter.Override(biome.GradeFilter);
            adjustments.saturation.Override(biome.GradeSaturation);
            adjustments.contrast.Override(biome.GradeContrast);
            adjustments.postExposure.Override(biome.GradeExposure);
            gradeProfile = profile;

            GameObject go = new GameObject("BiomeGrade Volume");
            go.transform.SetParent(root != null ? root : transform, false);
            Volume volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 5f;
            volume.sharedProfile = profile;
#endif
        }

        private Material GetMaterial(Color color)
        {
            if (materials.TryGetValue(color, out Material material))
            {
                return material;
            }

            material = RenderShaders.CreateLit(color, $"Map_{ColorUtility.ToHtmlStringRGB(color)}");
            materials[color] = material;
            return material;
        }
    }
}
