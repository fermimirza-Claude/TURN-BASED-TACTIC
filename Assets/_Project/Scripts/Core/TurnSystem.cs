using System;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Core
{
    /// <summary>
    /// Pengatur giliran sederhana. Tahap ini: hanya giliran pemain; "End Turn" mengisi ulang AP semua unit.
    /// Giliran musuh (AI) ditambahkan di tahap berikutnya lewat event OnTurnChanged.
    /// </summary>
    public class TurnSystem : MonoBehaviour
    {
        public static TurnSystem Instance { get; private set; }

        /// <summary>Parameter: nomor giliran baru.</summary>
        public event Action<int> OnTurnChanged;

        private int turnNumber = 1;

        public int TurnNumber => turnNumber;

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

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void EndTurn()
        {
            turnNumber++;

            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                units[i].ResetActionPoints();
            }

            Debug.Log($"[TurnSystem] Giliran {turnNumber} dimulai. AP semua unit diisi ulang.");
            OnTurnChanged?.Invoke(turnNumber);
        }
    }
}
