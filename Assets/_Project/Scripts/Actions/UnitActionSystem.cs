using System;
using System.Collections.Generic;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Grid;
using TurnBasedTactics.InputHandling;
using TurnBasedTactics.Pathfinding;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Actions
{
    /// <summary>
    /// Mengatur interaksi pemain dengan unit (ramah layar sentuh):
    ///   1. Tap unit pemain          -> pilih unit, tampilkan jangkauan gerak berwarna per AP.
    ///   2. Tap tile dalam jangkauan -> preview jalur + biaya AP (belum bergerak).
    ///   3. Tap tile yang SAMA lagi  -> konfirmasi, AP dipotong, unit berjalan.
    /// Pola "tap dua kali untuk konfirmasi" mencegah salah gerak karena jari tidak presisi di HP.
    ///
    /// Semua tampilan lewat GridSystemVisual; UI (HUD) bisa subscribe ke event di sini.
    /// </summary>
    public class UnitActionSystem : MonoBehaviour
    {
        public static UnitActionSystem Instance { get; private set; }

        public event Action<Unit> OnSelectedUnitChanged;
        public event Action<bool> OnBusyChanged;

        /// <summary>Parameter: biaya AP jalur yang sedang di-preview (0 = tidak ada preview).</summary>
        public event Action<int> OnPathPreviewChanged;

        /// <summary>Tile tujuan preview berubah (null = tidak ada preview).</summary>
        public event Action<GridPosition?> OnPreviewTargetChanged;

        /// <summary>Pemain men-tap unit musuh.</summary>
        public event Action<Unit> OnEnemyTapped;

        /// <summary>Aksi ditolak (mis. AP kurang, tangan hancur). Parameter: alasan untuk ditampilkan UI.</summary>
        public event Action<string> OnActionBlocked;

        /// <summary>Tahap 15: true = tombol UNDO GERAK boleh ditekan.</summary>
        public event Action<bool> OnUndoAvailabilityChanged;

        [SerializeField] private CameraController cameraController;

        [Tooltip("Geser kamera ke unit yang dipilih.")]
        [SerializeField] private bool focusCameraOnSelect = true;

        // Tahap 20: 4 pita warna per AP (ungu/biru pekat) diganti 2 area: GERAK (masih bisa menembak setelahnya)
        // dan DASH (sisa AP tidak cukup untuk menembak). Isian tipis + outline digambar GridSystemVisual.
        [Header("Warna Jangkauan (Tahap 20)")]
        [Tooltip("Area gerak biasa: setelah bergerak unit masih punya AP untuk menembak.")]
        [SerializeField] private Color moveRangeColor = new Color(0.3f, 0.85f, 1f, 0.28f);

        [Tooltip("Warna sekunder KHUSUS jangkauan dash: sisa AP setelah bergerak < biaya tembak.")]
        [SerializeField] private Color dashRangeColor = new Color(1f, 0.68f, 0.2f, 0.26f);

        [SerializeField] private Color pathPreviewColor = new Color(1f, 0.9f, 0.3f, 0.55f);

        [Tooltip("Layer hitbox unit (default: layer 8 'Unit'). Tap di badan unit diutamakan daripada tile di belakangnya.")]
        [SerializeField] private LayerMask unitTapMask = 1 << 8;

        [SerializeField] private float unitTapMaxDistance = 200f;

        private TacticalInputReader input;
        private LevelGrid levelGrid;
        private GridSystemVisual gridVisual;
        private GridPathfinder pathfinder;
        private Camera targetCamera;

        private Unit selectedUnit;
        private bool isBusy;
        private bool hasPreview;
        private GridPosition previewTarget;
        private int previewActionPointCost;

        // Buffer yang dipakai ulang (tanpa alokasi per tap).
        private readonly List<GridPosition> reachable = new List<GridPosition>(256);
        private readonly HashSet<GridPosition> reachableSet = new HashSet<GridPosition>();
        private readonly List<GridPosition> previewPath = new List<GridPosition>(64);
        private readonly List<GridPosition> moveTiles = new List<GridPosition>(128);
        private readonly List<GridPosition> dashTiles = new List<GridPosition>(128);

        // --- Undo gerak (Tahap 15)
        private Unit undoUnit;
        private GridPosition undoFrom;
        private Quaternion undoRotation;
        private int undoActionPoints;
        private bool undoAvailable;
        private bool moveInProgress;
        private bool moveInterrupted;
        private readonly HashSet<Unit> visibleBeforeMove = new HashSet<Unit>();
        private readonly HashSet<Unit> visibleScratch = new HashSet<Unit>();

        public bool CanUndoMove => undoAvailable && undoUnit != null && !undoUnit.IsDead && !isBusy && IsPlayerPhase;

        public Unit SelectedUnit => selectedUnit;
        public bool IsBusy => isBusy;

        /// <summary>Tile tujuan preview, atau null.</summary>
        public GridPosition? PreviewTarget => hasPreview ? previewTarget : (GridPosition?)null;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            input = TacticalInputReader.Instance;
            levelGrid = LevelGrid.Instance;
            gridVisual = GridSystemVisual.Instance;

            if (input == null || levelGrid == null || gridVisual == null)
            {
                Debug.LogError("UnitActionSystem: butuh TacticalInputReader, LevelGrid, dan GridSystemVisual di Scene.", this);
                enabled = false;
                return;
            }

            targetCamera = cameraController != null && cameraController.Camera != null ? cameraController.Camera : Camera.main;
            pathfinder = new GridPathfinder(levelGrid);

            input.OnTap += HandleTap;
            Unit.OnAnyActionPointsChanged += HandleAnyActionPointsChanged;
            UnitLimbs.OnAnyLimbDisabled += HandleAnyLimbDisabled;
            Unit.OnAnyUnitDied += HandleAnyUnitDied;
            Unit.OnAnyFactionChanged += HandleAnyFactionChanged;
            levelGrid.OnGridObjectChanged += HandleGridObjectChanged;
            Unit.OnAnyUnitDamaged += HandleAnyUnitDamagedForUndo;
            if (OverwatchSystem.Instance != null)
            {
                OverwatchSystem.Instance.OnReactionFired += HandleReactionFiredForUndo;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnTurnChanged += HandleTurnChanged;
                TurnSystem.Instance.OnPhaseChanged += HandlePhaseChanged;
                TurnSystem.Instance.OnPhaseStartResolved += HandlePhaseChanged;
            }
        }

        private void OnDestroy()
        {
            if (input != null)
            {
                input.OnTap -= HandleTap;
            }

            Unit.OnAnyActionPointsChanged -= HandleAnyActionPointsChanged;
            UnitLimbs.OnAnyLimbDisabled -= HandleAnyLimbDisabled;
            Unit.OnAnyUnitDied -= HandleAnyUnitDied;
            Unit.OnAnyFactionChanged -= HandleAnyFactionChanged;
            Unit.OnAnyUnitDamaged -= HandleAnyUnitDamagedForUndo;
            if (OverwatchSystem.Instance != null)
            {
                OverwatchSystem.Instance.OnReactionFired -= HandleReactionFiredForUndo;
            }

            if (levelGrid != null)
            {
                levelGrid.OnGridObjectChanged -= HandleGridObjectChanged;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnTurnChanged -= HandleTurnChanged;
                TurnSystem.Instance.OnPhaseChanged -= HandlePhaseChanged;
                TurnSystem.Instance.OnPhaseStartResolved -= HandlePhaseChanged;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            // Pilih unit pemain pertama secara otomatis setelah semua Unit.Start selesai mendaftar.
            if (selectedUnit == null && !isBusy)
            {
                IReadOnlyList<Unit> units = Unit.AllUnits;
                for (int i = 0; i < units.Count; i++)
                {
                    // Hanya prajurit pemain yang sudah terdaftar di grid (unit spawn runtime baru aktif setelah Start).
                    if (IsCommandable(units[i]) && units[i].IsRegistered)
                    {
                        SelectUnit(units[i]);
                        break;
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Input
        // ------------------------------------------------------------------

        private void HandleTap(Vector2 screenPosition)
        {
            if (isBusy || !IsPlayerPhase || ScreenInputBlocker.IsBlocked(screenPosition))
            {
                return;
            }

            // Unit berdiri ~2 m di atas tile; dari kamera miring, jari yang menekan badan/kepala unit
            // jatuh ke tile DI BELAKANGNYA bila hanya memproyeksikan ke ground. Jadi raycast ke hitbox
            // unit dulu (sekali per tap, bukan per frame), baru fallback ke proyeksi tile.
            GridPosition tapped;
            if (TryGetTappedUnit(screenPosition, out Unit hitUnit))
            {
                tapped = hitUnit.GridPosition;
            }
            else if (!levelGrid.TryGetGridPositionFromScreen(targetCamera, screenPosition, out tapped))
            {
                return;
            }

            // Tap di unit?
            if (levelGrid.GetOccupant(tapped) is Unit tappedUnit)
            {
                if (tappedUnit.IsEnemy)
                {
                    if (tappedUnit.Abilities != null && tappedUnit.Abilities.IsStealthed)
                    {
                        OnActionBlocked?.Invoke("Target tersembunyi (Stealth)");
                        return;
                    }

                    OnEnemyTapped?.Invoke(tappedUnit);
                    TryStartAim(tappedUnit);
                }
                else if (tappedUnit != selectedUnit && IsCommandable(tappedUnit))
                {
                    SelectUnit(tappedUnit);
                }

                return;
            }

            if (selectedUnit == null)
            {
                return;
            }

            if (hasPreview && previewTarget == tapped)
            {
                ConfirmMove();
            }
            else if (reachableSet.Contains(tapped))
            {
                PreviewPath(tapped);
            }
            else
            {
                ClearPreview();
                RefreshVisual();
            }
        }

        // ------------------------------------------------------------------
        // Seleksi & gerak
        // ------------------------------------------------------------------

        public void SelectUnit(Unit unit)
        {
            selectedUnit = unit;
            ClearPreview();
            RefreshReachable();
            RefreshVisual();

            if (unit != null && focusCameraOnSelect && cameraController != null)
            {
                cameraController.FocusOn(unit.transform.position);
            }

            OnSelectedUnitChanged?.Invoke(unit);
        }

        private void PreviewPath(GridPosition target)
        {
            if (!pathfinder.TryFindPath(selectedUnit.GridPosition, target, selectedUnit, previewPath, out int pathCost,
                    selectedUnit.GetMaxMoveCost()))
            {
                ClearPreview();
                RefreshVisual();
                return;
            }

            hasPreview = true;
            previewTarget = target;
            previewActionPointCost = selectedUnit.GetActionPointCostForPath(pathCost);

            RefreshVisual();
            OnPathPreviewChanged?.Invoke(previewActionPointCost);
            OnPreviewTargetChanged?.Invoke(target);
            Debug.Log($"[UnitActionSystem] Preview ke {target}: {previewPath.Count - 1} langkah, biaya {pathCost} MP = {previewActionPointCost} AP. Tap lagi untuk bergerak.");
        }

        private void ConfirmMove()
        {
            Unit unit = selectedUnit;
            GridPosition from = unit.GridPosition;
            Quaternion rotation = unit.transform.rotation;
            int cost = previewActionPointCost;
            CollectVisibleEnemies(visibleBeforeMove);
            if (!unit.TrySpendActionPoints(cost))
            {
                Debug.Log("[UnitActionSystem] AP tidak cukup.");
                return;
            }

            SetBusy(true); // juga membatalkan undo sebelumnya
            moveInProgress = true;
            moveInterrupted = false;
            gridVisual.ClearOverlay();
            gridVisual.SetSelected(null);

            // MoveAlongPath menyalin jalur ke buffer internal Unit, jadi previewPath aman dibersihkan.
            unit.MoveAlongPath(previewPath, () =>
            {
                moveInProgress = false;
                RecordUndo(unit, from, rotation, cost);
                SetBusy(false);
                if (selectedUnit == unit)
                {
                    RefreshReachable();
                    RefreshVisual();
                }
            });

            ClearPreview();
        }

        /// <summary>
        /// Aksi Overwatch untuk unit terpilih (dipanggil tombol UI). Sisa AP habis, unit siaga
        /// menembak musuh pertama yang lewat dalam jangkauan + LoS di fase Musuh.
        /// </summary>
        public void SelectNextUnit()
        {
            if (isBusy || !IsPlayerPhase)
            {
                return;
            }

            // Putar ke unit pemain hidup berikutnya setelah unit terpilih (wrap-around).
            var units = Unit.AllUnits;
            int start = selectedUnit != null ? IndexOf(units, selectedUnit) : -1;
            for (int step = 1; step <= units.Count; step++)
            {
                Unit candidate = units[(start + step + units.Count) % units.Count];
                if (IsCommandable(candidate))
                {
                    SelectUnit(candidate);
                    return;
                }
            }
        }

        private static int IndexOf(IReadOnlyList<Unit> units, Unit unit)
        {
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] == unit)
                {
                    return i;
                }
            }

            return -1;
        }

        public bool TryOverwatchSelected()
        {
            if (selectedUnit == null || isBusy || !IsPlayerPhase || OverwatchSystem.Instance == null)
            {
                return false;
            }

            if (!OverwatchSystem.Instance.TryEnterOverwatch(selectedUnit, out string reason))
            {
                OnActionBlocked?.Invoke(reason);
                return false;
            }

            InvalidateUndo();

            ClearPreview();
            RefreshReachable();
            RefreshVisual();
            return true;
        }

        /// <summary>Unit (hidup) di bawah titik layar — dipakai juga oleh hover LoS (CombatPreviewVisual) di Editor/PC.</summary>
        public bool TryGetUnitAtScreen(Vector2 screenPosition, out Unit unit)
        {
            unit = null;
            return targetCamera != null && TryGetTappedUnit(screenPosition, out unit);
        }

        private bool TryGetTappedUnit(Vector2 screenPosition, out Unit unit)
        {
            unit = null;
            Ray ray = targetCamera.ScreenPointToRay(screenPosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, unitTapMaxDistance, unitTapMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            // Hitbox ada di child "Body"; GetComponentInParent hanya dipanggil saat tap (event), aman untuk mobile.
            unit = hit.collider.GetComponentInParent<Unit>();
            return unit != null && !unit.IsDead;
        }

        private void TryStartAim(Unit enemy)
        {
            FreeAimController aim = FreeAimController.Instance;
            if (aim == null || selectedUnit == null)
            {
                return;
            }

            if (enemy.IsHiddenFromPlayer)
            {
                OnActionBlocked?.Invoke("Musuh tertutup kabut");
                return;
            }

            if (!aim.CanShoot(selectedUnit, out string reason))
            {
                Debug.Log($"[UnitActionSystem] Tidak bisa menembak: {reason}.");
                OnActionBlocked?.Invoke(reason);
                return;
            }

            ClearPreview();
            SetBusy(true);
            gridVisual.ClearOverlay();
            gridVisual.SetSelected(null);

            bool started = aim.StartAim(selectedUnit, enemy, () =>
            {
                SetBusy(false);
                RefreshReachable();
                RefreshVisual();
            });

            if (!started)
            {
                SetBusy(false);
                RefreshVisual();
            }
        }

        /// <summary>
        /// Dipakai sistem aksi lain (mis. ItemActionSystem) untuk mengambil alih input: preview gerak dibersihkan,
        /// overlay jangkauan dimatikan, dan tap grid di sini diabaikan sampai EndExternalAction.
        /// </summary>
        public bool TryBeginExternalAction()
        {
            if (isBusy || !IsPlayerPhase || selectedUnit == null || selectedUnit.IsMoving)
            {
                return false;
            }

            ClearPreview();
            SetBusy(true);
            gridVisual.ClearOverlay();
            gridVisual.SetSelected(null);
            return true;
        }

        public void EndExternalAction()
        {
            SetBusy(false);
            RefreshReachable();
            RefreshVisual();
        }

        // ------------------------------------------------------------------
        // Undo gerak (Tahap 15)
        // ------------------------------------------------------------------

        /// <summary>
        /// Kembalikan gerak terakhir: unit kembali ke tile & arah semula, AP dikembalikan. Hanya bila setelah gerak itu
        /// belum ada aksi lain, tidak ada Overwatch/damage yang terpicu selama berjalan, dan tidak ada musuh BARU yang
        /// terlihat (informasi baru tidak boleh "diintip" lalu dibatalkan — pengganti aturan fog of war sampai Tahap 18).
        /// </summary>
        public bool TryUndoMove()
        {
            if (!CanUndoMove)
            {
                OnActionBlocked?.Invoke("Tidak ada gerak yang bisa dibatalkan");
                return false;
            }

            Unit unit = undoUnit;
            if (levelGrid.HasAnyOccupant(undoFrom) && levelGrid.GetOccupant(undoFrom) != (IGridOccupant)unit)
            {
                OnActionBlocked?.Invoke("Tile asal sudah terisi");
                InvalidateUndo();
                return false;
            }

            unit.PlaceAt(undoFrom, false);
            unit.transform.rotation = undoRotation;
            unit.ModifyActionPoints(undoActionPoints);
            Debug.Log($"[UnitActionSystem] UNDO gerak '{unit.name}' kembali ke {undoFrom}, +{undoActionPoints} AP.");
            InvalidateUndo();
            SelectUnit(unit);
            RefreshReachable();
            RefreshVisual();
            return true;
        }

        private void RecordUndo(Unit unit, GridPosition from, Quaternion rotation, int cost)
        {
            if (unit.IsDead || moveInterrupted)
            {
                return;
            }

            CollectVisibleEnemies(visibleScratch);
            foreach (Unit enemy in visibleScratch)
            {
                if (!visibleBeforeMove.Contains(enemy))
                {
                    Debug.Log($"[UnitActionSystem] Musuh baru terlihat ({enemy.name}); undo tidak tersedia.");
                    return;
                }
            }

            undoUnit = unit;
            undoFrom = from;
            undoRotation = rotation;
            undoActionPoints = cost;
            undoAvailable = true;
            OnUndoAvailabilityChanged?.Invoke(true);
        }

        private void InvalidateUndo()
        {
            if (!undoAvailable)
            {
                return;
            }

            undoAvailable = false;
            undoUnit = null;
            OnUndoAvailabilityChanged?.Invoke(false);
        }

        /// <summary>Musuh yang terlihat (LoS dari tile salah satu unit pemain). Hanya dipanggil saat gerak (event), bukan per frame.</summary>
        private void CollectVisibleEnemies(HashSet<Unit> result)
        {
            result.Clear();
            LineOfSightSystem los = LineOfSightSystem.Instance;
            if (los == null)
            {
                return;
            }

            IReadOnlyList<Unit> units = Unit.AllUnits;
            for (int e = 0; e < units.Count; e++)
            {
                Unit enemy = units[e];
                if (!enemy.IsEnemy || enemy.IsDead)
                {
                    continue;
                }

                for (int p = 0; p < units.Count; p++)
                {
                    Unit ally = units[p];
                    if (!ally.IsEnemy && !ally.IsDead && los.Evaluate(ally.GridPosition, enemy).HasLineOfSight)
                    {
                        result.Add(enemy);
                        break;
                    }
                }
            }
        }

        private void HandleAnyUnitDamagedForUndo(Unit unit, DamageInfo info)
        {
            if (moveInProgress)
            {
                moveInterrupted = true;
            }
            else if (undoAvailable)
            {
                InvalidateUndo();
            }
        }

        private void HandleReactionFiredForUndo(Unit watcher, Unit target)
        {
            if (moveInProgress)
            {
                moveInterrupted = true;
            }

            InvalidateUndo();
        }

        /// <summary>Laporkan aksi yang ditolak (toast di HUD) dari sistem aksi lain.</summary>
        public void ReportBlocked(string reason) => OnActionBlocked?.Invoke(reason);

        private void SetBusy(bool value)
        {
            if (value)
            {
                // Aksi apa pun (gerak baru, tembak, skill, item) mengunci gerak sebelumnya.
                InvalidateUndo();
            }

            isBusy = value;
            OnBusyChanged?.Invoke(value);
        }

        private void ClearPreview()
        {
            bool had = hasPreview;
            hasPreview = false;
            previewPath.Clear();
            previewActionPointCost = 0;
            if (had)
            {
                OnPathPreviewChanged?.Invoke(0);
                OnPreviewTargetChanged?.Invoke(null);
            }
        }

        // ------------------------------------------------------------------
        // Jangkauan & visual
        // ------------------------------------------------------------------

        private void RefreshReachable()
        {
            reachable.Clear();
            reachableSet.Clear();

            if (selectedUnit == null || selectedUnit.IsMoving)
            {
                return;
            }

            pathfinder.GetReachablePositions(selectedUnit.GridPosition, selectedUnit.GetMaxMoveCost(), selectedUnit, reachable);
            for (int i = 0; i < reachable.Count; i++)
            {
                reachableSet.Add(reachable[i]);
            }
        }

        private void RefreshVisual()
        {
            gridVisual.ClearOverlay();

            if (selectedUnit == null || isBusy || !IsPlayerPhase)
            {
                gridVisual.SetSelected(null);
                return;
            }

            // Kelompokkan tile: GERAK bila sisa AP setelah bergerak masih cukup untuk menembak, selain itu DASH.
            // Biaya dihitung ulang dari flood fill terakhir; jalankan flood fill lagi bila pencarian terakhir A* preview.
            pathfinder.GetReachablePositions(selectedUnit.GridPosition, selectedUnit.GetMaxMoveCost(), selectedUnit, reachable);

            moveTiles.Clear();
            dashTiles.Clear();
            int availableAp = selectedUnit.ActionPoints;
            int shotCost = selectedUnit.ShotCost;
            for (int i = 0; i < reachable.Count; i++)
            {
                int cost = pathfinder.GetCostFromLastSearch(reachable[i]);
                int apCost = selectedUnit.GetActionPointCostForPath(cost);
                if (apCost < 1)
                {
                    continue;
                }

                // Unit tanpa senjata (shotCost 0): semua tile = gerak biasa.
                bool dash = shotCost > 0 && availableAp - apCost < shotCost;
                (dash ? dashTiles : moveTiles).Add(reachable[i]);
            }

            // Urutan penting: dua panggilan = dua grup outline (garis di batas gerak|dash).
            if (moveTiles.Count > 0)
            {
                gridVisual.ShowOverlay(moveTiles, moveRangeColor);
            }

            if (dashTiles.Count > 0)
            {
                gridVisual.ShowOverlay(dashTiles, dashRangeColor);
            }

            if (hasPreview)
            {
                gridVisual.ShowOverlay(previewPath, pathPreviewColor, GridSystemVisual.OverlayStyle.Path);
            }

            gridVisual.SetSelected(selectedUnit.GridPosition);
        }

        /// <summary>Kaki hancur mengubah biaya gerak, jadi jangkauan unit terpilih dihitung ulang.</summary>
        private void HandleAnyLimbDisabled(UnitLimbs limbs, Data.BodyPartType part)
        {
            if (limbs.Unit == selectedUnit && !isBusy && !selectedUnit.IsMoving)
            {
                ClearPreview();
                RefreshReachable();
                RefreshVisual();
            }
        }

        /// <summary>Unit terpilih mati: pindah seleksi ke unit pemain lain yang masih hidup (atau kosong).</summary>
        private void HandleAnyUnitDied(Unit unit)
        {
            if (unit != selectedUnit)
            {
                // Tile unit lain yang mati jadi kosong: jangkauan unit terpilih bisa berubah.
                if (selectedUnit != null && !isBusy)
                {
                    RefreshReachable();
                    RefreshVisual();
                }

                return;
            }

            Unit next = null;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] != unit && IsCommandable(units[i]))
                {
                    next = units[i];
                    break;
                }
            }

            SelectUnit(next);
        }

        /// <summary>Prajurit yang bisa diperintah pemain: faksi pemain (termasuk musuh yang di-Mind Control), bukan turret/decoy.</summary>
        private static bool IsCommandable(Unit unit) => unit != null && !unit.IsEnemy && unit.IsSoldier;

        /// <summary>Mind Control habis pada unit terpilih → pindah ke prajurit lain.</summary>
        private void HandleAnyFactionChanged(Unit unit)
        {
            if (unit == selectedUnit && unit.IsEnemy && !isBusy)
            {
                HandleAnyUnitDied(unit);
            }
        }

        private void HandleAnyActionPointsChanged(Unit unit)
        {
            if (unit == selectedUnit && !isBusy && !unit.IsMoving)
            {
                RefreshReachable();
                RefreshVisual();
            }
        }

        private void HandleGridObjectChanged(GridObject gridObject)
        {
            // Obstacle baru (mis. Shift+klik di GridTester) bisa mengubah jangkauan.
            if (gridObject.IsObstacle && selectedUnit != null && !isBusy && reachableSet.Contains(gridObject.GridPosition))
            {
                ClearPreview();
                RefreshReachable();
                RefreshVisual();
            }
        }

        /// <summary>Input pemain hanya berlaku di fase Pemain (fase Musuh dijalankan AI).</summary>
        private static bool IsPlayerPhase => TurnSystem.Instance == null || TurnSystem.Instance.IsPlayerPhase;

        private void HandlePhaseChanged(TurnPhase phase)
        {
            InvalidateUndo();
            ClearPreview();
            RefreshReachable();
            RefreshVisual();

            // Kamera mengikuti musuh selama fase Musuh; kembalikan ke unit terpilih saat giliran pemain.
            if (phase == TurnPhase.Player && selectedUnit != null && cameraController != null)
            {
                cameraController.FocusOn(selectedUnit.transform.position);
            }
        }

        private void HandleTurnChanged(int turnNumber)
        {
            ClearPreview();
            RefreshReachable();
            RefreshVisual();
        }
    }
}
