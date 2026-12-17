using System;
using System.Text;
using TurnBasedTactics.Abilities;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Evolusi alien adaptif (Tahap 12). Plain C#:
    ///   1. RecordMission: statistik taktik misi (headshot, jarak tembak, ledakan, api) dicampur ke profil
    ///      kampanye dengan rata-rata bergerak eksponensial  p' = p·(1-α) + x·α  (α = adaptRate).
    ///      Tiap misi juga menambah progres evolusi (alien belajar dari pertempuran).
    ///   2. ChooseMutation (dipanggil saat level evolusi naik): skor tiap mutasi = rasio taktik yang dilawannya
    ///      dikurangi ambang "normal"; mutasi belum dimiliki dengan skor tertinggi dipilih.
    ///      Contoh: headshot 45% (ambang 20%) → Karapas Kepala.
    /// </summary>
    public class AlienEvolutionManager
    {
        public event Action<MutationPassive, string> OnMutationGained;

        private const float AdaptRate = 0.4f;
        private const float LongRangeMeters = 11f; // ≥ 5.5 tile (cell 2 m)

        private readonly GameSessionData data;
        private readonly StrategyCatalog catalog;

        public AlienEvolutionManager(GameSessionData data, StrategyCatalog catalog)
        {
            this.data = data;
            this.catalog = catalog;
        }

        public static bool IsLongRange(float distanceMeters) => distanceMeters >= LongRangeMeters;

        /// <summary>Campur statistik misi ke profil. Mengembalikan ringkasan teks (untuk laporan misi).</summary>
        public string RecordMission(TacticStats stats)
        {
            if (stats == null)
            {
                return string.Empty;
            }

            TacticProfile profile = data.tacticProfile;
            float alpha = profile.missionsObserved == 0 ? 1f : AdaptRate; // misi pertama langsung jadi dasar

            if (stats.partHits > 0)
            {
                profile.headshotRatio = Mix(profile.headshotRatio, (float)stats.headHits / stats.partHits, alpha);
            }

            int rangedHits = stats.longRangeHits + stats.shortRangeHits;
            if (rangedHits > 0)
            {
                profile.longRangeRatio = Mix(profile.longRangeRatio, (float)stats.longRangeHits / rangedHits, alpha);
            }

            if (stats.totalDamage > 0)
            {
                profile.explosiveRatio = Mix(profile.explosiveRatio, (float)stats.explosiveDamage / stats.totalDamage, alpha);
                profile.fireRatio = Mix(profile.fireRatio, (float)stats.fireDamage / stats.totalDamage, alpha);
            }

            profile.missionsObserved++;
            return Describe(profile);
        }

        public static string Describe(TacticProfile profile)
        {
            return $"Headshot {profile.headshotRatio:P0} · jarak jauh {profile.longRangeRatio:P0} · ledakan {profile.explosiveRatio:P0} · api {profile.fireRatio:P0}";
        }

        /// <summary>Skor ancaman per taktik: rasio − ambang normal. &gt; 0 berarti pemain "berlebihan" di taktik itu.</summary>
        public float GetPressure(PlayerTactic tactic)
        {
            TacticProfile p = data.tacticProfile;
            switch (tactic)
            {
                case PlayerTactic.Headshot: return p.headshotRatio - 0.2f;
                case PlayerTactic.LongRange: return p.longRangeRatio - 0.55f;
                case PlayerTactic.ShortRange: return (1f - p.longRangeRatio) - 0.55f;
                case PlayerTactic.Explosive: return p.explosiveRatio - 0.15f;
                default: return p.fireRatio - 0.08f;
            }
        }

        /// <summary>Pilih & tambahkan satu mutasi baru (dipanggil saat level evolusi naik). Null bila semua sudah dimiliki.</summary>
        public MutationPassive ChooseMutation()
        {
            if (catalog == null || catalog.mutations == null)
            {
                return null;
            }

            MutationPassive best = null;
            float bestScore = float.MinValue;
            for (int i = 0; i < catalog.mutations.Length; i++)
            {
                MutationPassive mutation = catalog.mutations[i];
                if (mutation == null || data.alienMutations.Contains(mutation.name))
                {
                    continue;
                }

                float score = GetPressure(mutation.Counters);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = mutation;
                }
            }

            if (best == null)
            {
                return null;
            }

            data.alienMutations.Add(best.name);
            string reason = bestScore > 0f
                ? $"respon terhadap taktik {TacticName(best.Counters)} pemain"
                : "evolusi alami";
            data.Log($"Alien bermutasi: {best.DisplayName} ({reason}).");
            OnMutationGained?.Invoke(best, reason);
            return best;
        }

        public static string TacticName(PlayerTactic tactic)
        {
            switch (tactic)
            {
                case PlayerTactic.Headshot: return "headshot";
                case PlayerTactic.LongRange: return "tembak jarak jauh";
                case PlayerTactic.ShortRange: return "jarak dekat";
                case PlayerTactic.Explosive: return "ledakan";
                default: return "api";
            }
        }

        public string DescribeMutations()
        {
            if (data.alienMutations.Count == 0)
            {
                return "belum ada";
            }

            StringBuilder builder = new StringBuilder(64);
            for (int i = 0; i < data.alienMutations.Count; i++)
            {
                MutationPassive mutation = catalog != null ? catalog.FindMutation(data.alienMutations[i]) : null;
                builder.Append(i > 0 ? ", " : string.Empty).Append(mutation != null ? mutation.DisplayName : data.alienMutations[i]);
            }

            return builder.ToString();
        }

        private static float Mix(float current, float sample, float alpha) => Mathf.Lerp(current, Mathf.Clamp01(sample), alpha);
    }
}
