using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>Taktik pemain yang dilawan sebuah mutasi alien (dipakai AlienEvolutionManager untuk memilih).</summary>
    public enum PlayerTactic
    {
        Headshot = 0,
        LongRange = 1,
        ShortRange = 2,
        Explosive = 3,
        Fire = 4
    }

    /// <summary>
    /// Mutasi alien (Tahap 12) = pasif yang ditempel ke unit alien saat misi dibuat (UnitAbilities.AddPassive).
    /// Satu kelas data-driven untuk semua mutasi: armor tambahan, ketahanan per tipe damage, gerak lebih murah,
    /// akurasi, dan status saat mengenai target (mis. asam). Penanda visual kecil dibuat di bagian tubuh
    /// supaya pemain bisa "membaca" mutasi di medan tempur (pengganti model Blender di Tahap 17).
    /// </summary>
    [CreateAssetMenu(fileName = "MU_Mutation", menuName = "Turn Based Tactics/Abilities/Mutation")]
    public class MutationPassive : PassiveAbilityDefinition
    {
        [Header("Pemilihan")]
        [SerializeField] private PlayerTactic counters = PlayerTactic.Headshot;

        [Header("Efek")]
        [SerializeField] private BodyPartType armoredPart = BodyPartType.Head;
        [SerializeField, Min(0)] private int partArmorBonus;
        [SerializeField, Min(0)] private int allArmorBonus;
        [SerializeField, Min(0.1f)] private float moveCostMultiplier = 1f;
        [SerializeField, Min(0.05f)] private float spreadMultiplier = 1f;
        [SerializeField] private DamageTypeMask resistedTypes;
        [SerializeField, Range(0f, 1f)] private float resistedMultiplier = 1f;
        [SerializeField] private StatusEffectDefinition onHitStatus;
        [SerializeField, Range(0f, 1f)] private float onHitChance;

        [Header("Penanda visual")]
        [SerializeField] private BodyPartType markerPart = BodyPartType.Head;
        [SerializeField] private Vector3 markerOffset = new Vector3(0f, 0.95f, 0f);
        [SerializeField] private Vector3 markerScale = new Vector3(0.55f, 0.2f, 0.55f);

        public PlayerTactic Counters => counters;

        public override void OnBattleStart(UnitAbilities owner)
        {
            Unit unit = owner.Unit;
            UnitLimbs limbs = unit.Limbs;
            if (limbs != null)
            {
                if (partArmorBonus > 0)
                {
                    limbs.AddArmor(armoredPart, partArmorBonus);
                }

                if (allArmorBonus > 0)
                {
                    for (int i = 0; i < BodyPartTypes.Count; i++)
                    {
                        limbs.AddArmor((BodyPartType)i, allArmorBonus);
                    }
                }
            }

            CreateMarker(unit);
        }

        public override float GetMoveCostMultiplier(UnitAbilities owner) => moveCostMultiplier;

        public override float GetSpreadMultiplier(UnitAbilities owner) => spreadMultiplier;

        public override float GetIncomingDamageMultiplier(UnitAbilities owner, in DamageInfo info)
        {
            return (resistedTypes & DamageTypes.ToMask(info.Type)) != 0 ? resistedMultiplier : 1f;
        }

        public override void OnDealtDamage(UnitAbilities owner, Unit target, in DamageInfo info)
        {
            if (onHitStatus == null || target.Abilities == null || !DamageTypes.IsDirectAttack(info.Type) || Random.value > onHitChance)
            {
                return;
            }

            if (target.Abilities.ApplyStatus(onHitStatus, owner.Unit))
            {
                owner.ReportPassive(DisplayName, $"inflicts {onHitStatus.DisplayName} on {target.ClassName}");
            }
        }

        public override string GetStatusText(UnitAbilities owner) => DisplayName;

        private void CreateMarker(Unit unit)
        {
            // Primitive kecil tanpa collider (tidak boleh menghalangi raycast peluru/tap), material bersama per warna.
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = $"Mutation_{name}";
            Object.Destroy(marker.GetComponent<Collider>());
            marker.transform.SetParent(unit.transform, false);
            float side = markerPart == BodyPartType.LeftArm ? -1f : markerPart == BodyPartType.RightArm ? 1f : 0f;
            marker.transform.localPosition = markerOffset + new Vector3(side * 0.45f, 0f, 0f);
            marker.transform.localScale = markerScale;
            Renderer renderer = marker.GetComponent<Renderer>();
            renderer.sharedMaterial = UnitFactory.GetMaterial(Color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
