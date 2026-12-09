using System.IO;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Data;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.UI;
using TurnBasedTactics.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 10: 10 kelas unit + skill tree.
    ///   - 16 StatusEffect (SE_*), 30 skill (AB_* aktif, PA_* pasif), 10 UnitClass (UC_*), senjata per kelas (WD_*),
    ///     10 UnitDefinition (UD_*), plus UD_AutoTurret & UD_Decoy untuk objek yang dipasang.
    ///   - Scene: AbilitySystem, HazardSystem, CombatVfx, AbilityActionSystem, SquadSpawner (squad acak),
    ///     AbilityBarView di Canvas HUD. Unit lama di scene dihapus (diganti squad acak saat Play).
    ///
    /// Semua angka balancing ada di sini (satu tempat) dan bisa diubah lewat Inspector setelahnya.
    /// - Otomatis: sekali bila penanda belum ada.  - Manual: Tools > Turn Based Tactics > Setup Tahap 10 (Kelas & Skill).
    /// </summary>
    [InitializeOnLoad]
    public static class Stage10ClassSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage10_done";
        private const string AutoRunSessionKey = "TBT_Stage10SetupAutoRunChecked";
        private const string Root = "Assets/_Project/ScriptableObjects";
        private const string StatusFolder = Root + "/StatusEffects";
        private const string AbilityFolder = Root + "/Abilities";
        private const string ClassFolder = Root + "/Classes";
        private const string UnitFolder = Root + "/UnitClasses";
        private const string WeaponFolder = Root + "/Weapons";
        private const string BodyPlanPath = Root + "/BodyPlans/BP_Humanoid.asset";
        private const string GrenadePath = Root + "/Items/ID_FragGrenade.asset";
        private const string MedkitPath = Root + "/Items/ID_Medkit.asset";

        static Stage10ClassSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += TryAutoRun;
        }

        private static void TryAutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                File.Exists(MarkerPath) || !File.Exists(Stage1SceneSetup.ScenePath))
            {
                return;
            }

            Debug.Log("[Stage10] Membuat 10 kelas & skill...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 10 (Kelas & Skill)")]
        private static void BuildFromMenu() => Build();

        [MenuItem("Tools/Turn Based Tactics/Simulasi Kelas Acak (5 pertempuran)")]
        private static void RunClassSimulation()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[Stage10] Keluar dari Play mode dulu.");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            EditorPrefs.SetInt(AutoBattleSimulator.RequestKey, 5); // Fermi 2026-12-09: 5 game cukup (40 terlalu lama)
            EditorApplication.EnterPlaymode();
        }

        // ==================================================================
        // Build
        // ==================================================================

        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            ItemDefinition grenade = AssetDatabase.LoadAssetAtPath<ItemDefinition>(GrenadePath);
            ItemDefinition medkit = AssetDatabase.LoadAssetAtPath<ItemDefinition>(MedkitPath);
            BodyPlanDefinition bodyPlan = AssetDatabase.LoadAssetAtPath<BodyPlanDefinition>(BodyPlanPath);

            // ---------------- Status effect ----------------
            StatusEffectDefinition panic = Status("SE_Panic", "Panic", "PANIC", new Color(0.9f, 0.8f, 0.2f), 1, s =>
            {
                s.Bool("isMental", true);
                s.Int("actionPointPenalty", 2);
                s.Bool("blocksAttacks", true);
            });
            StatusEffectDefinition burn = Status("SE_Burn", "Burning", "BURN", new Color(1f, 0.45f, 0.1f), 2, s =>
            {
                s.Int("damagePerTurn", 10);
                s.Enum("damageType", (int)DamageType.Fire);
                s.Ref("triggeredStatus", panic);
                s.Float("triggeredChance", 0.3f);
            });
            StatusEffectDefinition acid = Status("SE_Acid", "Acid", "ACID", new Color(0.55f, 1f, 0.15f), 2, s =>
            {
                s.Int("damagePerTurn", 5);
                s.Enum("damageType", (int)DamageType.Acid);
                s.Int("armorShredPerTurn", 3);
            });
            StatusEffectDefinition poison = Status("SE_Poison", "Poison", "POISON", new Color(0.6f, 0.3f, 0.85f), 2, s =>
            {
                s.Int("damagePerTurn", 10);
                s.Enum("damageType", (int)DamageType.Poison);
            });
            StatusEffectDefinition bleed = Status("SE_Bleed", "Bleeding", "BLEED", new Color(0.8f, 0.05f, 0.1f), 3, s =>
            {
                s.Int("damagePerTurn", 8);
                s.Enum("damageType", (int)DamageType.Bleed);
            });
            StatusEffectDefinition stealth = Status("SE_Stealth", "Stealth", "STEALTH", new Color(0.5f, 0.6f, 0.9f), 1, s =>
            {
                s.Bool("isHarmful", false);
                s.Bool("grantsStealth", true);
                s.Bool("consumedOnAttack", true);
            });
            StatusEffectDefinition mindControl = Status("SE_MindControl", "Mind Controlled", "MC", new Color(0.85f, 0.35f, 1f), 0, s =>
            {
                s.Bool("isMental", true);
                s.Bool("mindControl", true);
            });
            StatusEffectDefinition intimidated = Status("SE_Intimidated", "Shaken", "SHAKEN", new Color(0.7f, 0.6f, 0.45f), 1, s =>
            {
                s.Bool("isMental", true);
                s.Int("actionPointPenalty", 2);
                s.Float("outgoingDamageMultiplier", 0.85f);
            });
            StatusEffectDefinition stun = Status("SE_Stun", "Stunned", "STUN", new Color(1f, 1f, 0.4f), 1, s =>
            {
                s.Int("actionPointPenalty", 3);
            });
            StatusEffectDefinition marked = Status("SE_Marked", "Marked", "MARK", new Color(1f, 0.25f, 0.25f), 1, s =>
            {
                s.Float("incomingDamageMultiplier", 1.5f);
            });
            StatusEffectDefinition quickAim = Status("SE_QuickAim", "Quick Aim", "AIM", new Color(0.4f, 0.9f, 1f), 1, s =>
            {
                s.Bool("isHarmful", false);
                s.Int("shotCostReduction", 1);
                s.Float("spreadMultiplier", 0.6f);
                s.Bool("consumedOnAttack", true);
            });
            StatusEffectDefinition dazed = Status("SE_Dazed", "Dazed", "DAZED", new Color(0.6f, 0.6f, 0.6f), 1, s =>
            {
                s.Int("actionPointPenalty", 2);
            });
            StatusEffectDefinition adrenaline = Status("SE_Adrenaline", "Adrenaline", "ADRN", new Color(1f, 0.3f, 0.5f), 0, s =>
            {
                s.Bool("isHarmful", false);
                s.Int("fixedActionCost", 1);
                s.Ref("applyOnExpire", dazed);
            });
            StatusEffectDefinition armorBreak = Status("SE_ArmorBreak", "Armor Break", "BREAK", new Color(1f, 0.6f, 0.2f), 1, s =>
            {
                s.Bool("isHarmful", false);
                s.Bool("armorBreakOnHit", true);
                s.Bool("consumedOnAttack", true);
            });
            StatusEffectDefinition hazardImmunity = Status("SE_HazardImmunity", "Hazard Immune", "IMMUNE", new Color(0.3f, 1f, 0.7f), 2, s =>
            {
                s.Bool("isHarmful", false);
                s.Enum("immunities", (int)(DamageTypeMask.Fire | DamageTypeMask.Acid | DamageTypeMask.Poison));
            });
            StatusEffectDefinition rapidClearance = Status("SE_RapidClearance", "Rapid Clearance", "RAPID", new Color(1f, 0.85f, 0.3f), 0, s =>
            {
                s.Bool("isHarmful", false);
                s.Int("actionPointsOnKill", 2);
            });

            // ---------------- Senjata ----------------
            WeaponDefinition rifle = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponFolder + "/WD_AssaultRifle.asset");
            WeaponDefinition cannon = Weapon("WD_HeavyCannon", "Heavy Cannon", 2, true, 2, 35, 3.5f, 55f, 50f);
            WeaponDefinition sniper = Weapon("WD_SniperRifle", "Sniper Rifle", 3, true, 1, 70, 0.6f, 120f, 80f);
            WeaponDefinition shotgun = Weapon("WD_Shotgun", "Shotgun", 2, true, 6, 12, 7f, 60f, 20f);
            WeaponDefinition pdw = Weapon("WD_PDW", "PDW", 2, false, 4, 15, 3.5f, 65f, 40f);
            WeaponDefinition pistol = Weapon("WD_Pistol", "Pistol", 2, false, 2, 25, 2.5f, 65f, 40f);
            WeaponDefinition carbine = Weapon("WD_Carbine", "Carbine", 2, false, 3, 18, 3f, 65f, 50f);
            WeaponDefinition turretGun = Weapon("WD_TurretGun", "Turret Gun", 2, false, 3, 15, 3f, 65f, 40f);

            // ---------------- Unit objek dipasang ----------------
            UnitDefinition turretUnit = UnitDef("UD_AutoTurret", "Auto-Turret", 60, turretGun, null, null, 2, 1, true, 1f);
            UnitDefinition decoyUnit = UnitDef("UD_Decoy", "Decoy", 35, null, null, null, 1, 1, true, 3f);

            // ---------------- Skill: Vanguard (Assault) ----------------
            var dash = Active<MoveAbility>("AB_Dash", "Dash", "DASH", "Sprint up to 4 tiles (1 AP).", new Color(0.95f, 0.65f, 0.2f),
                1, 2, AbilityTargeting.Tile, 4f, 0f, false, false, s => s.Bool("isJump", false));
            var rapid = Active<SelfBuffAbility>("AB_RapidClearance", "Rapid Clearance", "RAPID\nCLEAR",
                "0 AP: this turn, every kill refunds 2 AP.", new Color(0.9f, 0.55f, 0.15f),
                0, 3, AbilityTargeting.Self, 0f, 0f, false, false, s =>
                {
                    s.Ref("status", rapidClearance);
                    s.Enum("aiRule", (int)SelfBuffAIRule.KillSecure);
                });
            var returnFire = Passive<ReturnFirePassive>("PA_ReturnFire", "Return Fire", "Shoots back once per enemy phase when fired upon.", null);

            // ---------------- Juggernaut (Heavy) ----------------
            var jetJump = Active<MoveAbility>("AB_JetJump", "Jet Jump", "JET\nJUMP", "Jet-jump up to 5 tiles, clearing obstacles.",
                new Color(0.4f, 0.55f, 0.85f), 2, 2, AbilityTargeting.Tile, 5f, 0f, false, false, s =>
                {
                    s.Bool("isJump", true);
                    s.Float("jumpHeight", 4f);
                    s.Float("jumpDuration", 0.7f);
                });
            var warCry = Active<AreaAbility>("AB_WarCry", "War Cry", "WAR\nCRY", "Enemies within 3 tiles: Shaken (-2 AP, -15% damage).",
                new Color(0.75f, 0.45f, 0.3f), 1, 3, AbilityTargeting.Self, 0f, 3f, false, true, s =>
                {
                    s.Int("damage", 0);
                    s.Ref("statusToOpponents", intimidated);
                    s.Float("statusChance", 1f);
                    s.Bool("lobProjectile", false);
                    s.Color("vfxColor", new Color(0.9f, 0.6f, 0.3f, 0.5f));
                });
            var bash = Active<MeleeAbility>("AB_Bash", "Bash", "BASH", "50 damage strike + Stun (-3 AP).", new Color(0.7f, 0.4f, 0.25f),
                1, 2, AbilityTargeting.EnemyUnit, 1.5f, 0f, false, true, s =>
                {
                    s.Int("damage", 50);
                    s.Enum("hitPart", (int)BodyPartType.Torso);
                    s.Ref("statusOnHit", stun);
                });
            var brawler = Passive<BrawlerPassive>("PA_Brawler", "Brawler", "Melee +25% and unlocks the Bash skill.", new AbilityDefinition[] { bash });

            // ---------------- Marksman (Sniper) ----------------
            var quickAimAb = Active<SelfBuffAbility>("AB_QuickAim", "Quick Aim", "QUICK\nAIM", "0 AP: next shot costs -1 AP with spread x0.6.",
                new Color(0.35f, 0.8f, 0.95f), 0, 2, AbilityTargeting.Self, 0f, 0f, false, false, s =>
                {
                    s.Ref("status", quickAim);
                    s.Enum("aiRule", (int)SelfBuffAIRule.BeforeShot);
                });
            var markAb = Active<TargetUnitAbility>("AB_MarkForDeath", "Marked for Death", "MARK", "Target takes x1.5 damage until your next turn.",
                new Color(0.9f, 0.25f, 0.25f), 1, 3, AbilityTargeting.EnemyUnit, 12f, 0f, true, true, s =>
                {
                    s.Ref("status", marked);
                    s.Enum("aiRule", (int)TargetUnitAIRule.MarkTarget);
                });
            var marksman = Passive<MasterMarksmanPassive>("PA_MasterMarksman", "Master Marksman", "If stationary: spread x0.6, damage x1.25.", null);

            // ---------------- Shock Trooper (Berserker) ----------------
            var adrenalineAb = Active<SelfBuffAbility>("AB_Adrenaline", "Adrenaline Rush", "ADRENALINE",
                "0 AP: all actions cost 1 AP this turn; Dazed next turn (-2 AP).", new Color(0.95f, 0.3f, 0.45f),
                0, 4, AbilityTargeting.Self, 0f, 0f, false, false, s =>
                {
                    s.Ref("status", adrenaline);
                    s.Enum("aiRule", (int)SelfBuffAIRule.ActionBurst);
                });
            var armorBreakAb = Active<SelfBuffAbility>("AB_ArmorBreak", "Armor Break", "ARMOR\nBREAK", "Next attack ignores armor.",
                new Color(0.95f, 0.55f, 0.2f), 1, 2, AbilityTargeting.Self, 0f, 0f, false, false, s =>
                {
                    s.Ref("status", armorBreak);
                    s.Enum("aiRule", (int)SelfBuffAIRule.ArmorBreak);
                });
            var bloodlust = Passive<BloodlustPassive>("PA_Bloodlust", "Bloodlust", "The more wounded, the stronger and faster.", null);

            // ---------------- Combat Engineer (Technician) ----------------
            var repairAb = Active<TargetUnitAbility>("AB_FieldRepair", "Field Repair", "REPAIR", "Adjacent ally: +30 HP, restores disabled body parts.",
                new Color(0.3f, 0.85f, 0.45f), 2, 2, AbilityTargeting.AllyUnit, 1.5f, 0f, false, false, s =>
                {
                    s.Int("healAmount", 30);
                    s.Int("limbHealAmount", 20);
                    s.Float("restoreDisabledFraction", 0.5f);
                    s.Enum("aiRule", (int)TargetUnitAIRule.Repair);
                    s.Color("beamColor", new Color(0.3f, 1f, 0.5f, 0.9f));
                });
            var turretAb = Active<DeployAbility>("AB_AutoTurret", "Auto-Turret", "TURRET", "Deploys a turret for 3 turns: auto-fire + Overwatch.",
                new Color(0.4f, 0.75f, 0.9f), 2, 4, AbilityTargeting.Tile, 1.5f, 0f, false, false, s =>
                {
                    s.Enum("kind", (int)DeployKind.Turret);
                    s.Ref("deployedUnit", turretUnit);
                    s.Int("lifetimeTurns", 3);
                    s.Int("maxActive", 1);
                });
            var reinforcement = Passive<AuraArmorPassive>("PA_ElectricReinforcement", "Electric Reinforcement", "Allies within 2 tiles gain +5 armor.", null, s =>
            {
                s.Float("radiusTiles", 2f);
                s.Int("armorBonus", 5);
            });

            // ---------------- Shadow Recon (Infiltrator) ----------------
            var vanishAb = Active<SelfBuffAbility>("AB_Vanish", "Vanish", "VANISH", "Behind cover: Stealth until attacking (cannot be targeted or overwatched).",
                new Color(0.45f, 0.5f, 0.8f), 1, 3, AbilityTargeting.Self, 0f, 0f, false, false, s =>
                {
                    s.Ref("status", stealth);
                    s.Bool("requiresCover", true);
                    s.Enum("aiRule", (int)SelfBuffAIRule.Stealth);
                });
            var decoyAb = Active<DeployAbility>("AB_Decoy", "Decoy", "DECOY", "2-turn hologram that draws enemy fire and Overwatch.",
                new Color(0.45f, 0.9f, 1f), 1, 3, AbilityTargeting.Tile, 5f, 0f, false, false, s =>
                {
                    s.Enum("kind", (int)DeployKind.Decoy);
                    s.Ref("deployedUnit", decoyUnit);
                    s.Int("lifetimeTurns", 2);
                    s.Int("maxActive", 1);
                });
            var sneak = Passive<SneakAttackPassive>("PA_SneakAttack", "Sneak Attack", "Attacks from Stealth deal x2 damage.", null);

            // ---------------- Hazard Specialist (Pyromancer) ----------------
            var barrageAb = Active<AreaAbility>("AB_Barrage", "Barrage", "BARRAGE", "15 fire damage in radius 1; fire and acid tiles for 2 rounds.",
                new Color(1f, 0.45f, 0.1f), 2, 3, AbilityTargeting.Tile, 7f, 1f, false, true, s =>
                {
                    s.Int("damage", 15);
                    s.Enum("damageType", (int)DamageType.Fire);
                    s.Float("limbDamageFraction", 0f);
                    s.Enum("primaryHazard", (int)HazardType.Fire);
                    s.Enum("secondaryHazard", (int)HazardType.Acid);
                    s.Int("hazardRounds", 2);
                    s.Bool("lobProjectile", true);
                    s.Color("vfxColor", new Color(1f, 0.45f, 0.1f, 0.6f));
                });
            var immunityAb = Active<SelfBuffAbility>("AB_HazardImmunity", "Hazard Immunity", "HAZARD\nIMMUNE", "Immune to fire/acid/poison for 2 turns and cleanses them.",
                new Color(0.3f, 0.95f, 0.65f), 1, 3, AbilityTargeting.Self, 0f, 0f, false, false, s =>
                {
                    s.Ref("status", hazardImmunity);
                    s.Enum("cleanse", (int)(DamageTypeMask.Fire | DamageTypeMask.Acid | DamageTypeMask.Poison));
                    s.Enum("aiRule", (int)SelfBuffAIRule.HazardCleanse);
                });
            var toxic = Passive<ToxicPayloadPassive>("PA_ToxicPayload", "Toxic Payload", "Attacks have a 35% chance to inflict Poison or Bleeding.", null, s =>
            {
                s.Float("chance", 0.35f);
                s.Ref("poison", poison);
                s.Ref("bleed", bleed);
            });

            // ---------------- Ordnance Expert (Grenadier) ----------------
            var clusterAb = Active<AreaAbility>("AB_ClusterBomb", "Cluster Bomb", "CLUSTER", "30 blast damage in radius 2, destroys cover.",
                new Color(0.9f, 0.4f, 0.15f), 2, 4, AbilityTargeting.Tile, 8f, 2f, false, true, s =>
                {
                    s.Int("damage", 30);
                    s.Enum("damageType", (int)DamageType.Explosive);
                    s.Float("limbDamageFraction", 0.3f);
                    s.Bool("friendlyFire", true);
                    s.Float("destroyCoverRadiusTiles", 1f);
                    s.Bool("lobProjectile", true);
                });
            var shredderAb = Active<AreaAbility>("AB_ShredderRound", "Shredder Round", "SHRED", "15 blast damage in radius 1.5 and -10 armor.",
                new Color(0.8f, 0.6f, 0.2f), 2, 2, AbilityTargeting.Tile, 8f, 1.5f, false, true, s =>
                {
                    s.Int("damage", 15);
                    s.Enum("damageType", (int)DamageType.Explosive);
                    s.Float("limbDamageFraction", 0.2f);
                    s.Int("armorShred", 10);
                    s.Bool("lobProjectile", true);
                });
            var pockets = Passive<ExtraPocketsPassive>("PA_ExtraPockets", "Extra Pockets", "+1 grenade; grenades cost -1 AP.", null, s =>
            {
                s.Ref("bonusItem", grenade);
                s.Int("bonusCount", 1);
                s.Int("grenadeCostReduction", 1);
            });

            // ---------------- Mind Controller (Psionic) ----------------
            var crushAb = Active<AreaAbility>("AB_MindCrush", "Mind Crush", "MIND\nCRUSH", "30 psychic damage in radius 1, ignores armor.",
                new Color(0.75f, 0.35f, 1f), 2, 3, AbilityTargeting.Tile, 8f, 1f, false, true, s =>
                {
                    s.Int("damage", 30);
                    s.Enum("damageType", (int)DamageType.Psychic);
                    s.Bool("ignoreArmor", true);
                    s.Float("limbDamageFraction", 0f);
                    s.Bool("lobProjectile", false);
                    s.Color("vfxColor", new Color(0.75f, 0.35f, 1f, 0.6f));
                });
            var controlAb = Active<TargetUnitAbility>("AB_MindControl", "Mind Control", "MIND\nCTRL", "Control an enemy until the start of your next turn.",
                new Color(0.85f, 0.3f, 0.95f), 3, 5, AbilityTargeting.EnemyUnit, 8f, 0f, true, true, s =>
                {
                    s.Ref("status", mindControl);
                    s.Enum("aiRule", (int)TargetUnitAIRule.MindControl);
                    s.Color("beamColor", new Color(0.85f, 0.35f, 1f, 0.9f));
                });
            var ward = Passive<PsychicWardPassive>("PA_PsychicWard", "Psychic Ward", "Allies within 3 tiles are immune to mental effects.", null, s => s.Float("radiusTiles", 3f));

            // ---------------- Bastion (Shieldbearer) ----------------
            var bulwarkAb = Active<DeployAbility>("AB_Bulwark", "Deploy Bulwark", "BULWARK", "Shield wall (Full Cover) on the chosen side until next turn.",
                new Color(0.4f, 0.7f, 0.95f), 1, 2, AbilityTargeting.Tile, 1f, 0f, false, false, s => s.Enum("kind", (int)DeployKind.Bulwark));
            var shieldBashAb = Active<MeleeAbility>("AB_ShieldBash", "Shield Bash", "SHIELD\nBASH", "25 damage, knocks back 2 tiles, cancels Overwatch.",
                new Color(0.5f, 0.65f, 0.85f), 1, 2, AbilityTargeting.EnemyUnit, 1.5f, 0f, false, true, s =>
                {
                    s.Int("damage", 25);
                    s.Int("knockbackTiles", 2);
                    s.Bool("cancelsOverwatch", true);
                });
            var phalanx = Passive<PhalanxPassive>("PA_Phalanx", "Phalanx", "Frontal attacks (60°) deal x0.5 damage.", null);

            // ---------------- Kelas ----------------
            UnitClassDefinition vanguard = Class("UC_Vanguard", "Vanguard", "Assault", new Color(0.95f, 0.6f, 0.15f), new ArmorProfile(2, 4, 2, 2), dash, rapid, returnFire);
            UnitClassDefinition juggernaut = Class("UC_Juggernaut", "Juggernaut", "Heavy", new Color(0.45f, 0.5f, 0.6f), new ArmorProfile(8, 8, 8, 8), jetJump, warCry, brawler);
            UnitClassDefinition marksmanClass = Class("UC_Marksman", "Marksman", "Sniper", new Color(0.3f, 0.75f, 0.95f), new ArmorProfile(0, 2, 0, 0), quickAimAb, markAb, marksman);
            UnitClassDefinition shock = Class("UC_ShockTrooper", "Shock Trooper", "Berserker", new Color(0.9f, 0.2f, 0.35f), new ArmorProfile(2, 3, 2, 2), adrenalineAb, armorBreakAb, bloodlust);
            UnitClassDefinition engineer = Class("UC_CombatEngineer", "Engineer", "Technician", new Color(0.35f, 0.85f, 0.5f), new ArmorProfile(2, 4, 2, 2), repairAb, turretAb, reinforcement);
            UnitClassDefinition recon = Class("UC_ShadowRecon", "Shadow Recon", "Infiltrator", new Color(0.35f, 0.3f, 0.55f), new ArmorProfile(0, 2, 0, 0), vanishAb, decoyAb, sneak);
            UnitClassDefinition hazard = Class("UC_HazardSpecialist", "Hazard Spec", "Pyromancer", new Color(1f, 0.4f, 0.05f), new ArmorProfile(2, 4, 2, 2), barrageAb, immunityAb, toxic);
            UnitClassDefinition ordnance = Class("UC_OrdnanceExpert", "Ordnance", "Grenadier", new Color(0.6f, 0.45f, 0.2f), new ArmorProfile(2, 4, 2, 2), clusterAb, shredderAb, pockets);
            UnitClassDefinition mind = Class("UC_MindController", "Mind Controller", "Psionic", new Color(0.75f, 0.3f, 1f), new ArmorProfile(0, 2, 0, 0), crushAb, controlAb, ward);
            UnitClassDefinition bastion = Class("UC_Bastion", "Bastion", "Shieldbearer", new Color(0.3f, 0.5f, 0.85f), new ArmorProfile(5, 5, 5, 5), bulwarkAb, shieldBashAb, phalanx);

            // ---------------- UnitDefinition per kelas ----------------
            ItemLoadoutSpec standard = new ItemLoadoutSpec(grenade, 1, medkit, 1);
            UnitDefinition[] pool =
            {
                Soldier("UD_Assault", "Vanguard", 100, rifle, vanguard, bodyPlan, 3, standard),
                Soldier("UD_Juggernaut", "Juggernaut", 130, cannon, juggernaut, bodyPlan, 2, standard),
                Soldier("UD_Marksman", "Marksman", 80, sniper, marksmanClass, bodyPlan, 3, standard),
                Soldier("UD_ShockTrooper", "Shock Trooper", 110, shotgun, shock, bodyPlan, 3, standard),
                Soldier("UD_Engineer", "Engineer", 90, pdw, engineer, bodyPlan, 3, standard),
                Soldier("UD_ShadowRecon", "Shadow Recon", 80, pistol, recon, bodyPlan, 3, standard),
                Soldier("UD_HazardSpecialist", "Hazard Spec", 100, carbine, hazard, bodyPlan, 3, standard),
                Soldier("UD_Ordnance", "Ordnance", 100, carbine, ordnance, bodyPlan, 3, standard),
                Soldier("UD_MindController", "Mind Controller", 80, pistol, mind, bodyPlan, 3, standard),
                Soldier("UD_Bastion", "Bastion", 120, pdw, bastion, bodyPlan, 3, standard),
            };

            // Crabman: 3 unit di squad musuh, masing-masing 1 granat + 1 medkit. Unit KELAS musuh tidak membawa granat
            // (SquadSpawner.enemyClassRemovedItem). Riwayat simulasi pemain (40 pertempuran):
            //   2 Crabman ≈ 82% | 3 Crabman granat+medkit = 63% | granat saja = 80% | medkit saja = 88%.
            UnitDefinition crabmanDefinition = AssetDatabase.LoadAssetAtPath<UnitDefinition>(Stage2SceneSetup.EnemyDefinitionPath);
            if (crabmanDefinition != null)
            {
                Props c = new Props(crabmanDefinition);
                SerializedProperty crabItems = c.Property("startingItems");
                crabItems.arraySize = 2;
                crabItems.GetArrayElementAtIndex(0).FindPropertyRelative("item").objectReferenceValue = grenade;
                crabItems.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = 1;
                crabItems.GetArrayElementAtIndex(1).FindPropertyRelative("item").objectReferenceValue = medkit;
                crabItems.GetArrayElementAtIndex(1).FindPropertyRelative("count").intValue = 1;
                c.Apply(crabmanDefinition);
            }

            AssetDatabase.SaveAssets();

            // Simpan PATH sebelum membuka scene (lihat catatan OpenScene di bawah).
            string[] poolPaths = new string[pool.Length];
            for (int i = 0; i < pool.Length; i++)
            {
                poolPaths[i] = AssetDatabase.GetAssetPath(pool[i]);
            }

            string burnPath = AssetDatabase.GetAssetPath(burn);
            string grenadeItemPath = AssetDatabase.GetAssetPath(grenade);
            string acidPath = AssetDatabase.GetAssetPath(acid);
            UnitDefinition crabman = AssetDatabase.LoadAssetAtPath<UnitDefinition>(Stage2SceneSetup.EnemyDefinitionPath);

            // ---------------- Scene ----------------
            Stage7SceneSetup.Build(); // HUD bersih (tombol item, panel), lalu AbilityBarView ditempel di bawah.
            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);

            // OpenScene(Single) membongkar asset yang tidak dirujuk scene → referensi C# lama bisa jadi "null palsu".
            // Muat ulang dari path supaya yang ditulis ke komponen scene adalah objek asset yang valid.
            for (int i = 0; i < pool.Length; i++)
            {
                pool[i] = AssetDatabase.LoadAssetAtPath<UnitDefinition>(poolPaths[i]);
            }

            burn = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(burnPath);
            acid = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(acidPath);
            crabman = AssetDatabase.LoadAssetAtPath<UnitDefinition>(Stage2SceneSetup.EnemyDefinitionPath);
            CameraController cameraController = null;
            GameObject canvas = null;
            string[] systemNames = { "AbilitySystem", "HazardSystem", "CombatVfx", "AbilityActionSystem", "SquadSpawner" };
            foreach (GameObject rootObject in scene.GetRootGameObjects())
            {
                if (System.Array.IndexOf(systemNames, rootObject.name) >= 0)
                {
                    Object.DestroyImmediate(rootObject);
                    continue;
                }

                // Unit lama buatan tahap 2-9 dihapus: squad sekarang dibuat acak oleh SquadSpawner.
                if (rootObject.GetComponent<Unit>() != null)
                {
                    Object.DestroyImmediate(rootObject);
                    continue;
                }

                foreach (Unit child in rootObject.GetComponentsInChildren<Unit>(true))
                {
                    Object.DestroyImmediate(child.gameObject);
                }

                if (cameraController == null)
                {
                    cameraController = rootObject.GetComponentInChildren<CameraController>(true);
                }

                if (rootObject.name == "BattleHUD")
                {
                    canvas = rootObject;
                }
            }

            SerializedObject abilitySystem = new SerializedObject(new GameObject("AbilitySystem").AddComponent<AbilitySystem>());
            abilitySystem.FindProperty("projectileMask").intValue = (1 << 6) | (1 << 7) | (1 << 8);
            abilitySystem.FindProperty("obstacleMask").intValue = 1 << 7;
            abilitySystem.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject hazardSystem = new SerializedObject(new GameObject("HazardSystem").AddComponent<HazardSystem>());
            hazardSystem.FindProperty("burnStatus").objectReferenceValue = burn;
            hazardSystem.FindProperty("acidStatus").objectReferenceValue = acid;
            hazardSystem.ApplyModifiedPropertiesWithoutUndo();

            new GameObject("CombatVfx").AddComponent<CombatVfx>();

            SerializedObject abilityActions = new SerializedObject(new GameObject("AbilityActionSystem").AddComponent<AbilityActionSystem>());
            abilityActions.FindProperty("cameraController").objectReferenceValue = cameraController;
            abilityActions.FindProperty("unitTapMask").intValue = 1 << 8;
            abilityActions.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject spawner = new SerializedObject(new GameObject("SquadSpawner").AddComponent<SquadSpawner>());
            SerializedProperty poolProperty = spawner.FindProperty("classPool");
            poolProperty.arraySize = pool.Length;
            for (int i = 0; i < pool.Length; i++)
            {
                poolProperty.GetArrayElementAtIndex(i).objectReferenceValue = pool[i];
            }

            spawner.FindProperty("enemyBaseUnit").objectReferenceValue = crabman;
            spawner.FindProperty("playerSquadSize").intValue = 4;
            spawner.FindProperty("enemyBaseCount").intValue = 3;
            spawner.FindProperty("enemyClassCount").intValue = 2;
            spawner.FindProperty("enemyClassRemovedItem").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ItemDefinition>(grenadeItemPath);
            spawner.ApplyModifiedPropertiesWithoutUndo();

            if (canvas != null)
            {
                AbilityBarView bar = canvas.AddComponent<AbilityBarView>();
                SerializedObject barSo = new SerializedObject(bar);
                barSo.FindProperty("hud").objectReferenceValue = canvas.GetComponent<BattleHud>();
                barSo.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[Stage10] Canvas BattleHUD tidak ditemukan; AbilityBarView tidak dipasang.");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, "Tahap 10 setup selesai.");
            Debug.Log("[Stage10] Selesai: 16 status, 30 skill, 10 kelas. Play = squad acak 4 kelas vs 2 Crabman + 2 kelas. " +
                      "Tombol skill muncul di atas tombol item saat unit dipilih.");
        }

        // ==================================================================
        // Pabrik asset
        // ==================================================================

        /// <summary>Pembungkus SerializedObject agar penulisan field ringkas & aman (field yang salah ketik dilaporkan).</summary>
        private sealed class Props
        {
            private readonly SerializedObject so;

            public Props(Object target)
            {
                so = new SerializedObject(target);
            }

            private SerializedProperty Find(string name)
            {
                SerializedProperty property = so.FindProperty(name);
                if (property == null)
                {
                    Debug.LogError($"[Stage10] Field '{name}' tidak ada di {so.targetObject.GetType().Name}.");
                }

                return property;
            }

            public void Int(string name, int value) { SerializedProperty p = Find(name); if (p != null) p.intValue = value; }
            public void Float(string name, float value) { SerializedProperty p = Find(name); if (p != null) p.floatValue = value; }
            public void Bool(string name, bool value) { SerializedProperty p = Find(name); if (p != null) p.boolValue = value; }
            public void Str(string name, string value) { SerializedProperty p = Find(name); if (p != null) p.stringValue = value; }
            public void Color(string name, Color value) { SerializedProperty p = Find(name); if (p != null) p.colorValue = value; }
            public void Ref(string name, Object value) { SerializedProperty p = Find(name); if (p != null) p.objectReferenceValue = value; }

            /// <summary>Enum (termasuk [Flags]) ditulis lewat intValue agar kombinasi flag tersimpan apa adanya.</summary>
            public void Enum(string name, int value) { SerializedProperty p = Find(name); if (p != null) p.intValue = value; }

            public SerializedProperty Property(string name) => Find(name);

            public void Apply(Object target)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(target);
            }
        }

        private readonly struct ItemLoadoutSpec
        {
            public readonly ItemDefinition first;
            public readonly int firstCount;
            public readonly ItemDefinition second;
            public readonly int secondCount;

            public ItemLoadoutSpec(ItemDefinition first, int firstCount, ItemDefinition second, int secondCount)
            {
                this.first = first;
                this.firstCount = firstCount;
                this.second = second;
                this.secondCount = secondCount;
            }
        }

        private static StatusEffectDefinition Status(string file, string displayName, string label, Color color, int duration, System.Action<Props> configure)
        {
            StatusEffectDefinition asset = LoadOrCreate<StatusEffectDefinition>($"{StatusFolder}/{file}.asset");
            Props p = new Props(asset);

            // Reset ke nilai netral dulu supaya menjalankan setup ulang tidak meninggalkan nilai lama.
            p.Str("displayName", displayName);
            p.Str("shortLabel", label);
            p.Color("color", color);
            p.Bool("isMental", false);
            p.Bool("isHarmful", true);
            p.Int("durationTurns", duration);
            p.Bool("refreshOnReapply", true);
            p.Int("damagePerTurn", 0);
            p.Int("armorShredPerTurn", 0);
            p.Int("actionPointPenalty", 0);
            p.Float("outgoingDamageMultiplier", 1f);
            p.Float("incomingDamageMultiplier", 1f);
            p.Float("spreadMultiplier", 1f);
            p.Float("moveCostMultiplier", 1f);
            p.Int("shotCostReduction", 0);
            p.Int("fixedActionCost", 0);
            p.Int("actionPointsOnKill", 0);
            p.Bool("armorBreakOnHit", false);
            p.Bool("grantsStealth", false);
            p.Bool("mindControl", false);
            p.Bool("blocksAttacks", false);
            p.Enum("immunities", 0);
            p.Bool("consumedOnAttack", false);
            p.Ref("applyOnExpire", null);
            p.Ref("triggeredStatus", null);
            p.Float("triggeredChance", 0f);
            configure(p);
            p.Apply(asset);
            return asset;
        }

        private static WeaponDefinition Weapon(string file, string displayName, int apCost, bool bothArms, int bullets, int damage, float spread,
            float speed, float range)
        {
            WeaponDefinition asset = LoadOrCreate<WeaponDefinition>($"{WeaponFolder}/{file}.asset");
            Props p = new Props(asset);
            p.Str("displayName", displayName);
            p.Int("actionPointCost", apCost);
            p.Bool("requiresBothArms", bothArms);
            p.Int("bulletsPerShot", bullets);
            p.Float("timeBetweenBullets", bullets > 3 ? 0.05f : 0.1f);
            p.Int("damagePerBullet", damage);
            p.Enum("damageType", (int)DamageType.Ballistic);
            p.Float("spreadAngle", spread);
            p.Float("projectileSpeed", speed);
            p.Float("maxRange", range);
            p.Apply(asset);
            return asset;
        }

        private static T Active<T>(string file, string displayName, string label, string description, Color color, int apCost, int cooldown,
            AbilityTargeting targeting, float range, float radius, bool lineOfSight, bool offensive, System.Action<Props> configure)
            where T : ActiveAbilityDefinition
        {
            T asset = LoadOrCreate<T>($"{AbilityFolder}/{file}.asset");
            Props p = new Props(asset);
            p.Str("displayName", displayName);
            p.Str("buttonLabel", label);
            p.Str("description", description);
            p.Color("color", color);
            p.Int("actionPointCost", apCost);
            p.Int("cooldownTurns", cooldown);
            p.Int("maxUsesPerBattle", 0);
            p.Enum("targeting", (int)targeting);
            p.Float("rangeTiles", range);
            p.Float("areaRadiusTiles", radius);
            p.Bool("requiresLineOfSight", lineOfSight);
            p.Bool("isOffensive", offensive);
            configure?.Invoke(p);
            p.Apply(asset);
            return asset;
        }

        private static T Passive<T>(string file, string displayName, string description, AbilityDefinition[] granted, System.Action<Props> configure = null)
            where T : PassiveAbilityDefinition
        {
            T asset = LoadOrCreate<T>($"{AbilityFolder}/{file}.asset");
            Props p = new Props(asset);
            p.Str("displayName", displayName);
            p.Str("buttonLabel", displayName.ToUpperInvariant());
            p.Str("description", description);
            SerializedProperty grantedProperty = p.Property("grantedAbilities");
            grantedProperty.arraySize = granted != null ? granted.Length : 0;
            for (int i = 0; granted != null && i < granted.Length; i++)
            {
                grantedProperty.GetArrayElementAtIndex(i).objectReferenceValue = granted[i];
            }

            configure?.Invoke(p);
            p.Apply(asset);
            return asset;
        }

        private static UnitClassDefinition Class(string file, string displayName, string role, Color color, ArmorProfile armor,
            AbilityDefinition active1, AbilityDefinition active2, AbilityDefinition passive)
        {
            UnitClassDefinition asset = LoadOrCreate<UnitClassDefinition>($"{ClassFolder}/{file}.asset");
            Props p = new Props(asset);
            p.Str("displayName", displayName);
            p.Str("roleName", role);
            p.Str("description", $"{role}: {active1.DisplayName}, {active2.DisplayName}, passive {passive.DisplayName}.");
            p.Color("color", color);
            SerializedProperty armorProperty = p.Property("armor");
            armorProperty.FindPropertyRelative("head").intValue = armor.head;
            armorProperty.FindPropertyRelative("torso").intValue = armor.torso;
            armorProperty.FindPropertyRelative("arms").intValue = armor.arms;
            armorProperty.FindPropertyRelative("legs").intValue = armor.legs;

            // Skill tree: aktif 1 di level 1, aktif 2 di level 2, pasif di level 3 (butuh aktif 1).
            SerializedProperty tree = p.Property("skillTree");
            tree.arraySize = 3;
            SetNode(tree.GetArrayElementAtIndex(0), active1, 1, -1);
            SetNode(tree.GetArrayElementAtIndex(1), active2, 2, -1);
            SetNode(tree.GetArrayElementAtIndex(2), passive, 3, 0);
            p.Apply(asset);
            return asset;
        }

        private static void SetNode(SerializedProperty node, AbilityDefinition ability, int level, int prerequisite)
        {
            node.FindPropertyRelative("ability").objectReferenceValue = ability;
            node.FindPropertyRelative("requiredLevel").intValue = level;
            node.FindPropertyRelative("prerequisiteIndex").intValue = prerequisite;
        }

        private static UnitDefinition Soldier(string file, string displayName, int hp, WeaponDefinition weapon, UnitClassDefinition unitClass,
            BodyPlanDefinition bodyPlan, int tilesPerAp, ItemLoadoutSpec items)
        {
            UnitDefinition asset = UnitDef(file, displayName, hp, weapon, unitClass, bodyPlan, 4, tilesPerAp, false, 1f);
            Props p = new Props(asset);
            SerializedProperty loadout = p.Property("startingItems");
            loadout.arraySize = 2;
            loadout.GetArrayElementAtIndex(0).FindPropertyRelative("item").objectReferenceValue = items.first;
            loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = items.firstCount;
            loadout.GetArrayElementAtIndex(1).FindPropertyRelative("item").objectReferenceValue = items.second;
            loadout.GetArrayElementAtIndex(1).FindPropertyRelative("count").intValue = items.secondCount;
            p.Apply(asset);
            return asset;
        }

        private static UnitDefinition UnitDef(string file, string displayName, int hp, WeaponDefinition weapon, UnitClassDefinition unitClass,
            BodyPlanDefinition bodyPlan, int maxAp, int tilesPerAp, bool deployable, float priority)
        {
            UnitDefinition asset = LoadOrCreate<UnitDefinition>($"{UnitFolder}/{file}.asset");
            Props p = new Props(asset);
            p.Str("displayName", displayName);
            p.Int("maxActionPoints", maxAp);
            p.Int("tilesPerActionPoint", tilesPerAp);
            p.Int("maxHitPoints", hp);
            p.Ref("bodyPlan", bodyPlan);
            p.Ref("primaryWeapon", weapon);
            p.Ref("unitClass", unitClass);
            p.Int("level", 3);
            p.Bool("isDeployable", deployable);
            p.Float("targetPriority", priority);
            if (deployable)
            {
                p.Property("startingItems").arraySize = 0;
            }

            p.Apply(asset);
            return asset;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
