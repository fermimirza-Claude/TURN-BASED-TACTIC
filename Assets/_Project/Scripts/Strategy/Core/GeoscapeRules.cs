using System;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Logika simulasi Geoscape murni (plain C#, tanpa MonoBehaviour) → mudah diuji & tidak bergantung frame.
    /// GeoscapeManager memanggil Advance(jam) tiap frame; semua perubahan dilaporkan lewat C# event
    /// sehingga View/HUD tidak perlu polling.
    ///
    /// Satu tick dipecah menjadi langkah ≤ maxTickHours: bila frame lag (mis. aplikasi kembali dari background),
    /// event harian & serangan tetap diproses berurutan, tidak terlompati.
    /// </summary>
    public class GeoscapeRules
    {
        public event Action<WorldNodeState> OnAttackStarted;
        public event Action<WorldNodeState> OnAttackRepelled;
        public event Action<WorldNodeState> OnHavenDestroyed;
        public event Action<WorldNodeState> OnDropshipArrived;
        public event Action<int> OnDayChanged;
        public event Action<int> OnEvolutionChanged;
        public event Action<SoldierRecord> OnSoldierRecovered;
        public event Action OnResourcesChanged;
        /// <summary>Bangunan atau riset selesai (teks pemberitahuan).</summary>
        public event Action<string> OnProgressCompleted;

        private readonly GameSessionData data;
        private readonly GeoscapeConfig config;
        private readonly System.Random random;

        public GeoscapeRules(GameSessionData data, GeoscapeConfig config)
        {
            this.data = data;
            this.config = config;

            // Seed dari seed kampanye + jam dunia: setelah load, urutan kejadian tetap bervariasi tapi reproducible.
            random = new System.Random(data.seed ^ Mathf.FloorToInt(data.worldHours * 13f));

            Modifiers = new StrategyModifiers();
            Base = new BaseManager(data, config.catalog);
            Research = new ResearchSystem(data, config.catalog);
            Roster = new RosterManager(data, config);
            Evolution = new AlienEvolutionManager(data, config.catalog);
            Evolution.OnMutationGained += (mutation, reason) =>
                OnProgressCompleted?.Invoke($"ALIEN BERMUTASI: {mutation.DisplayName}\n{mutation.Description}\n({reason})");
            Base.OnFacilityCompleted += (facility, level) =>
            {
                RecalculateModifiers();
                OnProgressCompleted?.Invoke($"{(facility != null ? facility.displayName : "Fasilitas")} Lv{level} selesai dibangun.\n{facility?.description}");
            };
            Research.OnResearchCompleted += research =>
            {
                RecalculateModifiers();
                OnProgressCompleted?.Invoke($"Riset selesai: {(research != null ? research.displayName : "?")}\n{research?.description}");
            };
            RecalculateModifiers();
            RefreshMistCoverage();
        }

        public GameSessionData Data => data;
        public StrategyModifiers Modifiers { get; }
        public BaseManager Base { get; }
        public ResearchSystem Research { get; }
        public RosterManager Roster { get; }
        public AlienEvolutionManager Evolution { get; }

        public int MaxSquadSize => Mathf.Clamp(config.maxSquadSize + Modifiers.GetInt(StrategyEffect.SquadSize), 1, 6);
        public float DropshipSpeed => config.dropshipSpeed * (1f + Modifiers.Get(StrategyEffect.DropshipSpeed));

        public void RecalculateModifiers()
        {
            Modifiers.Recalculate(data, config.catalog);
        }

        public bool IsDropshipMoving => data.dropshipTargetNodeId >= 0;

        /// <summary>Majukan waktu dunia sebanyak 'hours' jam (dipecah menjadi langkah kecil).</summary>
        public void Advance(float hours)
        {
            float step = Mathf.Max(0.05f, config.maxTickHours);
            while (hours > 0f)
            {
                float delta = Mathf.Min(step, hours);
                hours -= delta;
                Step(delta);
            }
        }

        /// <summary>Kirim dropship ke node. Mengembalikan false bila node tidak valid.</summary>
        public bool SendDropship(int nodeId, System.Collections.Generic.List<int> squad)
        {
            WorldNodeState node = data.FindNode(nodeId);
            if (node == null || node.destroyed)
            {
                return false;
            }

            data.dropshipTargetNodeId = nodeId;
            data.dropshipSquad.Clear();
            if (squad != null)
            {
                data.dropshipSquad.AddRange(squad);
            }

            data.Log($"Dropship berangkat ke {node.displayName}.");
            return true;
        }

        /// <summary>Sisa waktu tempuh dropship (jam) ke node.</summary>
        public float GetTravelHours(WorldNodeState node)
        {
            if (node == null)
            {
                return 0f;
            }

            float distance = Vector2.Distance(new Vector2(data.dropshipX, data.dropshipY), node.Position);
            return distance / Mathf.Max(0.01f, DropshipSpeed);
        }

        /// <summary>Dropship sedang diam di node ini.</summary>
        public bool IsDropshipAt(WorldNodeState node)
        {
            return node != null && !IsDropshipMoving &&
                   Vector2.SqrMagnitude(new Vector2(data.dropshipX, data.dropshipY) - node.Position) < 0.25f;
        }

        // ------------------------------------------------------------------
        // Langkah simulasi
        // ------------------------------------------------------------------

        private void Step(float hours)
        {
            int previousDay = data.Day;
            data.worldHours += hours;

            UpdateRecovery(hours * (1f + Modifiers.Get(StrategyEffect.RecoverySpeed)));
            Base.Tick(hours);
            Research.Tick(hours, Modifiers.Get(StrategyEffect.ResearchSpeed));
            UpdateMist(hours);
            UpdateAttacks(hours);
            UpdateDropship(hours);
            UpdateEvolution(hours / Mathf.Max(1f, config.hoursPerEvolutionLevel));

            if (data.Day != previousDay)
            {
                ApplyDailyEconomy();
                OnDayChanged?.Invoke(data.Day);
            }
        }

        private void UpdateRecovery(float hours)
        {
            for (int i = 0; i < data.roster.Count; i++)
            {
                SoldierRecord soldier = data.roster[i];
                if (soldier.isDead || soldier.recoveryHours <= 0f)
                {
                    continue;
                }

                soldier.recoveryHours -= hours;
                if (soldier.recoveryHours <= 0f)
                {
                    soldier.HealFully();
                    data.Log($"{soldier.displayName} pulih dan siap tempur.");
                    OnSoldierRecovered?.Invoke(soldier);
                }
            }
        }

        private void UpdateMist(float hours)
        {
            for (int i = 0; i < data.nodes.Count; i++)
            {
                WorldNodeState node = data.nodes[i];
                if (node.type == WorldNodeType.AlienNest && !node.destroyed)
                {
                    node.mistRadius = Mathf.Min(config.maxMistRadius, node.mistRadius + config.mistGrowthPerHour * hours);
                }
            }

            RefreshMistCoverage();
        }

        /// <summary>Tandai node yang berada di dalam lingkaran Mist salah satu sarang aktif.</summary>
        public void RefreshMistCoverage()
        {
            for (int i = 0; i < data.nodes.Count; i++)
            {
                WorldNodeState node = data.nodes[i];
                node.inMist = false;
                if (node.type == WorldNodeType.AlienNest)
                {
                    continue;
                }

                for (int n = 0; n < data.nodes.Count && !node.inMist; n++)
                {
                    WorldNodeState nest = data.nodes[n];
                    if (nest.type != WorldNodeType.AlienNest || nest.destroyed)
                    {
                        continue;
                    }

                    // Bandingkan jarak kuadrat (tanpa sqrt).
                    float sqrDistance = (node.Position - nest.Position).sqrMagnitude;
                    node.inMist = sqrDistance <= nest.mistRadius * nest.mistRadius;
                }
            }
        }

        private void UpdateAttacks(float hours)
        {
            int activeAttacks = 0;
            for (int i = 0; i < data.nodes.Count; i++)
            {
                if (data.nodes[i].underAttack)
                {
                    activeAttacks++;
                }
            }

            for (int i = 0; i < data.nodes.Count; i++)
            {
                WorldNodeState node = data.nodes[i];
                if (node.type != WorldNodeType.AlliedHaven || node.destroyed)
                {
                    continue;
                }

                if (node.underAttack)
                {
                    node.attackHoursLeft -= hours;
                    if (node.attackHoursLeft <= 0f)
                    {
                        DestroyHaven(node);
                        activeAttacks--;
                    }

                    continue;
                }

                if (data.worldHours < config.graceHours ||
                    activeAttacks >= config.maxSimultaneousAttacks ||
                    data.worldHours - node.lastAttackHour < config.attackCooldownHours)
                {
                    continue;
                }

                // Peluang per jam → peluang untuk langkah 'hours': p = 1 - (1 - pJam)^jam
                // (benar untuk langkah berapa pun panjangnya, tidak tergantung frame rate).
                float chancePerHour = node.inMist ? config.attackChancePerHourInMist : config.attackChancePerHourOutside;
                float chance = 1f - Mathf.Pow(1f - chancePerHour, hours);
                if (random.NextDouble() < chance)
                {
                    StartAttack(node);
                    activeAttacks++;
                }
            }
        }

        /// <summary>Mulai serangan alien ke Haven (dipakai juga oleh tombol debug).</summary>
        public void StartAttack(WorldNodeState node)
        {
            if (node == null || node.destroyed || node.underAttack)
            {
                return;
            }

            float duration = config.attackDurationHours + Modifiers.Get(StrategyEffect.EmergencyHours);
            node.underAttack = true;
            node.attackTotalHours = duration;
            node.attackHoursLeft = duration;
            node.lastAttackHour = data.worldHours;
            data.Log($"DARURAT! {node.displayName} diserang alien ({duration:0} jam).");
            OnAttackStarted?.Invoke(node);
        }

        /// <summary>Serangan dipatahkan (misi Haven Defense menang).</summary>
        public void RepelAttack(WorldNodeState node)
        {
            if (node == null || !node.underAttack)
            {
                return;
            }

            node.underAttack = false;
            node.attackHoursLeft = 0f;
            node.lastAttackHour = data.worldHours;
            OnAttackRepelled?.Invoke(node);
        }

        public void DestroyHaven(WorldNodeState node)
        {
            node.underAttack = false;
            node.attackHoursLeft = 0f;
            node.destroyed = true;
            node.population = 0;
            data.havensLost++;
            data.Log($"{node.displayName} JATUH ke tangan alien.");
            UpdateEvolution(config.evolutionPerHavenLost);
            OnHavenDestroyed?.Invoke(node);
        }

        private void UpdateDropship(float hours)
        {
            if (data.dropshipTargetNodeId < 0)
            {
                return;
            }

            WorldNodeState target = data.FindNode(data.dropshipTargetNodeId);
            if (target == null)
            {
                data.dropshipTargetNodeId = -1;
                return;
            }

            // Gerak lurus dengan kecepatan konstan; MoveTowards tidak melewati target.
            Vector2 current = new Vector2(data.dropshipX, data.dropshipY);
            Vector2 next = Vector2.MoveTowards(current, target.Position, DropshipSpeed * hours);
            data.dropshipX = next.x;
            data.dropshipY = next.y;

            if ((next - target.Position).sqrMagnitude < 0.0001f)
            {
                data.dropshipTargetNodeId = -1;
                data.Log($"Dropship tiba di {target.displayName}.");
                OnDropshipArrived?.Invoke(target);
            }
        }

        /// <summary>Tambah progres evolusi dari luar (mis. alien belajar dari tiap misi).</summary>
        public void AddEvolutionProgress(float progress) => UpdateEvolution(progress);

        private void UpdateEvolution(float progress)
        {
            if (data.alienEvolutionLevel >= config.maxEvolutionLevel)
            {
                return;
            }

            data.evolutionProgress += progress;
            while (data.evolutionProgress >= 1f && data.alienEvolutionLevel < config.maxEvolutionLevel)
            {
                data.evolutionProgress -= 1f;
                data.alienEvolutionLevel++;
                data.Log($"Alien berevolusi ke level {data.alienEvolutionLevel}.");
                OnEvolutionChanged?.Invoke(data.alienEvolutionLevel);
                Evolution.ChooseMutation(); // tiap level evolusi = satu mutasi baru sesuai taktik pemain
            }
        }

        private void ApplyDailyEconomy()
        {
            int havens = 0;
            int soldiers = 0;
            for (int i = 0; i < data.nodes.Count; i++)
            {
                if (data.nodes[i].type == WorldNodeType.AlliedHaven && !data.nodes[i].destroyed)
                {
                    havens++;
                }
            }

            for (int i = 0; i < data.roster.Count; i++)
            {
                if (!data.roster[i].isDead)
                {
                    soldiers++;
                }
            }

            data.resources.Add(config.baseDailyIncome);
            data.resources.materials += Modifiers.GetInt(StrategyEffect.DailyMaterials);
            data.resources.tech += Modifiers.GetInt(StrategyEffect.DailyTech);
            data.resources.food += havens * config.foodPerHavenPerDay - soldiers * config.foodPerSoldierPerDay + Modifiers.GetInt(StrategyEffect.DailyFood);
            if (data.resources.food < 0)
            {
                data.resources.food = 0;
                data.Log("Persediaan makanan habis!");
            }

            OnResourcesChanged?.Invoke();
        }
    }
}
