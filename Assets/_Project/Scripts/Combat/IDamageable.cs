using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>Apa pun yang bisa menerima damage dari proyektil (unit, nanti juga tembok yang bisa hancur).</summary>
    public interface IDamageable
    {
        void TakeDamage(int amount, Vector3 hitPoint, Vector3 hitDirection);
    }
}
