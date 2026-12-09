using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Jembatan aturan misi (plain C#):
    ///   - BuildRequest : Geoscape → data misi (tipe dari node, squad, jumlah musuh dari evolusi).
    ///   - Apply        : hasil misi → roster (HP, limb, luka, XP, gugur), node (Haven aman / Nest hancur), resource.
    /// </summary>
    public static class MissionResolver
    {
        public static MissionType? GetMissionType(WorldNodeState node)
        {
            MissionType? mission = node?.AvailableMission;

            // Situs jarahan yang tertelan Mist dikuasai alien → misi Elimination, bukan sekadar Scavenge.
            if (mission == MissionType.ScavengeExtract && node.inMist)
            {
                return MissionType.Elimination;
            }

            return mission;
        }

        public static string GetMissionName(MissionType type)
        {
            switch (type)
            {
                case MissionType.HavenDefense: return "Haven Defense";
                case MissionType.ScavengeExtract: return "Scavenge & Extract";
                case MissionType.NestAssault: return "Nest Assault";
                default: return "Elimination";
            }
        }

        public static MissionRequest BuildRequest(GameSessionData data, GeoscapeConfig config, GeoscapeRules rules, WorldNodeState node, MissionType type, List<int> squad)
        {
            int evolution = data.alienEvolutionLevel;
            int classCount = config.enemyClassBase + evolution / Mathf.Max(1, config.evolutionPerExtraClass);
            int baseCount = config.GetEnemyBaseCount(type);

            // Total dibatasi (performa Android & peta 10x10); bila lewat batas, kurangi unit dasar dulu.
            int overflow = baseCount + classCount - config.maxEnemies;
            if (overflow > 0)
            {
                int fromBase = Mathf.Min(overflow, Mathf.Max(0, baseCount - 1));
                baseCount -= fromBase;
                classCount -= overflow - fromBase;
            }

            // Tahap 16: Sarang yang sudah berevolusi dijaga boss 2x2; kurangi unit dasar supaya tetap terkendali.
            bool spawnBoss = type == MissionType.NestAssault && evolution >= config.bossMinEvolutionLevel;
            if (spawnBoss)
            {
                baseCount = Mathf.Max(0, baseCount - config.bossReplacesBaseUnits);
            }

            return new MissionRequest
            {
                missionType = type,
                spawnBoss = spawnBoss,
                nodeId = node.id,
                nodeName = node.displayName,
                soldierIds = new List<int>(squad),
                enemyEvolutionLevel = evolution,
                enemyBaseCount = Mathf.Max(0, baseCount),
                enemyClassCount = Mathf.Max(0, classCount),
                seed = data.seed ^ Mathf.FloorToInt(data.worldHours * 31f),
                bonusGrenades = rules.Modifiers.GetInt(StrategyEffect.ExtraGrenades),
                bonusMedkits = rules.Modifiers.GetInt(StrategyEffect.ExtraMedkits),
                mutations = new List<string>(data.alienMutations)
            };
        }

        /// <summary>Terapkan hasil misi ke kampanye. Mengembalikan ringkasan teks untuk HUD/log.</summary>
        public static string Apply(GameSessionData data, GeoscapeConfig config, GeoscapeRules rules, MissionResult result)
        {
            StringBuilder summary = new StringBuilder(256);
            bool victory = result.outcome == MissionOutcome.Victory;
            bool retreat = result.outcome == MissionOutcome.Retreat;
            WorldNodeState node = data.FindNode(result.nodeId);
            System.Random random = new System.Random(data.seed ^ Mathf.FloorToInt(data.worldHours * 7f) ^ result.turns);

            summary.Append(GetMissionName(result.missionType)).Append(victory ? " BERHASIL" : retreat ? " — SQUAD MUNDUR" : " GAGAL");
            if (node != null)
            {
                summary.Append(" di ").Append(node.displayName);
            }

            summary.Append('\n');

            // --- Node & hadiah
            if (victory)
            {
                data.missionsWon++;
                ResourceWallet reward = config.GetReward(result.missionType).Clone();
                float bonus = 1f + rules.Modifiers.Get(StrategyEffect.MissionReward);
                reward = new ResourceWallet(Mathf.RoundToInt(reward.materials * bonus), Mathf.RoundToInt(reward.tech * bonus), Mathf.RoundToInt(reward.food * bonus));
                data.resources.Add(reward);
                summary.Append("Hadiah: ").Append(reward).Append('\n');

                if (node != null)
                {
                    switch (result.missionType)
                    {
                        case MissionType.HavenDefense:
                            rules.RepelAttack(node);
                            break;
                        case MissionType.NestAssault:
                            node.destroyed = true;
                            node.mistRadius = 0f;
                            rules.RefreshMistCoverage();
                            break;
                        default:
                            node.depleted = true;
                            break;
                    }
                }
            }
            else
            {
                data.missionsLost++;

                // Mundur: Haven belum jatuh (timer darurat tetap berjalan, bisa dicoba lagi).
                if (!retreat && node != null && result.missionType == MissionType.HavenDefense && node.underAttack)
                {
                    rules.DestroyHaven(node);
                }
            }

            // --- Prajurit
            int xpBase = victory ? config.xpVictory : retreat ? config.xpRetreat : config.xpDefeat;
            for (int i = 0; i < result.soldiers.Count; i++)
            {
                SoldierMissionReport report = result.soldiers[i];
                SoldierRecord soldier = data.FindSoldier(report.soldierId);
                if (soldier == null)
                {
                    continue;
                }

                soldier.missions++;
                soldier.kills += report.kills;

                if (!report.survived)
                {
                    // Tumbang: sebagian kecil selamat dengan luka parah (dievakuasi), sisanya gugur (permadeath).
                    if (random.NextDouble() < config.downedSurvivalChance)
                    {
                        soldier.hitPoints = 1;
                        soldier.recoveryHours = config.downedRecoveryHours;
                        summary.Append(soldier.displayName).Append(": luka parah (").Append(config.downedRecoveryHours.ToString("0")).Append(" jam)\n");
                    }
                    else
                    {
                        soldier.isDead = true;
                        summary.Append(soldier.displayName).Append(": GUGUR\n");
                        continue;
                    }
                }
                else
                {
                    soldier.maxHitPoints = Mathf.Max(1, report.maxHitPoints);
                    soldier.hitPoints = report.hitPoints >= report.maxHitPoints ? -1 : report.hitPoints;
                    if (report.limbHitPoints != null && report.limbHitPoints.Length == SoldierRecord.LimbCount)
                    {
                        soldier.limbHitPoints = (int[])report.limbHitPoints.Clone();
                    }

                    int missing = Mathf.Max(0, report.maxHitPoints - report.hitPoints);
                    float recovery = missing * config.recoveryHoursPerMissingHp + soldier.BrokenLimbCount * config.recoveryHoursPerBrokenLimb;
                    soldier.recoveryHours = recovery;
                    if (recovery > 0.5f)
                    {
                        summary.Append(soldier.displayName).Append(": rawat ").Append(recovery.ToString("0")).Append(" jam\n");
                    }
                    else
                    {
                        soldier.HealFully();
                    }
                }

                int xp = xpBase + report.kills * config.xpPerKill;
                if (soldier.AddExperience(xp, config.xpPerLevel))
                {
                    summary.Append(soldier.displayName).Append(" naik ke level ").Append(soldier.level);
                    if (SoldierProgression.CanChooseSecondary(soldier, config))
                    {
                        summary.Append(" — bisa pilih KELAS KEDUA (SQUAD > LATIH)");
                    }

                    summary.Append('\n');
                }
            }

            // --- Evolusi adaptif: alien mempelajari taktik misi ini.
            string profile = rules.Evolution.RecordMission(result.tactics);
            if (!string.IsNullOrEmpty(profile))
            {
                summary.Append("Intel alien: ").Append(profile).Append('\n');
            }

            rules.AddEvolutionProgress(config.evolutionPerMission);

            // Dropship pulang ke markas setelah misi.
            WorldNodeState home = data.FindBase();
            if (home != null && node != home)
            {
                data.dropshipTargetNodeId = home.id;
            }

            data.dropshipSquad.Clear();
            data.Log(summary.ToString().Split('\n')[0]);
            return summary.ToString().TrimEnd('\n');
        }
    }
}
