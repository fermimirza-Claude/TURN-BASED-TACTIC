using System;
using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Combat;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Data satu tile di grid. Class C# biasa (bukan MonoBehaviour) supaya ringan:
    /// grid 50x50 = 2.500 tile tanpa 2.500 GameObject.
    /// Menyimpan siapa yang menempati tile dan apakah tile terhalang obstacle.
    /// Setiap perubahan memicu event OnChanged (event-driven, UI/visual tidak perlu polling di Update).
    /// </summary>
    public class GridObject
    {
        /// <summary>Dipanggil setiap kali occupant atau status obstacle tile ini berubah.</summary>
        public event Action<GridObject> OnChanged;

        private readonly GridSystem<GridObject> gridSystem;
        private readonly GridPosition gridPosition;

        // List (bukan satu field) karena saat animasi gerak, dua unit bisa sesaat berada di tile yang sama.
        // Kapasitas awal 1 supaya tidak ada realokasi di kasus normal.
        private readonly List<IGridOccupant> occupants = new List<IGridOccupant>(1);
        private bool isObstacle;
        private CoverType obstacleCover = CoverType.None;

        public GridObject(GridSystem<GridObject> gridSystem, GridPosition gridPosition)
        {
            this.gridSystem = gridSystem;
            this.gridPosition = gridPosition;
        }

        public GridSystem<GridObject> GridSystem => gridSystem;
        public GridPosition GridPosition => gridPosition;
        public IReadOnlyList<IGridOccupant> Occupants => occupants;
        public bool HasOccupant => occupants.Count > 0;
        public bool IsObstacle => isObstacle;

        /// <summary>Cover yang diberikan obstacle di tile ini ke tile tetangga (None bila bukan obstacle).</summary>
        public CoverType ObstacleCover => obstacleCover;

        /// <summary>Tile bisa dimasuki unit bila tidak terhalang obstacle dan tidak sedang ditempati.</summary>
        public bool IsWalkable => !isObstacle && occupants.Count == 0;

        /// <summary>Occupant pertama, atau null bila tile kosong.</summary>
        public IGridOccupant GetOccupant() => occupants.Count > 0 ? occupants[0] : null;

        public void AddOccupant(IGridOccupant occupant)
        {
            if (occupant == null || occupants.Contains(occupant))
            {
                return;
            }

            occupants.Add(occupant);
            OnChanged?.Invoke(this);
        }

        public void RemoveOccupant(IGridOccupant occupant)
        {
            if (occupants.Remove(occupant))
            {
                OnChanged?.Invoke(this);
            }
        }

        /// <param name="value">Apakah tile terhalang.</param>
        /// <param name="cover">Tingkat cover yang diberikan obstacle ini (diabaikan bila value = false).</param>
        public void SetObstacle(bool value, CoverType cover = CoverType.Full)
        {
            CoverType newCover = value ? cover : CoverType.None;
            if (isObstacle == value && obstacleCover == newCover)
            {
                return;
            }

            isObstacle = value;
            obstacleCover = newCover;
            OnChanged?.Invoke(this);
        }

        /// <summary>Paksa event OnChanged (mis. data occupant berubah tapi occupant-nya sama, seperti AP).</summary>
        public void NotifyChanged()
        {
            OnChanged?.Invoke(this);
        }

        /// <summary>
        /// Teks untuk label debug. Hanya dipanggil saat tile berubah (bukan per frame),
        /// jadi alokasi string di sini tidak membebani GC.
        /// </summary>
        public string ToDebugString()
        {
            StringBuilder builder = new StringBuilder();
            builder.Append(gridPosition.ToString());

            if (isObstacle)
            {
                builder.Append(obstacleCover == CoverType.Half ? "\nHALF COVER" : "\nOBSTACLE");
            }

            for (int i = 0; i < occupants.Count; i++)
            {
                builder.Append('\n').Append(occupants[i].OccupantName);
            }

            return builder.ToString();
        }

        public override string ToString() => ToDebugString();
    }
}
