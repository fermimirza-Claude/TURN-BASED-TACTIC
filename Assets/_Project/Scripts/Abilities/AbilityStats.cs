using System.Collections.Generic;
using System.Text;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Penghitung pemakaian skill/pasif/status untuk simulasi balancing (berapa kali tiap skill benar-benar terpakai).
    /// Static supaya bertahan saat scene di-reload antar pertempuran simulasi. Biaya: satu lookup Dictionary per
    /// pemakaian skill (event), bukan per frame.
    /// </summary>
    public static class AbilityStats
    {
        private static readonly Dictionary<string, int> counts = new Dictionary<string, int>(64);

        public static void Record(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            counts.TryGetValue(key, out int count);
            counts[key] = count + 1;
        }

        public static int Get(string key) => counts.TryGetValue(key, out int count) ? count : 0;

        public static void Reset() => counts.Clear();

        /// <summary>Laporan "nama: jumlah" diurutkan alfabet.</summary>
        public static string BuildReport()
        {
            List<string> keys = new List<string>(counts.Keys);
            keys.Sort();
            StringBuilder builder = new StringBuilder(1024);
            for (int i = 0; i < keys.Count; i++)
            {
                builder.Append(keys[i]).Append(": ").Append(counts[keys[i]]).AppendLine();
            }

            return builder.ToString();
        }
    }
}
