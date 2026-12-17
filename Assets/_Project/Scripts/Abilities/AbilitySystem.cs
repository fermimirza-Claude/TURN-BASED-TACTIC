using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Core;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Pengatur global sistem skill di Scene (satu GameObject "AbilitySystem"):
    ///   - Pemroses awal fase (IPhaseStartHandler): status effect tiap unit faksi itu → hazard tile → objek pasang
    ///     (turret menembak & siaga, decoy/turret/bulwark yang habis umurnya dibuang).
    ///   - Menyimpan layer mask bersama untuk skill (peluru, obstacle, tap unit).
    ///   - Mereset state statis (antrian reaksi) setiap scene dimuat.
    /// Skill (ScriptableObject) tidak bisa menjalankan coroutine sendiri; sistem inilah host-nya bila perlu.
    /// </summary>
    public class AbilitySystem : MonoBehaviour, IPhaseStartHandler
    {
        public static AbilitySystem Instance { get; private set; }

        [Header("Layer")]
        [Tooltip("Layer yang bisa dikenai peluru (Ground | Obstacle | Unit).")]
        [SerializeField] private LayerMask projectileMask = (1 << 6) | (1 << 7) | (1 << 8);

        [Tooltip("Layer obstacle (cover yang bisa dihancurkan Cluster Bomb, penghalang lintasan).")]
        [SerializeField] private LayerMask obstacleMask = 1 << 7;

        [Header("Reaksi")]
        [Tooltip("Pengali spread tembakan reaksi (Return Fire, turret otomatis).")]
        [SerializeField, Min(1f)] private float reactionSpreadMultiplier = 1.5f;

        [Tooltip("Jeda kecil antar unit saat memproses status di awal fase (detik), agar terbaca di layar.")]
        [SerializeField, Min(0f)] private float tickDelay = 0.05f;

        private readonly List<Unit> tickBuffer = new List<Unit>(16);

        public LayerMask ProjectileMask => projectileMask;
        public LayerMask ObstacleMask => obstacleMask;
        public float ReactionSpreadMultiplier => reactionSpreadMultiplier;

        private void Awake()
        {
            Instance = this;
            CombatReactions.Reset();
        }

        private void Start()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.RegisterPhaseStartHandler(this);
            }
        }

        private void OnDestroy()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.UnregisterPhaseStartHandler(this);
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public IEnumerator OnPhaseStart(TurnPhase phase)
        {
            bool enemies = phase == TurnPhase.Enemy;

            // Salin dulu: unit bisa mati (Burn) atau berpindah faksi (Mind Control habis) di tengah proses.
            tickBuffer.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (!units[i].IsDead && units[i].IsEnemy == enemies)
                {
                    tickBuffer.Add(units[i]);
                }
            }

            for (int i = 0; i < tickBuffer.Count; i++)
            {
                Unit unit = tickBuffer[i];
                if (unit == null || unit.IsDead || unit.Abilities == null)
                {
                    continue;
                }

                bool hadStatus = unit.Abilities.Statuses.Count > 0;
                unit.Abilities.TickPhaseStart();
                if (hadStatus && tickDelay > 0f)
                {
                    yield return new WaitForSeconds(tickDelay);
                }

                if (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded)
                {
                    yield break;
                }
            }

            if (HazardSystem.Instance != null)
            {
                HazardSystem.Instance.OnPhaseStart(phase);
            }

            ShieldWall.RemoveForFaction(enemies);
            yield return DeployableController.RunPhaseStart(enemies);
        }
    }
}
