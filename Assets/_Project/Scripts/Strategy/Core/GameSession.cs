using System;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Pemegang state kampanye yang hidup lintas scene (static, bukan DontDestroyOnLoad GameObject):
    ///   Geoscape → (Current.pendingMission) → scene Battle → (Current.missionResult) → Geoscape.
    ///
    /// Kenapa static + JSON, bukan singleton MonoBehaviour DontDestroyOnLoad: tidak ada GameObject yang harus
    /// dijaga urutan inisialisasinya, dan state SELALU disimpan ke disk sebelum pindah scene. Jadi bila Android
    /// membunuh aplikasi saat di scene Battle, saat dibuka lagi kampanye dimuat dari file (misi pending tetap ada).
    ///
    /// Catatan Editor: "Enter Play Mode Options" (domain reload off) membuat static tidak di-reset;
    /// ResetStatics di bawah menangani itu.
    /// </summary>
    public static class GameSession
    {
        public static GameSessionData Current { get; private set; }

        /// <summary>Dipanggil setiap kampanye baru dimuat / dibuat.</summary>
        public static event Action<GameSessionData> OnSessionChanged;

        public static bool HasSession => Current != null;

        /// <summary>Muat dari disk bila ada; selain itu kembalikan false (pemanggil membuat kampanye baru).</summary>
        public static bool TryLoad()
        {
            GameSessionData data = SaveSystem.Load();
            if (data == null)
            {
                return false;
            }

            Set(data);
            return true;
        }

        /// <summary>Pastikan ada sesi: pakai yang di memori, lalu dari disk, lalu kampanye baru.</summary>
        public static GameSessionData EnsureSession(GeoscapeConfig config)
        {
            if (Current != null)
            {
                return Current;
            }

            if (!TryLoad())
            {
                Set(NewGameFactory.Create(config, Environment.TickCount));
                Save();
            }

            return Current;
        }

        public static void Set(GameSessionData data)
        {
            Current = data;
            OnSessionChanged?.Invoke(Current);
        }

        public static bool Save() => Current != null && SaveSystem.Save(Current);

        /// <summary>Hapus save & mulai kampanye baru.</summary>
        public static GameSessionData StartNewCampaign(GeoscapeConfig config, int seed)
        {
            SaveSystem.Delete();
            Set(NewGameFactory.Create(config, seed));
            Save();
            return Current;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
            OnSessionChanged = null;
        }
    }
}
