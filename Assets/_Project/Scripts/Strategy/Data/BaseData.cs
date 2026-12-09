using System;

namespace TurnBasedTactics.Strategy
{
    /// <summary>State satu fasilitas markas (disimpan ke JSON). key = nama asset FacilityDefinition.</summary>
    [Serializable]
    public class FacilityState
    {
        public string key;
        public int level;

        /// <summary>&gt; 0 = sedang dibangun / ditingkatkan ke level+1.</summary>
        public float buildHoursLeft;

        public bool IsBuilding => buildHoursLeft > 0.01f;
    }
}
