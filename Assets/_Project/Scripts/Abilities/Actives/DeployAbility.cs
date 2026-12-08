using System.Collections;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    public enum DeployKind
    {
        /// <summary>Auto-Turret: menembak otomatis tiap awal fase pemilik + Overwatch di fase lawan.</summary>
        Turret = 0,

        /// <summary>Decoy: hologram HP rendah yang memancing tembakan & Overwatch lawan.</summary>
        Decoy = 1,

        /// <summary>Bulwark: dinding perisai Full Cover yang ikut bergerak bersama pemakai.</summary>
        Bulwark = 2
    }

    /// <summary>
    /// Memasang objek di medan: Auto-Turret & Decoy (Unit runtime dari UnitFactory + DeployableController),
    /// atau dinding Bulwark (ShieldWall). Turret/Decoy memakai UnitDefinition sendiri (HP, senjata turret)
    /// sehingga seluruh sistem lain (peluru, LoS, Overwatch, AI) memperlakukannya seperti unit biasa.
    /// </summary>
    [CreateAssetMenu(fileName = "AB_Deploy", menuName = "Turn Based Tactics/Abilities/Active - Deploy")]
    public class DeployAbility : ActiveAbilityDefinition
    {
        [SerializeField] private DeployKind kind = DeployKind.Turret;

        [Tooltip("Definisi unit yang dipasang (Turret/Decoy). Kosong untuk Bulwark.")]
        [SerializeField] private UnitDefinition deployedUnit;

        [Tooltip("Umur objek dalam giliran pemilik.")]
        [SerializeField, Min(1)] private int lifetimeTurns = 3;

        [Tooltip("Maksimum objek jenis ini yang aktif bersamaan per pemakai.")]
        [SerializeField, Min(1)] private int maxActive = 1;

        [SerializeField] private Color vfxColor = new Color(0.4f, 0.9f, 1f, 0.6f);

        private static Material shieldMaterial;

        public DeployKind Kind => kind;

        public override bool CanUseSpecific(Unit user, out string reason)
        {
            reason = string.Empty;
            if (kind != DeployKind.Bulwark && deployedUnit == null)
            {
                reason = "Definisi objek belum diisi";
                return false;
            }

            if (kind != DeployKind.Bulwark && CountActive(user) >= maxActive)
            {
                reason = $"Maks {maxActive} {DisplayName} aktif";
                return false;
            }

            return true;
        }

        private int CountActive(Unit user)
        {
            UnitDefinition definition = deployedUnit;
            return DeployableController.CountOwnedBy(user, unit => unit.Definition == definition);
        }

        public override bool IsValidTarget(Unit user, GridPosition tile, out string reason)
        {
            if (!base.IsValidTarget(user, tile, out reason))
            {
                return false;
            }

            if (kind == DeployKind.Bulwark)
            {
                // Bulwark: tap tile di sebelah (4 arah) untuk menentukan arah dinding.
                if (Mathf.Abs(tile.x - user.GridPosition.x) + Mathf.Abs(tile.z - user.GridPosition.z) != 1)
                {
                    reason = "Tap tile di depan (atas/bawah/kiri/kanan) unit";
                    return false;
                }

                return true;
            }

            if (!AbilityUtil.IsFreeTile(tile))
            {
                reason = "Tile harus kosong";
                return false;
            }

            return true;
        }

        public override string DescribePreview(Unit user, GridPosition tile)
        {
            switch (kind)
            {
                case DeployKind.Bulwark:
                    return $"{DisplayName}: dinding Full Cover ke arah {tile} (ikut bergerak, sampai giliranmu berikutnya)";
                case DeployKind.Decoy:
                    return $"{DisplayName} di {tile}: hologram {(deployedUnit != null ? deployedUnit.MaxHitPoints : 0)} HP, memancing tembakan & Overwatch, {lifetimeTurns} giliran";
                default:
                    return $"{DisplayName} di {tile}: menembak otomatis + Overwatch, {lifetimeTurns} giliran";
            }
        }

        public override IEnumerator Execute(AbilityContext context)
        {
            Unit user = context.User;
            GridPosition tile = context.TargetTile;
            Vector3 world = LevelGrid.Instance.GetWorldPosition(tile);

            if (kind == DeployKind.Bulwark)
            {
                Vector3 direction = world - user.transform.position;
                int dirIndex = AbilityUtil.ClosestCardinal(direction);
                if (shieldMaterial == null)
                {
                    shieldMaterial = UnitFactory.GetMaterial(new Color(0.55f, 0.75f, 0.95f));
                }

                ShieldWall.Create(user, dirIndex, shieldMaterial);
                AbilityUtil.Face(user, world);
                if (CombatVfx.Instance != null)
                {
                    yield return CombatVfx.Instance.BurstRoutine(world * 0.5f + user.transform.position * 0.5f, 1.2f, vfxColor, 0.35f);
                }

                context.Summary = $"{user.name}: {DisplayName} dipasang (Full Cover bergerak)";
                yield break;
            }

            if (CombatVfx.Instance != null)
            {
                yield return CombatVfx.Instance.LobRoutine(user.transform.position + Vector3.up * 0.4f, world + Vector3.up * 0.3f, 1.5f, 0.35f, vfxColor);
            }

            if (!AbilityUtil.IsFreeTile(tile))
            {
                context.Summary = $"{DisplayName} gagal: tile terisi";
                yield break;
            }

            string deployedName = $"{(kind == DeployKind.Turret ? "Turret" : "Decoy")}_{user.name}";
            Unit deployed = kind == DeployKind.Turret
                ? UnitFactory.CreateTurret(deployedUnit, user.IsEnemy, tile, deployedName)
                : UnitFactory.CreateDecoy(deployedUnit, user.IsEnemy, tile, deployedName);
            deployed.gameObject.AddComponent<DeployableController>().Configure(deployed, user, lifetimeTurns, kind == DeployKind.Turret);

            // Tunggu Unit.Start (daftar ke grid) sebelum masuk Overwatch / memancing reaksi.
            yield return null;
            AbilityUtil.Face(deployed, user.transform.position + (world - user.transform.position) * 2f);

            if (kind == DeployKind.Turret)
            {
                if (OverwatchSystem.Instance != null)
                {
                    OverwatchSystem.Instance.TryEnterOverwatch(deployed, out _);
                }

                context.Summary = $"{user.name}: {DisplayName} aktif di {tile} (siaga)";
            }
            else
            {
                context.Summary = $"{user.name}: {DisplayName} di {tile}";
                if (OverwatchSystem.Instance != null)
                {
                    int reactions = 0;
                    yield return OverwatchSystem.Instance.ProvokeReactions(deployed, count => reactions = count);
                    if (reactions > 0)
                    {
                        AbilityStats.Record("Decoy memancing Overwatch");
                        context.Summary += $", memancing {reactions} Overwatch";
                    }
                }
            }
        }

        public override float EvaluateForAI(AbilityAIQuery query, out GridPosition tile)
        {
            Unit user = query.User;
            tile = user.GridPosition;
            Unit nearest = AbilityUtil.FindNearestOpponent(user, query.Opponents, out float distance);
            if (nearest == null)
            {
                return 0f;
            }

            switch (kind)
            {
                case DeployKind.Bulwark:
                {
                    if (ShieldWall.HasWall(user) || (query.CanShootNow && query.ShotTarget != null) || distance > 12f)
                    {
                        return 0f;
                    }

                    Vector3 direction = nearest.transform.position - user.transform.position;
                    GridPosition offset = CoverSystem.CardinalOffsets[AbilityUtil.ClosestCardinal(direction)];
                    tile = user.GridPosition + offset;
                    return IsValidTarget(user, tile, out _) ? 16f : 0f;
                }
                case DeployKind.Turret:
                    return BestFreeTile(user, nearest, true, out tile) ? (distance <= 9f ? 30f : 14f) : 0f;
                default:
                {
                    if (distance > 10f || !BestFreeTile(user, nearest, false, out tile))
                    {
                        return 0f;
                    }

                    return user.HitPoints < user.MaxHitPoints * 0.6f ? 26f : 15f;
                }
            }
        }

        /// <summary>
        /// Tile pasang terbaik. Turret: tile valid yang melihat lawan terdekat (LoS), paling dekat ke pemakai.
        /// Decoy: tile valid paling dekat ke lawan (tapi tidak bersebelahan) supaya menarik perhatian.
        /// </summary>
        private bool BestFreeTile(Unit user, Unit nearest, bool needsLineOfSight, out GridPosition best)
        {
            best = user.GridPosition;
            float bestScore = float.MaxValue;
            bool found = false;
            LevelGrid grid = LevelGrid.Instance;
            LineOfSightSystem los = LineOfSightSystem.Instance;
            int reach = Mathf.CeilToInt(RangeTiles);
            for (int x = -reach; x <= reach; x++)
            {
                for (int z = -reach; z <= reach; z++)
                {
                    GridPosition tile = new GridPosition(user.GridPosition.x + x, user.GridPosition.z + z);
                    if (!grid.IsValidGridPosition(tile) || !IsValidTarget(user, tile, out _))
                    {
                        continue;
                    }

                    float toOpponent = AbilityUtil.TileDistance(tile, nearest.GridPosition);
                    float score;
                    if (needsLineOfSight)
                    {
                        if (los != null && !los.Evaluate(tile, nearest).HasLineOfSight)
                        {
                            continue;
                        }

                        score = AbilityUtil.TileDistance(tile, user.GridPosition);
                    }
                    else
                    {
                        if (toOpponent < 2f)
                        {
                            continue;
                        }

                        score = toOpponent;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = tile;
                        found = true;
                    }
                }
            }

            return found;
        }
    }
}
