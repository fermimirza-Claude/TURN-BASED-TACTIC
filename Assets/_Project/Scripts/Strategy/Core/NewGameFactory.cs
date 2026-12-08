using System.Collections.Generic;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Membuat kampanye baru: node peta (Base, Haven, Scavenge, Nest) + roster awal + sumber daya awal.
    /// Deterministik terhadap seed (System.Random sendiri, tidak menyentuh UnityEngine.Random global).
    /// </summary>
    public static class NewGameFactory
    {
        private static readonly string[] HavenNames =
        {
            "Haven Merapi", "Haven Lembah Hijau", "Haven Pelabuhan Tua", "Haven Kota Batu", "Haven Sungai Biru",
            "Haven Bukit Angin", "Haven Tanjung", "Haven Sabana", "Haven Danau", "Haven Pasir Putih"
        };

        private static readonly string[] ScavengeNames =
        {
            "Reruntuhan Pabrik", "Pesawat Jatuh", "Gudang Militer", "Stasiun Radar", "Kapal Karam",
            "Kilang Minyak", "Bandara Mati", "Konvoi Ditinggal"
        };

        private static readonly string[] NestNames = { "Sarang Pandoravirus", "Sarang Karang", "Sarang Kabut", "Sarang Dalam" };

        private static readonly string[] SoldierNames =
        {
            "Raka", "Sari", "Dimas", "Ayu", "Bima", "Laras", "Yoga", "Intan", "Fajar", "Nadia",
            "Arif", "Wulan", "Gilang", "Putri", "Hendra", "Citra", "Bayu", "Maya", "Reza", "Tari"
        };

        public static GameSessionData Create(GeoscapeConfig config, int seed)
        {
            System.Random random = new System.Random(seed);
            GameSessionData data = new GameSessionData
            {
                seed = seed,
                worldHours = 8f, // mulai jam 08:00 hari 1
                resources = config.startingResources != null ? config.startingResources.Clone() : new ResourceWallet(),
                timeSpeed = TimeSpeed.Paused
            };

            CreateNodes(data, config, random);
            CreateRoster(data, config, random);

            WorldNodeState home = data.FindBase();
            data.dropshipX = home.x;
            data.dropshipY = home.y;
            data.Log("Kampanye dimulai. Lindungi Haven dari Mist alien!");
            return data;
        }

        /// <summary>Rekrut satu prajurit kelas acak (dipakai roster awal & nanti RosterManager).</summary>
        public static SoldierRecord CreateSoldier(GameSessionData data, GeoscapeConfig config, System.Random random)
        {
            UnitRegistry registry = config.unitRegistry;
            IReadOnlyList<UnitDefinition> pool = registry != null ? registry.RecruitableClasses : null;
            UnitDefinition definition = pool != null && pool.Count > 0 ? pool[random.Next(pool.Count)] : null;

            SoldierRecord soldier = new SoldierRecord
            {
                id = data.nextSoldierId++,
                displayName = SoldierNames[random.Next(SoldierNames.Length)],
                unitKey = UnitRegistry.KeyOf(definition),
                maxHitPoints = definition != null ? definition.MaxHitPoints : 100
            };
            soldier.HealFully();
            SoldierProgression.RollPerks(soldier, config.catalog, config, random);
            return soldier;
        }

        private static void CreateRoster(GameSessionData data, GeoscapeConfig config, System.Random random)
        {
            // Roster awal: usahakan kelas tidak dobel (ambil berurutan dari daftar teracak) supaya pemain
            // langsung bisa mencoba banyak kelas.
            UnitRegistry registry = config.unitRegistry;
            int classCount = registry != null ? registry.RecruitableClasses.Count : 0;
            List<int> order = new List<int>(classCount);
            for (int i = 0; i < classCount; i++)
            {
                order.Add(i);
            }

            Shuffle(order, random);
            ShuffleNames(SoldierNames, random, out string[] names);
            for (int i = 0; i < config.startingSoldiers; i++)
            {
                SoldierRecord soldier = CreateSoldier(data, config, random);
                if (classCount > 0)
                {
                    UnitDefinition definition = registry.RecruitableClasses[order[i % classCount]];
                    soldier.unitKey = UnitRegistry.KeyOf(definition);
                    soldier.maxHitPoints = definition.MaxHitPoints;
                }

                soldier.displayName = names[i % names.Length]; // nama unik dalam roster awal
                data.roster.Add(soldier);
            }
        }

        private static void CreateNodes(GameSessionData data, GeoscapeConfig config, System.Random random)
        {
            Vector2 size = config.mapSize;
            int nextId = 1;
            List<Vector2> placed = new List<Vector2>(16);

            // Markas pemain di sepertiga kiri tengah: memberi ruang Mist tumbuh dari sisi lain.
            Vector2 basePosition = new Vector2(size.x * 0.22f, size.y * 0.5f);
            AddNode(data, nextId++, "Markas Phoenix", WorldNodeType.PlayerBase, basePosition, 0);
            placed.Add(basePosition);

            // Sarang di sisi kanan, jauh dari markas.
            for (int i = 0; i < config.nestCount; i++)
            {
                Vector2 position = PickPosition(random, size, placed, config.minNodeSpacing * 2f, 0.6f, 0.95f, basePosition, size.x * 0.45f);
                WorldNodeState nest = AddNode(data, nextId++, NestNames[i % NestNames.Length], WorldNodeType.AlienNest, position, 1);
                nest.mistRadius = config.nestStartMistRadius;
                placed.Add(position);
            }

            ShuffleNames(HavenNames, random, out string[] havenNames);
            for (int i = 0; i < config.havenCount; i++)
            {
                Vector2 position = PickPosition(random, size, placed, config.minNodeSpacing, 0.08f, 0.92f, basePosition, config.minNodeSpacing);
                AddNode(data, nextId++, havenNames[i % havenNames.Length], WorldNodeType.AlliedHaven, position, 400 + random.Next(600));
                placed.Add(position);
            }

            ShuffleNames(ScavengeNames, random, out string[] scavengeNames);
            for (int i = 0; i < config.scavengeCount; i++)
            {
                Vector2 position = PickPosition(random, size, placed, config.minNodeSpacing, 0.1f, 0.9f, basePosition, config.minNodeSpacing);
                AddNode(data, nextId++, scavengeNames[i % scavengeNames.Length], WorldNodeType.ScavengeSite, position, 0);
                placed.Add(position);
            }
        }

        private static WorldNodeState AddNode(GameSessionData data, int id, string name, WorldNodeType type, Vector2 position, int population)
        {
            WorldNodeState node = new WorldNodeState
            {
                id = id,
                displayName = name,
                type = type,
                population = population
            };
            node.Position = position;
            data.nodes.Add(node);
            return node;
        }

        /// <summary>
        /// Rejection sampling: coba posisi acak sampai berjarak ≥ spacing dari semua node lain
        /// dan ≥ minFromBase dari markas. minX/maxX = fraksi lebar peta yang boleh dipakai.
        /// Bila gagal 200x (peta terlalu penuh), syarat jarak dilonggarkan bertahap.
        /// </summary>
        private static Vector2 PickPosition(System.Random random, Vector2 size, List<Vector2> placed, float spacing,
            float minX, float maxX, Vector2 basePosition, float minFromBase)
        {
            float margin = 8f;
            for (int attempt = 0; attempt < 600; attempt++)
            {
                float relax = 1f - Mathf.Floor(attempt / 200f) * 0.3f;
                Vector2 candidate = new Vector2(
                    Mathf.Lerp(size.x * minX, size.x * maxX, (float)random.NextDouble()),
                    Mathf.Lerp(margin, size.y - margin, (float)random.NextDouble()));

                if (Vector2.Distance(candidate, basePosition) < minFromBase * relax)
                {
                    continue;
                }

                bool ok = true;
                for (int i = 0; i < placed.Count && ok; i++)
                {
                    ok = Vector2.Distance(candidate, placed[i]) >= spacing * relax;
                }

                if (ok)
                {
                    return candidate;
                }
            }

            return new Vector2(size.x * 0.5f, size.y * 0.5f);
        }

        private static void ShuffleNames(string[] source, System.Random random, out string[] result)
        {
            result = (string[])source.Clone();
            for (int i = result.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (result[i], result[j]) = (result[j], result[i]);
            }
        }

        private static void Shuffle(List<int> list, System.Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
