using System;
using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Armor tambahan per bagian tubuh (dari kelas unit). Armor mengurangi damage fisik per peluru:
    /// damage akhir = max(0, damage - armor). Bisa dikikis (shred) oleh asam / Shredder Round / Armor Break.
    /// </summary>
    [Serializable]
    public struct ArmorProfile
    {
        [Min(0)] public int head;
        [Min(0)] public int torso;
        [Min(0)] public int arms;
        [Min(0)] public int legs;

        public ArmorProfile(int head, int torso, int arms, int legs)
        {
            this.head = head;
            this.torso = torso;
            this.arms = arms;
            this.legs = legs;
        }

        public int Get(BodyPartType type)
        {
            switch (type)
            {
                case BodyPartType.Head: return head;
                case BodyPartType.Torso: return torso;
                case BodyPartType.LeftArm:
                case BodyPartType.RightArm: return arms;
                default: return legs;
            }
        }
    }
}
