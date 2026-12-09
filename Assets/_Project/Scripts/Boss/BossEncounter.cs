using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Boss
{
    /// <summary>
    /// Pertempuran uji boss di Battle_Test (tanpa kampanye): squad pemain tetap vs Ratu Induk 2x2 + sedikit Crabman.
    /// Aktif bila menu Editor "Uji Boss 2x2" dipakai (SessionState) atau 'alwaysSpawnBoss' dicentang.
    /// Berperan sebagai ISquadProvider, jadi SquadSpawner tidak membuat squad acak. Di misi kampanye
    /// MissionBridge yang memasang provider (dan boss lewat MissionRequest.spawnBoss), jadi komponen ini diam.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class BossEncounter : MonoBehaviour, ISquadProvider
    {
        public const string SessionKey = "TBT_BossTest";

        [SerializeField] private BossDefinition boss;
        [Tooltip("Squad pemain untuk uji boss (diisi Setup Tahap 16).")]
        [SerializeField] private UnitDefinition[] playerSquad = new UnitDefinition[0];
        [SerializeField] private UnitDefinition escort;
        [SerializeField, Range(0, 4)] private int escortCount = 1;
        [Tooltip("Centang untuk selalu memunculkan boss saat Play (tanpa menu).")]
        [SerializeField] private bool alwaysSpawnBoss;

        public void Configure(BossDefinition bossDefinition, UnitDefinition[] squad, UnitDefinition escortUnit)
        {
            boss = bossDefinition;
            playerSquad = squad;
            escort = escortUnit;
        }

        private void Awake()
        {
            bool requested = alwaysSpawnBoss;
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(SessionKey, false))
            {
                requested = true;
                UnityEditor.SessionState.SetBool(SessionKey, false); // sekali pakai
            }
#endif
            if (requested && boss != null && SquadSpawner.Provider == null)
            {
                SquadSpawner.Provider = this;
                Debug.Log("[Boss] Mode uji boss aktif.");
            }
        }

        private void OnDestroy()
        {
            if (SquadSpawner.Provider == (ISquadProvider)this)
            {
                SquadSpawner.Provider = null;
            }
        }

        public bool TrySpawn(SquadSpawner spawner, StringBuilder composition)
        {
            if (!spawner.TryReserveBlock(boss.Unit.FootprintSize, true, out GridPosition anchor))
            {
                Debug.LogWarning("[Boss] Tidak ada kotak 2x2 kosong di baris musuh; uji boss dibatalkan.");
                return false;
            }

            composition.Append("P: ");
            for (int i = 0; i < playerSquad.Length; i++)
            {
                Unit unit = spawner.SpawnUnit(playerSquad[i], false, $"{ClassName(playerSquad[i])}_P{i + 1}");
                composition.Append(i > 0 ? ", " : string.Empty).Append(unit != null ? ClassName(playerSquad[i]) : "?");
            }

            composition.Append(" | E: BOSS ").Append(boss.BossTitle);
            BossFactory.CreateBoss(boss, true, anchor, $"{boss.BossTitle}_BOSS", spawner.transform);
            for (int i = 0; escort != null && i < escortCount; i++)
            {
                spawner.SpawnUnit(escort, true, $"{escort.DisplayName}_E{i + 1}");
            }

            if (escort != null && escortCount > 0)
            {
                composition.Append(", ").Append(escort.DisplayName).Append(" x").Append(escortCount);
            }

            return true;
        }

        private static string ClassName(UnitDefinition definition) =>
            definition.UnitClass != null ? definition.UnitClass.DisplayName : definition.DisplayName;
    }
}
