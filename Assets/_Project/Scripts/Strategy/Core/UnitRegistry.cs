using System.Collections.Generic;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Peta "unitKey" (string di save JSON) → UnitDefinition (asset). Key = nama asset (mis. "UD_Sniper").
    /// Save tidak boleh menyimpan referensi asset langsung, jadi semua prajurit roster memakai key ini.
    /// Lookup memakai Dictionary yang dibangun sekali (lazy), bukan pencarian linear tiap panggilan.
    /// </summary>
    [CreateAssetMenu(fileName = "UnitRegistry", menuName = "Turn Based Tactics/Strategy/Unit Registry")]
    public class UnitRegistry : ScriptableObject
    {
        [Tooltip("Kelas yang bisa direkrut pemain (10 kelas Tahap 10).")]
        [SerializeField] private UnitDefinition[] recruitableClasses = new UnitDefinition[0];

        [Tooltip("Unit alien dasar (Crabman).")]
        [SerializeField] private UnitDefinition alienBaseUnit;

        [Tooltip("Item yang dikurangi dari unit kelas di pihak musuh (knob balancing Tahap 10).")]
        [SerializeField] private ItemDefinition enemyClassRemovedItem;

        [Tooltip("Item yang ditambahkan riset 'granat/medkit ekstra' ke tiap prajurit misi.")]
        [SerializeField] private ItemDefinition bonusGrenade;
        [SerializeField] private ItemDefinition bonusMedkit;

        [Tooltip("Semua status effect (untuk memulihkan status dari auto-save pertempuran, Tahap 15).")]
        [SerializeField] private TurnBasedTactics.Abilities.StatusEffectDefinition[] statusEffects = new TurnBasedTactics.Abilities.StatusEffectDefinition[0];

        [Tooltip("Tahap 16: boss 2x2 untuk Nest Assault / uji boss.")]
        [SerializeField] private TurnBasedTactics.Boss.BossDefinition boss;

        private Dictionary<string, UnitDefinition> lookup;

        public TurnBasedTactics.Boss.BossDefinition Boss => boss;

        /// <summary>BossDefinition milik UnitDefinition ini (dipakai saat melanjutkan auto-save), atau null.</summary>
        public TurnBasedTactics.Boss.BossDefinition FindBoss(UnitDefinition definition) =>
            boss != null && definition != null && boss.Unit == definition ? boss : null;

        public TurnBasedTactics.Abilities.StatusEffectDefinition FindStatus(string assetName)
        {
            for (int i = 0; i < statusEffects.Length; i++)
            {
                if (statusEffects[i] != null && statusEffects[i].name == assetName)
                {
                    return statusEffects[i];
                }
            }

            return null;
        }

        public ItemDefinition BonusGrenade => bonusGrenade;
        public ItemDefinition BonusMedkit => bonusMedkit;

        public IReadOnlyList<UnitDefinition> RecruitableClasses => recruitableClasses;
        public UnitDefinition AlienBaseUnit => alienBaseUnit;
        public ItemDefinition EnemyClassRemovedItem => enemyClassRemovedItem;

        public static string KeyOf(UnitDefinition definition) => definition != null ? definition.name : string.Empty;

        public UnitDefinition Resolve(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            if (lookup == null)
            {
                lookup = new Dictionary<string, UnitDefinition>(recruitableClasses.Length + 1);
                for (int i = 0; i < recruitableClasses.Length; i++)
                {
                    if (recruitableClasses[i] != null)
                    {
                        lookup[KeyOf(recruitableClasses[i])] = recruitableClasses[i];
                    }
                }

                if (alienBaseUnit != null)
                {
                    lookup[KeyOf(alienBaseUnit)] = alienBaseUnit;
                }

                if (boss != null && boss.Unit != null)
                {
                    lookup[KeyOf(boss.Unit)] = boss.Unit;
                    if (boss.Minion != null)
                    {
                        lookup[KeyOf(boss.Minion)] = boss.Minion;
                    }
                }
            }

            return lookup.TryGetValue(key, out UnitDefinition definition) ? definition : null;
        }

        /// <summary>Cari UnitClassDefinition (kelas kedua dual-class) dari nama asset-nya di antara kelas rekrutan.</summary>
        public TurnBasedTactics.Abilities.UnitClassDefinition ResolveClass(string className)
        {
            if (string.IsNullOrEmpty(className))
            {
                return null;
            }

            for (int i = 0; i < recruitableClasses.Length; i++)
            {
                TurnBasedTactics.Abilities.UnitClassDefinition unitClass = recruitableClasses[i] != null ? recruitableClasses[i].UnitClass : null;
                if (unitClass != null && unitClass.name == className)
                {
                    return unitClass;
                }
            }

            return null;
        }

        private void OnValidate()
        {
            lookup = null;
        }
    }
}
