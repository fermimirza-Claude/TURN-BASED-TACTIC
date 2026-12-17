using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Jumlah semua efek dari fasilitas (x level jadi) + riset selesai. Dihitung ulang hanya saat ada
    /// bangunan/riset selesai (bukan tiap frame); pemakai cukup membaca Get(effect) → array lookup O(1).
    /// </summary>
    public class StrategyModifiers
    {
        private readonly float[] values = new float[12];

        public float Get(StrategyEffect effect) => values[(int)effect];
        public int GetInt(StrategyEffect effect) => Mathf.RoundToInt(values[(int)effect]);

        public void Recalculate(GameSessionData data, StrategyCatalog catalog)
        {
            System.Array.Clear(values, 0, values.Length);
            if (catalog == null)
            {
                return;
            }

            for (int i = 0; i < data.facilities.Count; i++)
            {
                FacilityState state = data.facilities[i];
                FacilityDefinition definition = catalog.FindFacility(state.key);
                if (definition != null && state.level > 0)
                {
                    Add(definition.effects, state.level);
                }
            }

            for (int i = 0; i < data.completedResearch.Count; i++)
            {
                ResearchDefinition definition = catalog.FindResearch(data.completedResearch[i]);
                if (definition != null)
                {
                    Add(definition.effects, 1);
                }
            }
        }

        private void Add(StrategyEffectValue[] effects, int multiplier)
        {
            for (int i = 0; effects != null && i < effects.Length; i++)
            {
                values[(int)effects[i].effect] += effects[i].value * multiplier;
            }
        }
    }
}
