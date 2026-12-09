using System.Collections.Generic;
using System.IO;
using System.Text;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 18 — peta prosedural:
    ///  - 12 chunk 10x10 buatan tangan (2 PlayerSpawn, 2 EnemySpawn, 2 Objective, 6 TacticalFiller) + versi 12x12
    ///    (dua baris & kolom lantai disisipkan di tengah) → peta 30x30, 36x36, 40x40, 48x48.
    ///  - 4 BiomeTheme (Haven, Wasteland, Sarang Alien, Markas) + 3 TimeOfDay (Siang, Senja, Malam berkabut).
    ///  - Battle_Test: MapBuilder, FogOfWarSystem, SelectionCameraFocus.
    /// Menu: "Uji Peta Prosedural" (Play dengan peta acak), "Validasi 10 Peta" (Logs/MapValidation.txt).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage18MapSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage18_done";
        private const string AutoRunSessionKey = "TBT_Stage18SetupAutoRunChecked";
        private const string MapFolder = "Assets/_Project/ScriptableObjects/Map";
        private const string ChunkFolder = MapFolder + "/Chunks";
        private const string ReportPath = "Logs/MapValidation.txt";

        private static readonly (string name, ChunkType type, string[] rows)[] Chunks =
        {
            ("CHK_PlayerSpawn_A", ChunkType.PlayerSpawn, new[] { "..........", "..h....h..", "..........", ".F..b...F.", "..........", "..PPPPPP..", "..PPPPPP..", "..........", ".h......h.", ".........." }),
            ("CHK_PlayerSpawn_B", ChunkType.PlayerSpawn, new[] { "..........", ".FF....FF.", "..........", "...h..h...", ".PPP..PPP.", ".PPP..PPP.", "..........", "....##....", "..........", ".........." }),
            ("CHK_EnemySpawn_A", ChunkType.EnemySpawn, new[] { "..........", ".EEEEEEEE.", ".E......E.", "..........", "..h.FF.h..", "..........", "...b..b...", "..........", ".F......F.", ".........." }),
            ("CHK_EnemySpawn_B", ChunkType.EnemySpawn, new[] { "..........", "..EEEEEE..", "..EEEEEE..", "..........", ".h.####.h.", "..........", "..F....F..", "..........", "....hh....", ".........." }),
            ("CHK_Objective_A", ChunkType.Objective, new[] { "..........", "..h....h..", ".F......F.", "....OO....", "...hOOh...", "....OO....", ".F......F.", "..h....h..", "..........", ".........." }),
            ("CHK_Objective_B", ChunkType.Objective, new[] { "..........", ".##....##.", ".#......#.", "...b..b...", "....OO....", "....OO....", "...h..h...", ".#......#.", ".##....##.", ".........." }),
            ("CHK_Filler_Ruins", ChunkType.TacticalFiller, new[] { "..........", ".FFF..h...", ".F........", ".F..h..b..", "......FF..", "..h...F...", "..........", ".b..FF..h.", "....F.....", ".........." }),
            ("CHK_Filler_Field", ChunkType.TacticalFiller, new[] { "..........", "..hh...hh.", "..........", ".....b....", ".hh.....h.", "........h.", "...hh.....", "..........", ".h....hh..", ".........." }),
            ("CHK_Filler_Rocks", ChunkType.TacticalFiller, new[] { "..........", "..##......", ".###...h..", "..#.......", ".......##.", "...h..###.", "........#.", "..b.......", "..hh...F..", ".........." }),
            ("CHK_Filler_Walls", ChunkType.TacticalFiller, new[] { "..........", ".FFFF.FFF.", "..........", "..h....h..", "....b.....", "..........", "..h....h..", "..........", ".FFF.FFFF.", ".........." }),
            ("CHK_Filler_Scatter", ChunkType.TacticalFiller, new[] { "..........", ".h...F..h.", "....F.....", "..b....h..", ".......F..", ".F.h......", "......b...", "..F....h..", ".h...F....", ".........." }),
            ("CHK_Filler_Growth", ChunkType.TacticalFiller, new[] { "..........", "...n......", "..nn...h..", "......n...", ".h........", "....n..nn.", "........n.", "..h.......", ".n....h...", ".........." }),
        };

        static Stage18MapSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath) && File.Exists(Stage1SceneSetup.ScenePath))
                {
                    Build();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 18 (Peta Prosedural)")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            CreateAssets(out List<MapChunkDefinition> library, out BiomeThemeDefinition[] biomes, out TimeOfDayDefinition[] times);
            AssetDatabase.SaveAssets();

            // Catat path SEBELUM OpenScene: setelah scene diganti, referensi SO di memori bisa menjadi
            // "fake null" sehingga GetAssetPath-nya kosong (bug: chunkLibrary terisi null semua).
            string[] libraryPaths = PathsOf(library);
            string[] biomePaths = PathsOf(biomes);
            string[] timePaths = PathsOf(times);

            Scene battle = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            // OpenScene(Single) membuang referensi SO di memori → muat ulang dari path.
            ReloadAll(library, libraryPaths);
            ReloadAll(biomes, biomePaths);
            ReloadAll(times, timePaths);

            LevelGrid grid = null;
            CameraController cameraController = null;
            Light sun = null;
            MapBuilder builder = null;
            FogOfWarSystem fog = null;
            SelectionCameraFocus focus = null;
            Renderer ground = null;
            List<GameObject> legacy = new List<GameObject>(3);
            foreach (GameObject root in battle.GetRootGameObjects())
            {
                grid = grid != null ? grid : root.GetComponentInChildren<LevelGrid>(true);
                cameraController = cameraController != null ? cameraController : root.GetComponentInChildren<CameraController>(true);
                builder = builder != null ? builder : root.GetComponentInChildren<MapBuilder>(true);
                fog = fog != null ? fog : root.GetComponentInChildren<FogOfWarSystem>(true);
                focus = focus != null ? focus : root.GetComponentInChildren<SelectionCameraFocus>(true);
                Light light = root.GetComponent<Light>();
                if (light != null && light.type == LightType.Directional)
                {
                    sun = light;
                }

                if (root.name == "Ground")
                {
                    ground = root.GetComponent<Renderer>();
                }

                if (root.name == "Obstacles" || root.name == "HalfCovers" || root.name == "Barrels")
                {
                    legacy.Add(root);
                }
            }

            if (grid == null)
            {
                Debug.LogError("[Stage18] LevelGrid tidak ditemukan di Battle_Test.");
                return;
            }

            if (builder == null)
            {
                builder = new GameObject("MapBuilder").AddComponent<MapBuilder>();
            }

            SerializedObject so = new SerializedObject(builder);
            SetArray(so.FindProperty("chunkLibrary"), library.ToArray());
            SetArray(so.FindProperty("biomes"), biomes);
            SetArray(so.FindProperty("timesOfDay"), times);
            so.FindProperty("levelGrid").objectReferenceValue = grid;
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("cameraRig").objectReferenceValue = cameraController != null ? cameraController.transform : null;
            so.FindProperty("ground").objectReferenceValue = ground;
            SetArray(so.FindProperty("legacyRoots"), legacy.ToArray());
            so.ApplyModifiedPropertiesWithoutUndo();

            if (fog == null)
            {
                fog = new GameObject("FogOfWarSystem").AddComponent<FogOfWarSystem>();
            }

            if (focus == null)
            {
                focus = new GameObject("SelectionCameraFocus").AddComponent<SelectionCameraFocus>();
            }

            SerializedObject focusSo = new SerializedObject(focus);
            focusSo.FindProperty("cameraController").objectReferenceValue = cameraController;
            focusSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(battle);
            EditorSceneManager.SaveScene(battle);
            File.WriteAllText(MarkerPath, "Tahap 18 setup selesai.");
            Debug.Log($"[Stage18] Selesai: {library.Count} chunk, {biomes.Length} biome, {times.Length} waktu; MapBuilder + FogOfWar di Battle_Test " +
                      $"(level uji disembunyikan saat peta prosedural: {legacy.Count} root).");
        }

        private const string ComboCounterKey = "TBT_ProcMapComboCounter";

        /// <summary>
        /// Uji visual biome x waktu (cek toon shader + fog/lighting): setiap klik memainkan kombinasi berikutnya
        /// dari 12 (Haven Siang, Wasteland Senja, Sarang Alien Malam, Markas Pemain Siang, ...).
        /// </summary>
        [MenuItem("Tools/Turn Based Tactics/Uji Peta - Biome & Waktu Berikutnya")]
        private static void PlayNextCombo()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            int combo = SessionState.GetInt(ComboCounterKey, 0);
            SessionState.SetInt(ComboCounterKey, (combo + 1) % 12);
            SessionState.SetInt(MapBuilder.ComboSessionKey, combo);
            Debug.Log($"[MapTest] Kombinasi {combo + 1}/12: biome {(MapBiome)(combo % 4)}, waktu index {combo % 3}");
            PlayProcedural();
        }

        [MenuItem("Tools/Turn Based Tactics/Uji Peta Prosedural")]
        private static void PlayProcedural()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            SessionState.SetBool(MapBuilder.SessionKey, true);
            EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>
        /// Buat 10 peta (seed 1001..1010, biome & ukuran berganti), validasi A* PlayerSpawn→Objective dan
        /// EnemySpawn→Objective, tulis ringkasan + peta ASCII ke Logs/MapValidation.txt.
        /// </summary>
        [MenuItem("Tools/Turn Based Tactics/Validasi 10 Peta")]
        private static void ValidateTenMaps()
        {
            CreateAssets(out List<MapChunkDefinition> library, out BiomeThemeDefinition[] biomes, out _);
            StringBuilder log = new StringBuilder(64 * 1024);
            int valid = 0;
            int repaired = 0;
            for (int i = 0; i < 10; i++)
            {
                MapGenerationReport report = new MapGenerationReport();
                MapGenerationSettings settings = new MapGenerationSettings
                {
                    seed = 1001 + i,
                    chunkCount = i % 2 == 0 ? 3 : 4,
                    chunkSize = i % 4 < 2 ? 10 : 12,
                    biome = biomes[i % biomes.Length],
                    library = library
                };

                MapLayout layout = MapGenerator.Generate(settings, report);
                bool ok = layout != null && report.Valid;
                valid += ok ? 1 : 0;
                repaired += report.repaired ? 1 : 0;
                log.AppendLine($"Peta {i + 1}: seed {settings.seed}, {(layout != null ? layout.Width + "x" + layout.Height : "-")}, " +
                               $"biome {settings.biome.DisplayName}, {(ok ? "VALID" : "GAGAL: " + report.error)}, percobaan {report.attempts}" +
                               $"{(report.repaired ? " + perbaikan" : string.Empty)}, A* P→O {report.playerPathSteps} langkah, E→O {report.enemyPathSteps} langkah, " +
                               $"spawn P {layout?.PlayerSpawnTiles.Count} E {layout?.EnemySpawnTiles.Count} (dibuang {report.droppedSpawnTiles}), " +
                               $"half {layout?.CountKind(TileKind.HalfCover)} full {layout?.CountKind(TileKind.FullCover)} " +
                               $"barel {layout?.CountKind(TileKind.Barrel)} sarang {layout?.CountKind(TileKind.Nest)} batu {layout?.CountKind(TileKind.Blocked)}");
                log.AppendLine("  chunk: " + string.Join(", ", report.chunks));
                if (layout != null)
                {
                    AppendAscii(log, layout);
                }

                log.AppendLine();
            }

            string summary = $"[MapValidation] SELESAI: {valid}/10 valid (A* spawn→objektif 100% = {(valid == 10 ? "YA" : "TIDAK")}), {repaired} perlu perbaikan.";
            log.Insert(0, summary + "\n\n");
            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, log.ToString());
            Debug.Log(summary + $" Detail: {ReportPath}");
        }

        private static void AppendAscii(StringBuilder log, MapLayout layout)
        {
            for (int z = layout.Height - 1; z >= 0; z--)
            {
                log.Append("  ");
                for (int x = 0; x < layout.Width; x++)
                {
                    ZoneMark zone = layout.GetZone(x, z);
                    char c;
                    switch (layout.GetKind(x, z))
                    {
                        case TileKind.HalfCover: c = 'h'; break;
                        case TileKind.FullCover: c = 'F'; break;
                        case TileKind.Barrel: c = 'b'; break;
                        case TileKind.Nest: c = 'n'; break;
                        case TileKind.Blocked: c = '#'; break;
                        default: c = zone == ZoneMark.PlayerSpawn ? 'P' : zone == ZoneMark.EnemySpawn ? 'E' : zone == ZoneMark.Objective ? 'O' : '.'; break;
                    }

                    log.Append(c);
                }

                log.AppendLine();
            }
        }

        // ------------------------------------------------------------------
        // Aset
        // ------------------------------------------------------------------

        private static void CreateAssets(out List<MapChunkDefinition> library, out BiomeThemeDefinition[] biomes, out TimeOfDayDefinition[] times)
        {
            EnsureFolder("Assets/_Project/ScriptableObjects", "Map");
            EnsureFolder(MapFolder, "Chunks");

            library = new List<MapChunkDefinition>(Chunks.Length * 2);
            for (int i = 0; i < Chunks.Length; i++)
            {
                MapChunkDefinition small = LoadOrCreate<MapChunkDefinition>($"{ChunkFolder}/{Chunks[i].name}_10.asset");
                small.Configure(Chunks[i].type, 1f, Chunks[i].rows);
                EditorUtility.SetDirty(small);
                library.Add(small);

                MapChunkDefinition large = LoadOrCreate<MapChunkDefinition>($"{ChunkFolder}/{Chunks[i].name}_12.asset");
                large.Configure(Chunks[i].type, 1f, ExpandTo12(Chunks[i].rows));
                EditorUtility.SetDirty(large);
                library.Add(large);
            }

            biomes = new[]
            {
                Biome("BIO_Haven", "Haven", new[] { new Color(0.62f, 0.6f, 0.52f), new Color(0.56f, 0.55f, 0.48f), new Color(0.5f, 0.6f, 0.42f) },
                    new Color(0.62f, 0.45f, 0.3f), new Color(0.72f, 0.68f, 0.6f), new Color(0.45f, 0.42f, 0.38f), new Color(0.85f, 0.35f, 0.12f),
                    new Color(0.45f, 0.2f, 0.5f), new Color(0.35f, 0.42f, 0.3f), 0.5f, 0f, 0.15f, true),
                Biome("BIO_Wasteland", "Wasteland", new[] { new Color(0.66f, 0.56f, 0.4f), new Color(0.6f, 0.5f, 0.36f), new Color(0.7f, 0.6f, 0.45f) },
                    new Color(0.5f, 0.45f, 0.4f), new Color(0.42f, 0.4f, 0.38f), new Color(0.48f, 0.38f, 0.3f), new Color(0.9f, 0.3f, 0.1f),
                    new Color(0.45f, 0.2f, 0.5f), new Color(0.42f, 0.35f, 0.25f), 0.8f, 0f, 0f, true),
                Biome("BIO_AlienNest", "Sarang Alien", new[] { new Color(0.32f, 0.24f, 0.36f), new Color(0.28f, 0.22f, 0.32f), new Color(0.36f, 0.3f, 0.26f) },
                    new Color(0.5f, 0.3f, 0.45f), new Color(0.42f, 0.22f, 0.4f), new Color(0.25f, 0.18f, 0.28f), new Color(0.55f, 0.9f, 0.2f),
                    new Color(0.6f, 0.25f, 0.55f), new Color(0.18f, 0.14f, 0.2f), 0.3f, 0.025f, 0.35f, true),
                Biome("BIO_PlayerBase", "Markas Pemain", new[] { new Color(0.55f, 0.58f, 0.62f), new Color(0.5f, 0.53f, 0.57f), new Color(0.6f, 0.62f, 0.66f) },
                    new Color(0.4f, 0.5f, 0.6f), new Color(0.35f, 0.4f, 0.48f), new Color(0.28f, 0.3f, 0.34f), new Color(0.95f, 0.75f, 0.1f),
                    new Color(0.45f, 0.2f, 0.5f), new Color(0.3f, 0.32f, 0.36f), 0.6f, 0f, 0.4f, false)
            };

            times = new[]
            {
                Time("TOD_Day", "Siang", 6, new Vector3(52f, -35f, 0f), new Color(1f, 0.96f, 0.88f), 1.1f, 0.7f, new Color(0.55f, 0.58f, 0.65f),
                    new Color(0.5f, 0.66f, 0.82f), false, Color.gray, 0f, 12),
                Time("TOD_Dusk", "Senja", 17, new Vector3(14f, -120f, 0f), new Color(1f, 0.62f, 0.38f), 0.85f, 0.8f, new Color(0.45f, 0.36f, 0.42f),
                    new Color(0.55f, 0.35f, 0.32f), true, new Color(0.5f, 0.36f, 0.34f), 0.008f, 9),
                Time("TOD_Night", "Malam Berkabut", 20, new Vector3(60f, 30f, 0f), new Color(0.55f, 0.65f, 1f), 0.35f, 0.5f, new Color(0.16f, 0.2f, 0.3f),
                    new Color(0.04f, 0.06f, 0.1f), true, new Color(0.08f, 0.1f, 0.16f), 0.022f, 6)
            };
        }

        /// <summary>Sisipkan 2 baris & 2 kolom lantai di tengah chunk 10x10 → 12x12 (penanda zona ikut bergeser, tidak hilang).</summary>
        private static string[] ExpandTo12(string[] rows)
        {
            List<string> result = new List<string>(12);
            for (int i = 0; i < rows.Length; i++)
            {
                if (i == 5)
                {
                    result.Add(new string('.', 12));
                    result.Add(new string('.', 12));
                }

                result.Add(rows[i].Substring(0, 5) + ".." + rows[i].Substring(5));
            }

            return result.ToArray();
        }

        private static BiomeThemeDefinition Biome(string asset, string title, Color[] floors, Color half, Color full, Color blocked, Color barrel,
            Color nest, Color ground, float barrelKeep, float extraNest, float halfToFull, bool destructible)
        {
            BiomeThemeDefinition biome = LoadOrCreate<BiomeThemeDefinition>($"{MapFolder}/{asset}.asset");
            biome.Configure(title, floors, half, full, blocked, barrel, nest, ground, barrelKeep, extraNest, halfToFull, destructible);
            EditorUtility.SetDirty(biome);
            return biome;
        }

        private static TimeOfDayDefinition Time(string asset, string title, int hour, Vector3 euler, Color sun, float intensity, float shadows,
            Color ambient, Color background, bool fog, Color fogColor, float density, int sight)
        {
            TimeOfDayDefinition time = LoadOrCreate<TimeOfDayDefinition>($"{MapFolder}/{asset}.asset");
            time.Configure(title, hour, euler, sun, intensity, shadows, ambient, background, fog, fogColor, density, sight);
            EditorUtility.SetDirty(time);
            return time;
        }

        /// <summary>Path aset untuk setiap elemen (dipanggil sebelum scene diganti).</summary>
        private static string[] PathsOf<T>(IList<T> assets) where T : Object
        {
            string[] paths = new string[assets.Count];
            for (int i = 0; i < assets.Count; i++)
            {
                paths[i] = AssetDatabase.GetAssetPath(assets[i]);
            }

            return paths;
        }

        /// <summary>Muat ulang setiap aset dari path yang dicatat sebelumnya.</summary>
        private static void ReloadAll<T>(IList<T> assets, string[] paths) where T : Object
        {
            for (int i = 0; i < assets.Count; i++)
            {
                assets[i] = AssetDatabase.LoadAssetAtPath<T>(paths[i]);
                if (assets[i] == null)
                {
                    Debug.LogError($"[Stage18] Gagal memuat ulang aset: {paths[i]}");
                }
            }
        }

        private static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
