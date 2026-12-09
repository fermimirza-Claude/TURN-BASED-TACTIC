using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Progresi prajurit (Tahap 13), plain C# tanpa MonoBehaviour supaya bisa dites tanpa scene:
    ///  - Perk personal: 2-3 PerkPassive acak berbobot per rekrut, tanpa duplikat & tanpa dua perk satu grup eksklusif.
    ///  - Dual-class: saat level prajurit >= config.dualClassLevel, pemain memilih 1 kelas kedua dari 9 kelas lain.
    ///    Skill kelas kedua terbuka bertahap: level kelas kedua = levelPrajurit - dualClassLevel + 1
    ///    (Lv4 → skill aktif 1, Lv5 → aktif 2, Lv6 → pasif), jadi tidak langsung mendapat semua skill.
    /// </summary>
    public static class SoldierProgression
    {
        /// <summary>Acak perk untuk prajurit yang belum punya perk. Mengembalikan jumlah perk yang diberikan.</summary>
        public static int RollPerks(SoldierRecord soldier, StrategyCatalog catalog, GeoscapeConfig config, System.Random random)
        {
            if (soldier == null || catalog == null || catalog.perks == null || catalog.perks.Length == 0)
            {
                return 0;
            }

            if (soldier.perks == null)
            {
                soldier.perks = new List<string>(3);
            }

            int target = random.Next(config.minPerks, config.maxPerks + 1);
            // Kandidat = semua perk valid; dipilih berbobot tanpa pengembalian (weighted sampling sederhana:
            // jumlah bobot, ambil angka acak di [0, total), telusuri kumulatif). Maks 3 iterasi x N perk → murah.
            List<PerkPassive> candidates = new List<PerkPassive>(catalog.perks.Length);
            for (int i = 0; i < catalog.perks.Length; i++)
            {
                if (catalog.perks[i] != null && !soldier.perks.Contains(catalog.perks[i].name))
                {
                    candidates.Add(catalog.perks[i]);
                }
            }

            int added = 0;
            while (soldier.perks.Count < target && candidates.Count > 0)
            {
                float total = 0f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    total += candidates[i].Weight;
                }

                double roll = random.NextDouble() * total;
                int pick = candidates.Count - 1;
                for (int i = 0; i < candidates.Count; i++)
                {
                    roll -= candidates[i].Weight;
                    if (roll <= 0d)
                    {
                        pick = i;
                        break;
                    }
                }

                PerkPassive chosen = candidates[pick];
                soldier.perks.Add(chosen.name);
                added++;

                // Buang kandidat yang sama dan yang satu grup eksklusif dengan perk terpilih.
                for (int i = candidates.Count - 1; i >= 0; i--)
                {
                    if (candidates[i] == chosen || (chosen.ExclusiveGroup > 0 && candidates[i].ExclusiveGroup == chosen.ExclusiveGroup))
                    {
                        candidates.RemoveAt(i);
                    }
                }
            }

            return added;
        }

        /// <summary>Migrasi save lama (sebelum Tahap 13): prajurit tanpa perk diberi perk sekarang.</summary>
        public static int EnsurePerks(GameSessionData data, GeoscapeConfig config)
        {
            if (data == null || config == null || config.catalog == null)
            {
                return 0;
            }

            int changed = 0;
            for (int i = 0; i < data.roster.Count; i++)
            {
                SoldierRecord soldier = data.roster[i];
                if (soldier.perks == null || soldier.perks.Count == 0)
                {
                    // Seed per prajurit: hasil stabil walau migrasi dijalankan ulang di urutan berbeda.
                    RollPerks(soldier, config.catalog, config, new System.Random(data.seed ^ (soldier.id * 7919)));
                    changed++;
                }
            }

            return changed;
        }

        public static bool CanChooseSecondary(SoldierRecord soldier, GeoscapeConfig config) =>
            soldier != null && !soldier.isDead && !soldier.HasSecondaryClass && soldier.level >= config.dualClassLevel;

        /// <summary>Level skill tree kelas kedua (0 = belum ada skill kelas kedua yang terbuka).</summary>
        public static int GetSecondaryLevel(SoldierRecord soldier, GeoscapeConfig config) =>
            soldier != null && soldier.HasSecondaryClass ? System.Math.Max(0, soldier.level - config.dualClassLevel + 1) : 0;

        public static UnitClassDefinition GetPrimaryClass(SoldierRecord soldier, UnitRegistry registry)
        {
            UnitDefinition definition = registry != null && soldier != null ? registry.Resolve(soldier.unitKey) : null;
            return definition != null ? definition.UnitClass : null;
        }

        /// <summary>Pilih kelas kedua. Mengembalikan pesan error, atau null bila berhasil.</summary>
        public static string TryChooseSecondary(SoldierRecord soldier, UnitClassDefinition secondary, UnitRegistry registry, GeoscapeConfig config)
        {
            if (soldier == null || secondary == null)
            {
                return "Data tidak valid.";
            }

            if (soldier.HasSecondaryClass)
            {
                return $"{soldier.displayName} sudah punya kelas kedua.";
            }

            if (soldier.level < config.dualClassLevel)
            {
                return $"Butuh level {config.dualClassLevel} (sekarang Lv{soldier.level}).";
            }

            if (GetPrimaryClass(soldier, registry) == secondary)
            {
                return "Kelas kedua harus berbeda dari kelas utama.";
            }

            soldier.secondaryClass = secondary.name;
            return null;
        }

        /// <summary>Resolve semua perk prajurit ke asset (untuk dipasang di misi). Mengisi 'result' (dikosongkan dulu).</summary>
        public static void ResolvePerks(SoldierRecord soldier, StrategyCatalog catalog, List<PerkPassive> result)
        {
            result.Clear();
            if (soldier == null || soldier.perks == null || catalog == null)
            {
                return;
            }

            for (int i = 0; i < soldier.perks.Count; i++)
            {
                PerkPassive perk = catalog.FindPerk(soldier.perks[i]);
                if (perk != null)
                {
                    result.Add(perk);
                }
            }
        }

        /// <summary>Teks perk singkat ("Nekat, Pelari") untuk HUD.</summary>
        public static string DescribePerks(SoldierRecord soldier, StrategyCatalog catalog)
        {
            if (soldier == null || soldier.perks == null || soldier.perks.Count == 0)
            {
                return "-";
            }

            StringBuilder builder = new StringBuilder(64);
            for (int i = 0; i < soldier.perks.Count; i++)
            {
                PerkPassive perk = catalog != null ? catalog.FindPerk(soldier.perks[i]) : null;
                builder.Append(i > 0 ? ", " : string.Empty).Append(perk != null ? perk.DisplayName : soldier.perks[i]);
            }

            return builder.ToString();
        }
    }
}
