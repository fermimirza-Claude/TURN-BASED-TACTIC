using System;
using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Actions;
using TurnBasedTactics.Core;
using TurnBasedTactics.Grid;
using TurnBasedTactics.InputHandling;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Mode sasaran skill aktif untuk PEMAIN (AI langsung memanggil UnitAbilities.Use).
    ///
    /// Alur sama dengan item (konsisten untuk jempol):
    ///   1. Tombol skill di AbilityBarView → BeginTargeting: tile valid disorot.
    ///      Skill Self langsung masuk preview (tinggal konfirmasi).
    ///   2. Tap tile/unit → preview: tile area efek disorot + teks ringkas (DescribePreview).
    ///   3. Tap tile yang SAMA lagi atau tombol PAKAI → skill dijalankan. BATAL keluar.
    ///
    /// Trade-off Android: tile valid dihitung sekali saat mulai (≤ (2r+1)² cek), preview hanya saat sasaran
    /// berubah. Raycast tap hanya saat tap, tidak ada kerja per frame.
    /// </summary>
    public class AbilityActionSystem : MonoBehaviour
    {
        public static AbilityActionSystem Instance { get; private set; }

        public event Action<Unit, ActiveAbilitySlot> OnTargetingStarted;
        public event Action OnTargetingEnded;

        /// <summary>Parameter: teks preview, apakah sasaran valid.</summary>
        public event Action<string, bool> OnPreviewChanged;

        [SerializeField] private CameraController cameraController;

        [Tooltip("Layer hitbox unit, supaya tap di badan unit memilih tile unit itu.")]
        [SerializeField] private LayerMask unitTapMask = 1 << 8;

        [SerializeField] private Color rangeColor = new Color(0.55f, 0.45f, 1f, 0.35f);
        [SerializeField] private Color areaColor = new Color(1f, 0.4f, 0.9f, 0.55f);

        private TacticalInputReader input;
        private LevelGrid levelGrid;
        private GridSystemVisual gridVisual;
        private UnitActionSystem actionSystem;

        private readonly List<GridPosition> rangeTiles = new List<GridPosition>(128);
        private readonly List<GridPosition> areaTiles = new List<GridPosition>(32);

        private bool isTargeting;
        private bool isUsing;
        private Unit user;
        private ActiveAbilitySlot slot;
        private bool hasPreview;
        private bool previewValid;
        private GridPosition previewTile;

        public bool IsTargeting => isTargeting;
        public bool IsUsing => isUsing;
        public bool PreviewValid => previewValid;
        public ActiveAbilitySlot CurrentSlot => slot;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            input = TacticalInputReader.Instance;
            levelGrid = LevelGrid.Instance;
            gridVisual = GridSystemVisual.Instance;
            actionSystem = UnitActionSystem.Instance;
            if (input != null)
            {
                input.OnTap += HandleTap;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged += HandlePhaseChanged;
                TurnSystem.Instance.OnBattleEnded += HandleBattleEnded;
            }
        }

        private void OnDestroy()
        {
            if (input != null)
            {
                input.OnTap -= HandleTap;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged -= HandlePhaseChanged;
                TurnSystem.Instance.OnBattleEnded -= HandleBattleEnded;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Dipanggil tombol skill.</summary>
        public void BeginTargeting(ActiveAbilitySlot abilitySlot)
        {
            Unit selected = actionSystem != null ? actionSystem.SelectedUnit : null;
            if (isTargeting || isUsing || selected == null || selected.Abilities == null || abilitySlot == null)
            {
                return;
            }

            if (ItemActionSystem.Instance != null && (ItemActionSystem.Instance.IsTargeting || ItemActionSystem.Instance.IsUsing))
            {
                return;
            }

            if (!selected.Abilities.CanUse(abilitySlot, out string reason))
            {
                actionSystem.ReportBlocked(reason);
                return;
            }

            if (!actionSystem.TryBeginExternalAction())
            {
                return;
            }

            isTargeting = true;
            user = selected;
            slot = abilitySlot;
            hasPreview = false;

            ActiveAbilityDefinition ability = slot.Definition;
            if (ability.Targeting == AbilityTargeting.Self)
            {
                rangeTiles.Clear();
                OnTargetingStarted?.Invoke(user, slot);
                SetPreview(user.GridPosition);
                return;
            }

            ability.CollectValidTiles(user, rangeTiles);
            RefreshOverlay();
            OnTargetingStarted?.Invoke(user, slot);
            if (rangeTiles.Count == 0)
            {
                SetPreviewText($"{ability.DisplayName}: tidak ada sasaran valid", false);
            }
            else
            {
                SetPreviewText($"{ability.DisplayName}: tap sasaran ({rangeTiles.Count} tile valid)", false);
            }
        }

        public void Cancel()
        {
            if (isTargeting && !isUsing)
            {
                EndTargeting();
            }
        }

        public void ConfirmPreview()
        {
            if (isTargeting && !isUsing && hasPreview && previewValid)
            {
                StartCoroutine(PlayerUse());
            }
        }

        private IEnumerator PlayerUse()
        {
            isUsing = true;
            gridVisual.ClearOverlay();
            OnPreviewChanged?.Invoke($"{slot.Definition.DisplayName}...", false);
            yield return user.Abilities.Use(slot, previewTile);
            isUsing = false;
            EndTargeting();
        }

        private void EndTargeting()
        {
            isTargeting = false;
            hasPreview = false;
            previewValid = false;
            user = null;
            slot = null;
            rangeTiles.Clear();
            areaTiles.Clear();
            if (gridVisual != null)
            {
                gridVisual.ClearOverlay();
            }

            actionSystem?.EndExternalAction();
            OnTargetingEnded?.Invoke();
        }

        private void HandleTap(Vector2 screenPosition)
        {
            if (!isTargeting || isUsing || ScreenInputBlocker.IsBlocked(screenPosition))
            {
                return;
            }

            if (!TryGetTappedTile(screenPosition, out GridPosition tile))
            {
                return;
            }

            if (hasPreview && previewValid && tile == previewTile)
            {
                StartCoroutine(PlayerUse()); // tap kedua = konfirmasi
                return;
            }

            if (slot.Definition.Targeting != AbilityTargeting.Self)
            {
                SetPreview(tile);
            }
        }

        private bool TryGetTappedTile(Vector2 screenPosition, out GridPosition tile)
        {
            Camera targetCamera = cameraController != null && cameraController.Camera != null ? cameraController.Camera : Camera.main;
            Ray ray = targetCamera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, unitTapMask, QueryTriggerInteraction.Ignore))
            {
                Unit unit = hit.collider.GetComponentInParent<Unit>(); // hanya saat tap
                if (unit != null && !unit.IsDead)
                {
                    tile = unit.GridPosition;
                    return true;
                }
            }

            return levelGrid.TryGetGridPositionFromScreen(targetCamera, screenPosition, out tile);
        }

        private void SetPreview(GridPosition tile)
        {
            hasPreview = true;
            previewTile = tile;
            ActiveAbilityDefinition ability = slot.Definition;
            if (!ability.IsValidTarget(user, tile, out string reason))
            {
                areaTiles.Clear();
                RefreshOverlay();
                SetPreviewText($"Tidak bisa: {reason}", false);
                return;
            }

            ability.CollectAffectedTiles(user, tile, areaTiles);
            RefreshOverlay();
            string verb = ability.Targeting == AbilityTargeting.Self ? "PAKAI" : "tap lagi / PAKAI";
            SetPreviewText($"{ability.DescribePreview(user, tile)}  -  {verb}", true);
        }

        private void SetPreviewText(string text, bool valid)
        {
            previewValid = valid;
            OnPreviewChanged?.Invoke(text, valid);
        }

        private void RefreshOverlay()
        {
            gridVisual.ClearOverlay();
            if (rangeTiles.Count > 0)
            {
                gridVisual.ShowOverlay(rangeTiles, rangeColor);
            }

            if (areaTiles.Count > 0)
            {
                gridVisual.ShowOverlay(areaTiles, areaColor);
            }
        }

        private void HandlePhaseChanged(TurnPhase phase)
        {
            if (isTargeting && !isUsing)
            {
                EndTargeting();
            }
        }

        private void HandleBattleEnded(bool playerWon)
        {
            HandlePhaseChanged(TurnPhase.Enemy);
        }
    }
}
