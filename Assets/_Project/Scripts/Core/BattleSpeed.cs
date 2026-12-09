using System;
using UnityEngine;

namespace TurnBasedTactics.Core
{
    /// <summary>
    /// Kecepatan animasi pertempuran 1x/2x (Tahap 15), disimpan di PlayerPrefs supaya pilihan pemain bertahan.
    /// Diterapkan lewat Time.timeScale: gerak unit, peluru, AI musuh, dan jeda giliran ikut cepat, sedangkan kamera,
    /// UI, dan angka melayang memakai waktu unscaled sehingga tetap nyaman dibaca.
    /// ExternalControl = sistem lain (auto-pilot, simulasi, uji performa) sedang memegang timeScale → jangan diubah.
    /// </summary>
    public static class BattleSpeed
    {
        private const string PrefKey = "TBT_BattleSpeed";

        public static event Action<float> OnChanged;

        public static bool ExternalControl;

        private static float multiplier = -1f;

        public static float Multiplier
        {
            get
            {
                if (multiplier < 0f)
                {
                    multiplier = PlayerPrefs.GetFloat(PrefKey, 1f) >= 1.5f ? 2f : 1f;
                }

                return multiplier;
            }
        }

        public static void Toggle() => Set(Multiplier >= 1.5f ? 1f : 2f);

        public static void Set(float value)
        {
            multiplier = value >= 1.5f ? 2f : 1f;
            PlayerPrefs.SetFloat(PrefKey, multiplier);
            PlayerPrefs.Save();
            Apply();
            OnChanged?.Invoke(multiplier);
        }

        /// <summary>Terapkan ke Time.timeScale (dipanggil saat toggle & tiap pergantian fase).</summary>
        public static void Apply()
        {
            if (!ExternalControl)
            {
                Time.timeScale = Multiplier;
            }
        }

        /// <summary>Kembalikan timeScale normal saat scene pertempuran ditutup.</summary>
        public static void Reset()
        {
            if (!ExternalControl)
            {
                Time.timeScale = 1f;
            }
        }
    }
}
