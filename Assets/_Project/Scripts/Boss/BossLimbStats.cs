using System;
using UnityEngine;

namespace TurnBasedTactics.Boss
{
    /// <summary>Bentuk primitif sementara untuk organ (diganti mesh Blender di Tahap 17).</summary>
    public enum BossLimbShape
    {
        Cube = 0,
        Sphere = 1,
        Capsule = 2,
        Cylinder = 3
    }

    /// <summary>Data satu organ boss di BossDefinition (diisi di Inspector).</summary>
    [Serializable]
    public struct BossLimbStats
    {
        [Tooltip("Key unik organ (dipakai auto-save), mis. 'sac_left'.")]
        public string id;
        public string displayName;
        public BossLimbRole role;
        [Min(1)] public int maxHitPoints;
        [Tooltip("Armor organ: damage fisik per peluru dikurangi angka ini.")]
        [Min(0)] public int armor;
        [Tooltip("Fraksi damage organ yang diteruskan ke HP inti boss (titik lemah > 1).")]
        [Min(0f)] public float coreDamageMultiplier;
        [Tooltip("Posisi lokal organ terhadap pusat boss (pusat kotak 2x2, tinggi pivot 1 m).")]
        public Vector3 localPosition;
        public Vector3 localScale;
        public BossLimbShape shape;
        public Color color;
        [Tooltip("Tahap 17: model organ dari Blender (opsional). Diisi = primitive tetap jadi hitbox tapi tidak digambar.")]
        public GameObject visualPrefab;
    }
}
