namespace TurnBasedTactics.Strategy
{
    /// <summary>Tipe node di World Map.</summary>
    public enum WorldNodeType
    {
        PlayerBase = 0,
        AlliedHaven = 1,
        ScavengeSite = 2,
        AlienNest = 3
    }

    /// <summary>Tipe misi taktis yang diluncurkan dari Geoscape.</summary>
    public enum MissionType
    {
        Elimination = 0,
        HavenDefense = 1,
        ScavengeExtract = 2,
        NestAssault = 3
    }

    /// <summary>Hasil misi taktis.</summary>
    public enum MissionOutcome
    {
        Victory = 0,
        Defeat = 1,
        Retreat = 2
    }

    /// <summary>Kecepatan waktu Geoscape (index = pengali, kecuali Paused).</summary>
    public enum TimeSpeed
    {
        Paused = 0,
        Normal = 1,
        Fast = 2
    }
}
