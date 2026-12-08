using System.Collections;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.AI;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// Alat balancing (Editor): memainkan banyak pertempuran otomatis AI-vs-AI lalu mencetak win rate.
    /// Sisi pemain dikendalikan EnemyAI yang sama (controlsEnemies = false) dengan profil 'Player Profile'
    /// (akurasi setara pemain manusia yang membidik tengah badan). Proyektil, cover, LoS, limb, Overwatch
    /// semuanya sistem asli, jadi hasilnya mencerminkan game sebenarnya, bukan rumus terpisah.
    ///
    /// Cara pakai: Tools > Turn Based Tactics > Simulasi Balancing (20 pertempuran).
    /// Menu itu menyimpan jumlah pertempuran di EditorPrefs lalu masuk Play mode. Komponen ini aktif HANYA
    /// bila permintaan itu ada; di build / Play biasa ia mematikan diri (tidak ada biaya runtime).
    ///
    /// Statistik disimpan di field static: tetap hidup saat scene di-reload antar pertempuran (domain tidak
    /// di-reload oleh SceneManager.LoadScene), dan otomatis bersih saat Play mode berikutnya.
    /// </summary>
    public class AutoBattleSimulator : MonoBehaviour
    {
        public const string RequestKey = "TBT_AutoBattleRequest";

        [Tooltip("Template EnemyAI di scene (diambil kamera & projectile mask-nya).")]
        [SerializeField] private EnemyAI enemyAITemplate;

        [Tooltip("Profil akurasi sisi pemain saat simulasi.")]
        [SerializeField] private AIDifficultyDefinition playerProfile;

        [Tooltip("Batas giliran; lewat dari ini dihitung SERI (mis. kedua pihak saling Overwatch terus).")]
        [SerializeField, Min(1)] private int maxTurns = 20;

        [Tooltip("Percepatan waktu selama simulasi.")]
        [SerializeField, Range(1f, 20f)] private float timeScale = 6f;

        private static bool active;
        private static int battlesRequested;
        private static int battlesDone;
        private static int wins;
        private static int losses;
        private static int draws;
        private static int totalTurns;
        private static int totalPlayerSurvivors;
        private static int totalEnemySurvivors;
        private static int errorCount;
        private static string firstError = string.Empty;
        private static readonly StringBuilder report = new StringBuilder(2048);

        private EnemyAI playerAI;
        private int lastPlayedTurn = -1;
        private bool finishing;

        public static bool IsRunning => active;

        private void Awake()
        {
#if UNITY_EDITOR
            if (!active)
            {
                int requested = UnityEditor.EditorPrefs.GetInt(RequestKey, 0);
                if (requested > 0)
                {
                    UnityEditor.EditorPrefs.SetInt(RequestKey, 0);
                    active = true;
                    battlesRequested = requested;
                    battlesDone = wins = losses = draws = totalTurns = totalPlayerSurvivors = totalEnemySurvivors = 0;
                    errorCount = 0;
                    firstError = string.Empty;
                    report.Clear();
                    AbilityStats.Reset();

                    // Hitung error/exception selama simulasi: "semua skill bekerja tanpa bug" = 0 error.
                    Application.logMessageReceived -= HandleLog;
                    Application.logMessageReceived += HandleLog;
                }
            }
#endif
            if (!active)
            {
                enabled = false;
                return;
            }

            Time.timeScale = timeScale;
        }

        private void Start()
        {
            if (!active || enemyAITemplate == null || TurnSystem.Instance == null)
            {
                if (active)
                {
                    Debug.LogError("[Sim] EnemyAI template / TurnSystem tidak ada; simulasi dibatalkan.", this);
                    Stop();
                }

                return;
            }

            // "AI pemain": komponen EnemyAI kedua, tidak mendaftar ke TurnSystem (kita panggil RunPhase sendiri).
            playerAI = gameObject.AddComponent<EnemyAI>();
            playerAI.Configure(false, false, playerProfile, null, enemyAITemplate.ProjectileMask, 0.1f);

            TurnSystem.Instance.OnPhaseChanged += HandlePhaseChanged;
            TurnSystem.Instance.OnBattleEnded += HandleBattleEnded;

            if (TurnSystem.Instance.Phase == TurnPhase.Player && !TurnSystem.Instance.BattleEnded)
            {
                StartCoroutine(PlayPlayerTurn());
            }
        }

        private void OnDestroy()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged -= HandlePhaseChanged;
                TurnSystem.Instance.OnBattleEnded -= HandleBattleEnded;
            }
        }

        private void HandlePhaseChanged(TurnPhase phase)
        {
            if (phase == TurnPhase.Player && !finishing)
            {
                StartCoroutine(PlayPlayerTurn());
            }
        }

        private static void HandleLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                errorCount++;
                if (firstError.Length == 0)
                {
                    firstError = condition + "\n" + stackTrace;
                }
            }
        }

        private IEnumerator PlayPlayerTurn()
        {
            TurnSystem turns = TurnSystem.Instance;
            // Tunggu squad acak selesai dibuat & efek awal fase (burn, turret, dsb.) selesai diproses.
            while (!SquadSpawner.IsReady || turns.IsResolvingPhaseStart)
            {
                yield return null;
            }

            if (turns.TurnNumber == lastPlayedTurn)
            {
                yield break; // jaga-jaga event ganda
            }

            lastPlayedTurn = turns.TurnNumber;
            yield return null; // biar UnitActionSystem/HUD selesai memproses awal giliran

            if (turns.TurnNumber > maxTurns)
            {
                Record(null);
                yield break;
            }

            yield return playerAI.RunPhase();

            if (!turns.BattleEnded && !finishing)
            {
                turns.EndTurn();
            }
        }

        private void HandleBattleEnded(bool playerWon)
        {
            Record(playerWon);
        }

        /// <summary>Catat hasil satu pertempuran. null = seri (batas giliran).</summary>
        private void Record(bool? playerWon)
        {
            if (finishing)
            {
                return;
            }

            finishing = true;
            battlesDone++;
            int turnsPlayed = TurnSystem.Instance.TurnNumber;
            totalTurns += turnsPlayed;

            int playerAlive = 0;
            int playerHp = 0;
            int enemyAlive = 0;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                // Hitung prajurit saja (bukan turret/decoy), menurut faksi ASLI (korban Mind Control tetap faksinya).
                if (!units[i].IsSoldier)
                {
                    continue;
                }

                if (units[i].IsOriginallyEnemy)
                {
                    enemyAlive++;
                }
                else
                {
                    playerAlive++;
                    playerHp += units[i].HitPoints;
                }
            }

            totalPlayerSurvivors += playerAlive;
            totalEnemySurvivors += enemyAlive;

            string result = playerWon == null ? "SERI" : playerWon.Value ? "MENANG" : "KALAH";
            if (playerWon == null) draws++;
            else if (playerWon.Value) wins++;
            else losses++;

            string line = $"#{battlesDone}: {result} di giliran {turnsPlayed}, pemain hidup {playerAlive} (HP {playerHp}), musuh hidup {enemyAlive}  [{SquadSpawner.LastComposition}]";
            report.AppendLine(line);
            Debug.Log($"[Sim] {line}");
            StartCoroutine(NextBattle());
        }

        private IEnumerator NextBattle()
        {
            yield return new WaitForSecondsRealtime(0.3f);

            if (battlesDone >= battlesRequested)
            {
                float n = Mathf.Max(1, battlesDone);
                string summary = $"[Sim] SELESAI {battlesDone} pertempuran: MENANG {wins} ({wins / n:P0}), KALAH {losses} ({losses / n:P0}), " +
                          $"SERI {draws}. Rata-rata {totalTurns / n:0.0} giliran, pemain hidup {totalPlayerSurvivors / n:0.00}, " +
                          $"musuh hidup {totalEnemySurvivors / n:0.00}. ERROR {errorCount}.\n{report}\n{AbilityStats.BuildReport()}" +
                          (errorCount > 0 ? $"\nError pertama: {firstError}" : string.Empty);
                Debug.Log(summary);

                // Salinan ke file (Logs/SimReport.txt di root proyek) supaya laporan panjang mudah dibaca/diarsipkan.
                try
                {
                    string path = System.IO.Path.Combine(Application.dataPath, "..", "Logs", "SimReport.txt");
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    System.IO.File.WriteAllText(path, summary);
                }
                catch (System.Exception exception)
                {
                    Debug.LogWarning($"[Sim] Gagal menulis SimReport.txt: {exception.Message}");
                }
                Stop();
                yield break;
            }

            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private static void Stop()
        {
            active = false;
            Time.timeScale = 1f;
            Application.logMessageReceived -= HandleLog;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
