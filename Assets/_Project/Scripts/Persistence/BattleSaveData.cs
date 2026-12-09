using System;
using System.Collections.Generic;

namespace TurnBasedTactics.Persistence
{
    /// <summary>
    /// Snapshot pertempuran (Tahap 15) yang ditulis ke JSON di awal setiap giliran pemain.
    /// Hanya data polos (string key asset, angka) supaya bisa diserialisasi JsonUtility dan tahan perubahan scene.
    /// </summary>
    [Serializable]
    public class BattleSaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        /// <summary>Seed MissionRequest: memastikan save milik misi yang sama.</summary>
        public int missionSeed;
        public int turn = 1;
        public string savedAtUtc;
        public List<UnitSaveData> units = new List<UnitSaveData>();
        public List<WorldObjectSaveData> worldObjects = new List<WorldObjectSaveData>();
        /// <summary>Prajurit kampanye yang sudah tumbang sebelum snapshot (tidak di-spawn ulang, tapi tetap dilaporkan).</summary>
        public List<FallenSoldierData> fallen = new List<FallenSoldierData>();
        /// <summary>Statistik taktik misi sejauh ini, supaya intel AlienEvolutionManager tidak hilang saat resume.</summary>
        public TurnBasedTactics.Strategy.TacticStats tactics = new TurnBasedTactics.Strategy.TacticStats();
    }

    /// <summary>Prajurit yang gugur/tumbang sebelum auto-save: dibutuhkan agar permadeath tetap diproses setelah resume.</summary>
    [Serializable]
    public class FallenSoldierData
    {
        public int soldierId;
        public int kills;
        public int[] limbHitPoints = new int[5];
    }

    [Serializable]
    public class UnitSaveData
    {
        public string definitionKey;
        public string name;
        public bool enemy;
        public int x;
        public int z;
        public int hitPoints;
        public int[] limbHitPoints = new int[5];
        public int[] armor = new int[5];
        /// <summary>Id prajurit roster (-1 = bukan prajurit kampanye).</summary>
        public int soldierId = -1;
        public int kills;
        public List<NamedValue> items = new List<NamedValue>();
        public List<CooldownSaveData> cooldowns = new List<CooldownSaveData>();
        public List<NamedValue> statuses = new List<NamedValue>();
        /// <summary>Tahap 16: HP organ boss (key = BossLimbStats.id).</summary>
        public List<NamedValue> bossLimbs = new List<NamedValue>();
    }

    [Serializable]
    public class NamedValue
    {
        public string key;
        public int value;

        public NamedValue(string key, int value)
        {
            this.key = key;
            this.value = value;
        }
    }

    [Serializable]
    public class CooldownSaveData
    {
        public string ability;
        public int cooldown;
        public int uses;
    }

    [Serializable]
    public class WorldObjectSaveData
    {
        public string key;
        public bool active;
        public int hitPoints;
        /// <summary>0 = none, 1 = Half, 2 = Full (CoverType).</summary>
        public int coverType;
        public bool isBarrel;
    }
}
