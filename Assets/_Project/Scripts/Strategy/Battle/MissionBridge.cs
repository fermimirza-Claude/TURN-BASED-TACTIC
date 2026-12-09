using System.Collections.Generic;
using System.Text;
using System.Collections;
using TurnBasedTactics.AI;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Persistence;
using TurnBasedTactics.UI;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Sisi scene Battle dari transisi Geoscape ↔ Battle.
    ///
    /// Saat scene dimuat dan kampanye punya misi pending:
    ///   1. Daftarkan diri sebagai SquadSpawner.Provider → squad = prajurit roster (HP & limb tersimpan),
    ///      musuh = Crabman + kelas acak sesuai jumlah dari MissionRequest (sudah memperhitungkan evolusi).
    ///   2. Catat kill per prajurit (penyerang terakhir sebelum musuh mati).
    ///   3. Saat pertempuran berakhir: bangun MissionResult, simpan JSON, tombol akhir jadi "KE PETA".
    /// Tanpa misi pending (Play langsung / simulasi balancing), komponen ini diam dan squad acak Tahap 10 dipakai.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class MissionBridge : MonoBehaviour
    {
        [SerializeField] private GeoscapeConfig config;
        [SerializeField] private string geoscapeSceneName = "Geoscape";
        [SerializeField] private BattleHud hud;

        [Header("Uji (Editor / Development Build)")]
        [Tooltip("F9 = auto-pilot: sisi pemain dimainkan AI (profil ini) supaya alur misi → hasil → peta bisa dites cepat.")]
        [SerializeField] private AIDifficultyDefinition autoPilotProfile;
        [SerializeField] private EnemyAI enemyAITemplate;
        [SerializeField, Range(1f, 10f)] private float autoPilotTimeScale = 4f;

        private readonly Dictionary<Unit, int> soldierByUnit = new Dictionary<Unit, int>(8);
        private readonly Dictionary<Unit, Unit> lastAttacker = new Dictionary<Unit, Unit>(16);
        private readonly Dictionary<int, int> killsBySoldier = new Dictionary<int, int>(8);
        private readonly Dictionary<int, int[]> limbsAtDeath = new Dictionary<int, int[]>(8);

        private MissionRequest request;
        private BattleSaveData resumeSave;
        private readonly List<KeyValuePair<Unit, UnitSaveData>> restoredUnits = new List<KeyValuePair<Unit, UnitSaveData>>(24);
        /// <summary>Prajurit yang sudah tumbang sebelum auto-save yang dilanjutkan (tidak punya Unit di scene).</summary>
        private readonly List<FallenSoldierData> fallenFromSave = new List<FallenSoldierData>(4);
        private GameSessionData session;
        private bool active;
        private bool resultWritten;
        private Provider provider;
        private EnemyAI autoPilot;
        private int autoPilotTurn = -1;

        public bool IsMissionActive => active;

        private void Awake()
        {
            if (AutoBattleSimulator.IsRunning || PerfTestRunner.IsRunning || config == null)
            {
                return;
            }

            if (!GameSession.HasSession)
            {
                GameSession.TryLoad();
            }

            session = GameSession.Current;
            if (session == null || !session.hasPendingMission || session.pendingMission == null)
            {
                return;
            }

            request = session.pendingMission;
            active = true;

            // Tahap 15: auto-save giliran milik misi INI → lanjutkan; save milik misi lain dibuang.
            if (BattleSaveSystem.TryLoad(out BattleSaveData save) && save.missionSeed == request.seed)
            {
                resumeSave = save;
            }
            else
            {
                BattleSaveSystem.Delete();
            }

            provider = new Provider(this);
            SquadSpawner.Provider = provider;

            // Tahap 18: peta prosedural dari seed misi (lanjut dari auto-save = peta identik), biome dari tipe misi,
            // waktu dari jam Geoscape. MapBuilder (urutan -55) membaca ini sebelum LevelGrid dibuat.
            TurnBasedTactics.Map.MapBuilder.PendingRequest = new TurnBasedTactics.Map.MapRequest
            {
                seed = request.seed,
                biome = (int)BiomeFor(request.missionType),
                timeOfDay = TimeOfDayIndex(session.HourOfDay)
            };
        }

        private static TurnBasedTactics.Map.MapBiome BiomeFor(MissionType type)
        {
            switch (type)
            {
                case MissionType.HavenDefense: return TurnBasedTactics.Map.MapBiome.Haven;
                case MissionType.NestAssault: return TurnBasedTactics.Map.MapBiome.AlienNest;
                default: return TurnBasedTactics.Map.MapBiome.Wasteland;
            }
        }

        /// <summary>0 = siang (06-16), 1 = senja (17-19), 2 = malam.</summary>
        private static int TimeOfDayIndex(int hour)
        {
            return hour >= 6 && hour <= 16 ? 0 : hour >= 17 && hour <= 19 ? 1 : 2;
        }

        private void OnEnable()
        {
            Unit.OnAnyUnitDamaged += HandleAnyUnitDamaged;
            Unit.OnAnyUnitDied += HandleAnyUnitDied;
            UnitLimbs.OnAnyPartHit += HandleAnyPartHit;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDamaged -= HandleAnyUnitDamaged;
            Unit.OnAnyUnitDied -= HandleAnyUnitDied;
            UnitLimbs.OnAnyPartHit -= HandleAnyPartHit;
        }

        private void Start()
        {
            if (!active)
            {
                return;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnBattleEnded += HandleBattleEnded;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseStartResolved += HandlePhaseStartResolved;
            }

            StartCoroutine(resumeSave != null ? FinishResume() : InitialAutoSave());
            BuildRetreatButton();
            if (hud != null)
            {
                hud.ShowToast($"{MissionResolver.GetMissionName(request.missionType)} — {request.nodeName}");
            }
        }

#if UNITY_EDITOR || DEBUG
        // Alat uji: membaca keyboard langsung (bukan lewat TacticalInputReader) karena hanya ada di Editor/dev build.
        private void Update()
        {
            // F9 juga berlaku di pertempuran cepat (tanpa misi), mis. Uji Boss Tahap 16.
            if (autoPilot == null && !AutoBattleSimulator.IsRunning && !PerfTestRunner.IsRunning && Input.GetKeyDown(KeyCode.F9))
            {
                StartAutoPilot();
            }
        }
#endif

        /// <summary>Aktifkan AI untuk sisi pemain (uji alur misi). Sama dengan AI pemain di AutoBattleSimulator.</summary>
        public void StartAutoPilot()
        {
            if (autoPilot != null || TurnSystem.Instance == null || TurnSystem.Instance.BattleEnded)
            {
                return;
            }

            autoPilot = gameObject.AddComponent<EnemyAI>();
            LayerMask mask = enemyAITemplate != null ? enemyAITemplate.ProjectileMask : (LayerMask)((1 << 6) | (1 << 7) | (1 << 8));
            autoPilot.Configure(false, false, autoPilotProfile, null, mask, 0.1f);
            BattleSpeed.ExternalControl = true; // auto-pilot memegang timeScale
            Time.timeScale = autoPilotTimeScale;
            TurnSystem.Instance.OnPhaseChanged += HandleAutoPilotPhase;
            Debug.Log("[Mission] Auto-pilot AKTIF (F9).");
            if (TurnSystem.Instance.Phase == TurnPhase.Player)
            {
                StartCoroutine(PlayAutoPilotTurn());
            }
        }

        private void HandleAutoPilotPhase(TurnPhase phase)
        {
            if (phase == TurnPhase.Player)
            {
                StartCoroutine(PlayAutoPilotTurn());
            }
        }

        private IEnumerator PlayAutoPilotTurn()
        {
            TurnSystem turns = TurnSystem.Instance;
            while (turns.IsResolvingPhaseStart)
            {
                yield return null;
            }

            if (turns.BattleEnded || turns.TurnNumber == autoPilotTurn)
            {
                yield break;
            }

            autoPilotTurn = turns.TurnNumber;
            yield return null;
            yield return autoPilot.RunPhase();
            if (!turns.BattleEnded)
            {
                turns.EndTurn();
            }
        }

        private void OnDestroy()
        {
            if (autoPilot != null)
            {
                Time.timeScale = 1f;
                if (TurnSystem.Instance != null)
                {
                    TurnSystem.Instance.OnPhaseChanged -= HandleAutoPilotPhase;
                }
            }

            if (SquadSpawner.Provider == provider)
            {
                SquadSpawner.Provider = null;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnBattleEnded -= HandleBattleEnded;
                TurnSystem.Instance.OnPhaseStartResolved -= HandlePhaseStartResolved;
            }
        }

        // ------------------------------------------------------------------
        // Spawn squad dari roster
        // ------------------------------------------------------------------

        private bool SpawnMissionSquad(SquadSpawner spawner, StringBuilder composition)
        {
            UnitRegistry registry = config.unitRegistry;
            if (registry == null)
            {
                Debug.LogError("[Mission] GeoscapeConfig.unitRegistry kosong; memakai squad acak.", this);
                return false;
            }

            if (resumeSave != null)
            {
                return SpawnFromSave(spawner, composition);
            }

            System.Random random = new System.Random(request.seed);
            composition.Append("P: ");
            int spawned = 0;
            for (int i = 0; i < request.soldierIds.Count; i++)
            {
                SoldierRecord soldier = session.FindSoldier(request.soldierIds[i]);
                UnitDefinition definition = soldier != null ? registry.Resolve(soldier.unitKey) : null;
                if (definition == null)
                {
                    continue;
                }

                Unit unit = spawner.SpawnUnit(definition, false, $"{soldier.displayName}_P{spawned + 1}");
                if (unit == null)
                {
                    continue;
                }

                // Unit sudah Awake tapi belum Start: HP & limb tersimpan dipasang sekarang,
                // Start() lalu memakainya (bukan MaxHitPoints).
                if (soldier.hitPoints > 0)
                {
                    unit.SetStartingHitPoints(soldier.hitPoints);
                }

                if (unit.Limbs != null && soldier.limbHitPoints != null)
                {
                    unit.Limbs.SetStartingPartHitPoints(soldier.limbHitPoints);
                }

                // Tahap 13: skill sesuai level prajurit + kelas kedua (dual-class) + perk personal.
                ApplyProgression(unit, soldier, registry);

                if (request.bonusGrenades > 0 && registry.BonusGrenade != null)
                {
                    unit.Inventory.AddCharges(registry.BonusGrenade, request.bonusGrenades);
                }

                if (request.bonusMedkits > 0 && registry.BonusMedkit != null)
                {
                    unit.Inventory.AddCharges(registry.BonusMedkit, request.bonusMedkits);
                }

                soldierByUnit[unit] = soldier.id;
                killsBySoldier[soldier.id] = 0;
                composition.Append(spawned > 0 ? ", " : string.Empty).Append(soldier.displayName).Append('(').Append(unit.ClassName);
                if (unit.Abilities != null && unit.Abilities.SecondaryClass != null)
                {
                    composition.Append('/').Append(unit.Abilities.SecondaryClass.DisplayName);
                }

                composition.Append(" Lv").Append(soldier.level).Append(" skill ").Append(unit.Abilities != null ? unit.Abilities.Actives.Count : 0)
                    .Append(" perk ").Append(SoldierProgression.DescribePerks(soldier, config.catalog)).Append(')');
                spawned++;
            }

            if (spawned == 0)
            {
                Debug.LogError("[Mission] Tidak ada prajurit valid di squad; memakai squad acak.", this);
                return false;
            }

            // --- Musuh: Crabman dasar + kelas acak berbeda. Kotak 2x2 boss dipesan DULU supaya tidak terhalang.
            GridPosition bossAnchor = default;
            bool bossReserved = request.spawnBoss && registry.Boss != null && registry.Boss.Unit != null &&
                                spawner.TryReserveBlock(registry.Boss.Unit.FootprintSize, true, out bossAnchor);
            composition.Append(" | E: ");
            int enemyNumber = 0;
            if (registry.AlienBaseUnit != null)
            {
                for (int i = 0; i < request.enemyBaseCount; i++)
                {
                    Unit alien = spawner.SpawnUnit(registry.AlienBaseUnit, true, $"{registry.AlienBaseUnit.DisplayName}_E{++enemyNumber}");
                    ApplyMutations(alien);
                }

                composition.Append(registry.AlienBaseUnit.DisplayName).Append(" x").Append(request.enemyBaseCount);
            }

            IReadOnlyList<UnitDefinition> pool = registry.RecruitableClasses;
            List<int> order = new List<int>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                order.Add(i);
            }

            for (int i = 0; i < request.enemyClassCount && order.Count > 0; i++)
            {
                int pick = random.Next(order.Count);
                UnitDefinition definition = pool[order[pick]];
                order.RemoveAt(pick);
                spawner.SpawnUnit(definition, true, $"{definition.DisplayName}_E{++enemyNumber}");
                composition.Append(", ").Append(definition.UnitClass != null ? definition.UnitClass.DisplayName : definition.DisplayName);
            }

            // Tahap 16: boss 2x2 di Sarang yang sudah berevolusi (kotak sudah dipesan sebelum musuh lain).
            if (bossReserved)
            {
                TurnBasedTactics.Boss.BossFactory.CreateBoss(registry.Boss, true, bossAnchor, $"{registry.Boss.BossTitle}_BOSS", spawner.transform);
                composition.Append(", BOSS ").Append(registry.Boss.BossTitle);
            }

            composition.Append(" | Evo ").Append(request.enemyEvolutionLevel);
            if (request.mutations != null && request.mutations.Count > 0)
            {
                composition.Append(" | Mutasi: ").Append(string.Join(", ", request.mutations));
            }
            return true;
        }

        private readonly List<PerkPassive> perkBuffer = new List<PerkPassive>(3);

        private void ApplyProgression(Unit unit, SoldierRecord soldier, UnitRegistry registry)
        {
            if (unit.Abilities == null)
            {
                return;
            }

            UnitClassDefinition secondary = registry.ResolveClass(soldier.secondaryClass);
            unit.Abilities.ApplyProgression(soldier.level, secondary, SoldierProgression.GetSecondaryLevel(soldier, config));
            SoldierProgression.ResolvePerks(soldier, config.catalog, perkBuffer);
            for (int i = 0; i < perkBuffer.Count; i++)
            {
                unit.Abilities.AddPassive(perkBuffer[i]);
            }
        }

        /// <summary>Mutasi alien (Tahap 12) hanya untuk alien dasar (Crabman), bukan unit kelas manusia musuh.</summary>
        private void ApplyMutations(Unit alien)
        {
            StrategyCatalog catalog = config.catalog;
            if (alien == null || alien.Abilities == null || catalog == null || request.mutations == null)
            {
                return;
            }

            for (int i = 0; i < request.mutations.Count; i++)
            {
                MutationPassive mutation = catalog.FindMutation(request.mutations[i]);
                if (mutation != null)
                {
                    alien.Abilities.AddPassive(mutation);
                }
            }
        }

        // ------------------------------------------------------------------
        // Pelacakan taktik (Tahap 12)
        // ------------------------------------------------------------------

        private readonly TacticStats tactics = new TacticStats();

        private void HandleAnyPartHit(UnitLimbs limbs, BodyPartType part, DamageInfo info)
        {
            Unit target = limbs.Unit;
            if (!active || info.Attacker == null || !soldierByUnit.ContainsKey(info.Attacker) || target == null || !target.IsOriginallyEnemy)
            {
                return;
            }

            tactics.partHits++;
            if (part == BodyPartType.Head)
            {
                tactics.headHits++;
            }

            float distance = Vector3.Distance(info.Attacker.transform.position, target.transform.position);
            if (AlienEvolutionManager.IsLongRange(distance))
            {
                tactics.longRangeHits++;
            }
            else
            {
                tactics.shortRangeHits++;
            }
        }

        // ------------------------------------------------------------------
        // Pelacakan kill
        // ------------------------------------------------------------------

        private void HandleAnyUnitDamaged(Unit unit, DamageInfo info)
        {
            if (active && info.Attacker != null)
            {
                lastAttacker[unit] = info.Attacker;

                // Damage pemain ke musuh per tipe → rasio ledakan / api.
                if (soldierByUnit.ContainsKey(info.Attacker) && unit.IsOriginallyEnemy)
                {
                    tactics.totalDamage += info.Amount;
                    if (info.Type == DamageType.Explosive) tactics.explosiveDamage += info.Amount;
                    else if (info.Type == DamageType.Fire) tactics.fireDamage += info.Amount;
                }
            }
        }

        private void HandleAnyUnitDied(Unit unit)
        {
            if (!active)
            {
                return;
            }

            // Prajurit pemain: simpan kondisi limb saat tumbang (objeknya di-Destroy setelah ini).
            if (soldierByUnit.TryGetValue(unit, out int soldierId) && unit.Limbs != null)
            {
                limbsAtDeath[soldierId] = ReadLimbs(unit);
            }

            if (unit.IsOriginallyEnemy && !unit.IsDeployable &&
                lastAttacker.TryGetValue(unit, out Unit attacker) && attacker != null &&
                soldierByUnit.TryGetValue(attacker, out int killerId))
            {
                killsBySoldier[killerId]++;
            }
        }

        // ------------------------------------------------------------------
        // Hasil misi
        // ------------------------------------------------------------------

        // ------------------------------------------------------------------
        // Retreat (mundur)
        // ------------------------------------------------------------------

        private UnityEngine.UI.Button retreatButton;
        private float retreatArmedUntil;

        /// <summary>
        /// Tombol MUNDUR kecil di kanan atas (jauh dari zona jempol supaya tidak tertekan tak sengaja),
        /// butuh tap 2x dalam 3 detik. Dibuat runtime karena hanya ada di misi Geoscape.
        /// </summary>
        private void BuildRetreatButton()
        {
            if (hud == null)
            {
                return;
            }

            GameObject go = new GameObject("RetreatButton", typeof(RectTransform)) { layer = 5 };
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(hud.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-30f, -30f);
            rect.sizeDelta = new Vector2(200f, 80f);
            UnityEngine.UI.Image image = go.AddComponent<UnityEngine.UI.Image>();
            image.color = new Color(0.45f, 0.15f, 0.12f, 0.9f);
            retreatButton = go.AddComponent<UnityEngine.UI.Button>();
            retreatButton.targetGraphic = image;

            GameObject labelObject = new GameObject("Label", typeof(RectTransform)) { layer = 5 };
            RectTransform labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Text label = labelObject.AddComponent<UnityEngine.UI.Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 30;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.text = "MUNDUR";
            label.raycastTarget = false;
            retreatButton.onClick.AddListener(OnRetreatPressed);
        }

        private void OnRetreatPressed()
        {
            TurnSystem turns = TurnSystem.Instance;
            if (resultWritten || turns == null || !turns.IsPlayerPhase)
            {
                hud?.ShowToast("Mundur hanya bisa di giliran pemain.");
                return;
            }

            if (Time.unscaledTime > retreatArmedUntil)
            {
                retreatArmedUntil = Time.unscaledTime + 3f;
                hud?.ShowToast("Tap MUNDUR sekali lagi: misi gagal, squad dievakuasi.");
                return;
            }

            WriteResult(MissionOutcome.Retreat);
            ReturnToGeoscape();
        }

        // ------------------------------------------------------------------
        // Auto-save giliran (Tahap 15)
        // ------------------------------------------------------------------

        private void HandlePhaseStartResolved(TurnPhase phase)
        {
            if (phase == TurnPhase.Player)
            {
                AutoSave();
            }
        }

        private IEnumerator InitialAutoSave()
        {
            // Tunggu semua Start (pasif OnBattleStart) selesai supaya snapshot giliran 1 sudah lengkap.
            yield return null;
            yield return null;
            AutoSave();
        }

        private void AutoSave()
        {
            if (!active || resultWritten || TurnSystem.Instance == null || TurnSystem.Instance.BattleEnded)
            {
                return;
            }

            BattleSaveData data = BattleStateSerializer.Capture(request.seed, TurnSystem.Instance.TurnNumber,
                unit => soldierByUnit.TryGetValue(unit, out int id) ? id : -1,
                unit => soldierByUnit.TryGetValue(unit, out int id) && killsBySoldier.TryGetValue(id, out int kills) ? kills : 0);
            // Prajurit yang sudah tumbang tidak ikut di Capture (unitnya mati), jadi dicatat terpisah: tanpa ini
            // prajurit tumbang "hidup lagi" di roster bila misi dilanjutkan dari save.
            data.fallen.AddRange(fallenFromSave);
            foreach (KeyValuePair<Unit, int> pair in soldierByUnit)
            {
                if (pair.Key != null && !pair.Key.IsDead)
                {
                    continue;
                }

                data.fallen.Add(new FallenSoldierData
                {
                    soldierId = pair.Value,
                    kills = killsBySoldier.TryGetValue(pair.Value, out int fallenKills) ? fallenKills : 0,
                    limbHitPoints = limbsAtDeath.TryGetValue(pair.Value, out int[] limbs) ? limbs : new int[5]
                });
            }

            data.tactics = tactics;
            if (BattleSaveSystem.Save(data))
            {
                Debug.Log($"[Mission] Auto-save giliran {data.turn}: {data.units.Count} unit, {data.worldObjects.Count} objek.");
            }
        }

        /// <summary>Spawn dari auto-save: posisi & HP sebelum Start, sisanya satu frame kemudian.</summary>
        private bool SpawnFromSave(SquadSpawner spawner, StringBuilder composition)
        {
            UnitRegistry registry = config.unitRegistry;
            restoredUnits.Clear();
            composition.Append("LANJUT giliran ").Append(resumeSave.turn).Append(": ");
            for (int i = 0; i < resumeSave.units.Count; i++)
            {
                UnitSaveData save = resumeSave.units[i];
                UnitDefinition definition = registry.Resolve(save.definitionKey);
                if (definition == null)
                {
                    Debug.LogWarning($"[Mission] Definisi '{save.definitionKey}' tidak ditemukan saat melanjutkan; unit dilewati.");
                    continue;
                }

                TurnBasedTactics.Boss.BossDefinition boss = registry.FindBoss(definition);
                Unit unit = boss != null
                    ? TurnBasedTactics.Boss.BossFactory.CreateBoss(boss, save.enemy, new GridPosition(save.x, save.z), save.name, spawner.transform)
                    : spawner.SpawnUnitAt(definition, save.enemy, new GridPosition(save.x, save.z), save.name);
                if (unit == null)
                {
                    continue;
                }

                BattleStateSerializer.ApplyPreStart(unit, save);
                SoldierRecord soldier = save.soldierId >= 0 ? session.FindSoldier(save.soldierId) : null;
                if (soldier != null && !save.enemy)
                {
                    ApplyProgression(unit, soldier, registry);
                    soldierByUnit[unit] = soldier.id;
                    killsBySoldier[soldier.id] = save.kills;
                }
                else if (save.enemy && definition == registry.AlienBaseUnit)
                {
                    ApplyMutations(unit);
                }

                restoredUnits.Add(new KeyValuePair<Unit, UnitSaveData>(unit, save));
                composition.Append(i > 0 ? ", " : string.Empty).Append(save.name);
            }

            fallenFromSave.Clear();
            if (resumeSave.fallen != null)
            {
                fallenFromSave.AddRange(resumeSave.fallen);
            }

            if (resumeSave.tactics != null)
            {
                // Salin nilai (field tactics readonly dan dipakai event handler) — sekali saat resume, alokasi tak masalah.
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(resumeSave.tactics), tactics);
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.RestoreTurnNumber(resumeSave.turn);
            }

            return restoredUnits.Count > 0;
        }

        private IEnumerator FinishResume()
        {
            // Dua frame: unit dibuat di SquadSpawner.Start (urutan Start antar objek tidak dijamin), lalu Unit.Start
            // & pasif OnBattleStart berjalan sebelum frame berikutnya.
            yield return null;
            yield return null;
            UnitRegistry registry = config.unitRegistry;
            for (int i = 0; i < restoredUnits.Count; i++)
            {
                BattleStateSerializer.ApplyPostStart(restoredUnits[i].Key, restoredUnits[i].Value, registry);
            }

            BattleStateSerializer.ApplyWorld(resumeSave);
            if (hud != null)
            {
                hud.ShowToast($"Misi dilanjutkan dari giliran {resumeSave.turn}");
            }

            Debug.Log($"[Mission] Pertempuran dilanjutkan dari auto-save giliran {resumeSave.turn} ({restoredUnits.Count} unit).");
            resumeSave = null;
        }

        private void HandleBattleEnded(bool playerWon)
        {
            WriteResult(playerWon ? MissionOutcome.Victory : MissionOutcome.Defeat);
        }

        private void WriteResult(MissionOutcome outcome)
        {
            if (resultWritten)
            {
                return;
            }

            resultWritten = true;
            BattleSaveSystem.Delete();
            if (retreatButton != null)
            {
                retreatButton.gameObject.SetActive(false);
            }

            MissionResult result = new MissionResult
            {
                missionType = request.missionType,
                nodeId = request.nodeId,
                outcome = outcome,
                turns = TurnSystem.Instance != null ? TurnSystem.Instance.TurnNumber : 0,
                tactics = tactics
            };

            int survivors = 0;
            foreach (KeyValuePair<Unit, int> pair in soldierByUnit)
            {
                Unit unit = pair.Key;
                bool alive = unit != null && !unit.IsDead; // Unity null: objek sudah di-Destroy = gugur
                SoldierMissionReport report = new SoldierMissionReport
                {
                    soldierId = pair.Value,
                    survived = alive,
                    hitPoints = alive ? unit.HitPoints : 0,
                    maxHitPoints = alive ? unit.MaxHitPoints : 100,
                    kills = killsBySoldier.TryGetValue(pair.Value, out int kills) ? kills : 0
                };

                if (alive)
                {
                    report.limbHitPoints = ReadLimbs(unit);
                    survivors++;
                }
                else if (limbsAtDeath.TryGetValue(pair.Value, out int[] limbs))
                {
                    report.limbHitPoints = limbs;
                }

                result.enemiesKilled += report.kills;
                result.soldiers.Add(report);
            }

            for (int i = 0; i < fallenFromSave.Count; i++)
            {
                FallenSoldierData fallen = fallenFromSave[i];
                result.enemiesKilled += fallen.kills;
                result.soldiers.Add(new SoldierMissionReport
                {
                    soldierId = fallen.soldierId,
                    survived = false,
                    hitPoints = 0,
                    maxHitPoints = 100,
                    kills = fallen.kills,
                    limbHitPoints = fallen.limbHitPoints
                });
            }

            session.missionResult = result;
            session.hasMissionResult = true;
            session.hasPendingMission = false;
            GameSession.Save();

            string detail = $"{MissionResolver.GetMissionName(request.missionType)} — {request.nodeName}\n" +
                            $"Prajurit selamat: {survivors}/{result.soldiers.Count}   Kill: {result.enemiesKilled}\n" +
                            "Hadiah, XP & luka diproses di peta.";
            if (hud != null)
            {
                // Dipasang di sini (bukan Start) supaya listener MAIN LAGI bawaan BattleHud.Start sudah ada
                // dan bisa diganti total (RemoveAllListeners).
                hud.ConfigureEndButton("KE PETA", ReturnToGeoscape);
                hud.SetEndDetail(detail);
            }

            if (outcome == MissionOutcome.Retreat)
            {
                Debug.Log($"[Mission] Mundur: selamat {survivors}/{result.soldiers.Count}.");
                return;
            }

            Debug.Log($"[Mission] Taktik: head {tactics.headHits}/{tactics.partHits}, jauh {tactics.longRangeHits}, dekat {tactics.shortRangeHits}, " +
                      $"ledakan {tactics.explosiveDamage}, api {tactics.fireDamage}, total {tactics.totalDamage}.");
            Debug.Log($"[Mission] Selesai: {result.outcome}, selamat {survivors}/{result.soldiers.Count}, kill {result.enemiesKilled}, giliran {result.turns}.");
        }

        private static int[] ReadLimbs(Unit unit)
        {
            int[] values = new int[SoldierRecord.LimbCount];
            for (int i = 0; i < values.Length; i++)
            {
                BodyPartType part = (BodyPartType)i;
                values[i] = unit.Limbs != null && unit.Limbs.HasPart(part) ? unit.Limbs.GetHitPoints(part) : -1;
            }

            return values;
        }

        public void ReturnToGeoscape()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(geoscapeSceneName);
        }

        /// <summary>Adapter kecil: SquadSpawner hanya mengenal interface, bukan MissionBridge.</summary>
        private sealed class Provider : ISquadProvider
        {
            private readonly MissionBridge owner;

            public Provider(MissionBridge owner)
            {
                this.owner = owner;
            }

            public bool TrySpawn(SquadSpawner spawner, StringBuilder composition) => owner.SpawnMissionSquad(spawner, composition);
        }
    }
}
