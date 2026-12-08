using System;
using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Overwatch: unit menghabiskan sisa AP-nya untuk siaga. Selama giliran lawan, saat unit lawan tiba di tile
    /// yang berada dalam jangkauan siaga DAN terlihat (LoS), gerakannya di-pause, unit siaga menembak satu burst
    /// (proyektil nyata, aturan balistik sama dengan tembakan biasa), lalu gerakan dilanjutkan bila masih hidup.
    /// Satu siaga = satu reaksi. Siaga hilang saat fase pemiliknya dimulai lagi.
    ///
    /// Trade-off Android: pengecekan hanya terjadi saat unit tiba di tile (event OnAnyUnitTileReached),
    /// bukan tiap frame, dan hanya untuk unit yang sedang siaga (biasanya 0-4), jadi biayanya kecil
    /// (6 Linecast per penjaga per tile).
    /// </summary>
    public class OverwatchSystem : MonoBehaviour
    {
        public static OverwatchSystem Instance { get; private set; }

        /// <summary>Parameter: unit yang status siaganya berubah.</summary>
        public event Action<Unit> OnOverwatchChanged;

        /// <summary>Parameter: penjaga, target. Dipanggil tepat sebelum tembakan reaksi (untuk UI/efek).</summary>
        public event Action<Unit, Unit> OnReactionFired;

        [Tooltip("Layer yang bisa dikenai peluru (Ground | Obstacle | Unit).")]
        [SerializeField] private LayerMask projectileMask = ~0;

        [Tooltip("Jangkauan siaga dalam tile (radius).")]
        [SerializeField, Min(1f)] private float rangeInTiles = 8f;

        [Tooltip("Profil akurasi untuk reaksi Overwatch MUSUH (spread & aim error). Kosong = seakurat pemain.")]
        [SerializeField] private AIDifficultyDefinition enemyDifficulty;

        [Tooltip("Jeda sebelum tembakan reaksi (detik), supaya pemain sempat melihat apa yang terjadi.")]
        [SerializeField, Min(0f)] private float reactionDelay = 0.25f;

        [Header("Visual")]
        [SerializeField] private Color playerRingColor = new Color(0.3f, 0.8f, 1f, 0.8f);
        [SerializeField] private Color enemyRingColor = new Color(1f, 0.35f, 0.25f, 0.8f);
        [SerializeField, Min(8)] private int ringSegments = 64;
        [SerializeField, Min(0.01f)] private float ringWidth = 0.08f;

        private readonly List<Unit> watchers = new List<Unit>(8);
        private readonly List<Unit> triggeredWatchers = new List<Unit>(8);
        private readonly List<LineRenderer> rings = new List<LineRenderer>(8);
        private readonly BurstResult burstResult = new BurstResult();
        private Material ringMaterial;
        private bool subscribedToTurns;

        public IReadOnlyList<Unit> Watchers => watchers;

        /// <summary>Jangkauan siaga dalam meter dunia.</summary>
        public float RangeMeters => rangeInTiles * (LevelGrid.Instance != null ? LevelGrid.Instance.CellSize : 2f);

        private void Awake()
        {
            Instance = this;
            ringMaterial = new Material(Shader.Find("Sprites/Default")) { name = "OverwatchRing (Runtime)" };
        }

        private void OnEnable()
        {
            Unit.OnAnyUnitTileReached += HandleUnitTileReached;
            Unit.OnAnyUnitDied += HandleUnitDied;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitTileReached -= HandleUnitTileReached;
            Unit.OnAnyUnitDied -= HandleUnitDied;
        }

        private void Start()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged += HandlePhaseChanged;
                subscribedToTurns = true;
            }
        }

        private void OnDestroy()
        {
            if (subscribedToTurns && TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged -= HandlePhaseChanged;
            }

            if (Instance == this)
            {
                Instance = null;
            }

            if (ringMaterial != null)
            {
                Destroy(ringMaterial);
            }
        }

        // ------------------------------------------------------------------
        // API
        // ------------------------------------------------------------------

        /// <summary>Syarat siaga: punya senjata yang bisa dipakai (cek limb) dan AP &gt;= biaya tembak.</summary>
        public bool CanEnterOverwatch(Unit unit, out string reason)
        {
            reason = null;
            if (unit == null || unit.IsDead || unit.Weapon == null)
            {
                reason = "Tidak ada senjata";
                return false;
            }

            if (unit.IsOnOverwatch)
            {
                reason = "Sudah siaga";
                return false;
            }

            if (unit.Abilities != null && !unit.Abilities.CanAttack)
            {
                reason = "Panik: tidak bisa siaga";
                return false;
            }

            if (!unit.CanSpendActionPoints(unit.ShotCost))
            {
                reason = $"Overwatch butuh {unit.ShotCost} AP";
                return false;
            }

            return unit.Limbs == null || unit.Limbs.CanUseWeapon(unit.Weapon, out reason);
        }

        /// <summary>Masuk siaga: SEMUA sisa AP dipakai (unit tidak bisa beraksi lagi giliran ini).</summary>
        public bool TryEnterOverwatch(Unit unit, out string reason)
        {
            if (!CanEnterOverwatch(unit, out reason))
            {
                return false;
            }

            unit.TrySpendActionPoints(unit.ActionPoints);
            unit.IsOnOverwatch = true;
            watchers.Add(unit);
            Debug.Log($"[Overwatch] '{unit.name}' siaga (jangkauan {rangeInTiles:0.#} tile).");
            RefreshRings();
            OnOverwatchChanged?.Invoke(unit);
            return true;
        }

        /// <summary>Batalkan siaga (Shield Bash, Mind Control, objek pasang dibuang).</summary>
        public void CancelOverwatch(Unit unit)
        {
            ClearOverwatch(unit);
        }

        /// <summary>
        /// Picu reaksi Overwatch lawan terhadap 'target' yang muncul tanpa berjalan (Decoy dipasang).
        /// Penjaga yang menembak kehilangan siaganya. report = jumlah penjaga yang bereaksi.
        /// </summary>
        public IEnumerator ProvokeReactions(Unit target, Action<int> report)
        {
            CollectTriggeredWatchers(target);
            int count = triggeredWatchers.Count;
            if (count > 0)
            {
                yield return ResolveReactions(target, false);
            }

            report?.Invoke(count);
        }

        // ------------------------------------------------------------------
        // Reaksi
        // ------------------------------------------------------------------

        private void HandleUnitTileReached(Unit mover)
        {
            // Unit dalam Stealth tidak memicu Overwatch.
            if (mover.IsDead || watchers.Count == 0 || mover.IsMovementPaused ||
                (mover.Abilities != null && mover.Abilities.IsStealthed))
            {
                return;
            }

            CollectTriggeredWatchers(mover);
            if (triggeredWatchers.Count > 0)
            {
                mover.PauseMovement();
                StartCoroutine(ResolveReactions(mover, true));
            }
        }

        private void CollectTriggeredWatchers(Unit mover)
        {
            LineOfSightSystem lineOfSight = LineOfSightSystem.Instance;
            float rangeSqr = RangeMeters * RangeMeters;
            triggeredWatchers.Clear();

            for (int i = 0; i < watchers.Count; i++)
            {
                Unit watcher = watchers[i];
                if (watcher.IsDead || watcher.IsEnemy == mover.IsEnemy)
                {
                    continue;
                }

                // Jarak horizontal (XZ) dibanding radius siaga, lalu LoS 6 titik tubuh.
                Vector3 delta = mover.transform.position - watcher.transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > rangeSqr)
                {
                    continue;
                }

                if (lineOfSight != null && !lineOfSight.Evaluate(watcher.GridPosition, mover).HasLineOfSight)
                {
                    continue;
                }

                triggeredWatchers.Add(watcher);
            }
        }

        private IEnumerator ResolveReactions(Unit mover, bool resumeMovement)
        {
            for (int i = 0; i < triggeredWatchers.Count; i++)
            {
                if (mover.IsDead)
                {
                    break;
                }

                Unit watcher = triggeredWatchers[i];
                if (watcher.IsDead || !watcher.IsOnOverwatch)
                {
                    continue;
                }

                // Satu siaga = satu reaksi.
                ClearOverwatch(watcher);

                yield return new WaitForSeconds(reactionDelay);
                yield return FireAt(watcher, mover);
            }

            if (resumeMovement && !mover.IsDead)
            {
                mover.ResumeMovement();
            }
        }

        private IEnumerator FireAt(Unit shooter, Unit target)
        {
            // Arah: dari mata penjaga ke tengah badan target (y +0.2 dari pivot capsule = tengah torso).
            Vector3 eye = LineOfSightSystem.Instance != null
                ? LineOfSightSystem.Instance.GetEyePosition(shooter.GridPosition)
                : shooter.transform.position + Vector3.up;
            Vector3 aimPoint = target.transform.position + Vector3.up * 0.2f;
            float spread = BurstFire.GetSpreadAngle(shooter, shooter.Weapon);
            if (shooter.IsEnemy && enemyDifficulty != null)
            {
                // Reaksi musuh: tembakan cepat, kurang akurat (lihat AIDifficultyDefinition).
                aimPoint = enemyDifficulty.ApplyAimError(aimPoint, eye);
                spread = Mathf.Min(spread * enemyDifficulty.OverwatchSpreadMultiplier, BurstFire.MaxSpreadAngle);
            }

            Vector3 direction = (aimPoint - eye).normalized;
            Vector3 muzzle = BurstFire.GetMuzzlePosition(eye, direction);
            direction = (aimPoint - muzzle).normalized;

            // Penjaga berbalik menghadap target (hanya yaw).
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude > 0.0001f)
            {
                shooter.transform.rotation = Quaternion.LookRotation(flat);
            }

            OnReactionFired?.Invoke(shooter, target);
            Debug.Log($"[Overwatch] '{shooter.name}' bereaksi menembak '{target.name}' di {target.GridPosition}!");
            yield return BurstFire.Fire(shooter, target, shooter.Weapon, muzzle, direction,
                spread, projectileMask, burstResult);
            Debug.Log($"[Overwatch] {burstResult.OnTarget} dari {burstResult.Fired} peluru kena '{target.name}'.");
        }

        // ------------------------------------------------------------------
        // Status
        // ------------------------------------------------------------------

        private void ClearOverwatch(Unit unit)
        {
            if (watchers.Remove(unit))
            {
                unit.IsOnOverwatch = false;
                RefreshRings();
                OnOverwatchChanged?.Invoke(unit);
            }
        }

        /// <summary>Siaga berakhir saat fase pemiliknya dimulai lagi (Pemain: unit pemain, Musuh: unit musuh).</summary>
        private void HandlePhaseChanged(TurnPhase phase)
        {
            bool clearEnemies = phase == TurnPhase.Enemy;
            for (int i = watchers.Count - 1; i >= 0; i--)
            {
                if (watchers[i].IsEnemy == clearEnemies)
                {
                    ClearOverwatch(watchers[i]);
                }
            }
        }

        private void HandleUnitDied(Unit unit)
        {
            ClearOverwatch(unit);
        }

        // ------------------------------------------------------------------
        // Visual: lingkaran jangkauan siaga (LineRenderer di-pool, digambar ulang hanya saat status berubah)
        // ------------------------------------------------------------------

        private void RefreshRings()
        {
            while (rings.Count < watchers.Count)
            {
                rings.Add(CreateRing(rings.Count));
            }

            float radius = RangeMeters;
            for (int i = 0; i < rings.Count; i++)
            {
                bool active = i < watchers.Count;
                rings[i].gameObject.SetActive(active);
                if (!active)
                {
                    continue;
                }

                Unit watcher = watchers[i];
                Color color = watcher.IsEnemy ? enemyRingColor : playerRingColor;
                rings[i].startColor = color;
                rings[i].endColor = color;

                Vector3 center = LevelGrid.Instance.GetWorldPosition(watcher.GridPosition) + Vector3.up * 0.05f;
                for (int s = 0; s < ringSegments; s++)
                {
                    float angle = s * Mathf.PI * 2f / ringSegments;
                    rings[i].SetPosition(s, center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
                }
            }
        }

        private LineRenderer CreateRing(int index)
        {
            GameObject ringObject = new GameObject($"OverwatchRing_{index}");
            ringObject.transform.SetParent(transform, false);
            LineRenderer line = ringObject.AddComponent<LineRenderer>();
            line.sharedMaterial = ringMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = ringSegments;
            line.startWidth = ringWidth;
            line.endWidth = ringWidth;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            ringObject.SetActive(false);
            return line;
        }
    }
}
