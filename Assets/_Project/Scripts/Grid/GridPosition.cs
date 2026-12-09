using System;
using UnityEngine;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Koordinat diskrit sebuah tile di grid (x = kolom, z = baris).
    /// Berupa struct (value type) supaya tidak menghasilkan alokasi GC saat
    /// dipakai di pathfinding, dictionary, atau dibandingkan setiap frame.
    /// </summary>
    [Serializable]
    public struct GridPosition : IEquatable<GridPosition>
    {
        public int x;
        public int z;

        public static readonly GridPosition Zero = new GridPosition(0, 0);

        public GridPosition(int x, int z)
        {
            this.x = x;
            this.z = z;
        }

        public bool Equals(GridPosition other) => x == other.x && z == other.z;

        public override bool Equals(object obj) => obj is GridPosition other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(x, z);

        public static bool operator ==(GridPosition a, GridPosition b) => a.x == b.x && a.z == b.z;

        public static bool operator !=(GridPosition a, GridPosition b) => !(a == b);

        public static GridPosition operator +(GridPosition a, GridPosition b) => new GridPosition(a.x + b.x, a.z + b.z);

        public static GridPosition operator -(GridPosition a, GridPosition b) => new GridPosition(a.x - b.x, a.z - b.z);

        /// <summary>
        /// Jarak Manhattan (|dx| + |dz|). Berguna nanti sebagai heuristik A* untuk gerak 4 arah.
        /// </summary>
        public int ManhattanDistance(GridPosition other) => Mathf.Abs(x - other.x) + Mathf.Abs(z - other.z);

        /// <summary>
        /// Jarak Chebyshev (max(|dx|, |dz|)). Berguna untuk jangkauan gerak 8 arah.
        /// </summary>
        public int ChebyshevDistance(GridPosition other) => Mathf.Max(Mathf.Abs(x - other.x), Mathf.Abs(z - other.z));

        public override string ToString() => $"({x}, {z})";
    }
}
