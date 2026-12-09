using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Semua angka desain Geoscape dalam satu ScriptableObject (diubah di Inspector tanpa menyentuh kode).
    /// Satuan waktu: JAM dunia. Satuan jarak: unit peta (= meter di scene Geoscape).
    /// </summary>
    [CreateAssetMenu(fileName = "GeoscapeConfig", menuName = "Turn Based Tactics/Strategy/Geoscape Config")]
    public class GeoscapeConfig : ScriptableObject
    {
        [Header("Referensi")]
        [Tooltip("Registry kelas yang bisa direkrut + unit alien dasar.")]
        public UnitRegistry unitRegistry;
        [Tooltip("Daftar fasilitas markas & riset.")]
        public StrategyCatalog catalog;

        [Header("Peta")]
        [Tooltip("Ukuran peta (x = lebar, y = tinggi) dalam unit.")]
        public Vector2 mapSize = new Vector2(160f, 100f);
        [Range(2, 10)] public int havenCount = 5;
        [Range(1, 8)] public int scavengeCount = 3;
        [Range(1, 4)] public int nestCount = 2;
        [Tooltip("Jarak minimum antar node supaya tidak menumpuk (dan mudah di-tap).")]
        public float minNodeSpacing = 18f;

        [Header("Waktu")]
        [Tooltip("Jam dunia per detik nyata pada kecepatan 1x.")]
        public float hoursPerSecond = 1.5f;
        [Tooltip("Pengali kecepatan 2x.")]
        public float fastMultiplier = 3f;
        [Tooltip("Batas langkah simulasi per tick (jam) supaya lag spike tidak melompati event.")]
        public float maxTickHours = 1f;

        [Header("Mist & Sarang Alien")]
        public float nestStartMistRadius = 14f;
        [Tooltip("Pertumbuhan radius Mist per jam.")]
        public float mistGrowthPerHour = 0.12f;
        public float maxMistRadius = 60f;

        [Header("Serangan ke Haven")]
        [Tooltip("Peluang per jam sebuah Haven DI DALAM Mist diserang.")]
        [Range(0f, 1f)] public float attackChancePerHourInMist = 0.012f;
        [Tooltip("Peluang per jam Haven DI LUAR Mist diserang (serangan nyasar, kecil).")]
        [Range(0f, 1f)] public float attackChancePerHourOutside = 0.002f;
        [Tooltip("Batas waktu darurat: Haven hancur bila tidak ditolong dalam waktu ini (jam).")]
        public float attackDurationHours = 36f;
        [Tooltip("Jeda minimal antar serangan ke Haven yang sama (jam).")]
        public float attackCooldownHours = 72f;
        [Tooltip("Serangan pertama paling cepat setelah jam ke-")]
        public float graceHours = 12f;
        [Tooltip("Jumlah Haven yang boleh diserang bersamaan.")]
        [Range(1, 5)] public int maxSimultaneousAttacks = 2;

        [Header("Ekonomi (per hari, jam 00:00)")]
        public ResourceWallet startingResources = new ResourceWallet(300, 60, 200);
        public ResourceWallet baseDailyIncome = new ResourceWallet(20, 5, 0);
        [Tooltip("Food per hari dari tiap Haven sekutu yang masih berdiri.")]
        public int foodPerHavenPerDay = 15;
        [Tooltip("Konsumsi Food per prajurit per hari.")]
        public int foodPerSoldierPerDay = 2;

        [Header("Roster")]
        [Range(4, 16)] public int startingSoldiers = 8;
        [Range(1, 6)] public int maxSquadSize = 4;
        public int xpPerLevel = 100;
        [Tooltip("Kapasitas barak tanpa fasilitas Barak.")]
        public int baseRosterCapacity = 10;
        public ResourceWallet recruitCost = new ResourceWallet(30, 0, 40);
        [Tooltip("XP prajurit yang mundur (Retreat).")]
        public int xpRetreat = 5;

        [Header("Progresi prajurit (Tahap 13)")]
        [Tooltip("Level saat prajurit boleh memilih kelas kedua (dual-class).")]
        [Range(2, 10)] public int dualClassLevel = 4;
        [Range(0, 4)] public int minPerks = 2;
        [Range(0, 4)] public int maxPerks = 3;

        [Header("Dropship")]
        [Tooltip("Kecepatan dropship (unit peta per jam dunia).")]
        public float dropshipSpeed = 9f;

        [Header("Hadiah misi (menang)")]
        public ResourceWallet rewardElimination = new ResourceWallet(60, 15, 20);
        public ResourceWallet rewardHavenDefense = new ResourceWallet(40, 10, 80);
        public ResourceWallet rewardScavenge = new ResourceWallet(120, 30, 40);
        public ResourceWallet rewardNestAssault = new ResourceWallet(150, 80, 0);
        public int xpVictory = 40;
        public int xpDefeat = 15;
        public int xpPerKill = 10;

        [Header("Luka & pemulihan")]
        [Tooltip("Jam rawat per 1 HP yang hilang.")]
        public float recoveryHoursPerMissingHp = 0.6f;
        [Tooltip("Jam rawat tambahan per bagian tubuh hancur.")]
        public float recoveryHoursPerBrokenLimb = 24f;
        [Tooltip("Peluang prajurit yang tumbang ternyata selamat (luka parah) alih-alih gugur.")]
        [Range(0f, 1f)] public float downedSurvivalChance = 0.35f;
        public float downedRecoveryHours = 120f;

        [Header("Musuh & evolusi")]
        [Tooltip("Jam dunia per kenaikan level evolusi alien.")]
        public float hoursPerEvolutionLevel = 120f;
        [Tooltip("Progres evolusi tambahan (fraksi level) setiap Haven hancur.")]
        public float evolutionPerHavenLost = 0.35f;
        [Range(0, 10)] public int maxEvolutionLevel = 6;
        [Tooltip("Progres evolusi (fraksi level) setiap misi selesai: alien belajar dari pertempuran.")]
        public float evolutionPerMission = 0.2f;
        [Tooltip("Jumlah Crabman dasar per tipe misi (sebelum evolusi).")]
        public int enemyBaseElimination = 3;
        public int enemyBaseHavenDefense = 3;
        public int enemyBaseScavenge = 2;
        public int enemyBaseNestAssault = 4;
        [Tooltip("Unit kelas musuh dasar; +1 tiap 'evolutionPerExtraClass' level evolusi.")]
        public int enemyClassBase = 2;
        public int evolutionPerExtraClass = 3;
        [Tooltip("Batas total musuh (performa Android & ukuran peta 10x10).")]
        public int maxEnemies = 6;
        [Tooltip("Tahap 16: Nest Assault memunculkan boss 2x2 (Ratu Induk) bila evolusi alien >= angka ini.")]
        [Range(0, 10)] public int bossMinEvolutionLevel = 2;
        [Tooltip("Unit dasar yang dikurangi saat boss muncul (boss + minion sudah cukup berat).")]
        public int bossReplacesBaseUnits = 2;

        public ResourceWallet GetReward(MissionType type)
        {
            switch (type)
            {
                case MissionType.HavenDefense: return rewardHavenDefense;
                case MissionType.ScavengeExtract: return rewardScavenge;
                case MissionType.NestAssault: return rewardNestAssault;
                default: return rewardElimination;
            }
        }

        public int GetEnemyBaseCount(MissionType type)
        {
            switch (type)
            {
                case MissionType.HavenDefense: return enemyBaseHavenDefense;
                case MissionType.ScavengeExtract: return enemyBaseScavenge;
                case MissionType.NestAssault: return enemyBaseNestAssault;
                default: return enemyBaseElimination;
            }
        }
    }
}
