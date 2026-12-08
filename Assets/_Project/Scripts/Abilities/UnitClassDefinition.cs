using System;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Satu node skill tree: skill yang terbuka saat unit mencapai level tertentu.</summary>
    [Serializable]
    public struct SkillTreeNode
    {
        public AbilityDefinition ability;

        [Range(1, 10)] public int requiredLevel;

        [Tooltip("Index node prasyarat di array yang sama (-1 = tanpa prasyarat).")]
        public int prerequisiteIndex;

        public SkillTreeNode(AbilityDefinition ability, int requiredLevel, int prerequisiteIndex = -1)
        {
            this.ability = ability;
            this.requiredLevel = requiredLevel;
            this.prerequisiteIndex = prerequisiteIndex;
        }
    }

    /// <summary>
    /// Kelas unit (Vanguard, Juggernaut, Marksman, ...): identitas, armor per bagian tubuh, dan skill tree
    /// berisi skill aktif & pasif. Statistik dasar (HP, AP, senjata, item) tetap di UnitDefinition yang
    /// menunjuk ke kelas ini, jadi satu kelas bisa dipakai beberapa varian unit (mis. versi musuh).
    /// Buat lewat: Create > Turn Based Tactics > Abilities > Unit Class.
    /// </summary>
    [CreateAssetMenu(fileName = "UC_NewClass", menuName = "Turn Based Tactics/Abilities/Unit Class")]
    public class UnitClassDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Vanguard";

        [Tooltip("Peran umum (Assault, Heavy, Sniper, ...).")]
        [SerializeField] private string roleName = "Assault";

        [TextArea(2, 4)]
        [SerializeField] private string description = string.Empty;

        [Tooltip("Warna identitas kelas (kepala unit & tombol).")]
        [SerializeField] private Color color = Color.white;

        [Header("Pertahanan")]
        [Tooltip("Armor tambahan per bagian tubuh (ditambah ke armor Body Plan).")]
        [SerializeField] private ArmorProfile armor;

        [Header("Skill Tree")]
        [SerializeField] private SkillTreeNode[] skillTree = new SkillTreeNode[0];

        public string DisplayName => displayName;
        public string RoleName => roleName;
        public string Description => description;
        public Color Color => color;
        public ArmorProfile Armor => armor;
        public SkillTreeNode[] SkillTree => skillTree;

        /// <summary>
        /// Apakah node 'index' terbuka di level ini: level cukup DAN prasyaratnya (berantai) juga terbuka.
        /// Rekursi dibatasi panjang array supaya data salah (siklus) tidak membuat stack overflow.
        /// </summary>
        public bool IsUnlocked(int index, int level) => IsUnlocked(index, level, skillTree.Length);

        private bool IsUnlocked(int index, int level, int depth)
        {
            if (index < 0 || index >= skillTree.Length || depth < 0)
            {
                return false;
            }

            SkillTreeNode node = skillTree[index];
            if (node.ability == null || level < node.requiredLevel)
            {
                return false;
            }

            return node.prerequisiteIndex < 0 || IsUnlocked(node.prerequisiteIndex, level, depth - 1);
        }
    }
}
