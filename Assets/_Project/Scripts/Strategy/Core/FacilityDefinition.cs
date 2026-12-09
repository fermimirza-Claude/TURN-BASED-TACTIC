using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>Fasilitas markas: dibangun dengan resource + waktu, tiap level menambah efeknya.</summary>
    [CreateAssetMenu(fileName = "FD_Facility", menuName = "Turn Based Tactics/Strategy/Facility")]
    public class FacilityDefinition : ScriptableObject
    {
        public string displayName = "Fasilitas";
        [TextArea] public string description;
        public ResourceWallet cost = new ResourceWallet(80, 0, 0);
        [Tooltip("Biaya & waktu level berikutnya = dasar x (pengali ^ level saat ini).")]
        public float costMultiplierPerLevel = 1.5f;
        public float buildHours = 48f;
        [Range(1, 5)] public int maxLevel = 2;
        [Tooltip("Efek PER LEVEL.")]
        public StrategyEffectValue[] effects = new StrategyEffectValue[0];

        public string Key => name;

        public ResourceWallet GetCost(int currentLevel)
        {
            float multiplier = Mathf.Pow(costMultiplierPerLevel, currentLevel);
            return new ResourceWallet(Mathf.RoundToInt(cost.materials * multiplier), Mathf.RoundToInt(cost.tech * multiplier), Mathf.RoundToInt(cost.food * multiplier));
        }

        public float GetBuildHours(int currentLevel) => buildHours * Mathf.Pow(costMultiplierPerLevel, currentLevel);
    }
}
