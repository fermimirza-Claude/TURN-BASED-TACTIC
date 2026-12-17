using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Perilaku objek pasang (Auto-Turret, Decoy) yang berupa Unit runtime:
    ///   - Umur: berkurang tiap awal fase pemiliknya; 0 = objek dibuang (Despawn).
    ///   - Turret (autoFire): di awal fase pemiliknya menembak lawan yang paling terlihat, lalu masuk Overwatch
    ///     dengan sisa AP untuk bereaksi di fase lawan.
    /// Dikelola statis lewat RunPhaseStart (dipanggil AbilitySystem), bukan Update → nol biaya per frame.
    /// </summary>
    public class DeployableController : MonoBehaviour
    {
        private static readonly List<DeployableController> all = new List<DeployableController>(4);
        private static readonly List<DeployableController> buffer = new List<DeployableController>(4);

        private Unit unit;
        private Unit owner;
        private int remainingTurns;
        private bool autoFire;
        private readonly BurstResult burstResult = new BurstResult();

        public Unit Unit => unit;
        public Unit Owner => owner;
        public int RemainingTurns => remainingTurns;

        public static IReadOnlyList<DeployableController> All => all;

        public void Configure(Unit deployedUnit, Unit deployer, int lifetimeTurns, bool fireAutomatically)
        {
            unit = deployedUnit;
            owner = deployer;
            remainingTurns = Mathf.Max(1, lifetimeTurns);
            autoFire = fireAutomatically;
        }

        private void OnEnable()
        {
            all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        /// <summary>Jumlah objek pasang aktif milik 'deployer' (batas satu turret per Technician).</summary>
        public static int CountOwnedBy(Unit deployer, UnitDefinitionFilter filter)
        {
            int count = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].owner == deployer && all[i].unit != null && !all[i].unit.IsDead && filter(all[i].unit))
                {
                    count++;
                }
            }

            return count;
        }

        public delegate bool UnitDefinitionFilter(Unit unit);

        /// <summary>Proses awal fase faksi: umur berkurang, turret menembak lalu siaga.</summary>
        public static IEnumerator RunPhaseStart(bool enemies)
        {
            buffer.Clear();
            buffer.AddRange(all);
            for (int i = 0; i < buffer.Count; i++)
            {
                DeployableController controller = buffer[i];
                if (controller == null || controller.unit == null || controller.unit.IsDead || controller.unit.IsEnemy != enemies)
                {
                    continue;
                }

                controller.remainingTurns--;
                if (controller.remainingTurns <= 0)
                {
                    Debug.Log($"[Deploy] '{controller.unit.name}' habis umurnya.");
                    controller.unit.Despawn();
                    continue;
                }

                if (controller.autoFire)
                {
                    yield return controller.AutoFire();
                }
            }
        }

        /// <summary>Tembak lawan yang paling terlihat dalam jangkauan, lalu masuk Overwatch dengan sisa AP.</summary>
        public IEnumerator AutoFire()
        {
            if (unit == null || unit.IsDead || unit.Weapon == null || LineOfSightSystem.Instance == null || AbilitySystem.Instance == null)
            {
                yield break;
            }

            Unit target = FindTarget();
            if (target != null && unit.TrySpendActionPoints(unit.ShotCost))
            {
                Vector3 eye = LineOfSightSystem.Instance.GetEyePosition(unit.GridPosition);
                Vector3 aimPoint = target.transform.position + Vector3.up * 0.2f;
                Vector3 direction = (aimPoint - eye).normalized;
                Vector3 muzzle = BurstFire.GetMuzzlePosition(eye, direction);
                direction = (aimPoint - muzzle).normalized;
                AbilityUtil.Face(unit, aimPoint);
                yield return new WaitForSeconds(0.2f);
                yield return BurstFire.Fire(unit, target, unit.Weapon, muzzle, direction,
                    BurstFire.GetSpreadAngle(unit, unit.Weapon), AbilitySystem.Instance.ProjectileMask, burstResult);
                AbilityStats.Record("Auto-Turret menembak");
                Debug.Log($"[Deploy] Turret '{unit.name}' menembak '{target.name}': {burstResult.OnTarget}/{burstResult.Fired} kena.");
            }

            if (!unit.IsDead && OverwatchSystem.Instance != null)
            {
                OverwatchSystem.Instance.TryEnterOverwatch(unit, out _);
            }
        }

        private Unit FindTarget()
        {
            LineOfSightSystem los = LineOfSightSystem.Instance;
            float rangeTiles = unit.Weapon.MaxRange / 2f;
            Unit best = null;
            float bestScore = 0f;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                Unit candidate = units[i];
                if (!AbilityUtil.CanTarget(unit, candidate) ||
                    AbilityUtil.TileDistance(unit.GridPosition, candidate.GridPosition) > rangeTiles)
                {
                    continue;
                }

                float visibility = los.Evaluate(unit.GridPosition, candidate).VisibleFraction;
                if (visibility > bestScore)
                {
                    bestScore = visibility;
                    best = candidate;
                }
            }

            return best;
        }
    }
}
