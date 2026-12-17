namespace TurnBasedTactics.Strategy
{
    /// <summary>Rekrut prajurit baru (kelas acak) dengan biaya Food + Material, dibatasi kapasitas barak.</summary>
    public class RosterManager
    {
        private readonly GameSessionData data;
        private readonly GeoscapeConfig config;
        private readonly System.Random random;

        public RosterManager(GameSessionData data, GeoscapeConfig config)
        {
            this.data = data;
            this.config = config;
            random = new System.Random(data.seed ^ data.nextSoldierId * 977);
        }

        public int GetCapacity(StrategyModifiers modifiers) => config.baseRosterCapacity + modifiers.GetInt(StrategyEffect.RosterCap);

        public string TryRecruit(StrategyModifiers modifiers, out SoldierRecord recruit)
        {
            recruit = null;
            if (data.CountAliveSoldiers() >= GetCapacity(modifiers))
            {
                return "Barak penuh. Bangun/tingkatkan Barak.";
            }

            if (!data.resources.TrySpend(config.recruitCost))
            {
                return $"Resource kurang ({config.recruitCost}).";
            }

            recruit = NewGameFactory.CreateSoldier(data, config, random);
            data.roster.Add(recruit);
            data.Log($"{recruit.displayName} bergabung.");
            return null;
        }
    }
}
