using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>Daftar semua fasilitas & riset (satu referensi di GeoscapeConfig).</summary>
    [CreateAssetMenu(fileName = "StrategyCatalog", menuName = "Turn Based Tactics/Strategy/Catalog")]
    public class StrategyCatalog : ScriptableObject
    {
        public FacilityDefinition[] facilities = new FacilityDefinition[0];
        public ResearchDefinition[] research = new ResearchDefinition[0];
        [Tooltip("Mutasi alien yang bisa muncul (Tahap 12).")]
        public TurnBasedTactics.Abilities.MutationPassive[] mutations = new TurnBasedTactics.Abilities.MutationPassive[0];

        [Tooltip("Perk personal prajurit (Tahap 13).")]
        public TurnBasedTactics.Abilities.PerkPassive[] perks = new TurnBasedTactics.Abilities.PerkPassive[0];

        public TurnBasedTactics.Abilities.PerkPassive FindPerk(string key)
        {
            for (int i = 0; i < perks.Length; i++)
            {
                if (perks[i] != null && perks[i].name == key)
                {
                    return perks[i];
                }
            }

            return null;
        }

        public TurnBasedTactics.Abilities.MutationPassive FindMutation(string key)
        {
            for (int i = 0; i < mutations.Length; i++)
            {
                if (mutations[i] != null && mutations[i].name == key)
                {
                    return mutations[i];
                }
            }

            return null;
        }

        public FacilityDefinition FindFacility(string key)
        {
            for (int i = 0; i < facilities.Length; i++)
            {
                if (facilities[i] != null && facilities[i].Key == key)
                {
                    return facilities[i];
                }
            }

            return null;
        }

        public ResearchDefinition FindResearch(string key)
        {
            for (int i = 0; i < research.Length; i++)
            {
                if (research[i] != null && research[i].Key == key)
                {
                    return research[i];
                }
            }

            return null;
        }
    }
}
