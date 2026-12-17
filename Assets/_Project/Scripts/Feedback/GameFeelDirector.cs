using System.Collections;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.WorldObjects;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Feedback
{
    /// <summary>
    /// Pusat "game feel" pertempuran (Tahap 14). Hanya MENDENGAR event gameplay statis (damage, limb, armor,
    /// ledakan, kematian) lalu memicu umpan balik: screen shake, hit-stop, dan angka melayang berwarna.
    /// Gameplay tidak tahu komponen ini ada (event-driven, bisa dicabut tanpa mengubah logika tempur).
    ///
    /// Warna angka: merah = damage HP, kuning = armor terkikis, magenta besar = bagian tubuh hancur,
    /// abu-abu = ditahan armor, hijau = pulih, krem = damage ke cover/barel.
    /// String angka di-cache (0..299) supaya event damage tidak mengalokasikan string baru.
    /// </summary>
    public class GameFeelDirector : MonoBehaviour
    {
        [SerializeField] private GameFeelConfig config;
        [SerializeField] private CameraController cameraController;
        [SerializeField] private FloatingTextPool floatingText;

        private const int CachedNumbers = 300;
        private static string[] damageStrings;
        private static string[] healStrings;
        private static string[] shredStrings;
        private static string[] limbBreakStrings;

        private WaitForSecondsRealtime hitStopWait;
        private float lastHitStopTime = -10f;
        private bool hitStopActive;

        /// <summary>Simulasi/uji performa mematikan hit-stop (waktu dipercepat).</summary>
        public static bool SuppressHitStop;

        public void Initialize(GameFeelConfig feelConfig, CameraController controller, FloatingTextPool pool)
        {
            config = feelConfig;
            cameraController = controller;
            floatingText = pool;
        }

        private void Awake()
        {
            BuildStringCache();
            if (cameraController == null)
            {
                cameraController = FindAnyObjectByType<CameraController>();
            }

            if (floatingText == null)
            {
                floatingText = FindAnyObjectByType<FloatingTextPool>();
            }

            hitStopWait = new WaitForSecondsRealtime(config != null ? config.hitStopDuration : 0.08f);
        }

        private static void BuildStringCache()
        {
            if (damageStrings != null)
            {
                return;
            }

            damageStrings = new string[CachedNumbers];
            healStrings = new string[CachedNumbers];
            shredStrings = new string[CachedNumbers];
            for (int i = 0; i < CachedNumbers; i++)
            {
                damageStrings[i] = i.ToString();
                healStrings[i] = "+" + i;
                shredStrings[i] = "-" + i + " ARMOR";
            }

            limbBreakStrings = new string[BodyPartTypes.Count];
            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                limbBreakStrings[i] = BodyPartTypes.DisplayName((BodyPartType)i).ToUpperInvariant() + " BROKEN!";
            }
        }

        private static string Number(string[] cache, int value, string prefix = "") =>
            value >= 0 && value < CachedNumbers ? cache[value] : prefix + value;

        private void OnEnable()
        {
            Unit.OnAnyUnitDamaged += HandleUnitDamaged;
            Unit.OnAnyUnitHealed += HandleUnitHealed;
            Unit.OnAnyUnitDied += HandleUnitDied;
            UnitLimbs.OnAnyLimbDisabled += HandleLimbDisabled;
            UnitLimbs.OnAnyArmorShredded += HandleArmorShredded;
            UnitLimbs.OnAnyDamageBlocked += HandleDamageBlocked;
            UnitLimbs.OnAnyPartHit += HandlePartHit;
            Explosion.OnAnyExplosion += HandleExplosion;
            DestructibleCover.OnAnyEnvironmentDamaged += HandleEnvironmentDamaged;
            TurnBasedTactics.Boss.BossAnatomy.OnAnyLimbDestroyed += HandleBossLimbDestroyed;
            TurnBasedTactics.Boss.BossAnatomy.OnMinionsSpawned += HandleBossMinions;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDamaged -= HandleUnitDamaged;
            Unit.OnAnyUnitHealed -= HandleUnitHealed;
            Unit.OnAnyUnitDied -= HandleUnitDied;
            UnitLimbs.OnAnyLimbDisabled -= HandleLimbDisabled;
            UnitLimbs.OnAnyArmorShredded -= HandleArmorShredded;
            UnitLimbs.OnAnyDamageBlocked -= HandleDamageBlocked;
            UnitLimbs.OnAnyPartHit -= HandlePartHit;
            Explosion.OnAnyExplosion -= HandleExplosion;
            DestructibleCover.OnAnyEnvironmentDamaged -= HandleEnvironmentDamaged;
            TurnBasedTactics.Boss.BossAnatomy.OnAnyLimbDestroyed -= HandleBossLimbDestroyed;
            TurnBasedTactics.Boss.BossAnatomy.OnMinionsSpawned -= HandleBossMinions;

            if (hitStopActive)
            {
                // Jangan tinggalkan game dalam keadaan "membeku" bila scene ditutup saat hit-stop.
                Time.timeScale = 1f;
                hitStopActive = false;
            }
        }

        // ------------------------------------------------------------------
        // Handler event
        // ------------------------------------------------------------------

        private void HandleUnitDamaged(Unit unit, DamageInfo info)
        {
            ShowText(Head(unit), Number(damageStrings, info.Amount), config.hpDamageColor, info.Amount >= config.heavyHitThreshold ? 1.15f : 0.9f);
            if (info.Amount >= config.heavyHitThreshold)
            {
                Shake(config.heavyHitShake);
            }
        }

        private void HandleUnitHealed(Unit unit, int amount)
        {
            if (amount > 0)
            {
                ShowText(Head(unit), Number(healStrings, amount, "+"), config.healColor, 1f);
            }
        }

        private void HandleUnitDied(Unit unit)
        {
            ShowText(Head(unit) + Vector3.up * 0.4f, "DOWN", config.limbBreakColor, 1.3f);
            Shake(config.killShake);
            HitStop();
        }

        private void HandleLimbDisabled(UnitLimbs limbs, BodyPartType type)
        {
            if (limbs.Unit == null || limbs.Unit.IsDead)
            {
                return;
            }

            ShowText(Head(limbs.Unit) + Vector3.up * 0.35f, limbBreakStrings[(int)type], config.limbBreakColor, 1.35f);
            Shake(config.limbBreakShake);
            HitStop();
        }

        private void HandleArmorShredded(UnitLimbs limbs, BodyPartType type, int amount)
        {
            if (limbs.Unit != null && amount > 0)
            {
                ShowText(Head(limbs.Unit) + Vector3.up * 0.2f, Number(shredStrings, amount, "-"), config.armorShredColor, 0.85f);
            }
        }

        private void HandleDamageBlocked(UnitLimbs limbs, BodyPartType type)
        {
            if (limbs.Unit != null)
            {
                ShowText(Head(limbs.Unit), "BLOCKED", config.blockedColor, 0.75f);
            }
        }

        private void HandlePartHit(UnitLimbs limbs, BodyPartType type, DamageInfo info)
        {
            // Headshot dari penyerang = "crit": jeda singkat menekankan tembakan yang presisi (free-aim).
            if (type == BodyPartType.Head && info.Attacker != null)
            {
                HitStop();
            }
        }

        /// <summary>Organ boss hancur: nama organ melayang + shake + hit-stop (momen besar, layak ditekankan).</summary>
        private void HandleBossLimbDestroyed(TurnBasedTactics.Boss.BossAnatomy boss, int index)
        {
            if (boss.Unit == null || boss.Unit.IsDead)
            {
                return;
            }

            // String nama organ sudah ada di asset (tanpa alokasi baru); "HANCUR" digabung sekali per organ (jarang).
            ShowText(Head(boss.Unit) + Vector3.up * 0.8f, boss.GetLimbName(index).ToUpperInvariant() + " BROKEN!", config.limbBreakColor, 1.5f);
            Shake(config.limbBreakShake);
            HitStop();
        }

        private void HandleBossMinions(TurnBasedTactics.Boss.BossAnatomy boss, int count)
        {
            ShowText(Head(boss.Unit) + Vector3.up * 0.8f, "EGG HATCHED!", config.armorShredColor, 1.3f);
            Shake(config.explosionShake);
        }

        private void HandleExplosion(Vector3 center, float radius)
        {
            Shake(config.explosionShake);
        }

        private void HandleEnvironmentDamaged(Vector3 position, int amount, bool destroyed)
        {
            ShowText(position, Number(damageStrings, amount), config.environmentColor, 0.8f);
            if (destroyed)
            {
                ShowText(position + Vector3.up * 0.3f, "COVER BROKEN!", config.limbBreakColor, 1f);
                Shake(config.limbBreakShake);
            }
        }

        // ------------------------------------------------------------------
        // Efek
        // ------------------------------------------------------------------

        private static Vector3 Head(Unit unit) => unit.transform.position + Vector3.up * 2.3f;

        private void ShowText(Vector3 position, string message, Color color, float scale)
        {
            if (floatingText != null)
            {
                floatingText.Show(position, message, color, scale);
            }
        }

        private void Shake(Vector2 amplitudeDuration)
        {
            if (cameraController != null)
            {
                cameraController.AddShake(amplitudeDuration.x, amplitudeDuration.y);
            }
        }

        private void HitStop()
        {
            if (config == null || !config.hitStopEnabled || hitStopActive || SuppressHitStop || AutoBattleSimulator.IsRunning ||
                Time.unscaledTime - lastHitStopTime < config.hitStopCooldown || Time.timeScale <= 0f)
            {
                return;
            }

            StartCoroutine(HitStopRoutine());
        }

        /// <summary>
        /// Perlambat waktu sejenak lalu kembalikan ke skala SEBELUMNYA (bukan 1), supaya cocok dengan mode
        /// kecepatan 2x / auto-pilot. Bila sistem lain mengubah timeScale selama hit-stop, nilainya dihormati.
        /// </summary>
        private IEnumerator HitStopRoutine()
        {
            hitStopActive = true;
            lastHitStopTime = Time.unscaledTime;
            float previous = Time.timeScale;
            float slowed = previous * config.hitStopTimeScale;
            Time.timeScale = slowed;
            yield return hitStopWait;
            if (Mathf.Approximately(Time.timeScale, slowed))
            {
                Time.timeScale = previous;
            }

            hitStopActive = false;
        }
    }
}
