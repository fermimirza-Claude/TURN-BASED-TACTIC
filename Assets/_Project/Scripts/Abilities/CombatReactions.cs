using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Antrian reaksi tempur (mis. Return Fire). Reaksi diminta di tengah serangan (saat peluru mengenai),
    /// tapi baru DIJALANKAN setelah serangan itu selesai (akhir BurstFire.Fire / skill / granat), berurutan.
    /// Dengan begitu tidak ada dua burst yang saling tumpang tindih, dan reaksi tidak memicu reaksi lagi
    /// (flag 'resolving' mencegah rantai tak berujung).
    /// </summary>
    public static class CombatReactions
    {
        private struct Request
        {
            public Unit Shooter;
            public Unit Target;
        }

        private static readonly List<Request> pending = new List<Request>(4);
        private static readonly BurstResult burstResult = new BurstResult();
        private static bool resolving;

        public static bool IsResolving => resolving;

        /// <summary>Bersihkan state statis (dipanggil saat scene dimuat ulang).</summary>
        public static void Reset()
        {
            pending.Clear();
            resolving = false;
        }

        public static void RequestReturnFire(Unit shooter, Unit target)
        {
            if (resolving || shooter == null || target == null)
            {
                return;
            }

            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].Shooter == shooter)
                {
                    return;
                }
            }

            pending.Add(new Request { Shooter = shooter, Target = target });
        }

        public static IEnumerator ResolvePending()
        {
            if (resolving || pending.Count == 0)
            {
                yield break;
            }

            resolving = true;
            while (pending.Count > 0)
            {
                Request request = pending[0];
                pending.RemoveAt(0);
                if (request.Shooter == null || request.Shooter.IsDead || request.Target == null || request.Target.IsDead)
                {
                    continue;
                }

                yield return FireReturnShot(request.Shooter, request.Target);
            }

            resolving = false;
        }

        private static IEnumerator FireReturnShot(Unit shooter, Unit target)
        {
            AbilitySystem system = AbilitySystem.Instance;
            LineOfSightSystem los = LineOfSightSystem.Instance;
            if (system == null || los == null || shooter.Weapon == null)
            {
                yield break;
            }

            yield return new WaitForSeconds(0.2f);
            Vector3 eye = los.GetEyePosition(shooter.GridPosition);
            Vector3 aimPoint = target.transform.position + Vector3.up * 0.2f;
            Vector3 direction = (aimPoint - eye).normalized;
            Vector3 muzzle = BurstFire.GetMuzzlePosition(eye, direction);
            direction = (aimPoint - muzzle).normalized;
            AbilityUtil.Face(shooter, aimPoint);

            // Tembakan refleks: sebaran x1.5 (tidak sempat membidik).
            float spread = Mathf.Min(BurstFire.GetSpreadAngle(shooter, shooter.Weapon) * system.ReactionSpreadMultiplier,
                BurstFire.MaxSpreadAngle);
            yield return BurstFire.Fire(shooter, target, shooter.Weapon, muzzle, direction, spread, system.ProjectileMask, burstResult);
            Debug.Log($"[Return Fire] '{shooter.name}' membalas '{target.name}': {burstResult.OnTarget}/{burstResult.Fired} kena.");
        }
    }
}
