using System;
using System.Collections.Generic;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Seluruh state kampanye dalam satu objek [Serializable] → satu file JSON lokal.
    ///
    /// Kenapa plain class (bukan ScriptableObject) untuk state runtime: SO yang diubah saat Play di Editor ikut
    /// tersimpan ke asset (state "bocor" antar sesi), dan di build SO tidak bisa ditulis balik. Plain class +
    /// JsonUtility = cepat, tanpa alokasi refleksi berat, aman di Android. Data DESAIN (config, daftar kelas)
    /// tetap ScriptableObject.
    /// </summary>
    [Serializable]
    public class GameSessionData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public int seed;

        /// <summary>Waktu dunia dalam jam sejak kampanye dimulai (hari = jam / 24).</summary>
        public float worldHours;

        public TimeSpeed timeSpeed = TimeSpeed.Paused;
        public ResourceWallet resources = new ResourceWallet();
        public List<SoldierRecord> roster = new List<SoldierRecord>();
        public List<WorldNodeState> nodes = new List<WorldNodeState>();
        public int nextSoldierId = 1;

        /// <summary>Tingkat evolusi alien (naik seiring waktu & kemenangan alien). Dipakai Tahap 12.</summary>
        public int alienEvolutionLevel;
        public float evolutionProgress;

        // --- Evolusi adaptif (Tahap 12)
        public TacticProfile tacticProfile = new TacticProfile();
        public List<string> alienMutations = new List<string>();

        // --- Dropship
        public float dropshipX;
        public float dropshipY;
        public int dropshipTargetNodeId = -1;
        public List<int> dropshipSquad = new List<int>();

        // --- Misi
        /// <summary>Tahap 16: tutorial prolog sudah diselesaikan (tombol TUTORIAL berhenti berkedip).</summary>
        public bool tutorialDone;

        public bool hasPendingMission;
        public MissionRequest pendingMission = new MissionRequest();
        public bool hasMissionResult;
        public MissionResult missionResult = new MissionResult();

        // --- Markas & riset (Tahap 11 bagian 2)
        public List<FacilityState> facilities = new List<FacilityState>();
        public List<string> completedResearch = new List<string>();
        public string activeResearch = string.Empty;
        public float activeResearchHoursLeft;

        // --- Statistik
        public int havensLost;
        public int missionsWon;
        public int missionsLost;
        public List<string> eventLog = new List<string>();

        public int Day => 1 + (int)(worldHours / 24f);

        public FacilityState FindFacility(string key)
        {
            for (int i = 0; i < facilities.Count; i++)
            {
                if (facilities[i].key == key)
                {
                    return facilities[i];
                }
            }

            return null;
        }

        public int CountAliveSoldiers()
        {
            int count = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                if (!roster[i].isDead)
                {
                    count++;
                }
            }

            return count;
        }
        public int HourOfDay => (int)(worldHours % 24f);

        public WorldNodeState FindNode(int id)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].id == id)
                {
                    return nodes[i];
                }
            }

            return null;
        }

        public WorldNodeState FindBase()
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].type == WorldNodeType.PlayerBase)
                {
                    return nodes[i];
                }
            }

            return null;
        }

        public SoldierRecord FindSoldier(int id)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i].id == id)
                {
                    return roster[i];
                }
            }

            return null;
        }

        public int CountAvailableSoldiers()
        {
            int count = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i].IsAvailable)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Catat kejadian (maks 12 terakhir) untuk log di HUD.</summary>
        public void Log(string message)
        {
            eventLog.Add($"H{Day} {HourOfDay:00}:00  {message}");
            while (eventLog.Count > 12)
            {
                eventLog.RemoveAt(0);
            }
        }
    }
}
