using System;
using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>Statistik satu bagian tubuh di dalam BodyPlanDefinition.</summary>
    [Serializable]
    public struct BodyPartStats
    {
        public BodyPartType type;

        [Tooltip("HP bagian ini. Saat 0, bagian tubuh HANCUR (disabled) dan memberi debuff.")]
        [Min(1)] public int maxHitPoints;

        [Tooltip("Pengali damage peluru yang mengenai bagian ini (mis. kepala 1.5 = headshot lebih sakit).")]
        [Min(0f)] public float damageMultiplier;

        [Tooltip("Armor dasar bagian ini: damage fisik per peluru dikurangi angka ini (kelas bisa menambah).")]
        [Min(0)] public int armor;

        public BodyPartStats(BodyPartType type, int maxHitPoints, float damageMultiplier, int armor = 0)
        {
            this.type = type;
            this.maxHitPoints = maxHitPoints;
            this.damageMultiplier = damageMultiplier;
            this.armor = armor;
        }
    }

    /// <summary>
    /// "Denah tubuh" sebuah kelas unit: HP per bagian tubuh + besar debuff saat bagian itu hancur.
    /// Satu asset dipakai bersama oleh banyak UnitDefinition (mis. semua humanoid), jadi menyeimbangkan
    /// limb system cukup di satu tempat di Inspector.
    ///
    /// Model damage (mengikuti Phoenix Point):
    ///   - Peluru yang kena bagian tubuh mengurangi HP bagian itu DAN HP total unit.
    ///   - HP bagian habis = bagian HANCUR. Unit belum mati (kecuali HP total juga habis), tapi kena debuff.
    ///   - Bagian yang sudah hancur tetap meneruskan damage ke HP total.
    /// Buat lewat: Create > Turn Based Tactics > Body Plan Definition.
    /// </summary>
    [CreateAssetMenu(fileName = "BP_NewBodyPlan", menuName = "Turn Based Tactics/Body Plan Definition")]
    public class BodyPlanDefinition : ScriptableObject
    {
        [SerializeField] private BodyPartStats[] parts =
        {
            new BodyPartStats(BodyPartType.Head, 30, 1.5f),
            new BodyPartStats(BodyPartType.Torso, 60, 1f),
            new BodyPartStats(BodyPartType.LeftArm, 40, 1f),
            new BodyPartStats(BodyPartType.RightArm, 40, 1f),
            new BodyPartStats(BodyPartType.Legs, 50, 1f)
        };

        [Header("Debuff saat bagian tubuh hancur")]
        [Tooltip("Kaki hancur: biaya AP gerak dikali angka ini (2 = jangkauan gerak tinggal setengah).")]
        [SerializeField, Min(1f)] private float brokenLegsMoveCostMultiplier = 2f;

        [Tooltip("Per tangan hancur: sebaran peluru (spread) dikali angka ini.")]
        [SerializeField, Min(1f)] private float brokenArmSpreadMultiplier = 1.5f;

        [Tooltip("Kepala hancur: penglihatan/fokus terganggu, spread dikali angka ini.")]
        [SerializeField, Min(1f)] private float brokenHeadSpreadMultiplier = 1.25f;

        [Tooltip("Badan hancur: pendarahan, HP total berkurang sebanyak ini tiap awal giliran.")]
        [SerializeField, Min(0)] private int brokenTorsoBleedPerTurn = 10;

        public float BrokenLegsMoveCostMultiplier => brokenLegsMoveCostMultiplier;
        public float BrokenArmSpreadMultiplier => brokenArmSpreadMultiplier;
        public float BrokenHeadSpreadMultiplier => brokenHeadSpreadMultiplier;
        public int BrokenTorsoBleedPerTurn => brokenTorsoBleedPerTurn;

        /// <summary>Ambil statistik bagian tubuh. False bila tipe itu tidak ada di denah (mis. makhluk tanpa kepala).</summary>
        public bool TryGetStats(BodyPartType type, out BodyPartStats stats)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].type == type)
                {
                    stats = parts[i];
                    return true;
                }
            }

            stats = default;
            return false;
        }
    }
}
