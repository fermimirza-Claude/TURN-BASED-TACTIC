using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Efek strategis yang bisa diberikan fasilitas & riset. Semua efek dijumlah (StrategyModifiers),
    /// jadi menambah konten baru cukup membuat asset baru, tanpa mengubah kode (Open/Closed).
    /// </summary>
    public enum StrategyEffect
    {
        RecoverySpeed = 0,     // +fraksi kecepatan pulih (0.5 = 50% lebih cepat)
        DailyMaterials = 1,    // +Material per hari
        DailyTech = 2,         // +Tech per hari
        DailyFood = 3,         // +Food per hari
        ResearchSpeed = 4,     // +fraksi kecepatan riset
        SquadSize = 5,         // +prajurit per misi
        RosterCap = 6,         // +kapasitas barak
        DropshipSpeed = 7,     // +fraksi kecepatan dropship
        ExtraGrenades = 8,     // +granat per prajurit di misi
        ExtraMedkits = 9,      // +medkit per prajurit di misi
        EmergencyHours = 10,   // +jam batas waktu darurat Haven
        MissionReward = 11     // +fraksi hadiah misi
    }

    [System.Serializable]
    public struct StrategyEffectValue
    {
        public StrategyEffect effect;
        public float value;
    }
}
