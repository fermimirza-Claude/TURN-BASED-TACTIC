using TurnBasedTactics.Visuals;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Grid;
using TurnBasedTactics.WorldObjects;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Membangun peta prosedural di scene pertempuran (Tahap 18). Urutan eksekusi -55: setelah MissionBridge (-60)
    /// mengisi PendingRequest, sebelum LevelGrid (-50) & SquadSpawner (-50) membaca ukuran grid dan zona spawn.
    ///
    /// Langkah Awake:
    ///  1. MapGenerator → MapLayout (data murni, sudah divalidasi A*).
    ///  2. Sembunyikan level uji buatan tangan (legacyRoots).
    ///  3. Lantai = satu mesh dengan 3 submesh (varian A/B/C), cover/barel/sarang = primitive ber-collider (layer Obstacle)
    ///     + CoverObject (+ DestructibleCover / ExplosiveBarrel). Prefab model biome dipasang sebagai visual saja.
    ///  4. LevelGrid.PendingLayout = layout (obstacle diisi dari data, tanpa physics scan), SquadSpawner.Zones = zona spawn.
    ///  5. Cahaya, ambient, kabut, warna langit sesuai waktu; kamera mulai di atas zona pemain.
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

        private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        private readonly List<GridPosition> playerTiles = new List<GridPosition>(32);
        private readonly List<GridPosition> enemyTiles = new List<GridPosition>(32);
        private MapLayout layout;
        private BiomeThemeDefinition biome;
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
                                PickPrefab(biome.HalfCoverPrefabs, visualRandom));
                            break;
                        case TileKind.FullCover:
                            CreateCover(covers, $"Full_{x}_{z}", PrimitiveType.Cube, tile + new Vector3(0f, 1f, 0f),
                                new Vector3(cell * 0.9f, 2f, cell * 0.9f), biome.FullCoverColor, CoverType.Full, biome.DestructibleCover,
                                PickPrefab(biome.FullCoverPrefabs, visualRandom));
                            break;
                        case TileKind.Blocked:
                            CreateCover(covers, $"Rock_{x}_{z}", PrimitiveType.Cube, tile + new Vector3(0f, 1.2f, 0f),
                                new Vector3(cell * 0.98f, 2.4f, cell * 0.98f), biome.BlockedColor, CoverType.Full, false, null);
                            break;
                        case TileKind.Nest:
                            CreateCover(covers, $"Nest_{x}_{z}", PrimitiveType.Sphere, tile + new Vector3(0f, 1f, 0f),
                                new Vector3(cell * 0.85f, 2f, cell * 0.85f), biome.NestColor, CoverType.Full, true, biome.NestPrefab);
                            break;
                        case TileKind.Barrel:
                            CreateBarrel(barrels, x, z, tile);
                            break;
                    }
                }
            }

            CreateObjectiveMarker();
            FitGround();
        }

        /// <summary>
        /// Lantai seluruh peta = 1 Mesh, 3 submesh (satu per varian warna) → 3 draw call untuk 2.304 tile.
        /// Tanpa prefab lantai; bila biome punya prefab lantai, tile diisi prefab lalu di-static-batch.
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

            float half = levelGrid.CellSize * 0.5f;
            int tiles = layout.Width * layout.Height;
            Vector3[] vertices = new Vector3[tiles * 4];
            Vector3[] normals = new Vector3[tiles * 4];
            List<int>[] triangles = new List<int>[variants];
            for (int v = 0; v < variants; v++)
            {
                triangles[v] = new List<int>(tiles * 6 / variants + 6);
            }

            int vertex = 0;
            for (int x = 0; x < layout.Width; x++)
            {
                for (int z = 0; z < layout.Height; z++)
                {
                    Vector3 c = TileToWorld(x, z) + new Vector3(0f, 0.005f, 0f);
                    vertices[vertex + 0] = c + new Vector3(-half, 0f, -half);
                    vertices[vertex + 1] = c + new Vector3(-half, 0f, half);
                    vertices[vertex + 2] = c + new Vector3(half, 0f, half);
                    vertices[vertex + 3] = c + new Vector3(half, 0f, -half);
                    normals[vertex] = normals[vertex + 1] = normals[vertex + 2] = normals[vertex + 3] = Vector3.up;

                    List<int> list = triangles[Mathf.Min(layout.GetFloorVariant(x, z), variants - 1)];
                    list.Add(vertex);
                    list.Add(vertex + 1);
                    list.Add(vertex + 2);
                    list.Add(vertex);
                    list.Add(vertex + 2);
                    list.Add(vertex + 3);
                    vertex += 4;
                }
            }

            Mesh mesh = new Mesh { name = "ProcFloor", indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.subMeshCount = variants;
            Material[] floorMaterials = new Material[variants];
            for (int v = 0; v < variants; v++)
            {
                mesh.SetTriangles(triangles[v], v);
                floorMaterials[v] = GetMaterial(biome.GetFloorColor(v));
            }

            mesh.RecalculateBounds();
            GameObject floor = new GameObject("Floor");
            floor.transform.SetParent(root, false);
            floor.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = floor.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = floorMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void CreateCover(Transform parent, string objectName, PrimitiveType primitive, Vector3 position, Vector3 scale, Color color,
            CoverType coverType, bool destructible, GameObject visualPrefab)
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
            AttachVisual(cover, renderer, visualPrefab, position.y);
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
            AttachVisual(barrel, renderer, biome.BarrelPrefab, 0.6f);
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
            float margin = 20f;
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
            RenderSettings.ambientLight = timeOfDay.AmbientColor;
            RenderSettings.fog = timeOfDay.Fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = timeOfDay.FogColor;
            RenderSettings.fogDensity = timeOfDay.FogDensity;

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
