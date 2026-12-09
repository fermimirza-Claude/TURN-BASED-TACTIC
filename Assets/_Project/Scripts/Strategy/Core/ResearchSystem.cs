using System;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Riset: satu proyek aktif. Tech dibayar di awal; progres = jam dunia x (1 + bonus ResearchSpeed).
    /// </summary>
    public class ResearchSystem
    {
        public event Action<ResearchDefinition> OnResearchCompleted;

        private readonly GameSessionData data;
        private readonly StrategyCatalog catalog;

        public ResearchSystem(GameSessionData data, StrategyCatalog catalog)
        {
            this.data = data;
            this.catalog = catalog;
        }

        public ResearchDefinition Active => catalog != null && !string.IsNullOrEmpty(data.activeResearch) ? catalog.FindResearch(data.activeResearch) : null;

        public bool IsCompleted(ResearchDefinition research) => research != null && data.completedResearch.Contains(research.Key);

        public bool IsAvailable(ResearchDefinition research) =>
            research != null && !IsCompleted(research) && (research.prerequisite == null || IsCompleted(research.prerequisite));

        public string TryStart(ResearchDefinition research)
        {
            if (research == null)
            {
                return "Riset tidak valid.";
            }

            if (Active != null)
            {
                return $"Sedang meriset {Active.displayName}.";
            }

            if (IsCompleted(research))
            {
                return "Riset sudah selesai.";
            }

            if (!IsAvailable(research))
            {
                return $"Butuh riset {research.prerequisite.displayName} dulu.";
            }

            if (!data.resources.TrySpend(new ResourceWallet(0, research.techCost, 0)))
            {
                return $"Tech kurang ({research.techCost}).";
            }

            data.activeResearch = research.Key;
            data.activeResearchHoursLeft = research.hours;
            data.Log($"Riset {research.displayName} dimulai.");
            return null;
        }

        public void Tick(float hours, float speedBonus)
        {
            if (string.IsNullOrEmpty(data.activeResearch))
            {
                return;
            }

            data.activeResearchHoursLeft -= hours * (1f + speedBonus);
            if (data.activeResearchHoursLeft > 0f)
            {
                return;
            }

            ResearchDefinition research = Active;
            data.completedResearch.Add(data.activeResearch);
            data.activeResearch = string.Empty;
            data.activeResearchHoursLeft = 0f;
            data.Log($"Riset {(research != null ? research.displayName : "?")} selesai.");
            OnResearchCompleted?.Invoke(research);
        }
    }
}
