using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Actions;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Pathfinding;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.AI
{
    /// <summary>
    /// AI musuh sederhana berbasis skor (utility AI), dijalankan TurnSystem pada fase Musuh.
    /// Untuk tiap musuh secara berurutan:
    ///   1. Kumpulkan tile yang bisa dicapai sambil MENYISAKAN AP untuk menembak.
    ///   2. Beri skor tiap tile: bisa melihat target (LoS) + cover terhadap pemain + jarak ideal - biaya AP
    ///      - jumlah pemain yang bisa menembaknya tanpa cover (terekspos).
    ///   3. Jalan ke tile terbaik (Overwatch pemain bisa memotong di tengah jalan).
    ///   4. Tembak target yang paling terlihat (target yang sudah ditembak rekan di fase ini diberi penalti
    ///      sesuai AIDifficultyDefinition); bila tidak ada target terlihat, masuk Overwatch.
    ///
    /// Item: medkit dipakai ke diri sendiri bila HP di bawah ambang di awal aksi; granat dilempar bila
    /// mengenai ≥ 2 lawan, atau bila tidak ada lawan yang bisa ditembak tapi granat bisa mengenai lawan
    /// (mis. lawan di balik full cover) tanpa melukai kawan.
    ///
    /// Faksi yang dikendalikan bisa diganti (controlsEnemies = false) supaya AutoBattleSimulator bisa memakai
    /// otak yang sama untuk sisi pemain saat mengukur win rate balancing.
    ///
    /// Trade-off Android: penilaian tile memanggil LoS (6 Linecast) per tile per pemain. Dengan ~60 tile x 2 pemain
    /// = ~720 Linecast per musuh, cukup murah untuk sekali per giliran, tapi tetap dicicil:
    /// setiap 'tilesPerFrame' tile, coroutine yield satu frame supaya tidak ada frame spike.
    /// </summary>
    public class EnemyAI : MonoBehaviour, ITurnPhaseRunner
    {
        [SerializeField] private CameraController cameraController;

        [Tooltip("Layer yang bisa dikenai peluru (Ground | Obstacle | Unit).")]
        [SerializeField] private LayerMask projectileMask = ~0;

        [Header("Kesulitan")]
        [Tooltip("Profil akurasi & pemilihan target (ScriptableObject). Kosong = pakai Fallback Spread Multiplier.")]
        [SerializeField] private AIDifficultyDefinition difficulty;

        [Tooltip("Dipakai hanya bila Difficulty kosong.")]
        [SerializeField, Min(0.5f)] private float aimSpreadMultiplier = 1.5f;

        [Header("Faksi")]
        [Tooltip("true = mengendalikan musuh (normal). false = mengendalikan unit pemain (simulasi balancing).")]
        [SerializeField] private bool controlsEnemies = true;

        [Tooltip("Daftarkan diri ke TurnSystem sebagai penjalan fase musuh.")]
        [SerializeField] private bool registerAsEnemyPhaseRunner = true;

        [Header("Tempo")]
        [Tooltip("Jeda 'berpikir' sebelum tiap musuh beraksi (detik).")]
        [SerializeField, Min(0f)] private float thinkDelay = 0.5f;

        [Tooltip("Jumlah tile yang dinilai per frame (sisanya di frame berikutnya).")]
        [SerializeField, Min(1)] private int tilesPerFrame = 12;

        [Header("Bobot Skor Tile")]
        [SerializeField] private float visibleTargetScore = 40f;
        [SerializeField] private float fullCoverScore = 30f;
        [SerializeField] private float halfCoverScore = 15f;
        [SerializeField] private float exposedPenalty = 12f;

        [Tooltip("Jarak tembak favorit (tile). Menjauh/mendekat dari angka ini mengurangi skor.")]
        [SerializeField, Min(1f)] private float preferredRangeTiles = 5f;

        [SerializeField] private float rangePenaltyPerTile = 2f;
        [SerializeField] private float apCostPenalty = 3f;

        [Header("Item")]
        [Tooltip("Pakai medkit ke diri sendiri bila HP di bawah fraksi ini.")]
        [SerializeField, Range(0f, 1f)] private float medkitHealthThreshold = 0.5f;

        [Tooltip("Bobot damage ke kawan saat menilai lemparan granat (2 = luka kawan dihitung dua kali lipat).")]
        [SerializeField, Min(0f)] private float friendlyFireWeight = 2f;

        [Tooltip("Perkiraan fraksi peluru yang kena saat menembak, untuk membandingkan tembakan vs granat.")]
        [SerializeField, Range(0.05f, 1f)] private float expectedShotHitRate = 0.5f;

        [Header("Skill")]
        [Tooltip("Nilai minimum (satuan perkiraan damage) agar skill dipakai bila masih menyisakan AP untuk menembak.")]
        [SerializeField, Min(0f)] private float minAbilityValue = 8f;

        [Tooltip("Dash/Jet Jump dipakai bila skor tile tujuan lebih tinggi sebanyak ini dari tile sekarang.")]
        [SerializeField, Min(0f)] private float repositionMinGain = 12f;

        [Tooltip("Bonus skor tile di sebelah lawan bila unit punya serangan melee (Bash/Shield Bash) yang siap.")]
        [SerializeField] private float meleeAdjacencyScore = 25f;

        [Tooltip("Penalti skor tile api/asam (bila tidak kebal).")]
        [SerializeField] private float hazardPenalty = 25f;

        private readonly List<Unit> playerUnits = new List<Unit>(8); // = unit lawan dari faksi yang dikendalikan
        private readonly List<Unit> targetedThisPhase = new List<Unit>(8);
        private readonly List<GridPosition> candidates = new List<GridPosition>(128);
        private readonly List<int> candidateCosts = new List<int>(128);
        private readonly List<GridPosition> path = new List<GridPosition>(32);
        private readonly BurstResult burstResult = new BurstResult();
        private readonly List<BlastHit> blastHits = new List<BlastHit>(8);
        private readonly List<Unit> actedThisPhase = new List<Unit>(8);
        private readonly List<GridPosition> abilityTiles = new List<GridPosition>(64);
        private readonly AbilityAIQuery aiQuery = new AbilityAIQuery();
        private bool currentHasMelee;

        private GridPathfinder pathfinder;
        private bool moveFinished;

        public AIDifficultyDefinition Difficulty => difficulty;
        public CameraController CameraController => cameraController;
        public LayerMask ProjectileMask => projectileMask;

        /// <summary>
        /// Konfigurasi saat runtime, dipanggil TEPAT setelah AddComponent (sebelum Start).
        /// Dipakai AutoBattleSimulator untuk membuat "AI pemain" dari template EnemyAI di scene.
        /// </summary>
        public void Configure(bool controlEnemies, bool registerAsRunner, AIDifficultyDefinition aiDifficulty,
            CameraController camera, LayerMask mask, float delay)
        {
            controlsEnemies = controlEnemies;
            registerAsEnemyPhaseRunner = registerAsRunner;
            difficulty = aiDifficulty;
            cameraController = camera;
            projectileMask = mask;
            thinkDelay = delay;
        }

        private void Start()
        {
            pathfinder = new GridPathfinder(LevelGrid.Instance);
            if (!registerAsEnemyPhaseRunner)
            {
                return;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.RegisterEnemyPhaseRunner(this);
            }
            else
            {
                Debug.LogError("EnemyAI: TurnSystem tidak ditemukan.", this);
            }
        }

        // ------------------------------------------------------------------
        // Fase musuh
        // ------------------------------------------------------------------

        public IEnumerator RunPhase()
        {
            // Unit dipilih satu per satu dari daftar terkini (bukan salinan di awal fase): unit yang baru saja
            // di-Mind Control oleh faksi ini ikut beraksi, unit yang direbut lawan otomatis terlewati.
            actedThisPhase.Clear();
            targetedThisPhase.Clear();
            for (int guard = 0; guard < 24; guard++)
            {
                if (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded)
                {
                    yield break;
                }

                Unit next = FindNextActor();
                if (next == null)
                {
                    yield break;
                }

                actedThisPhase.Add(next);
                yield return ActUnit(next);
            }
        }

        private Unit FindNextActor()
        {
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];
                if (unit.IsEnemy == controlsEnemies && unit.IsSoldier && unit.IsRegistered && !actedThisPhase.Contains(unit))
                {
                    return unit;
                }
            }

            return null;
        }

        private IEnumerator ActUnit(Unit enemy)
        {
            CollectPlayers(enemy);
            if (playerUnits.Count == 0)
            {
                yield break;
            }

            if (cameraController != null && !enemy.IsHiddenFromPlayer)
            {
                cameraController.FocusOn(enemy.transform.position);
            }

            yield return new WaitForSeconds(thinkDelay);

            // --- 0. Obati diri sendiri bila luka parah (sebelum menghitung anggaran gerak).
            ItemActionSystem items = ItemActionSystem.Instance;
            if (items != null && enemy.HitPoints < enemy.MaxHitPoints * medkitHealthThreshold &&
                enemy.Inventory.TryFind(out MedkitDefinition medkit) && items.CanUse(enemy, medkit, out _))
            {
                yield return items.Use(enemy, medkit, enemy.GridPosition);
                yield return new WaitForSeconds(thinkDelay * 0.5f);
            }

            bool canUseWeapon = CanUseWeapon(enemy);
            currentHasMelee = HasUsableMelee(enemy);

            // --- 0b. Skill gerak (Dash / Jet Jump) bila dari posisi sekarang tidak ada target.
            if (!enemy.IsImmobile) // boss berakar tidak memakai skill gerak
            {
                yield return TryRepositionWithAbility(enemy, canUseWeapon);
            }

            if (enemy.IsDead || (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded))
            {
                yield break;
            }

            // --- 1. Anggaran gerak: sisakan AP untuk menembak bila senjata bisa dipakai.
            int shotCost = canUseWeapon ? enemy.ShotCost : 0;
            int moveBudgetAp = Mathf.Max(0, enemy.ActionPoints - shotCost);
            int maxMoveCost = enemy.IsImmobile
                ? 0 // boss 2x2 berakar: hanya menilai posisi sekarang
                : Mathf.FloorToInt(moveBudgetAp * enemy.MovePointsPerActionPoint / Mathf.Max(0.01f, enemy.MoveCostMultiplier));

            // --- 2. Kandidat tile (posisi sekarang selalu ikut dinilai, biaya 0).
            candidates.Clear();
            candidateCosts.Clear();
            candidates.Add(enemy.GridPosition);
            candidateCosts.Add(0);
            if (maxMoveCost > 0)
            {
                pathfinder.GetReachablePositions(enemy.GridPosition, maxMoveCost, enemy, path);
                for (int i = 0; i < path.Count; i++)
                {
                    candidates.Add(path[i]);
                    candidateCosts.Add(pathfinder.GetCostFromLastSearch(path[i]));
                }
            }

            GridPosition bestTile = enemy.GridPosition;
            float bestScore = float.MinValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                float score = ScoreTile(enemy, candidates[i], candidateCosts[i], canUseWeapon);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestTile = candidates[i];
                }

                if ((i + 1) % tilesPerFrame == 0)
                {
                    yield return null; // cicil penilaian ke beberapa frame
                }
            }

            // --- 3. Gerak.
            if (bestTile != enemy.GridPosition &&
                pathfinder.TryFindPath(enemy.GridPosition, bestTile, enemy, path, out int pathCost, maxMoveCost))
            {
                int apCost = enemy.GetActionPointCostForPath(pathCost);
                if (enemy.TrySpendActionPoints(apCost))
                {
                    Debug.Log($"[AI] '{enemy.name}' bergerak ke {bestTile} ({apCost} AP, skor {bestScore:0.0}).");
                    yield return MoveAlong(enemy);
                }
            }

            // --- 4. Aksi: skill, granat, atau tembak (berulang selama AP & pilihan masih ada).
            for (int step = 0; step < 6; step++)
            {
                if (enemy.IsDead || (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded))
                {
                    yield break; // tumbang kena Overwatch/Return Fire, atau pertempuran sudah selesai
                }

                CollectPlayers(enemy);
                if (playerUnits.Count == 0)
                {
                    break;
                }

                canUseWeapon = CanUseWeapon(enemy);
                Unit target = canUseWeapon ? PickTarget(enemy) : null;
                bool canShoot = target != null && enemy.CanSpendActionPoints(enemy.ShotCost);
                float shotValue = canShoot ? EstimateShotValue(enemy, target) : 0f;

                // Skill: dipakai bila nilainya cukup DAN (masih menyisakan AP untuk menembak, atau lebih bernilai dari tembakan).
                float abilityValue = PickAbility(enemy, target, shotValue, canShoot, out ActiveAbilitySlot slot, out GridPosition abilityTile);
                if (slot != null)
                {
                    bool keepsShot = !canShoot || enemy.ActionPoints - enemy.Abilities.GetCost(slot) >= enemy.ShotCost;
                    float threshold = keepsShot ? minAbilityValue : shotValue;
                    if (abilityValue >= threshold)
                    {
                        yield return new WaitForSeconds(thinkDelay * 0.5f);
                        yield return enemy.Abilities.Use(slot, abilityTile);
                        yield return WaitUnitSettled(enemy);
                        continue;
                    }
                }

                if (items != null && TryPickGrenadeTarget(enemy, items, shotValue, out GrenadeDefinition grenade, out GridPosition grenadeTile))
                {
                    yield return new WaitForSeconds(thinkDelay * 0.5f);
                    yield return items.Use(enemy, grenade, grenadeTile);
                    continue;
                }

                if (canShoot && enemy.TrySpendActionPoints(enemy.ShotCost))
                {
                    targetedThisPhase.Add(target);
                    yield return new WaitForSeconds(thinkDelay * 0.5f);
                    yield return Shoot(enemy, target);
                    continue;
                }

                break;
            }

            if (enemy.IsDead || (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded))
            {
                yield break;
            }

            // --- 5. Sisa AP: siaga (bila senjata siap) menunggu lawan lewat.
            if (OverwatchSystem.Instance != null && OverwatchSystem.Instance.TryEnterOverwatch(enemy, out _))
            {
                Debug.Log($"[AI] '{enemy.name}' siaga (Overwatch).");
            }

            yield return new WaitForSeconds(thinkDelay * 0.5f);
        }

        private bool CanUseWeapon(Unit unit) =>
            unit.CanFireWeapon(out _) &&
            (unit.Abilities == null || unit.Abilities.CanAttack);

        private IEnumerator MoveAlong(Unit enemy)
        {
            moveFinished = false;
            enemy.MoveAlongPath(path, () => moveFinished = true);
            while (!moveFinished)
            {
                if (cameraController != null && !enemy.IsDead && !enemy.IsHiddenFromPlayer)
                {
                    cameraController.FocusOn(enemy.transform.position);
                }

                yield return null;
            }
        }

        /// <summary>Tunggu unit berhenti bergerak / reaksi Overwatch selesai (setelah skill gerak, dorongan, dsb.).</summary>
        private static IEnumerator WaitUnitSettled(Unit unit)
        {
            for (int frame = 0; frame < 600 && !unit.IsDead && (unit.IsMoving || unit.IsMovementPaused); frame++)
            {
                yield return null;
            }
        }

        // ------------------------------------------------------------------
        // Skill
        // ------------------------------------------------------------------

        /// <summary>
        /// Nilai skill terbaik yang bisa dipakai sekarang. Tiap skill menilai dirinya sendiri (EvaluateForAI) dengan
        /// satuan "perkiraan damage", jadi AI tidak perlu tahu detail 30 skill (Open/Closed). Skill gerak dinilai
        /// terpisah di TryRepositionWithAbility.
        /// </summary>
        private float PickAbility(Unit enemy, Unit shotTarget, float shotValue, bool canShoot, out ActiveAbilitySlot bestSlot, out GridPosition bestTile)
        {
            bestSlot = null;
            bestTile = enemy.GridPosition;
            UnitAbilities abilities = enemy.Abilities;
            if (abilities == null || abilities.Actives.Count == 0)
            {
                return 0f;
            }

            aiQuery.User = enemy;
            aiQuery.ShotTarget = shotTarget;
            aiQuery.ShotValue = shotValue;
            aiQuery.CanShootNow = canShoot;
            aiQuery.Opponents.Clear();
            aiQuery.Opponents.AddRange(playerUnits);
            aiQuery.Allies.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (!units[i].IsDead && units[i].IsEnemy == enemy.IsEnemy)
                {
                    aiQuery.Allies.Add(units[i]);
                }
            }

            float bestValue = 0f;
            var slots = abilities.Actives;
            for (int i = 0; i < slots.Count; i++)
            {
                ActiveAbilitySlot slot = slots[i];
                if (slot.Definition is MoveAbility || !abilities.CanUse(slot, out _))
                {
                    continue;
                }

                float value = slot.Definition.EvaluateForAI(aiQuery, out GridPosition tile);
                if (value > bestValue && slot.Definition.IsValidTarget(enemy, tile, out _))
                {
                    bestValue = value;
                    bestSlot = slot;
                    bestTile = tile;
                }
            }

            return bestValue;
        }

        /// <summary>
        /// Dash / Jet Jump: bila dari tile sekarang tidak ada target, nilai semua tujuan skill dengan ScoreTile yang
        /// sama dengan gerak biasa. Dipakai bila jauh lebih baik dan masih menyisakan AP untuk menembak.
        /// </summary>
        private IEnumerator TryRepositionWithAbility(Unit enemy, bool canUseWeapon)
        {
            UnitAbilities abilities = enemy.Abilities;
            if (abilities == null || (canUseWeapon && PickTarget(enemy) != null && !currentHasMelee))
            {
                yield break;
            }

            var slots = abilities.Actives;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!(slots[i].Definition is MoveAbility move) || !abilities.CanUse(slots[i], out _))
                {
                    continue;
                }

                int cost = abilities.GetCost(slots[i]);
                if (canUseWeapon && enemy.ActionPoints - cost < enemy.ShotCost)
                {
                    continue;
                }

                move.CollectDestinations(enemy, abilityTiles);
                float currentScore = ScoreTile(enemy, enemy.GridPosition, 0, canUseWeapon);
                float bestScore = currentScore + repositionMinGain;
                GridPosition best = enemy.GridPosition;
                for (int t = 0; t < abilityTiles.Count; t++)
                {
                    float score = ScoreTile(enemy, abilityTiles[t], 0, canUseWeapon);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = abilityTiles[t];
                    }

                    if ((t + 1) % tilesPerFrame == 0)
                    {
                        yield return null;
                    }
                }

                if (best != enemy.GridPosition)
                {
                    yield return abilities.Use(slots[i], best);
                    yield return WaitUnitSettled(enemy);
                    yield break;
                }
            }
        }

        private static bool HasUsableMelee(Unit unit)
        {
            UnitAbilities abilities = unit.Abilities;
            if (abilities == null)
            {
                return false;
            }

            for (int i = 0; i < abilities.Actives.Count; i++)
            {
                if (abilities.Actives[i].Definition is MeleeAbility && abilities.Actives[i].Cooldown == 0)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------
        // Penilaian
        // ------------------------------------------------------------------

        /// <summary>
        /// Skor satu tile. Semua komponen dijumlah (utility AI linear):
        ///   + visibleTargetScore x fraksi tubuh target terbaik yang terlihat (hanya bila bisa menembak)
        ///   + bonus cover terhadap pemain terdekat (Full/Half)
        ///   - exposedPenalty x jumlah pemain yang melihat tile ini tanpa cover (risiko diserang balik)
        ///   - |jarak ke pemain terdekat - jarak favorit| x rangePenaltyPerTile
        ///   - biaya AP gerak x apCostPenalty (lebih suka tidak boros gerak)
        /// </summary>
        private float ScoreTile(Unit enemy, GridPosition tile, int moveCost, bool canUseWeapon)
        {
            LevelGrid levelGrid = LevelGrid.Instance;
            LineOfSightSystem lineOfSight = LineOfSightSystem.Instance;
            Vector3 tileWorld = levelGrid.GetWorldPosition(tile);

            float bestVisibility = 0f;
            float nearestDistanceSqr = float.MaxValue;
            Unit nearest = null;
            int exposedTo = 0;

            for (int i = 0; i < playerUnits.Count; i++)
            {
                Unit player = playerUnits[i];
                Vector3 playerWorld = levelGrid.GetWorldPosition(player.GridPosition);
                float distanceSqr = (playerWorld - tileWorld).sqrMagnitude;
                if (distanceSqr < nearestDistanceSqr)
                {
                    nearestDistanceSqr = distanceSqr;
                    nearest = player;
                }

                if (lineOfSight == null)
                {
                    continue;
                }

                VisibilityResult visibility = lineOfSight.Evaluate(tile, player);
                if (visibility.VisibleFraction > bestVisibility)
                {
                    bestVisibility = visibility.VisibleFraction;
                }

                // LoS simetris (mata ke badan): bila tile ini melihat pemain, pemain juga bisa menembak ke sini.
                if (visibility.HasLineOfSight &&
                    CoverSystem.GetCoverAgainst(levelGrid, tile, playerWorld + Vector3.up * lineOfSight.EyeHeight) == CoverType.None)
                {
                    exposedTo++;
                }
            }

            float score = 0f;
            if (canUseWeapon)
            {
                score += bestVisibility * visibleTargetScore;
            }

            if (nearest != null)
            {
                Vector3 nearestEye = levelGrid.GetWorldPosition(nearest.GridPosition) +
                                     Vector3.up * (lineOfSight != null ? lineOfSight.EyeHeight : 1.6f);
                CoverType cover = CoverSystem.GetCoverAgainst(levelGrid, tile, nearestEye);
                if (cover == CoverType.Full) score += fullCoverScore;
                else if (cover == CoverType.Half) score += halfCoverScore;

                float distanceTiles = Mathf.Sqrt(nearestDistanceSqr) / levelGrid.CellSize;
                score -= Mathf.Abs(distanceTiles - preferredRangeTiles) * rangePenaltyPerTile;
            }

            score -= exposedTo * exposedPenalty;
            score -= enemy.GetActionPointCostForPath(moveCost) * apCostPenalty;

            // Unit melee (Juggernaut/Bastion) suka berdiri tepat di sebelah lawan.
            if (currentHasMelee && nearest != null && tile.ChebyshevDistance(nearest.GridPosition) == 1 && !nearest.IsDeployable)
            {
                score += meleeAdjacencyScore;
            }

            // Hindari api/asam kecuali kebal.
            if (HazardSystem.Instance != null && HazardSystem.Instance.GetHazard(tile) != HazardType.None &&
                (enemy.Abilities == null || enemy.Abilities.Immunities == Data.DamageTypeMask.None))
            {
                score -= hazardPenalty;
            }

            return score;
        }

        /// <summary>
        /// Coba tiap tile lawan sebagai sasaran granat (simulasi lintasan & ledakan yang sama dengan pemain).
        /// Nilai = damage ke lawan - friendlyFireWeight x damage ke kawan (termasuk diri sendiri).
        /// Dipakai bila mengenai ≥ 2 lawan, atau nilainya melebihi perkiraan damage tembakan terbaik
        /// (shotValue = 0 bila tidak ada lawan yang bisa ditembak).
        /// </summary>
        private bool TryPickGrenadeTarget(Unit enemy, ItemActionSystem items, float shotValue, out GrenadeDefinition grenade, out GridPosition tile)
        {
            tile = default;
            if (!enemy.Inventory.TryFind(out grenade) || !items.CanUse(enemy, grenade, out _))
            {
                return false;
            }

            float bestValue = 0f;
            int bestOpponentsHit = 0;
            bool found = false;
            for (int i = 0; i < playerUnits.Count; i++)
            {
                GridPosition candidate = playerUnits[i].GridPosition;
                if (playerUnits[i].IsDeployable || !items.IsValidTarget(enemy, grenade, candidate, out _))
                {
                    continue;
                }

                items.SimulateGrenade(enemy, grenade, candidate, blastHits, out _);
                float value = 0f;
                int opponentsHit = 0;
                for (int h = 0; h < blastHits.Count; h++)
                {
                    if (blastHits[h].unit.IsEnemy == enemy.IsEnemy)
                    {
                        value -= blastHits[h].damage * friendlyFireWeight;
                    }
                    else
                    {
                        value += blastHits[h].damage;
                        opponentsHit++;
                    }
                }

                if (value > bestValue)
                {
                    bestValue = value;
                    bestOpponentsHit = opponentsHit;
                    tile = candidate;
                    found = true;
                }
            }

            return found && (bestOpponentsHit >= 2 || bestValue > shotValue);
        }

        /// <summary>Perkiraan damage tembakan: peluru x damage x fraksi tubuh terlihat x peluang kena rata-rata.</summary>
        private float EstimateShotValue(Unit enemy, Unit target)
        {
            if (target == null || enemy.Weapon == null || LineOfSightSystem.Instance == null)
            {
                return 0f;
            }

            // Armor badan target mengurangi damage tiap peluru (pipeline DamageResolver).
            float visibility = LineOfSightSystem.Instance.Evaluate(enemy.GridPosition, target).VisibleFraction;
            int armor = target.Limbs != null ? target.Limbs.GetArmor(Data.BodyPartType.Torso) : 0;
            int perBullet = Mathf.Max(1, enemy.Weapon.DamagePerBullet - armor);
            return enemy.Weapon.BulletsPerShot * perBullet * visibility * expectedShotHitRate;
        }

        /// <summary>
        /// Target = pemain dengan nilai terbesar: fraksi tubuh terlihat x (1 - focusFirePenalty bila sudah
        /// ditembak rekan di fase ini). Seri → yang lebih dekat.
        /// </summary>
        private Unit PickTarget(Unit enemy)
        {
            LineOfSightSystem lineOfSight = LineOfSightSystem.Instance;
            if (lineOfSight == null)
            {
                return null;
            }

            Unit best = null;
            float bestVisibility = 0f;
            float bestDistanceSqr = float.MaxValue;
            float maxRangeSqr = enemy.Weapon.MaxRange * enemy.Weapon.MaxRange;

            for (int i = 0; i < playerUnits.Count; i++)
            {
                Unit player = playerUnits[i];
                float distanceSqr = (player.transform.position - enemy.transform.position).sqrMagnitude;
                if (distanceSqr > maxRangeSqr)
                {
                    continue;
                }

                float visibility = lineOfSight.Evaluate(enemy.GridPosition, player).VisibleFraction;
                if (visibility <= 0f)
                {
                    continue;
                }

                if (difficulty != null && targetedThisPhase.Contains(player))
                {
                    visibility *= 1f - difficulty.FocusFirePenalty; // sebar tembakan antar target
                }

                // Decoy (prioritas > 1) sengaja lebih menarik untuk ditembak.
                if (player.Definition != null)
                {
                    visibility *= player.Definition.TargetPriority;
                }

                if (visibility > bestVisibility + 0.01f ||
                    (Mathf.Abs(visibility - bestVisibility) <= 0.01f && distanceSqr < bestDistanceSqr))
                {
                    best = player;
                    bestVisibility = visibility;
                    bestDistanceSqr = distanceSqr;
                }
            }

            return best;
        }

        private IEnumerator Shoot(Unit enemy, Unit target)
        {
            // Bidik tengah badan target (+ aim error dari profil kesulitan). AI tidak "curang": memakai spread &
            // proyektil yang sama dengan pemain.
            Vector3 eye = LineOfSightSystem.Instance.GetEyePosition(enemy.GridPosition);
            Vector3 aimPoint = target.transform.position + Vector3.up * 0.2f;
            if (difficulty != null)
            {
                aimPoint = difficulty.ApplyAimError(aimPoint, eye);
            }

            Vector3 direction = (aimPoint - eye).normalized;
            Vector3 muzzle = BurstFire.GetMuzzlePosition(eye, direction);
            direction = (aimPoint - muzzle).normalized;

            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude > 0.0001f)
            {
                enemy.transform.rotation = Quaternion.LookRotation(flat);
            }

            yield return BurstFire.Fire(enemy, target, enemy.Weapon, muzzle, direction,
                Mathf.Min(BurstFire.GetSpreadAngle(enemy, enemy.Weapon) * SpreadMultiplier, BurstFire.MaxSpreadAngle),
                projectileMask, burstResult);
            Debug.Log($"[AI] '{enemy.name}' menembak '{target.name}': {burstResult.OnTarget} dari {burstResult.Fired} peluru kena.");
        }

        private float SpreadMultiplier => difficulty != null ? difficulty.AimSpreadMultiplier : aimSpreadMultiplier;

        /// <summary>
        /// Kumpulkan unit LAWAN dari unit yang sedang beraksi (nama lama: "players"), termasuk turret/decoy.
        /// Unit dalam Stealth tidak terlihat oleh AI.
        /// </summary>
        private void CollectPlayers(Unit actor)
        {
            playerUnits.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (AbilityUtil.CanTarget(actor, units[i]) && units[i].IsRegistered)
                {
                    playerUnits.Add(units[i]);
                }
            }
        }
    }
}
