using UnityEngine;

namespace TurnBasedTactics.Feedback
{
    /// <summary>
    /// Semua angka "game feel" (Tahap 14) di satu ScriptableObject supaya bisa di-tuning tanpa kode:
    /// kekuatan screen shake per kejadian, hit-stop, dan warna/ukuran angka damage melayang.
    /// Buat lewat: Create > Turn Based Tactics > Feedback > Game Feel Config.
    /// </summary>
    [CreateAssetMenu(fileName = "GameFeelConfig", menuName = "Turn Based Tactics/Feedback/Game Feel Config")]
    public class GameFeelConfig : ScriptableObject
    {
        [Header("Screen shake (amplitudo meter, durasi detik)")]
        public Vector2 explosionShake = new Vector2(0.28f, 0.4f);
        public Vector2 killShake = new Vector2(0.12f, 0.25f);
        public Vector2 limbBreakShake = new Vector2(0.1f, 0.2f);
        public Vector2 heavyHitShake = new Vector2(0.05f, 0.15f);
        [Tooltip("Damage satu kena yang dianggap 'berat' (shake kecil).")]
        public int heavyHitThreshold = 20;

        [Header("Hit-stop (crit: headshot, limb hancur, kill)")]
        public bool hitStopEnabled = true;
        [Tooltip("Durasi hit-stop (detik waktu nyata).")]
        [Range(0f, 0.3f)] public float hitStopDuration = 0.08f;
        [Tooltip("Skala waktu selama hit-stop (relatif terhadap skala saat itu).")]
        [Range(0f, 1f)] public float hitStopTimeScale = 0.05f;
        [Tooltip("Jeda minimum antar hit-stop supaya burst tidak terasa tersendat.")]
        [Range(0f, 1f)] public float hitStopCooldown = 0.25f;

        [Header("Angka melayang")]
        [Range(8, 64)] public int poolSize = 24;
        public float riseSpeed = 1.2f;
        public float lifetime = 1.1f;
        public float characterSize = 0.06f;
        public Color hpDamageColor = new Color(1f, 0.25f, 0.2f, 1f);
        public Color limbBreakColor = new Color(1f, 0.1f, 0.35f, 1f);
        public Color armorShredColor = new Color(1f, 0.85f, 0.15f, 1f);
        public Color blockedColor = new Color(0.75f, 0.8f, 0.85f, 1f);
        public Color healColor = new Color(0.35f, 1f, 0.45f, 1f);
        public Color environmentColor = new Color(0.85f, 0.75f, 0.6f, 1f);
    }
}
