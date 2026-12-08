using TurnBasedTactics.Grid;
using UnityEngine;

namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// Occupant dummy untuk menguji status "ditempati" di grid sebelum class Unit dibuat.
    /// Pasang di Capsule mana pun: objek akan mendaftarkan diri ke tile di bawahnya.
    /// Saat Play, geser Capsule di Scene view -> tile lama kosong, tile baru jadi "occupied".
    /// </summary>
    public class DebugGridOccupant : MonoBehaviour, IGridOccupant
    {
        [SerializeField] private bool snapToTileCenterOnStart = true;

        private GridPosition currentGridPosition;
        private bool isRegistered;

        public string OccupantName => name;
        public Transform OccupantTransform => transform;

        private void Start()
        {
            LevelGrid levelGrid = LevelGrid.Instance;
            if (levelGrid == null)
            {
                Debug.LogError("DebugGridOccupant: LevelGrid tidak ditemukan.", this);
                enabled = false;
                return;
            }

            currentGridPosition = levelGrid.GetGridPosition(transform.position);

            if (snapToTileCenterOnStart && levelGrid.IsValidGridPosition(currentGridPosition))
            {
                Vector3 snapped = levelGrid.GetWorldPosition(currentGridPosition);
                transform.position = new Vector3(snapped.x, transform.position.y, snapped.z);
            }

            levelGrid.AddOccupantAtGridPosition(currentGridPosition, this);
            isRegistered = true;
        }

        private void Update()
        {
            // Hanya hitung matematika World->Grid (tanpa alokasi). Event grid hanya dipicu saat pindah tile.
            GridPosition newGridPosition = LevelGrid.Instance.GetGridPosition(transform.position);
            if (newGridPosition != currentGridPosition)
            {
                LevelGrid.Instance.MoveOccupant(this, currentGridPosition, newGridPosition);
                currentGridPosition = newGridPosition;
            }
        }

        private void OnDestroy()
        {
            if (isRegistered && LevelGrid.Instance != null)
            {
                LevelGrid.Instance.RemoveOccupantAtGridPosition(currentGridPosition, this);
            }
        }
    }
}
