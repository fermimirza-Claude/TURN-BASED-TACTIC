using System.Collections;
using System.Collections.Generic;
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

        private readonly List<Unit> actingEnemies = new List<Unit>(8);
        private readonly List<Unit> playerUnits = new List<Unit>(8); // = unit lawan dari faksi yang dikendalikan
        private readonly List<Unit> targetedThisPhase = new List<Unit>(8);
        private readonly List<GridPosition> candidates = new List<GridPosition>(128);
        private readonly List<int> candidateCosts = new List<int>(128);
        private readonly List<GridPosition> path = new List<GridPosition>(32);
        private readonly BurstResult burstResult = new BurstResult();
        private readonly List<BlastHit> blastHits = new List<BlastHit>(8);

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
            // Salin daftar dulu: AllUnits bisa berubah saat ada unit mati di tengah fase.
            actingEnemies.Clear();
            targetedThisPhase.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].IsEnemy == controlsEnemies && !units[i].IsDead)
                {
                    actingEnemies.Add(units[i]);
                }
            }

            for (int i = 0; i < actingEnemies.Count; i++)
            {
                Unit enemy = actingEnemies[i];
                if (enemy == null || enemy.IsDead || TurnSystem.Instance.BattleEnded)
                {
                    continue;
                }

                yield return ActUnit(enemy);
            }
        }

        private IEnumerator ActUnit(Unit enemy)
        {
            CollectPlayers();
            if (playerUnits.Count == 0)
            {
                yield break;
            }

            if (cameraController != null)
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

            // --- 1. Anggaran gerak: sisakan AP untuk menembak bila senjata bisa dipakai.
            bool canUseWeapon = enemy.Weapon != null && (enemy.Limbs == null || enemy.Limbs.CanUseWeapon(enemy.Weapon, out _));
            int shotCost = canUseWeapon ? enemy.Weapon.ActionPointCost : 0;
            int moveBudgetAp = Mathf.Max(0, enemy.ActionPoints - shotCost);
            int maxMoveCost = Mathf.FloorToInt(moveBudgetAp * enemy.MovePointsPerActionPoint / Mathf.Max(0.01f, enemy.MoveCostMultiplier));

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
                    moveFinished = false;
                    enemy.MoveAlongPath(path, () => moveFinished = true);
                    while (!moveFinished)
                    {
                        if (cameraController != null && !enemy.IsDead)
                        {
                            cameraController.FocusOn(enemy.transform.position);
                        }

                        yield return null;
                    }
                }
            }

            if (enemy.IsDead || (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded))
            {
                yield break; // tumbang kena Overwatch di jalan, atau pertempuran sudah selesai
            }

            // --- 4. Granat, tembak, atau siaga.
            CollectPlayers();
            Unit target = canUseWeapon ? PickTarget(enemy) : null;
            float shotValue = EstimateShotValue(enemy, target);
            if (items != null && TryPickGrenadeTarget(enemy, items, shotValue, out GrenadeDefinition grenade, out GridPosition grenadeTile))
            {
                yield return new WaitForSeconds(thinkDelay * 0.5f);
                yield return items.Use(enemy, grenade, grenadeTile);
            }
            else if (target != null && enemy.TrySpendActionPoints(enemy.Weapon.ActionPointCost))
            {
                targetedThisPhase.Add(target);
                yield return new WaitForSeconds(thinkDelay * 0.5f);
                yield return Shoot(enemy, target);
            }
            else if (OverwatchSystem.Instance != null && OverwatchSystem.Instance.TryEnterOverwatch(enemy, out _))
            {
                // Tidak ada target terlihat: siaga menunggu pemain lewat.
            }
            else
            {
                Debug.Log($"[AI] '{enemy.name}' tidak punya aksi lain.");
            }

            yield return new WaitForSeconds(thinkDelay * 0.5f);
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
                if (!items.IsValidTarget(enemy, grenade, candidate, out _))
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

            float visibility = LineOfSightSystem.Instance.Evaluate(enemy.GridPosition, target).VisibleFraction;
            return enemy.Weapon.BulletsPerShot * enemy.Weapon.DamagePerBullet * visibility * expectedShotHitRate;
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

        /// <summary>Kumpulkan unit LAWAN dari faksi yang dikendalikan (nama lama: "players").</summary>
        private void CollectPlayers()
        {
            playerUnits.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].IsEnemy != controlsEnemies && !units[i].IsDead)
                {
                    playerUnits.Add(units[i]);
                }
            }
        }
    }
}
