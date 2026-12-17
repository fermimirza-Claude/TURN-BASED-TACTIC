using UnityEngine;

namespace TurnBasedTactics.WorldObjects
{
    /// <summary>Kunci identitas objek lingkungan di scene (parent/nama#urutan) untuk auto-save pertempuran.</summary>
    public static class WorldObjectKeys
    {
        public static string Of(Transform transform)
        {
            Transform parent = transform.parent;
            return (parent != null ? parent.name + "/" : string.Empty) + transform.name + "#" + transform.GetSiblingIndex();
        }
    }
}
