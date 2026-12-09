namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// Tahap 20: satu saklar untuk semua label teks debug di dunia 3D (koordinat ubin, "OBSTACLE", "HALF COVER",
    /// "x/6 terlihat | Cover").
    ///
    /// Dua lapis:
    ///  1. Compile-time: hanya ada di Editor dan build Development (<c>UNITY_EDITOR || DEBUG</c>).
    ///     Catatan Unity 6.6: define <c>DEVELOPMENT_BUILD</c> sudah usang (memberi warning), dan build Development
    ///     otomatis mendefinisikan <c>DEBUG</c>, jadi hasilnya sama: build Release tidak berisi kode label sama sekali.
    ///  2. Runtime: walau ter-compile, label MATI secara default supaya screenshot/uji visual di Editor bersih.
    ///     Nyalakan lewat menu Tools > Turn Based Tactics > Label Debug Dunia (Nyala/Mati).
    /// </summary>
    public static class DebugWorldLabels
    {
        /// <summary>Kunci EditorPrefs untuk saklar menu (dibaca saat label akan dibuat).</summary>
        public const string EditorPrefsKey = "TBT_DebugWorldLabels";

#if UNITY_EDITOR || DEBUG
        public const bool Compiled = true;
#else
        public const bool Compiled = false;
#endif

        private static bool runtimeOverride;

        /// <summary>True bila label debug dunia boleh dibuat/ditampilkan saat ini.</summary>
        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetBool(EditorPrefsKey, false) || runtimeOverride;
#elif DEBUG
                return runtimeOverride;
#else
                return false;
#endif
            }
        }

        /// <summary>Build Development: nyalakan dari kode/konsol debug bila perlu (Release: diabaikan).</summary>
        public static void SetRuntimeOverride(bool enabled)
        {
            runtimeOverride = Compiled && enabled;
        }
    }
}
