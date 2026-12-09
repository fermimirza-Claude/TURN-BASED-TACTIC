using System;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.Units;
using TurnBasedTactics.WorldObjects;
using UnityEngine;

namespace TurnBasedTactics.Persistence
{
    /// <summary>
    /// Ubah keadaan pertempuran ↔ BattleSaveData (Tahap 15).
    /// Pemulihan dua tahap karena urutan lifecycle Unity:
    ///  1. ApplyPreStart  — setelah Awake, sebelum Start: HP & HP limb (Start memakai nilai awal ini).
    ///  2. ApplyPostStart — satu frame setelah semua Start: armor, inventori, cooldown, status. Harus SETELAH
    ///     pasif OnBattleStart (perk/mutasi menambah armor & item) supaya nilai tersimpan tidak terhitung dua kali.
    /// Yang belum disimpan: objek pasang (turret/decoy), hazard api/asam, dan Overwatch (siaga hilang saat lanjut).
    /// </summary>
    public static class BattleStateSerializer
    {
        public static BattleSaveData Capture(int missionSeed, int turn, Func<Unit, int> soldierIdOf, Func<Unit, int> killsOf)
        {
            BattleSaveData data = new BattleSaveData { missionSeed = missionSeed, turn = turn };
            IReadOnlyList<Unit> units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];
                if (unit.IsDead || unit.IsDeployable || unit.Definition == null)
                {
                    continue;
                }

                UnitSaveData save = new UnitSaveData
                {
                    definitionKey = UnitRegistry.KeyOf(unit.Definition),
                    name = unit.name,
                    enemy = unit.IsOriginallyEnemy,
                    x = unit.GridPosition.x,
                    z = unit.GridPosition.z,
                    hitPoints = unit.HitPoints,
                    soldierId = soldierIdOf != null ? soldierIdOf(unit) : -1,
                    kills = killsOf != null ? killsOf(unit) : 0
                };

                UnitLimbs limbs = unit.Limbs;
                for (int p = 0; p < BodyPartTypes.Count; p++)
                {
                    BodyPartType part = (BodyPartType)p;
                    bool has = limbs != null && limbs.HasPart(part);
                    save.limbHitPoints[p] = has ? limbs.GetHitPoints(part) : -1;
                    save.armor[p] = has ? limbs.GetArmor(part) : 0;
                }

                // Tahap 16: HP organ boss (Capture jarang dipanggil → GetComponent di sini tidak masalah).
                TurnBasedTactics.Boss.BossAnatomy anatomy = unit.GetComponent<TurnBasedTactics.Boss.BossAnatomy>();
                for (int o = 0; anatomy != null && o < anatomy.LimbCount; o++)
                {
                    save.bossLimbs.Add(new NamedValue(anatomy.GetLimbId(o), anatomy.GetLimbHitPoints(o)));
                }

                UnitInventory inventory = unit.Inventory;
                for (int s = 0; inventory != null && s < inventory.SlotCount; s++)
                {
                    if (inventory.GetItem(s) != null)
                    {
                        save.items.Add(new NamedValue(inventory.GetItem(s).name, inventory.GetCharges(s)));
                    }
                }

                if (unit.Abilities != null)
                {
                    IReadOnlyList<ActiveAbilitySlot> actives = unit.Abilities.Actives;
                    for (int a = 0; a < actives.Count; a++)
                    {
                        if (actives[a].Definition != null && (actives[a].Cooldown > 0 || actives[a].Uses > 0))
                        {
                            save.cooldowns.Add(new CooldownSaveData { ability = actives[a].Definition.name, cooldown = actives[a].Cooldown, uses = actives[a].Uses });
                        }
                    }

                    IReadOnlyList<StatusEffectInstance> statuses = unit.Abilities.Statuses;
                    for (int s = 0; s < statuses.Count; s++)
                    {
                        if (statuses[s].Definition != null)
                        {
                            save.statuses.Add(new NamedValue(statuses[s].Definition.name, statuses[s].Remaining));
                        }
                    }
                }

                data.units.Add(save);
            }

            DestructibleCover[] covers = FindAll<DestructibleCover>();
            for (int i = 0; i < covers.Length; i++)
            {
                data.worldObjects.Add(new WorldObjectSaveData
                {
                    key = covers[i].SaveKey,
                    active = covers[i].gameObject.activeSelf,
                    hitPoints = covers[i].HitPoints,
                    coverType = (int)covers[i].CoverType
                });
            }

            ExplosiveBarrel[] barrels = FindAll<ExplosiveBarrel>();
            for (int i = 0; i < barrels.Length; i++)
            {
                data.worldObjects.Add(new WorldObjectSaveData
                {
                    key = barrels[i].SaveKey,
                    active = barrels[i].gameObject.activeSelf && !barrels[i].IsExploding,
                    hitPoints = barrels[i].HitPoints,
                    isBarrel = true
                });
            }

            return data;
        }

        public static void ApplyPreStart(Unit unit, UnitSaveData save)
        {
            if (save.hitPoints > 0)
            {
                unit.SetStartingHitPoints(save.hitPoints);
            }

            if (unit.Limbs != null && save.limbHitPoints != null)
            {
                unit.Limbs.SetStartingPartHitPoints(save.limbHitPoints);
            }
        }

        public static void ApplyPostStart(Unit unit, UnitSaveData save, UnitRegistry registry)
        {
            if (unit == null || unit.IsDead)
            {
                return;
            }

            if (save.bossLimbs != null && save.bossLimbs.Count > 0)
            {
                TurnBasedTactics.Boss.BossAnatomy anatomy = unit.GetComponent<TurnBasedTactics.Boss.BossAnatomy>();
                for (int i = 0; anatomy != null && i < save.bossLimbs.Count; i++)
                {
                    anatomy.RestoreLimb(save.bossLimbs[i].key, save.bossLimbs[i].value);
                }
            }

            UnitLimbs limbs = unit.Limbs;
            for (int p = 0; limbs != null && save.armor != null && p < BodyPartTypes.Count && p < save.armor.Length; p++)
            {
                if (limbs.HasPart((BodyPartType)p))
                {
                    limbs.SetArmor((BodyPartType)p, save.armor[p]);
                }
            }

            // Inventori: set absolut. Item yang tidak ada di save (habis) → 0.
            UnitInventory inventory = unit.Inventory;
            if (inventory != null)
            {
                for (int s = 0; s < inventory.SlotCount; s++)
                {
                    inventory.SetCharges(inventory.GetItem(s), FindValue(save.items, inventory.GetItem(s) != null ? inventory.GetItem(s).name : null));
                }

                for (int i = 0; i < save.items.Count; i++)
                {
                    if (inventory.FindByName(save.items[i].key) != null)
                    {
                        continue;
                    }

                    ItemDefinition extra = registry != null ? ResolveItem(registry, save.items[i].key) : null;
                    if (extra != null)
                    {
                        inventory.SetCharges(extra, save.items[i].value);
                    }
                }
            }

            if (unit.Abilities != null)
            {
                for (int i = 0; i < save.cooldowns.Count; i++)
                {
                    unit.Abilities.RestoreCooldown(save.cooldowns[i].ability, save.cooldowns[i].cooldown, save.cooldowns[i].uses);
                }

                for (int i = 0; registry != null && i < save.statuses.Count; i++)
                {
                    StatusEffectDefinition status = registry.FindStatus(save.statuses[i].key);
                    if (status != null)
                    {
                        unit.Abilities.RestoreStatus(status, save.statuses[i].value);
                    }
                }
            }
        }

        /// <summary>Pulihkan cover & barel lalu pindai ulang grid sekali.</summary>
        public static void ApplyWorld(BattleSaveData data)
        {
            if (data.worldObjects.Count == 0)
            {
                return;
            }

            Dictionary<string, WorldObjectSaveData> byKey = new Dictionary<string, WorldObjectSaveData>(data.worldObjects.Count);
            for (int i = 0; i < data.worldObjects.Count; i++)
            {
                byKey[data.worldObjects[i].key] = data.worldObjects[i];
            }

            DestructibleCover[] covers = FindAll<DestructibleCover>();
            for (int i = 0; i < covers.Length; i++)
            {
                if (byKey.TryGetValue(covers[i].SaveKey, out WorldObjectSaveData save) && !save.isBarrel)
                {
                    covers[i].RestoreState(save.active, (CoverType)save.coverType, save.hitPoints);
                }
            }

            ExplosiveBarrel[] barrels = FindAll<ExplosiveBarrel>();
            for (int i = 0; i < barrels.Length; i++)
            {
                if (byKey.TryGetValue(barrels[i].SaveKey, out WorldObjectSaveData save) && save.isBarrel)
                {
                    barrels[i].RestoreState(save.active, save.hitPoints);
                }
            }

            Physics.SyncTransforms();
            if (LevelGrid.Instance != null)
            {
                LevelGrid.Instance.ScanObstacles();
            }
        }

        private static int FindValue(List<NamedValue> values, string key)
        {
            for (int i = 0; key != null && i < values.Count; i++)
            {
                if (values[i].key == key)
                {
                    return values[i].value;
                }
            }

            return 0;
        }

        private static ItemDefinition ResolveItem(UnitRegistry registry, string key)
        {
            if (registry.BonusGrenade != null && registry.BonusGrenade.name == key)
            {
                return registry.BonusGrenade;
            }

            if (registry.BonusMedkit != null && registry.BonusMedkit.name == key)
            {
                return registry.BonusMedkit;
            }

            return null;
        }

        /// <summary>
        /// Cari semua komponen T (termasuk yang nonaktif). Hanya dipanggil saat save/load (bukan per frame).
        /// Unity 6.6 men-deprecate overload dengan FindObjectsSortMode; versi lama masih membutuhkannya.
        /// </summary>
        private static T[] FindAll<T>() where T : UnityEngine.Object
        {
#if UNITY_6000_6_OR_NEWER
            return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include);
#else
            return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
        }
    }
}
