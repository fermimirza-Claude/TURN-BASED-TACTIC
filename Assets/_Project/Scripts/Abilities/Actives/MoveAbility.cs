using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Pathfinding;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Skill gerak khusus:
    ///   - Dash (isJump = false): lari sepanjang jalur A* sampai 'Range' tile dengan biaya AP tetap (lebih murah
    ///     dari gerak biasa). Tetap bisa dipotong Overwatch karena memakai Unit.MoveAlongPath.
    ///   - Jet Jump (isJump = true): lompat parabola ke tile kosong mana pun dalam jangkauan, MELEWATI obstacle.
    ///     Mendarat memicu Overwatch lawan (seperti Phoenix Point).
    /// AI memakai skill ini lewat EnemyAI (menilai tiap tujuan dengan skor tile yang sama dengan gerak biasa).
    /// </summary>
    [CreateAssetMenu(fileName = "AB_Move", menuName = "Turn Based Tactics/Abilities/Active - Move (Dash, Jet Jump)")]
    public class MoveAbility : ActiveAbilityDefinition
    {
        [Tooltip("true = lompat melewati obstacle (Jet Jump); false = lari mengikuti jalur (Dash).")]
        [SerializeField] private bool isJump;

        [SerializeField, Min(0.5f)] private float jumpHeight = 3.5f;
        [SerializeField, Min(0.1f)] private float jumpDuration = 0.7f;
        [SerializeField] private Color trailColor = new Color(1f, 0.75f, 0.2f, 0.6f);

        private static GridPathfinder pathfinder;
        private static LevelGrid pathfinderGrid;
        private static readonly List<GridPosition> path = new List<GridPosition>(32);

        public bool IsJump => isJump;

        private static GridPathfinder Pathfinder
        {
            get
            {
                // Pathfinder dibuat ulang bila scene (LevelGrid) berganti.
                if (pathfinder == null || pathfinderGrid != LevelGrid.Instance)
                {
                    pathfinderGrid = LevelGrid.Instance;
                    pathfinder = new GridPathfinder(pathfinderGrid);
                }

                return pathfinder;
            }
        }

        private int MaxPathCost => Mathf.RoundToInt(RangeTiles * GridPathfinder.StraightCost);

        public override bool IsValidTarget(Unit user, GridPosition tile, out string reason)
        {
            if (!base.IsValidTarget(user, tile, out reason))
            {
                return false;
            }

            if (tile == user.GridPosition || !AbilityUtil.IsFreeTile(tile))
            {
                reason = "Destination tile must be empty";
                return false;
            }

            if (!isJump && !Pathfinder.TryFindPath(user.GridPosition, tile, user, path, out _, MaxPathCost))
            {
                reason = $"No path within {RangeTiles:0} tiles";
                return false;
            }

            return true;
        }

        public override void CollectAffectedTiles(Unit user, GridPosition tile, List<GridPosition> results)
        {
            results.Clear();
            if (!isJump && Pathfinder.TryFindPath(user.GridPosition, tile, user, path, out _, MaxPathCost))
            {
                results.AddRange(path);
            }
            else
            {
                results.Add(tile);
            }
        }

        public override string DescribePreview(Unit user, GridPosition tile) =>
            isJump ? $"{DisplayName}: lompat ke {tile} (melewati rintangan)" : $"{DisplayName}: lari ke {tile}";

        /// <summary>Semua tujuan valid (dipakai AI untuk menilai reposisi).</summary>
        public void CollectDestinations(Unit user, List<GridPosition> results) => CollectValidTiles(user, results);

        public override IEnumerator Execute(AbilityContext context)
        {
            Unit user = context.User;
            GridPosition target = context.TargetTile;
            if (isJump)
            {
                yield return Jump(user, target);
            }
            else if (Pathfinder.TryFindPath(user.GridPosition, target, user, path, out _, MaxPathCost))
            {
                bool done = false;
                user.MoveAlongPath(path, () => done = true);
                while (!done)
                {
                    yield return null;
                }
            }

            context.Summary = $"{user.ClassName}: {DisplayName} to {target}";
        }

        /// <summary>
        /// Animasi lompat: posisi = lerp(awal, akhir, t) + up * 4h·t(1−t) (parabola, puncak h di tengah),
        /// lalu unit "ditempatkan" di tile tujuan (occupancy grid diperbarui, Overwatch lawan dicek).
        /// </summary>
        private IEnumerator Jump(Unit user, GridPosition target)
        {
            Vector3 start = user.transform.position;
            Vector3 world = LevelGrid.Instance.GetWorldPosition(target);
            Vector3 end = new Vector3(world.x, start.y, world.z);
            if (CombatVfx.Instance != null)
            {
                CombatVfx.Instance.Burst(start - Vector3.up * 0.8f, 1.2f, trailColor, 0.4f);
            }

            float elapsed = 0f;
            while (elapsed < jumpDuration && !user.IsDead)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / jumpDuration);
                user.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * (jumpHeight * 4f * t * (1f - t));
                yield return null;
            }

            user.Abilities.MarkMoved();
            user.PlaceAt(target, true);
            if (CombatVfx.Instance != null)
            {
                CombatVfx.Instance.Burst(end - Vector3.up * 0.8f, 1.4f, trailColor, 0.4f);
            }

            // Bila Overwatch memotong pendaratan, tunggu reaksinya selesai.
            while (user.IsMovementPaused && !user.IsDead)
            {
                yield return null;
            }
        }
    }
}
