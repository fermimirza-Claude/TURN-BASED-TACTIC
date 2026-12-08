using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Jenis sasaran skill aktif (menentukan tile mana yang valid saat mode sasaran).</summary>
    public enum AbilityTargeting
    {
        /// <summary>Langsung dipakai di tile pemakai (tap tombol → konfirmasi).</summary>
        Self = 0,

        /// <summary>Tile apa pun dalam jangkauan (barrage, bom, lompat, pasang objek).</summary>
        Tile = 1,

        /// <summary>Unit lawan dalam jangkauan.</summary>
        EnemyUnit = 2,

        /// <summary>Unit kawan (termasuk diri sendiri) dalam jangkauan.</summary>
        AllyUnit = 3
    }

    /// <summary>
    /// Skill aktif (punya tombol, biaya AP, cooldown). Subkelas mengimplementasikan Execute (coroutine efek)
    /// dan boleh mempersempit validasi sasaran / memberi penilaian AI.
    ///
    /// Alur pemakaian (pemain & AI sama, lewat UnitAbilities.Use):
    ///   CanUse (AP, cooldown, sisa pakai, panic) → IsValidTarget(tile) → AP dipotong, cooldown diset →
    ///   Execute(ctx) → status sekali-pakai habis (bila ofensif) → reaksi (Return Fire) diselesaikan.
    /// </summary>
    public abstract class ActiveAbilityDefinition : AbilityDefinition
    {
        [Header("Biaya")]
        [SerializeField, Min(0)] private int actionPointCost = 1;

        [Tooltip("Giliran menunggu sebelum bisa dipakai lagi (0 = bisa tiap giliran).")]
        [SerializeField, Min(0)] private int cooldownTurns = 2;

        [Tooltip("Batas pemakaian per pertempuran (0 = tanpa batas).")]
        [SerializeField, Min(0)] private int maxUsesPerBattle;

        [Header("Sasaran")]
        [SerializeField] private AbilityTargeting targeting = AbilityTargeting.Self;

        [Tooltip("Jangkauan dalam tile dari pemakai (Self: diabaikan).")]
        [SerializeField, Min(0f)] private float rangeTiles = 6f;

        [Tooltip("Radius area efek dalam tile (0 = hanya tile sasaran).")]
        [SerializeField, Min(0f)] private float areaRadiusTiles;

        [Tooltip("Sasaran unit harus terlihat (LoS).")]
        [SerializeField] private bool requiresLineOfSight;

        [Tooltip("Skill menyerang: diblok Panic, menghabiskan status 'sekali serang' (Quick Aim, Stealth).")]
        [SerializeField] private bool isOffensive;

        public int ActionPointCost => actionPointCost;
        public int CooldownTurns => cooldownTurns;
        public int MaxUsesPerBattle => maxUsesPerBattle;
        public AbilityTargeting Targeting => targeting;
        public float RangeTiles => rangeTiles;
        public float AreaRadiusTiles => areaRadiusTiles;
        public bool RequiresLineOfSight => requiresLineOfSight;
        public bool IsOffensive => isOffensive;

        /// <summary>Syarat khusus skill (di luar AP/cooldown). Contoh: Vanish butuh cover.</summary>
        public virtual bool CanUseSpecific(Unit user, out string reason)
        {
            reason = string.Empty;
            return true;
        }

        /// <summary>
        /// Validasi tile sasaran. Dasar: dalam peta, dalam jangkauan, jenis unit sesuai Targeting, LoS bila diminta.
        /// Subkelas memanggil base lalu menambah syarat.
        /// </summary>
        public virtual bool IsValidTarget(Unit user, GridPosition tile, out string reason)
        {
            reason = string.Empty;
            LevelGrid grid = LevelGrid.Instance;
            if (grid == null || !grid.IsValidGridPosition(tile))
            {
                reason = "Di luar peta";
                return false;
            }

            if (targeting == AbilityTargeting.Self)
            {
                if (tile != user.GridPosition)
                {
                    reason = "Skill ini untuk diri sendiri";
                    return false;
                }

                return true;
            }

            if (AbilityUtil.TileDistance(user.GridPosition, tile) > rangeTiles + 0.01f)
            {
                reason = $"Terlalu jauh (maks {rangeTiles:0.#} tile)";
                return false;
            }

            Unit occupant = grid.GetOccupant(tile) as Unit;
            switch (targeting)
            {
                case AbilityTargeting.EnemyUnit:
                    if (!AbilityUtil.CanTarget(user, occupant))
                    {
                        reason = "Pilih unit musuh yang terlihat";
                        return false;
                    }

                    break;
                case AbilityTargeting.AllyUnit:
                    if (occupant == null || occupant.IsDead || occupant.IsEnemy != user.IsEnemy)
                    {
                        reason = "Pilih unit kawan";
                        return false;
                    }

                    break;
            }

            if (requiresLineOfSight && occupant != null && occupant != user && !AbilityUtil.HasLineOfSight(user, occupant))
            {
                reason = "Tidak terlihat (LoS)";
                return false;
            }

            return true;
        }

        /// <summary>Tile yang terkena efek (untuk overlay preview). Dasar: tile sasaran + radius area.</summary>
        public virtual void CollectAffectedTiles(Unit user, GridPosition tile, List<GridPosition> results)
        {
            results.Clear();
            LevelGrid grid = LevelGrid.Instance;
            int reach = Mathf.CeilToInt(areaRadiusTiles);
            for (int x = tile.x - reach; x <= tile.x + reach; x++)
            {
                for (int z = tile.z - reach; z <= tile.z + reach; z++)
                {
                    GridPosition candidate = new GridPosition(x, z);
                    if (grid.IsValidGridPosition(candidate) && AbilityUtil.TileDistance(tile, candidate) <= areaRadiusTiles + 0.01f)
                    {
                        results.Add(candidate);
                    }
                }
            }
        }

        /// <summary>Teks preview untuk HUD (dipanggil hanya saat sasaran berubah).</summary>
        public virtual string DescribePreview(Unit user, GridPosition tile) => DisplayName;

        /// <summary>Efek skill. AP & cooldown sudah diurus UnitAbilities sebelum coroutine ini berjalan.</summary>
        public abstract IEnumerator Execute(AbilityContext context);

        /// <summary>
        /// Penilaian AI: kembalikan nilai (satuan "perkiraan damage") dan tile sasaran terbaik. 0 = jangan dipakai.
        /// Default 0 supaya skill tanpa logika AI tidak dipakai sembarangan.
        /// </summary>
        public virtual float EvaluateForAI(AbilityAIQuery query, out GridPosition tile)
        {
            tile = query.User.GridPosition;
            return 0f;
        }

        /// <summary>Kumpulkan semua tile valid (overlay pemain & AI) dalam jangkauan (dipakai skill area/pasang).</summary>
        public void CollectValidTiles(Unit user, List<GridPosition> results)
        {
            results.Clear();
            LevelGrid grid = LevelGrid.Instance;
            int reach = Mathf.CeilToInt(rangeTiles);
            GridPosition origin = user.GridPosition;
            for (int x = origin.x - reach; x <= origin.x + reach; x++)
            {
                for (int z = origin.z - reach; z <= origin.z + reach; z++)
                {
                    GridPosition tile = new GridPosition(x, z);
                    if (grid.IsValidGridPosition(tile) && IsValidTarget(user, tile, out _))
                    {
                        results.Add(tile);
                    }
                }
            }
        }
    }
}
