using System.Collections.Generic;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Fungsi bantu geometri & sasaran yang dipakai bersama semua skill (statis, tanpa alokasi).</summary>
    public static class AbilityUtil
    {
        /// <summary>Jarak horizontal (XZ) antara dua titik dalam satuan tile.</summary>
        public static float TileDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            float cell = LevelGrid.Instance != null ? LevelGrid.Instance.CellSize : 2f;
            return Mathf.Sqrt(dx * dx + dz * dz) / cell;
        }

        /// <summary>Jarak antar tile (Euclid, satuan tile). Diagonal 1 tile = 1.41.</summary>
        public static float TileDistance(GridPosition a, GridPosition b)
        {
            int dx = a.x - b.x;
            int dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static bool AreOpponents(Unit a, Unit b) => a != null && b != null && a.IsEnemy != b.IsEnemy;

        /// <summary>Apakah 'viewer' bisa menjadikan 'target' sasaran (hidup, bukan kawan, tidak Stealth).</summary>
        public static bool CanTarget(Unit viewer, Unit target)
        {
            return target != null && !target.IsDead && AreOpponents(viewer, target) &&
                   (target.Abilities == null || !target.Abilities.IsStealthed);
        }

        /// <summary>LoS 6 titik tubuh dari tile pemakai (true bila minimal satu titik terlihat).</summary>
        public static bool HasLineOfSight(Unit user, Unit target)
        {
            LineOfSightSystem los = LineOfSightSystem.Instance;
            return los == null || los.Evaluate(user.GridPosition, target).HasLineOfSight;
        }

        /// <summary>Kumpulkan unit hidup yang berdiri dalam radius (tile) dari titik pusat.</summary>
        public static void CollectUnitsInRadius(Vector3 center, float radiusTiles, List<Unit> results)
        {
            results.Clear();
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];
                if (!unit.IsDead && TileDistance(center, unit.transform.position) <= radiusTiles + 0.01f)
                {
                    results.Add(unit);
                }
            }
        }

        /// <summary>Hadapkan unit ke titik dunia (hanya yaw).</summary>
        public static void Face(Unit unit, Vector3 worldPoint)
        {
            Vector3 flat = worldPoint - unit.transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0001f)
            {
                unit.transform.rotation = Quaternion.LookRotation(flat);
            }
        }

        /// <summary>Tile kosong & bisa diinjak (bukan obstacle, tanpa unit).</summary>
        public static bool IsFreeTile(GridPosition tile)
        {
            LevelGrid grid = LevelGrid.Instance;
            return grid != null && grid.IsValidGridPosition(tile) && grid.IsWalkable(tile);
        }

        /// <summary>Unit lawan terdekat (boleh null).</summary>
        public static Unit FindNearestOpponent(Unit user, IReadOnlyList<Unit> opponents, out float distanceTiles)
        {
            Unit best = null;
            distanceTiles = float.MaxValue;
            for (int i = 0; i < opponents.Count; i++)
            {
                float d = TileDistance(user.GridPosition, opponents[i].GridPosition);
                if (d < distanceTiles)
                {
                    distanceTiles = d;
                    best = opponents[i];
                }
            }

            return best;
        }

        /// <summary>Arah cardinal (index 0..3 di CoverSystem.CardinalOffsets) yang paling dekat dengan vektor XZ.</summary>
        public static int ClosestCardinal(Vector3 direction)
        {
            int best = 0;
            float bestDot = float.MinValue;
            for (int i = 0; i < CoverSystem.CardinalOffsets.Length; i++)
            {
                GridPosition offset = CoverSystem.CardinalOffsets[i];
                float dot = offset.x * direction.x + offset.z * direction.z;
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = i;
                }
            }

            return best;
        }
    }
}
