using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Tandai obstacle sebagai Half/Full cover. Pasang di Prefab tembok/peti/mobil (bersama collider di layer Obstacle).
    /// Obstacle tanpa komponen ini dianggap Full cover.
    /// Dibaca sekali saat LevelGrid memindai obstacle, jadi tidak ada biaya per frame.
    /// </summary>
    public class CoverObject : MonoBehaviour
    {
        [SerializeField] private CoverType coverType = CoverType.Full;

        public CoverType CoverType => coverType;
    }
}
