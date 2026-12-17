using TurnBasedTactics.Actions;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Peta besar (Tahap 18): kamera mengikuti unit yang dipilih (tap / UNIT BERIKUT) supaya pemain tidak perlu menggeser
    /// layar mencari prajurit. Event-driven, dipisah dari CameraController & UnitActionSystem (tidak saling bergantung).
    /// Hanya aktif di peta prosedural; di peta uji 10x10 kamera tetap seperti sebelumnya.
    /// </summary>
    public class SelectionCameraFocus : MonoBehaviour
    {
        [SerializeField] private CameraController cameraController;

        private UnitActionSystem actionSystem;

        private void Start()
        {
            actionSystem = UnitActionSystem.Instance;
            if (MapBuilder.Current == null || actionSystem == null || cameraController == null)
            {
                enabled = false;
                return;
            }

            actionSystem.OnSelectedUnitChanged += HandleSelected;
        }

        private void OnDestroy()
        {
            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged -= HandleSelected;
            }
        }

        private void HandleSelected(Unit unit)
        {
            if (unit != null)
            {
                cameraController.FocusOn(unit.transform.position);
            }
        }
    }
}
