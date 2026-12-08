using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TurnBasedTactics.InputHandling
{
    /// <summary>
    /// Menentukan apakah titik layar sedang ditutupi UI, supaya tap/drag di tombol tidak ikut memilih tile
    /// atau menggeser kamera di belakangnya.
    ///   1. Area IMGUI (debug HUD) didaftarkan manual lewat SetBlocker (koordinat Input: 0,0 = kiri-bawah).
    ///   2. uGUI: GraphicRaycaster lewat EventSystem.RaycastAll. Hanya Graphic dengan Raycast Target = true
    ///      yang menghalangi, jadi teks/hiasan tidak "memakan" tap.
    /// Dipanggil hanya saat jari/mouse mulai ditekan dan saat tap, bukan tiap frame. List & PointerEventData
    /// dipakai ulang supaya tidak ada alokasi.
    /// </summary>
    public static class ScreenInputBlocker
    {
        private static readonly Dictionary<object, Rect> blockers = new Dictionary<object, Rect>();
        private static readonly List<RaycastResult> raycastResults = new List<RaycastResult>(8);
        private static PointerEventData pointerData;
        private static EventSystem pointerDataOwner;

        public static void SetBlocker(object owner, Rect screenRect) => blockers[owner] = screenRect;

        public static void RemoveBlocker(object owner) => blockers.Remove(owner);

        public static bool IsBlocked(Vector2 screenPosition)
        {
            foreach (KeyValuePair<object, Rect> pair in blockers)
            {
                if (pair.Value.Contains(screenPosition))
                {
                    return true;
                }
            }

            return IsOverUI(screenPosition);
        }

        /// <summary>True bila ada elemen uGUI (raycast target) di titik layar ini.</summary>
        public static bool IsOverUI(Vector2 screenPosition)
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return false;
            }

            // PointerEventData terikat ke satu EventSystem; buat ulang hanya bila EventSystem berganti (mis. reload scene).
            if (pointerData == null || pointerDataOwner != eventSystem)
            {
                pointerData = new PointerEventData(eventSystem);
                pointerDataOwner = eventSystem;
            }

            pointerData.position = screenPosition;
            raycastResults.Clear();
            eventSystem.RaycastAll(pointerData, raycastResults);
            return raycastResults.Count > 0;
        }
    }
}
