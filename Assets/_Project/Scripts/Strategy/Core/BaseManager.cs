using System;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Markas pemain: membangun/meningkatkan fasilitas (bayar resource di depan, selesai setelah X jam dunia).
    /// Plain C#; di-tick oleh GeoscapeRules. Satu proyek bangunan pada satu waktu (keputusan bermakna,
    /// mirip antrean konstruksi Phoenix Point).
    /// </summary>
    public class BaseManager
    {
        public event Action<FacilityDefinition, int> OnFacilityCompleted;

        private readonly GameSessionData data;
        private readonly StrategyCatalog catalog;

        public BaseManager(GameSessionData data, StrategyCatalog catalog)
        {
            this.data = data;
            this.catalog = catalog;
        }

        public StrategyCatalog Catalog => catalog;

        public int GetLevel(FacilityDefinition facility)
        {
            FacilityState state = facility != null ? data.FindFacility(facility.Key) : null;
            return state != null ? state.level : 0;
        }

        public FacilityState GetConstruction()
        {
            for (int i = 0; i < data.facilities.Count; i++)
            {
                if (data.facilities[i].IsBuilding)
                {
                    return data.facilities[i];
                }
            }

            return null;
        }

        /// <summary>Mulai bangun / tingkatkan. Mengembalikan pesan error atau null bila berhasil.</summary>
        public string TryBuild(FacilityDefinition facility)
        {
            if (facility == null)
            {
                return "Fasilitas tidak valid.";
            }

            if (GetConstruction() != null)
            {
                return "Masih ada pembangunan berjalan.";
            }

            FacilityState state = data.FindFacility(facility.Key);
            int level = state != null ? state.level : 0;
            if (level >= facility.maxLevel)
            {
                return $"{facility.displayName} sudah level maksimal.";
            }

            ResourceWallet cost = facility.GetCost(level);
            if (!data.resources.TrySpend(cost))
            {
                return $"Resource kurang ({cost}).";
            }

            if (state == null)
            {
                state = new FacilityState { key = facility.Key };
                data.facilities.Add(state);
            }

            state.buildHoursLeft = facility.GetBuildHours(level);
            data.Log($"Mulai membangun {facility.displayName} Lv{level + 1}.");
            return null;
        }

        public void Tick(float hours)
        {
            for (int i = 0; i < data.facilities.Count; i++)
            {
                FacilityState state = data.facilities[i];
                if (!state.IsBuilding)
                {
                    continue;
                }

                state.buildHoursLeft -= hours;
                if (state.buildHoursLeft <= 0f)
                {
                    state.buildHoursLeft = 0f;
                    state.level++;
                    FacilityDefinition definition = catalog != null ? catalog.FindFacility(state.key) : null;
                    data.Log($"{(definition != null ? definition.displayName : state.key)} Lv{state.level} selesai dibangun.");
                    OnFacilityCompleted?.Invoke(definition, state.level);
                }
            }
        }
    }
}
