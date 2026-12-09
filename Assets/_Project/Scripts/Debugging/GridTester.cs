using TurnBasedTactics.Actions;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Grid;
using TurnBasedTactics.InputHandling;
using UnityEngine;

namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// Script tes Tahap 1 (boleh dihapus nanti):
    ///   - Tap/klik tile  -> tile ditandai hijau + info GridObject dicetak ke Console.
    ///   - Mouse hover    -> tile di bawah kursor ditandai biru (Editor saja; di touch tidak ada hover).
    ///   - Shift + klik   -> toggle obstacle di tile tersebut (untuk tes status tile).
    /// </summary>
    public class GridTester : MonoBehaviour
    {
        [SerializeField] private CameraController cameraController;
        [SerializeField] private bool logToConsole = true;

        [Tooltip("Matikan bila UnitActionSystem yang menangani tap (Tahap 2+). Hover tetap aktif.")]
        [SerializeField] private bool handleTap = true;

        private TacticalInputReader input;
        private LevelGrid levelGrid;
        private GridSystemVisual gridVisual;
        private Camera targetCamera;

        private void Start()
        {
            input = TacticalInputReader.Instance;
            levelGrid = LevelGrid.Instance;
            gridVisual = GridSystemVisual.Instance;
            targetCamera = cameraController != null && cameraController.Camera != null ? cameraController.Camera : Camera.main;

            if (input == null || levelGrid == null)
            {
                Debug.LogError("GridTester: butuh TacticalInputReader dan LevelGrid di Scene.", this);
                enabled = false;
                return;
            }

            input.OnTap += HandleTap;
        }

        private void OnDestroy()
        {
            if (input != null)
            {
                input.OnTap -= HandleTap;
            }
        }

        private void Update()
        {
            if (gridVisual == null)
            {
                return;
            }

            // Hover dimatikan saat unit bergerak / mode bidik.
            bool busy = UnitActionSystem.Instance != null && UnitActionSystem.Instance.IsBusy;

            // Hover hanya bermakna untuk mouse. Satu Plane.Raycast per frame: sangat murah, tanpa alokasi.
            if (!busy && input.IsUsingMouse && levelGrid.TryGetGridPositionFromScreen(targetCamera, input.PointerPosition, out GridPosition hovered))
            {
                gridVisual.SetHover(hovered);
            }
            else
            {
                gridVisual.SetHover(null);
            }
        }

        private void HandleTap(Vector2 screenPosition)
        {
            if (!handleTap || ScreenInputBlocker.IsBlocked(screenPosition))
            {
                return;
            }

            if (!levelGrid.TryGetGridPositionFromScreen(targetCamera, screenPosition, out GridPosition gridPosition))
            {
                if (gridVisual != null)
                {
                    gridVisual.SetSelected(null);
                }

                return;
            }

            levelGrid.TryGetGridObject(gridPosition, out GridObject gridObject);

            if (input.IsModifierHeld)
            {
                levelGrid.SetObstacle(gridPosition, !gridObject.IsObstacle);
            }

            if (gridVisual != null)
            {
                gridVisual.SetSelected(gridPosition);
            }

            if (logToConsole)
            {
                Vector3 world = levelGrid.GetWorldPosition(gridPosition);
                Debug.Log($"[GridTester] Tile {gridPosition} | World center {world} | Walkable: {gridObject.IsWalkable} | Obstacle: {gridObject.IsObstacle} | Occupant: {(gridObject.HasOccupant ? gridObject.GetOccupant().OccupantName : "-")}");
            }
        }
    }
}
