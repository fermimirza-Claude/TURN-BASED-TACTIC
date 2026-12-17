using System;
using System.Collections;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Boss
{
    /// <summary>
    /// Otak "tubuh" boss 2x2 (Tahap 16), dipasang di root boss bersama Unit.
    ///
    /// Model damage organ (mirip limb system Phoenix Point, tapi organ unik per boss):
    ///   peluru kena organ → modifier penyerang/target (DamageResolver) → armor organ → HP organ berkurang
    ///   → damage x coreDamageMultiplier diteruskan ke HP inti (Unit). HP inti 0 = boss mati.
    /// Organ hancur memberi efek taktis (lihat BossLimbRole), jadi pemain memilih: bunuh inti cepat,
    /// atau lumpuhkan meriam/kantung telur dulu dengan Free-Aim.
    ///
    /// Aturan giliran (IPhaseStartHandler, dijalankan TurnSystem):
    ///   - Awal fase MUSUH : Cakar menyapu prajurit yang menempel (jarak 1 tile dari kotak 2x2).
    ///   - Awal fase PEMAIN: tiap N giliran, tiap Kantung Telur utuh menetaskan 1 minion di tile kosong sekeliling boss
    ///                       (minion baru beraksi di fase musuh berikutnya → pemain sempat bereaksi).
    ///
    /// Semua kerja dipicu event/fase, tidak ada Update. Array HP organ dialokasikan sekali.
    /// </summary>
    [RequireComponent(typeof(Unit))]
    public class BossAnatomy : MonoBehaviour, IPhaseStartHandler
    {
        /// <summary>Boss yang sedang aktif di pertempuran (untuk HUD). Null bila tidak ada.</summary>
        public static BossAnatomy Current { get; private set; }

        public static event Action<BossAnatomy> OnBossSpawned;
        /// <summary>(boss, index organ) — HP organ berubah.</summary>
        public static event Action<BossAnatomy, int> OnAnyLimbChanged;
        /// <summary>(boss, index organ) — organ hancur.</summary>
        public static event Action<BossAnatomy, int> OnAnyLimbDestroyed;
        /// <summary>(boss, jumlah minion) — kantung telur menetas.</summary>
        public static event Action<BossAnatomy, int> OnMinionsSpawned;

        private BossDefinition definition;
        private Unit unit;
        private int[] hitPoints;
        private int[] armor;
        private BossLimb[] limbViews;
        private bool coreBroken;
        private bool clawActive;
        private int minionCounter;
        private CameraController cameraController;
        private readonly List<GridPosition> freeTiles = new List<GridPosition>(16);

        public BossDefinition Definition => definition;
        public Unit Unit => unit;
        public int LimbCount => hitPoints != null ? hitPoints.Length : 0;

        public string GetLimbName(int index) => definition.Limbs[index].displayName;
        public BossLimbRole GetLimbRole(int index) => definition.Limbs[index].role;
        public string GetLimbId(int index) => definition.Limbs[index].id;
        public int GetLimbHitPoints(int index) => hitPoints[index];
        public int GetLimbMaxHitPoints(int index) => definition.Limbs[index].maxHitPoints;
        public bool IsLimbDestroyed(int index) => hitPoints[index] <= 0;

        /// <summary>Dipanggil BossFactory saat root masih NONAKTIF (sebelum Awake).</summary>
        public void Initialize(BossDefinition bossDefinition, BossLimb[] views)
        {
            definition = bossDefinition;
            BossLimbStats[] stats = definition.Limbs;
            hitPoints = new int[stats.Length];
            armor = new int[stats.Length];
            for (int i = 0; i < stats.Length; i++)
            {
                hitPoints[i] = stats[i].maxHitPoints;
                armor[i] = stats[i].armor;
            }

            limbViews = views;
            clawActive = HasIntactRole(BossLimbRole.Claw);
        }

        private void Awake()
        {
            unit = GetComponent<Unit>();
        }

        private void Start()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.RegisterPhaseStartHandler(this);
            }

            cameraController = FindAnyObjectByType<CameraController>();
            unit.OnDied += HandleDied;
            Current = this;
            Debug.Log($"[Boss] {definition.BossTitle} muncul di {unit.GridPosition} (2x2), {LimbCount} organ, HP {unit.MaxHitPoints}.");
            OnBossSpawned?.Invoke(this);
        }

        private void OnDestroy()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.UnregisterPhaseStartHandler(this);
            }

            if (unit != null)
            {
                unit.OnDied -= HandleDied;
            }

            if (Current == this)
            {
                Current = null;
            }
        }

        private void HandleDied(Unit deadUnit)
        {
            Debug.Log($"[Boss] {definition.BossTitle} TUMBANG!");
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.UnregisterPhaseStartHandler(this);
            }
        }

        // ------------------------------------------------------------------
        // Damage organ
        // ------------------------------------------------------------------

        public void ApplyLimbDamage(int index, DamageInfo info)
        {
            if (unit == null || unit.IsDead || index < 0 || index >= LimbCount)
            {
                return;
            }

            // 1. Modifier penyerang & target (perk, status, kebal) — armor limb manusia tidak berlaku (part = null).
            DamageResolver.Resolve(unit, ref info, null);

            // 2. Armor organ (fisik saja). Armor Break penyerang menghancurkan armor organ ini.
            if (!info.IgnoreArmor && DamageTypes.IsBlockedByArmor(info.Type) && armor[index] > 0)
            {
                UnitAbilities attacker = info.Attacker != null ? info.Attacker.Abilities : null;
                if (attacker != null && attacker.HasArmorBreak)
                {
                    attacker.ReportPassive("Armor Break", $"{GetLimbName(index)} armor shredded (-{armor[index]})");
                    armor[index] = 0;
                }

                info.Amount = Mathf.Max(0, info.Amount - armor[index]);
            }

            if (info.Amount <= 0)
            {
                return;
            }

            BossLimbStats stats = definition.Limbs[index];
            if (hitPoints[index] > 0)
            {
                hitPoints[index] = Mathf.Max(0, hitPoints[index] - info.Amount);
                Debug.Log($"[Boss] {stats.displayName} kena {info.Amount}, sisa {hitPoints[index]}/{stats.maxHitPoints}.");
                OnAnyLimbChanged?.Invoke(this, index);
                if (hitPoints[index] == 0)
                {
                    HandleLimbDestroyed(index, true);
                }
            }

            // 3. Teruskan ke HP inti. Karapas pecah = organ lain makin "tembus" ke inti.
            float forward = info.Amount * stats.coreDamageMultiplier;
            if (coreBroken && stats.role != BossLimbRole.Core)
            {
                forward *= definition.CoreBrokenForwardMultiplier;
            }

            info.Amount = Mathf.Max(1, Mathf.RoundToInt(forward));
            unit.ApplyResolvedDamage(info);
        }

        private void HandleLimbDestroyed(int index, bool announce)
        {
            BossLimbStats stats = definition.Limbs[index];
            if (limbViews != null && index < limbViews.Length && limbViews[index] != null)
            {
                limbViews[index].SetDestroyedVisual();
            }

            string effect;
            switch (stats.role)
            {
                case BossLimbRole.Core:
                    coreBroken = true;
                    effect = $"karapas pecah: damage ke organ lain diteruskan x{definition.CoreBrokenForwardMultiplier:0.0} ke inti";
                    break;
                case BossLimbRole.Crown:
                    unit.ExternalSpreadMultiplier = definition.CrownBrokenSpreadMultiplier;
                    effect = $"buta sebagian: spread x{definition.CrownBrokenSpreadMultiplier:0.0}";
                    break;
                case BossLimbRole.AcidCannon:
                    if (!HasIntactRole(BossLimbRole.AcidCannon))
                    {
                        unit.WeaponDisabled = true;
                        effect = "meriam asam mati: boss tidak bisa menembak";
                    }
                    else
                    {
                        effect = "satu meriam mati";
                    }

                    break;
                case BossLimbRole.Claw:
                    clawActive = HasIntactRole(BossLimbRole.Claw);
                    effect = clawActive ? "satu cakar putus" : "cakar putus: tidak ada sapuan melee";
                    break;
                case BossLimbRole.SpawnSac:
                    effect = HasIntactRole(BossLimbRole.SpawnSac) ? "satu kantung telur pecah" : "semua kantung telur pecah: tidak ada penetasan lagi";
                    break;
                default:
                    effect = string.Empty;
                    break;
            }

            if (announce)
            {
                Debug.Log($"[Boss] {stats.displayName} HANCUR! {effect}");
                OnAnyLimbDestroyed?.Invoke(this, index);
            }
        }

        private bool HasIntactRole(BossLimbRole role)
        {
            BossLimbStats[] stats = definition.Limbs;
            for (int i = 0; i < stats.Length; i++)
            {
                if (stats[i].role == role && hitPoints[i] > 0)
                {
                    return true;
                }
            }

            return false;
        }

        private int CountIntact(BossLimbRole role)
        {
            int count = 0;
            BossLimbStats[] stats = definition.Limbs;
            for (int i = 0; i < stats.Length; i++)
            {
                if (stats[i].role == role && hitPoints[i] > 0)
                {
                    count++;
                }
            }

            return count;
        }

#if UNITY_EDITOR || DEBUG
        /// <summary>Cheat uji (tombol B di DebugTurnHud): hancurkan organ utuh berikutnya (selain Karapas Inti) lengkap dengan efek & feedback.</summary>
        public void DebugBreakNextLimb()
        {
            for (int i = 0; i < LimbCount; i++)
            {
                if (hitPoints[i] <= 0 || definition.Limbs[i].role == BossLimbRole.Core)
                {
                    continue;
                }

                hitPoints[i] = 0;
                Debug.Log($"[Boss] (cheat) {definition.Limbs[i].displayName} dihancurkan.");
                OnAnyLimbChanged?.Invoke(this, i);
                HandleLimbDestroyed(i, true);
                return;
            }
        }
#endif

        // ------------------------------------------------------------------
        // Auto-save (Tahap 15)
        // ------------------------------------------------------------------

        /// <summary>Pulihkan HP organ dari save (organ yang sudah hancur langsung menerapkan efeknya, tanpa log).</summary>
        public void RestoreLimb(string id, int value)
        {
            for (int i = 0; i < LimbCount; i++)
            {
                if (definition.Limbs[i].id != id)
                {
                    continue;
                }

                hitPoints[i] = Mathf.Clamp(value, 0, definition.Limbs[i].maxHitPoints);
                if (hitPoints[i] == 0)
                {
                    HandleLimbDestroyed(i, false);
                }

                OnAnyLimbChanged?.Invoke(this, i);
                return;
            }
        }

        // ------------------------------------------------------------------
        // Aturan giliran
        // ------------------------------------------------------------------

        public IEnumerator OnPhaseStart(TurnPhase phase)
        {
            if (unit == null || unit.IsDead || !unit.IsRegistered)
            {
                yield break;
            }

            bool ownPhase = (phase == TurnPhase.Enemy) == unit.IsEnemy;
            if (ownPhase)
            {
                yield return ClawSweep();
            }
            else
            {
                yield return SpawnFromSacs();
            }
        }

        private IEnumerator ClawSweep()
        {
            if (!clawActive || definition.ClawDamage <= 0)
            {
                yield break;
            }

            var units = Unit.AllUnits;
            bool focused = false;
            // Iterasi mundur: target bisa mati (OnDisable → keluar dari AllUnits) di tengah loop.
            for (int i = units.Count - 1; i >= 0; i--)
            {
                Unit target = units[i];
                if (target == unit || target.IsDead || target.IsEnemy == unit.IsEnemy || !IsAdjacent(target.GridPosition))
                {
                    continue;
                }

                if (!focused && cameraController != null)
                {
                    cameraController.FocusOn(unit.transform.position);
                    focused = true;
                    yield return new WaitForSeconds(0.35f);
                }

                Vector3 direction = (target.transform.position - unit.transform.position).normalized;
                DamageInfo info = new DamageInfo(definition.ClawDamage, DamageType.Melee, unit, target.transform.position, direction);
                Debug.Log($"[Boss] Sapuan cakar mengenai '{target.name}' ({definition.ClawDamage}).");
                if (target.Limbs != null && target.Limbs.HasBodyPlan)
                {
                    target.Limbs.ApplyDamage(BodyPartType.Torso, info);
                }
                else
                {
                    target.TakeDamage(info);
                }

                yield return new WaitForSeconds(0.2f);
            }
        }

        private IEnumerator SpawnFromSacs()
        {
            TurnSystem turns = TurnSystem.Instance;
            if (definition.Minion == null || turns == null || turns.TurnNumber % definition.SpawnIntervalTurns != 0)
            {
                yield break;
            }

            int sacs = CountIntact(BossLimbRole.SpawnSac);
            int room = definition.MaxMinions - CountAliveMinions();
            int toSpawn = Mathf.Min(sacs, room);
            if (toSpawn <= 0)
            {
                yield break;
            }

            CollectFreeTilesAround();
            int spawned = 0;
            for (int i = 0; i < toSpawn && freeTiles.Count > 0; i++)
            {
                int pick = UnityEngine.Random.Range(0, freeTiles.Count);
                GridPosition tile = freeTiles[pick];
                freeTiles.RemoveAt(pick);
                Unit minion = UnitFactory.CreateSoldier(definition.Minion, unit.IsEnemy, tile,
                    $"{definition.Minion.DisplayName}_Telur{++minionCounter}", transform.parent);
                minion.transform.rotation = transform.rotation;
                spawned++;
            }

            if (spawned > 0)
            {
                if (cameraController != null)
                {
                    cameraController.FocusOn(unit.transform.position);
                }

                Debug.Log($"[Boss] Kantung telur menetas: {spawned} {definition.Minion.DisplayName} muncul.");
                OnMinionsSpawned?.Invoke(this, spawned);
                yield return new WaitForSeconds(0.5f); // minion sempat Start (daftar grid) sebelum fase lanjut
            }
        }

        private int CountAliveMinions()
        {
            int count = 0;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Definition == definition.Minion && !units[i].IsDead && units[i].IsEnemy == unit.IsEnemy)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Tile walkable & kosong di cincin 1 tile sekeliling kotak boss.</summary>
        private void CollectFreeTilesAround()
        {
            freeTiles.Clear();
            LevelGrid grid = LevelGrid.Instance;
            GridPosition anchor = unit.GridPosition;
            int size = unit.FootprintSize;
            for (int x = anchor.x - 1; x <= anchor.x + size; x++)
            {
                for (int z = anchor.z - 1; z <= anchor.z + size; z++)
                {
                    GridPosition tile = new GridPosition(x, z);
                    if (unit.OccupiesTile(tile) || !grid.IsValidGridPosition(tile) || !grid.IsWalkable(tile) || grid.HasAnyOccupant(tile))
                    {
                        continue;
                    }

                    freeTiles.Add(tile);
                }
            }
        }

        /// <summary>Jarak Chebyshev 1 dari kotak footprint (termasuk diagonal).</summary>
        private bool IsAdjacent(GridPosition tile)
        {
            GridPosition anchor = unit.GridPosition;
            int size = unit.FootprintSize;
            int dx = tile.x < anchor.x ? anchor.x - tile.x : (tile.x >= anchor.x + size ? tile.x - (anchor.x + size - 1) : 0);
            int dz = tile.z < anchor.z ? anchor.z - tile.z : (tile.z >= anchor.z + size ? tile.z - (anchor.z + size - 1) : 0);
            return Mathf.Max(dx, dz) == 1;
        }
    }
}
