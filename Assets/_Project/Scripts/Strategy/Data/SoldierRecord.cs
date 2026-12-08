using System;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Satu prajurit di roster (data persisten antar misi & disimpan ke JSON).
    /// Kelas disimpan sebagai KEY string (nama asset UnitDefinition) yang di-resolve lewat UnitRegistry,
    /// karena referensi asset tidak bisa diserialisasi ke JSON.
    /// </summary>
    [Serializable]
    public class SoldierRecord
    {
        public const int LimbCount = 5; // sama dengan BodyPartTypes.Count (Head, Torso, LeftArm, RightArm, Legs)

        public int id;
        public string displayName;
        public string unitKey;
        public int level = 1;
        public int experience;
        public int missions;
        public int kills;

        /// <summary>HP saat ini; -1 = penuh (belum pernah terluka).</summary>
        public int hitPoints = -1;
        public int maxHitPoints = 100;

        /// <summary>HP tiap bagian tubuh; -1 = penuh. 0 = hancur (perlu rawat di markas).</summary>
        public int[] limbHitPoints = { -1, -1, -1, -1, -1 };

        /// <summary>Sisa jam penyembuhan di markas. Selama &gt; 0 prajurit tidak bisa ikut misi.</summary>
        public float recoveryHours;

        public bool isDead;

        public bool IsInjured => recoveryHours > 0.01f;
        public bool IsAvailable => !isDead && !IsInjured;

        /// <summary>HP efektif (penuh bila -1).</summary>
        public int CurrentHitPoints => hitPoints < 0 ? maxHitPoints : hitPoints;

        public int BrokenLimbCount
        {
            get
            {
                int count = 0;
                for (int i = 0; limbHitPoints != null && i < limbHitPoints.Length; i++)
                {
                    if (limbHitPoints[i] == 0)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>Pulihkan penuh (setelah masa rawat selesai).</summary>
        public void HealFully()
        {
            hitPoints = -1;
            recoveryHours = 0f;
            if (limbHitPoints == null || limbHitPoints.Length != LimbCount)
            {
                limbHitPoints = new int[LimbCount];
            }

            for (int i = 0; i < limbHitPoints.Length; i++)
            {
                limbHitPoints[i] = -1;
            }
        }

        /// <summary>Tambah XP; naik level tiap 'xpPerLevel' (maks 10). Mengembalikan true bila naik level.</summary>
        public bool AddExperience(int amount, int xpPerLevel)
        {
            experience += Mathf.Max(0, amount);
            int newLevel = Mathf.Clamp(1 + experience / Mathf.Max(1, xpPerLevel), 1, 10);
            bool leveled = newLevel > level;
            level = Mathf.Max(level, newLevel);
            return leveled;
        }
    }
}
