using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>Proyek riset: biaya Tech di awal, selesai setelah 'hours' jam riset; efek permanen.</summary>
    [CreateAssetMenu(fileName = "RD_Research", menuName = "Turn Based Tactics/Strategy/Research")]
    public class ResearchDefinition : ScriptableObject
    {
        public string displayName = "Riset";
        [TextArea] public string description;
        public int techCost = 40;
        public float hours = 48f;
        [Tooltip("Harus selesai lebih dulu (boleh kosong).")]
        public ResearchDefinition prerequisite;
        public StrategyEffectValue[] effects = new StrategyEffectValue[0];

        public string Key => name;
    }
}
