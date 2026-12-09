using UnityEngine;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Kontrak untuk apa pun yang bisa "menempati" sebuah tile (unit pemain, musuh, objek interaktif).
    /// GridObject hanya bergantung pada interface ini (Dependency Inversion), jadi class Unit
    /// di tahap berikutnya cukup mengimplementasikan interface ini tanpa mengubah sistem grid.
    /// </summary>
    public interface IGridOccupant
    {
        /// <summary>Nama yang ditampilkan di label debug.</summary>
        string OccupantName { get; }

        /// <summary>Transform di dunia milik occupant.</summary>
        Transform OccupantTransform { get; }
    }
}
