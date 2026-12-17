using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>
    /// Profil kesulitan AI (ScriptableObject): seberapa akurat AI menembak dan bagaimana ia memilih target.
    /// Satu asset per tingkat kesulitan (Mudah/Normal/Sulit) supaya balancing cukup di Inspector.
    /// Buat lewat: Create > Turn Based Tactics > AI Difficulty.
    ///
    /// Akurasi AI dibentuk dua lapis (keduanya memakai balistik nyata, bukan persentase hit):
    ///   1. Pengali spread  : kerucut sebaran senjata diperlebar (tangan "kurang stabil").
    ///   2. Aim error       : titik bidik digeser acak dalam lingkaran radius X meter di bidang tegak lurus
    ///                        arah tembak (AI tidak selalu membidik tepat di tengah badan, mirip jari manusia).
    /// Pengali spread efeknya tumbuh dengan jarak (sudut), aim error konstan dalam meter: kombinasi keduanya
    /// membuat AI cukup akurat di jarak dekat tapi jauh lebih sering meleset di jarak jauh.
    /// </summary>
    [CreateAssetMenu(fileName = "AID_Normal", menuName = "Turn Based Tactics/AI Difficulty")]
    public class AIDifficultyDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Normal";

        [Header("Akurasi")]
        [Tooltip("Pengali spread senjata saat AI menembak di gilirannya (1 = seakurat bidikan pemain).")]
        [SerializeField, Min(0.5f)] private float aimSpreadMultiplier = 1.5f;

        [Tooltip("Radius geseran acak titik bidik (meter). 0 = selalu tepat di tengah badan.")]
        [SerializeField, Min(0f)] private float aimErrorRadius = 0.4f;

        [Tooltip("Pengali spread untuk tembakan reaksi Overwatch AI (tembakan cepat = kurang akurat).")]
        [SerializeField, Min(0.5f)] private float overwatchSpreadMultiplier = 1.75f;

        [Header("Pemilihan Target")]
        [Tooltip("Penalti skor target yang sudah ditembak unit lain di fase ini (0..1). " +
                 "Tinggi = AI menyebar tembakan (lebih ramah), 0 = fokus satu target (lebih mematikan).")]
        [SerializeField, Range(0f, 1f)] private float focusFirePenalty = 0.35f;

        public string DisplayName => displayName;
        public float AimSpreadMultiplier => aimSpreadMultiplier;
        public float AimErrorRadius => aimErrorRadius;
        public float OverwatchSpreadMultiplier => overwatchSpreadMultiplier;
        public float FocusFirePenalty => focusFirePenalty;

        /// <summary>
        /// Geser titik bidik secara acak di bidang yang tegak lurus arah tembak.
        /// Basis bidang: right = up x dir, up' = dir x right (ortonormal), lalu offset = insideUnitCircle * radius.
        /// Random.insideUnitCircle seragam per luas, jadi peluang geseran besar = kecil-besar sama rata per area.
        /// Tanpa alokasi (semua struct).
        /// </summary>
        public Vector3 ApplyAimError(Vector3 aimPoint, Vector3 shooterPosition)
        {
            if (aimErrorRadius <= 0f)
            {
                return aimPoint;
            }

            Vector3 direction = aimPoint - shooterPosition;
            if (direction.sqrMagnitude < 0.0001f)
            {
                return aimPoint;
            }

            direction.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            if (right.sqrMagnitude < 0.0001f)
            {
                right = Vector3.right; // menembak lurus ke atas/bawah: basis apa saja cukup
            }

            right.Normalize();
            Vector3 up = Vector3.Cross(direction, right);
            Vector2 offset = Random.insideUnitCircle * aimErrorRadius;
            return aimPoint + right * offset.x + up * offset.y;
        }
    }
}
