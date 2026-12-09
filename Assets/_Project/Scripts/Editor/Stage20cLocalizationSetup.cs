using System.IO;
using UnityEditor;
using UnityEngine;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 20 Pass 3: menerjemahkan teks data ScriptableObject (skill aktif/pasif, status, mutasi, perk, deskripsi kelas)
    /// ke Bahasa Inggris tanpa membangun ulang aset (Setup Tahap 10/12/13 akan menimpa nilai balancing yang sudah disetel).
    /// Setup sumber (Stage10/12/13) sudah memakai teks yang sama, sehingga hasilnya konsisten bila dijalankan ulang.
    /// Aset dicari berdasarkan nama file (AssetDatabase.FindAssets), lalu field diubah lewat SerializedObject.
    /// Menu: "Terjemahkan Data Skill (EN)". Auto-run sekali bila marker belum ada.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage20cLocalizationSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage20c2_done";
        private const string AutoRunSessionKey = "TBT_Stage20cAutoRunChecked";

        private readonly struct Entry
        {
            public readonly string file;
            public readonly string displayName;
            public readonly string labelField;
            public readonly string label;
            public readonly string description;

            public Entry(string file, string displayName, string labelField, string label, string description)
            {
                this.file = file;
                this.displayName = displayName;
                this.labelField = labelField;
                this.label = label;
                this.description = description;
            }
        }

        private static readonly Entry[] Entries =
        {
            new Entry("ID_FragGrenade", "Frag Grenade", "buttonLabel", "GRENADE", null),
            new Entry("SE_Panic", "Panic", "shortLabel", "PANIC", null),
            new Entry("SE_Burn", "Burning", "shortLabel", "BURN", null),
            new Entry("SE_Acid", "Acid", "shortLabel", "ACID", null),
            new Entry("SE_Poison", "Poison", "shortLabel", "POISON", null),
            new Entry("SE_Bleed", "Bleeding", "shortLabel", "BLEED", null),
            new Entry("SE_Stealth", "Stealth", "shortLabel", "STEALTH", null),
            new Entry("SE_MindControl", "Mind Controlled", "shortLabel", "MC", null),
            new Entry("SE_Intimidated", "Shaken", "shortLabel", "SHAKEN", null),
            new Entry("SE_Stun", "Stunned", "shortLabel", "STUN", null),
            new Entry("SE_Marked", "Marked", "shortLabel", "MARK", null),
            new Entry("SE_QuickAim", "Quick Aim", "shortLabel", "AIM", null),
            new Entry("SE_Dazed", "Dazed", "shortLabel", "DAZED", null),
            new Entry("SE_Adrenaline", "Adrenaline", "shortLabel", "ADRN", null),
            new Entry("SE_ArmorBreak", "Armor Break", "shortLabel", "BREAK", null),
            new Entry("SE_HazardImmunity", "Hazard Immune", "shortLabel", "IMMUNE", null),
            new Entry("SE_RapidClearance", "Rapid Clearance", "shortLabel", "RAPID", null),
            new Entry("AB_Dash", "Dash", "buttonLabel", "DASH", "Sprint up to 4 tiles (1 AP)."),
            new Entry("AB_RapidClearance", "Rapid Clearance", "buttonLabel", "RAPID\nCLEAR", "0 AP: this turn, every kill refunds 2 AP."),
            new Entry("PA_ReturnFire", "Return Fire", "buttonLabel", "RETURN FIRE", "Shoots back once per enemy phase when fired upon."),
            new Entry("AB_JetJump", "Jet Jump", "buttonLabel", "JET\nJUMP", "Jet-jump up to 5 tiles, clearing obstacles."),
            new Entry("AB_WarCry", "War Cry", "buttonLabel", "WAR\nCRY", "Enemies within 3 tiles: Shaken (-2 AP, -15% damage)."),
            new Entry("AB_Bash", "Bash", "buttonLabel", "BASH", "50 damage strike + Stun (-3 AP)."),
            new Entry("PA_Brawler", "Brawler", "buttonLabel", "BRAWLER", "Melee +25% and unlocks the Bash skill."),
            new Entry("AB_QuickAim", "Quick Aim", "buttonLabel", "QUICK\nAIM", "0 AP: next shot costs -1 AP with spread x0.6."),
            new Entry("AB_MarkForDeath", "Marked for Death", "buttonLabel", "MARK", "Target takes x1.5 damage until your next turn."),
            new Entry("PA_MasterMarksman", "Master Marksman", "buttonLabel", "MASTER MARKSMAN", "If stationary: spread x0.6, damage x1.25."),
            new Entry("AB_Adrenaline", "Adrenaline Rush", "buttonLabel", "ADRENALINE", "0 AP: all actions cost 1 AP this turn; Dazed next turn (-2 AP)."),
            new Entry("AB_ArmorBreak", "Armor Break", "buttonLabel", "ARMOR\nBREAK", "Next attack ignores armor."),
            new Entry("PA_Bloodlust", "Bloodlust", "buttonLabel", "BLOODLUST", "The more wounded, the stronger and faster."),
            new Entry("AB_FieldRepair", "Field Repair", "buttonLabel", "REPAIR", "Adjacent ally: +30 HP, restores disabled body parts."),
            new Entry("AB_AutoTurret", "Auto-Turret", "buttonLabel", "TURRET", "Deploys a turret for 3 turns: auto-fire + Overwatch."),
            new Entry("PA_ElectricReinforcement", "Electric Reinforcement", "buttonLabel", "ELECTRIC REINFORCEMENT", "Allies within 2 tiles gain +5 armor."),
            new Entry("AB_Vanish", "Vanish", "buttonLabel", "VANISH", "Behind cover: Stealth until attacking (cannot be targeted or overwatched)."),
            new Entry("AB_Decoy", "Decoy", "buttonLabel", "DECOY", "2-turn hologram that draws enemy fire and Overwatch."),
            new Entry("PA_SneakAttack", "Sneak Attack", "buttonLabel", "SNEAK ATTACK", "Attacks from Stealth deal x2 damage."),
            new Entry("AB_Barrage", "Barrage", "buttonLabel", "BARRAGE", "15 fire damage in radius 1; fire and acid tiles for 2 rounds."),
            new Entry("AB_HazardImmunity", "Hazard Immunity", "buttonLabel", "HAZARD\nIMMUNE", "Immune to fire/acid/poison for 2 turns and cleanses them."),
            new Entry("PA_ToxicPayload", "Toxic Payload", "buttonLabel", "TOXIC PAYLOAD", "Attacks have a 35% chance to inflict Poison or Bleeding."),
            new Entry("AB_ClusterBomb", "Cluster Bomb", "buttonLabel", "CLUSTER", "30 blast damage in radius 2, destroys cover."),
            new Entry("AB_ShredderRound", "Shredder Round", "buttonLabel", "SHRED", "15 blast damage in radius 1.5 and -10 armor."),
            new Entry("PA_ExtraPockets", "Extra Pockets", "buttonLabel", "EXTRA POCKETS", "+1 grenade; grenades cost -1 AP."),
            new Entry("AB_MindCrush", "Mind Crush", "buttonLabel", "MIND\nCRUSH", "30 psychic damage in radius 1, ignores armor."),
            new Entry("AB_MindControl", "Mind Control", "buttonLabel", "MIND\nCTRL", "Control an enemy until the start of your next turn."),
            new Entry("PA_PsychicWard", "Psychic Ward", "buttonLabel", "PSYCHIC WARD", "Allies within 3 tiles are immune to mental effects."),
            new Entry("AB_Bulwark", "Deploy Bulwark", "buttonLabel", "BULWARK", "Shield wall (Full Cover) on the chosen side until next turn."),
            new Entry("AB_ShieldBash", "Shield Bash", "buttonLabel", "SHIELD\nBASH", "25 damage, knocks back 2 tiles, cancels Overwatch."),
            new Entry("PA_Phalanx", "Phalanx", "buttonLabel", "PHALANX", "Frontal attacks (60°) deal x0.5 damage."),
            new Entry("MU_HeadCarapace", "Head Carapace", "buttonLabel", "Head Carapace", "Alien head is plated with carapace: +12 head armor."),
            new Entry("MU_AcidSpitter", "Acid Spitter", "buttonLabel", "Acid Spitter", "Alien shots are more accurate (spread x0.8) and 50% apply Acid."),
            new Entry("MU_LeapLegs", "Leap Legs", "buttonLabel", "Leap Legs", "Alien move cost x0.65 (much longer reach)."),
            new Entry("MU_BlastPlating", "Blast Plating", "buttonLabel", "Blast Plating", "Blast damage to aliens x0.5, +3 armor on all parts."),
            new Entry("MU_FireGland", "Fire Gland", "buttonLabel", "Fire Gland", "Fire and burn damage to aliens x0.3."),
            new Entry("PK_Quarterback", "Quarterback", "buttonLabel", "Quarterback", "Reliable thrower: +1 grenade at mission start."),
            new Entry("PK_Cautious", "Cautious", "buttonLabel", "Cautious", "Damage taken x0.85, damage dealt x0.9."),
            new Entry("PK_Reckless", "Reckless", "buttonLabel", "Reckless", "Damage dealt x1.2, damage taken x1.15."),
            new Entry("PK_EagleEye", "Eagle Eye", "buttonLabel", "Eagle Eye", "Bullet spread x0.85."),
            new Entry("PK_Steady", "Steady", "buttonLabel", "Steady", "Bullet spread x0.7 if not moved this turn."),
            new Entry("PK_Sprinter", "Sprinter", "buttonLabel", "Sprinter", "Move cost x0.85."),
            new Entry("PK_Brute", "Brute", "buttonLabel", "Brute", "+2 armor on all body parts."),
            new Entry("PK_FieldMedic", "Field Medic", "buttonLabel", "Field Medic", "+1 medkit at mission start."),
        };

        static Stage20cLocalizationSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !File.Exists(MarkerPath))
                {
                    Apply();
                }
            };
        }

        [MenuItem("Tools/Turn Based Tactics/Terjemahkan Data Skill (EN)")]
        private static void Apply()
        {
            int updated = 0;
            int missing = 0;
            for (int i = 0; i < Entries.Length; i++)
            {
                Entry entry = Entries[i];
                ScriptableObject asset = FindByFileName(entry.file);
                if (asset == null)
                {
                    missing++;
                    Debug.LogWarning($"[Stage20c] Aset {entry.file} tidak ditemukan.");
                    continue;
                }

                SerializedObject so = new SerializedObject(asset);
                SetString(so, "displayName", entry.displayName);
                SetString(so, entry.labelField, entry.label);
                if (entry.description != null)
                {
                    SetString(so, "description", entry.description);
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                updated++;
            }

            // Deskripsi kelas: "{role}: A, B, pasif C." → "passive".
            int classes = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:UnitClassDefinition"))
            {
                ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null)
                {
                    continue;
                }

                SerializedObject so = new SerializedObject(asset);
                SerializedProperty description = so.FindProperty("description");
                if (description != null && description.stringValue.Contains(" pasif "))
                {
                    description.stringValue = description.stringValue.Replace(" pasif ", " passive ");
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(asset);
                    classes++;
                }
            }

            AssetDatabase.SaveAssets();
            File.WriteAllText(MarkerPath, "Tahap 20c selesai.");
            Debug.Log($"[Stage20c] Selesai: {updated} aset diterjemahkan, {classes} deskripsi kelas, {missing} tidak ditemukan.");
        }

        private static ScriptableObject FindByFileName(string file)
        {
            foreach (string guid in AssetDatabase.FindAssets($"{file} t:ScriptableObject"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == file)
                {
                    return AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                }
            }

            return null;
        }

        private static void SetString(SerializedObject so, string property, string value)
        {
            SerializedProperty p = so.FindProperty(property);
            if (p != null && p.propertyType == SerializedPropertyType.String)
            {
                p.stringValue = value;
            }
        }
    }
}
