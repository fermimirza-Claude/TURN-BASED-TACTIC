using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Granat (ScriptableObject). Dilempar mengikuti parabola ke tile sasaran, meledak dengan damage area.
    ///
    /// Damage menurun linear dari pusat ke tepi:
    ///   d = jarak pusat ledakan ke badan target, t = d / radius (0..1)
    ///   damage = damageAtCenter * lerp(1, edgeDamageFraction, t)       (0 bila d > radius)
    /// Ledakan terhalang obstacle (Linecast pusat → badan): damage x coverDamageMultiplier.
    /// Ledakan mengenai SEMUA bagian tubuh (limbDamageFraction dari damage per bagian), ciri khas Phoenix Point:
    /// granat efektif menghancurkan tangan/kaki musuh yang bersembunyi.
    /// </summary>
    [CreateAssetMenu(fileName = "ID_Grenade", menuName = "Turn Based Tactics/Items/Grenade")]
    public class GrenadeDefinition : ItemDefinition
    {
        [Header("Ledakan")]
        [SerializeField, Min(0)] private int damageAtCenter = 40;

        [Tooltip("Radius ledakan (meter). 3 m = tile sasaran + tile tetangga (1 tile = 2 m).")]
        [SerializeField, Min(0.1f)] private float blastRadius = 3f;

        [Tooltip("Fraksi damage di tepi radius (0..1).")]
        [SerializeField, Range(0f, 1f)] private float edgeDamageFraction = 0.5f;

        [Tooltip("Damage ke tiap bagian tubuh = damage unit x fraksi ini.")]
        [SerializeField, Range(0f, 1f)] private float limbDamageFraction = 0.35f;

        [Tooltip("Pengali damage bila ada obstacle di antara pusat ledakan dan badan target.")]
        [SerializeField, Range(0f, 1f)] private float coverDamageMultiplier = 0.25f;

        [Header("Lemparan")]
        [Tooltip("Waktu terbang granat (detik).")]
        [SerializeField, Min(0.1f)] private float flightTime = 0.8f;

        [Tooltip("Tinggi puncak parabola minimum (meter).")]
        [SerializeField, Min(0f)] private float minArcHeight = 2f;

        [Tooltip("Tambahan tinggi puncak per meter jarak lempar.")]
        [SerializeField, Min(0f)] private float arcHeightPerMeter = 0.3f;

        public int DamageAtCenter => damageAtCenter;
        public float BlastRadius => blastRadius;
        public float LimbDamageFraction => limbDamageFraction;
        public float CoverDamageMultiplier => coverDamageMultiplier;
        public float FlightTime => flightTime;

        public override ItemTargeting Targeting => ItemTargeting.GroundTile;
        public override string Summary => $"{damageAtCenter} dmg, radius {blastRadius:0.#} m";

        /// <summary>Damage (sebelum cover) pada jarak tertentu dari pusat ledakan.</summary>
        public int GetDamageAtDistance(float distance)
        {
            if (distance > blastRadius)
            {
                return 0;
            }

            float t = distance / blastRadius;
            return Mathf.RoundToInt(damageAtCenter * Mathf.Lerp(1f, edgeDamageFraction, t));
        }

        /// <summary>
        /// Titik parabola pada t (0..1). Posisi horizontal & vertikal dasar = lerp start→end, lalu ditambah
        /// "punuk" h * 4t(1-t): bernilai 0 di kedua ujung dan h tepat di tengah (t = 0.5).
        /// Tinggi puncak h tumbuh dengan jarak supaya lemparan jauh tidak terlihat datar.
        /// </summary>
        public Vector3 EvaluateArc(Vector3 start, Vector3 end, float t)
        {
            float distance = Vector3.Distance(new Vector3(start.x, 0f, start.z), new Vector3(end.x, 0f, end.z));
            float height = minArcHeight + distance * arcHeightPerMeter;
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y += height * 4f * t * (1f - t);
            return point;
        }
    }
}
