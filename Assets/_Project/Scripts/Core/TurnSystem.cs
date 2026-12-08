using System;
using System.Collections;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Core
{
    public enum TurnPhase
    {
        Player,
        Enemy
    }

    /// <summary>
    /// Pengatur giliran dua fase: Pemain lalu Musuh.
    ///   END TURN (pemain) → fase Musuh: AP musuh diisi ulang, ITurnPhaseRunner (AI) dijalankan sampai selesai
    ///   → giliran baru: nomor giliran +1, AP pemain diisi ulang, fase Pemain.
    /// Sistem lain cukup mendengar event (OnPhaseChanged / OnTurnChanged / OnBattleEnded).
    /// </summary>
    public class TurnSystem : MonoBehaviour
    {
        public static TurnSystem Instance { get; private set; }

        /// <summary>Parameter: nomor giliran baru (dipanggil saat fase Pemain dimulai, mulai giliran 2).</summary>
        public event Action<int> OnTurnChanged;

        /// <summary>Parameter: fase yang baru dimulai.</summary>
        public event Action<TurnPhase> OnPhaseChanged;

        /// <summary>Parameter: true = pemain menang.</summary>
        public event Action<bool> OnBattleEnded;

        [Tooltip("Jeda singkat sebelum musuh mulai bergerak (detik), supaya pemain sadar fase berganti.")]
        [SerializeField, Min(0f)] private float enemyPhaseIntroDelay = 0.6f;

        private int turnNumber = 1;
        private TurnPhase phase = TurnPhase.Player;
        private ITurnPhaseRunner enemyPhaseRunner;
        private bool battleEnded;

        public int TurnNumber => turnNumber;
        public TurnPhase Phase => phase;
        public bool IsPlayerPhase => phase == TurnPhase.Player && !battleEnded;
        public bool BattleEnded => battleEnded;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("Ada lebih dari satu TurnSystem di Scene.", this);
                Destroy(this);
                return;
            }

            Instance = this;
        }

        private void OnEnable()
        {
            Unit.OnAnyUnitDied += HandleAnyUnitDied;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitDied -= HandleAnyUnitDied;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>AI musuh mendaftarkan diri di sini.</summary>
        public void RegisterEnemyPhaseRunner(ITurnPhaseRunner runner)
        {
            enemyPhaseRunner = runner;
        }

        /// <summary>Dipanggil tombol END TURN. Hanya berlaku di fase Pemain.</summary>
        public void EndTurn()
        {
            if (!IsPlayerPhase)
            {
                return;
            }

            StartCoroutine(RunEnemyPhase());
        }

        private IEnumerator RunEnemyPhase()
        {
            phase = TurnPhase.Enemy;
            ResetActionPoints(true);
            Debug.Log($"[TurnSystem] Giliran {turnNumber}: fase MUSUH.");
            OnPhaseChanged?.Invoke(TurnPhase.Enemy);

            yield return new WaitForSeconds(enemyPhaseIntroDelay);

            if (enemyPhaseRunner != null && !battleEnded)
            {
                yield return enemyPhaseRunner.RunPhase();
            }

            if (battleEnded)
            {
                yield break;
            }

            turnNumber++;
            phase = TurnPhase.Player;
            ResetActionPoints(false);
            Debug.Log($"[TurnSystem] Giliran {turnNumber} dimulai: fase PEMAIN. AP unit pemain diisi ulang.");
            OnPhaseChanged?.Invoke(TurnPhase.Player);
            OnTurnChanged?.Invoke(turnNumber);
        }

        private static void ResetActionPoints(bool enemies)
        {
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].IsEnemy == enemies)
                {
                    units[i].ResetActionPoints();
                }
            }
        }

        /// <summary>Cek menang/kalah setiap ada unit mati.</summary>
        private void HandleAnyUnitDied(Unit deadUnit)
        {
            if (battleEnded)
            {
                return;
            }

            int players = 0;
            int enemies = 0;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                // Unit yang mati masih terdaftar saat event ini (dinonaktifkan setelahnya), jadi dilewati.
                if (units[i] == deadUnit || units[i].IsDead)
                {
                    continue;
                }

                if (units[i].IsEnemy) enemies++;
                else players++;
            }

            if (players == 0 || enemies == 0)
            {
                battleEnded = true;
                bool playerWon = enemies == 0;
                Debug.Log(playerWon ? "[TurnSystem] MENANG! Semua musuh tumbang." : "[TurnSystem] KALAH! Semua unit pemain tumbang.");
                OnBattleEnded?.Invoke(playerWon);
            }
        }
    }
}
