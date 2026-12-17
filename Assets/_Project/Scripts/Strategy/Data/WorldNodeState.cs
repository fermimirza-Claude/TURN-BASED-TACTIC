using System;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// State satu node World Map (disimpan ke JSON). Posisi dalam "unit peta" (1 unit = 1 meter di scene Geoscape).
    /// </summary>
    [Serializable]
    public class WorldNodeState
    {
        public int id;
        public string displayName;
        public WorldNodeType type;
        public float x;
        public float y;

        /// <summary>Haven: penduduk (berkurang saat diserang & kalah). Nest: kekuatan sarang (naik seiring waktu).</summary>
        public int population;

        /// <summary>Nest: radius Mist (unit peta) yang terus tumbuh. Node lain: 0.</summary>
        public float mistRadius;

        /// <summary>Node berada di dalam Mist (dihitung ulang tiap tick).</summary>
        public bool inMist;

        /// <summary>Sedang diserang alien. attackHoursLeft = sisa waktu sebelum Haven hancur.</summary>
        public bool underAttack;
        public float attackHoursLeft;
        public float attackTotalHours;

        /// <summary>Haven hancur / Nest dihancurkan / situs habis dijarah.</summary>
        public bool destroyed;

        /// <summary>Scavenge site: sudah dijarah (sekali pakai).</summary>
        public bool depleted;

        /// <summary>Jam dunia saat node ini terakhir menghasilkan serangan (cooldown supaya tidak beruntun).</summary>
        public float lastAttackHour = -999f;

        public Vector2 Position
        {
            get => new Vector2(x, y);
            set
            {
                x = value.x;
                y = value.y;
            }
        }

        /// <summary>Misi yang tersedia di node ini sekarang (null = tidak ada).</summary>
        public MissionType? AvailableMission
        {
            get
            {
                if (destroyed)
                {
                    return null;
                }

                switch (type)
                {
                    case WorldNodeType.AlliedHaven:
                        return underAttack ? MissionType.HavenDefense : (MissionType?)null;
                    case WorldNodeType.PlayerBase:
                        return underAttack ? MissionType.HavenDefense : (MissionType?)null;
                    case WorldNodeType.ScavengeSite:
                        return depleted ? (MissionType?)null : MissionType.ScavengeExtract;
                    case WorldNodeType.AlienNest:
                        return MissionType.NestAssault;
                    default:
                        return null;
                }
            }
        }
    }
}
