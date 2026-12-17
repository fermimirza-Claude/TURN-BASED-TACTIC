using System;
using System.Collections.Generic;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Data yang dibawa dari Geoscape ke scene taktis: tipe misi, node, squad (id roster), dan tingkat evolusi musuh.
    /// Disimpan di GameSessionData (bukan static saja) supaya misi tetap bisa dilanjutkan bila aplikasi ditutup
    /// saat loading (Android bisa membunuh proses kapan saja).
    /// </summary>
    [Serializable]
    public class MissionRequest
    {
        public MissionType missionType;
        public int nodeId;
        public string nodeName;
        public List<int> soldierIds = new List<int>();
        public int enemyEvolutionLevel;
        public int enemyBaseCount = 3;
        public int enemyClassCount = 2;
        public int seed;

        /// <summary>Tahap 16: munculkan boss 2x2 (UnitRegistry.Boss) di misi ini.</summary>
        public bool spawnBoss;

        /// <summary>Item tambahan per prajurit dari riset (granat / medkit).</summary>
        public int bonusGrenades;
        public int bonusMedkits;

        /// <summary>Key mutasi alien (MutationPassive.name) yang dipasang ke unit alien di misi ini.</summary>
        public List<string> mutations = new List<string>();
    }

    /// <summary>Laporan satu prajurit setelah misi.</summary>
    [Serializable]
    public class SoldierMissionReport
    {
        public int soldierId;
        public bool survived;
        public int hitPoints;
        public int maxHitPoints;
        public int[] limbHitPoints = new int[SoldierRecord.LimbCount];
        public int kills;
    }

    /// <summary>Hasil misi yang dikembalikan ke Geoscape.</summary>
    [Serializable]
    public class MissionResult
    {
        public MissionType missionType;
        public int nodeId;
        public MissionOutcome outcome;
        public int turns;
        public int enemiesKilled;
        public List<SoldierMissionReport> soldiers = new List<SoldierMissionReport>();
        public TacticStats tactics = new TacticStats();
    }
}
