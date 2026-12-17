using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.AI;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Feedback;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.Units;
using Unity.Profiling;
using UnityEngine;

namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// Uji performa (Tahap 14): pertempuran 8 pemain vs 12 musuh, kedua pihak dimainkan AI, lalu mengukur
    /// waktu frame (rata-rata, p95, maks), alokasi GC per frame (ProfilerRecorder "GC Allocated In Frame"),
    /// dan jumlah batch render. Hasil → Console "[Perf] SELESAI" dan Logs/PerfTest.txt.
    ///
    /// Aktif HANYA bila menu "Uji Performa 8 vs 12" menulis permintaan di EditorPrefs; selain itu mematikan diri.
    /// Catatan: angka di Editor lebih berat daripada build (overhead Editor), jadi pakai sebagai pembanding
    /// relatif antar versi; target Android tetap diverifikasi dengan Profiler di perangkat.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class PerfTestRunner : MonoBehaviour, ISquadProvider
    {
        public const string RequestKey = "TBT_PerfTestRequest";

        [SerializeField] private UnitRegistry registry;
        [SerializeField] private EnemyAI enemyAITemplate;
        [SerializeField] private AIDifficultyDefinition playerProfile;
        [SerializeField, Range(1, 12)] private int playerCount = 8;
        [SerializeField, Range(0, 12)] private int enemyBaseCount = 6;
        [SerializeField, Range(0, 12)] private int enemyClassCount = 6;
        [SerializeField, Range(1f, 6f)] private float timeScale = 2f;
        [SerializeField, Min(1)] private int maxTurns = 6;
        [SerializeField, Min(10f)] private float maxSeconds = 150f;
        [SerializeField, Min(0)] private int warmupFrames = 30;
        [Tooltip("Matikan Debug.Log selama uji: log tempur per peluru mengalokasikan string + stack trace, " +
                 "yang di build rilis juga dimatikan. Tanpa ini angka GC didominasi logging, bukan gameplay.")]
        [SerializeField] private bool disableLogsDuringTest = true;

        private const int MaxSamples = 20000;

        public static bool IsRunning { get; private set; }

        private readonly float[] frameMs = new float[MaxSamples];
        private readonly long[] gcBytes = new long[MaxSamples];
        private int sampleCount;
        private int frameIndex;
        private long batchesTotal;
        private long batchesMax;
        private float startTime;
        private bool finished;
        private int autoPilotTurn = -1;
        private EnemyAI playerAI;
        private ProfilerRecorder gcRecorder;
        private ProfilerRecorder batchRecorder;
        private string composition = string.Empty;

        private void Awake()
        {
            IsRunning = false;
#if UNITY_EDITOR
            if (UnityEditor.EditorPrefs.GetInt(RequestKey, 0) > 0)
            {
                UnityEditor.EditorPrefs.SetInt(RequestKey, 0);
                IsRunning = true;
                SquadSpawner.Provider = this;
                GameFeelDirector.SuppressHitStop = true;
                return;
            }
#endif
            enabled = false;
        }

        public bool TrySpawn(SquadSpawner spawner, StringBuilder builder)
        {
            if (registry == null || registry.RecruitableClasses.Count == 0)
            {
                return false;
            }

            IReadOnlyList<UnitDefinition> pool = registry.RecruitableClasses;
            builder.Append("PERF P: ");
            for (int i = 0; i < playerCount; i++)
            {
                UnitDefinition definition = pool[i % pool.Count];
                spawner.SpawnUnit(definition, false, $"{definition.DisplayName}_P{i + 1}");
            }

            builder.Append(playerCount).Append(" | E: ");
            int number = 0;
            for (int i = 0; i < enemyBaseCount && registry.AlienBaseUnit != null; i++)
            {
                spawner.SpawnUnit(registry.AlienBaseUnit, true, $"{registry.AlienBaseUnit.DisplayName}_E{++number}");
            }

            for (int i = 0; i < enemyClassCount; i++)
            {
                UnitDefinition definition = pool[(i + 3) % pool.Count];
                spawner.SpawnUnit(definition, true, $"{definition.DisplayName}_E{++number}");
            }

            builder.Append(number);
            composition = builder.ToString();
            return true;
        }

        private void Start()
        {
            if (!IsRunning)
            {
                return;
            }

            gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            batchRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            startTime = Time.realtimeSinceStartup;

            playerAI = gameObject.AddComponent<EnemyAI>();
            LayerMask mask = enemyAITemplate != null ? enemyAITemplate.ProjectileMask : (LayerMask)((1 << 6) | (1 << 7) | (1 << 8));
            playerAI.Configure(false, false, playerProfile, null, mask, 0.1f);
            Time.timeScale = timeScale;

            TurnSystem.Instance.OnPhaseChanged += HandlePhase;
            TurnSystem.Instance.OnBattleEnded += HandleBattleEnded;
            Debug.Log($"[Perf] Uji performa dimulai: {composition} (log {(disableLogsDuringTest ? "dimatikan" : "aktif")} selama uji)");
            if (disableLogsDuringTest)
            {
                Debug.unityLogger.logEnabled = false;
            }
            if (TurnSystem.Instance.Phase == TurnPhase.Player)
            {
                StartCoroutine(PlayPlayerTurn());
            }
        }

        private void HandlePhase(TurnPhase phase)
        {
            if (phase == TurnPhase.Player && !finished)
            {
                if (TurnSystem.Instance.TurnNumber > maxTurns)
                {
                    Finish("batas giliran");
                    return;
                }

                StartCoroutine(PlayPlayerTurn());
            }
        }

        private void HandleBattleEnded(bool playerWon) => Finish(playerWon ? "pemain menang" : "musuh menang");

        private IEnumerator PlayPlayerTurn()
        {
            TurnSystem turns = TurnSystem.Instance;
            while (turns.IsResolvingPhaseStart)
            {
                yield return null;
            }

            if (turns.BattleEnded || turns.TurnNumber == autoPilotTurn || finished)
            {
                yield break;
            }

            autoPilotTurn = turns.TurnNumber;
            yield return null;
            yield return playerAI.RunPhase();
            if (!turns.BattleEnded && !finished)
            {
                turns.EndTurn();
            }
        }

        private void Update()
        {
            if (!IsRunning || finished)
            {
                return;
            }

            frameIndex++;
            if (frameIndex > warmupFrames && sampleCount < MaxSamples)
            {
                frameMs[sampleCount] = Time.unscaledDeltaTime * 1000f;
                gcBytes[sampleCount] = gcRecorder.Valid ? gcRecorder.LastValue : -1;
                sampleCount++;
                if (batchRecorder.Valid)
                {
                    long batches = batchRecorder.LastValue;
                    batchesTotal += batches;
                    batchesMax = Math.Max(batchesMax, batches);
                }
            }

            if (Time.realtimeSinceStartup - startTime > maxSeconds)
            {
                Finish("batas waktu");
            }
        }

        private void Finish(string reason)
        {
            if (finished)
            {
                return;
            }

            finished = true;
            Debug.unityLogger.logEnabled = true;
            StopAllCoroutines();
            Time.timeScale = 1f;

            float[] sorted = new float[sampleCount];
            Array.Copy(frameMs, sorted, sampleCount);
            Array.Sort(sorted);
            double sum = 0d;
            long gcTotal = 0;
            int gcFrames = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                sum += frameMs[i];
                if (gcBytes[i] > 0)
                {
                    gcTotal += gcBytes[i];
                    gcFrames++;
                }
            }

            float average = sampleCount > 0 ? (float)(sum / sampleCount) : 0f;
            float p95 = sampleCount > 0 ? sorted[Mathf.Clamp(Mathf.FloorToInt(sampleCount * 0.95f), 0, sampleCount - 1)] : 0f;
            float max = sampleCount > 0 ? sorted[sampleCount - 1] : 0f;
            int alive = 0;
            for (int i = 0; i < Unit.AllUnits.Count; i++)
            {
                if (!Unit.AllUnits[i].IsDead)
                {
                    alive++;
                }
            }

            StringBuilder report = new StringBuilder(512);
            report.Append("[Perf] SELESAI (").Append(reason).Append(") ").Append(composition).AppendLine();
            report.Append("Giliran: ").Append(TurnSystem.Instance != null ? TurnSystem.Instance.TurnNumber : 0)
                .Append(" · unit hidup: ").Append(alive).Append(" · frame diukur: ").Append(sampleCount).AppendLine();
            report.Append("Frame ms: rata ").Append(average.ToString("0.00")).Append(" (").Append((1000f / Mathf.Max(0.01f, average)).ToString("0")).Append(" fps)")
                .Append(" · p95 ").Append(p95.ToString("0.00")).Append(" · maks ").Append(max.ToString("0.00")).AppendLine();
            report.Append("GC: ").Append(gcRecorder.Valid ? $"{gcTotal / 1024f / Mathf.Max(1, sampleCount):0.00} KB/frame rata, {100f * gcFrames / Mathf.Max(1, sampleCount):0.0}% frame beralokasi, total {gcTotal / 1024f:0} KB" : "recorder tidak tersedia").AppendLine();
            report.Append("Batches: ").Append(batchRecorder.Valid && batchesMax > 0 ? $"rata {batchesTotal / sampleCount}, maks {batchesMax}" : "tidak tersedia di Editor (cek Stats/Frame Debugger)").AppendLine();
            report.Append("Log selama uji: ").Append(disableLogsDuringTest ? "dimatikan" : "aktif").AppendLine();
            report.Append("Skill/peristiwa: ").Append(AbilityStats.BuildReport().Replace('\n', ' ')).AppendLine();

            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/PerfTest.txt", report.ToString());
            Debug.Log(report.ToString());

            gcRecorder.Dispose();
            batchRecorder.Dispose();
            IsRunning = false;
            GameFeelDirector.SuppressHitStop = false;
            if (SquadSpawner.Provider == (ISquadProvider)this)
            {
                SquadSpawner.Provider = null;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private void OnDestroy()
        {
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged -= HandlePhase;
                TurnSystem.Instance.OnBattleEnded -= HandleBattleEnded;
            }

            if (IsRunning)
            {
                IsRunning = false;
                Debug.unityLogger.logEnabled = true;
                Time.timeScale = 1f;
                GameFeelDirector.SuppressHitStop = false;
                if (gcRecorder.Valid) gcRecorder.Dispose();
                if (batchRecorder.Valid) batchRecorder.Dispose();
            }
        }
    }
}
