using System;

namespace TurnBasedTactics.Strategy
{
    /// <summary>Statistik taktik pemain dalam SATU misi (dikirim balik lewat MissionResult).</summary>
    [Serializable]
    public class TacticStats
    {
        public int headHits;
        public int partHits;
        public int longRangeHits;
        public int shortRangeHits;
        public int explosiveDamage;
        public int fireDamage;
        public int totalDamage;
    }

    /// <summary>
    /// Profil taktik pemain sepanjang kampanye (rata-rata bergerak eksponensial: misi baru berbobot lebih besar,
    /// jadi alien "melupakan" kebiasaan lama bila pemain berganti gaya). Semua nilai rasio 0..1.
    /// </summary>
    [Serializable]
    public class TacticProfile
    {
        public float headshotRatio;
        public float longRangeRatio = 0.5f;
        public float explosiveRatio;
        public float fireRatio;
        public int missionsObserved;
    }
}
