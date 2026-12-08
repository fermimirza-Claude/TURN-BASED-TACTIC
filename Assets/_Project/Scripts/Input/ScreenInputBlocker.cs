using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.InputHandling
{
    /// <summary>
    /// Daftar area layar yang sedang ditutupi UI, supaya tap di tombol tidak ikut memilih tile di belakangnya.
    /// Koordinat layar memakai konvensi Input (0,0 = kiri-bawah).
    /// Setelah package UI (EventSystem) dipasang nanti, cek EventSystem.IsPointerOverGameObject bisa ditambahkan di sini.
    /// </summary>
    public static class ScreenInputBlocker
    {
        private static readonly Dictionary<object, Rect> blockers = new Dictionary<object, Rect>();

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

            return false;
        }
    }
}
