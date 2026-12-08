using TurnBasedTactics.Grid;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Perhitungan cover berbasis grid (C# statis, tanpa state, tanpa alokasi).
    ///
    /// Cover sebuah tile ke arah tertentu = cover obstacle di tile tetangga pada arah itu.
    /// Cover terhadap penyerang = cover tertinggi dari sisi-sisi yang "menghadap" penyerang.
    /// </summary>
    public static class CoverSystem
    {
        /// <summary>Utara (+Z), Timur (+X), Selatan (-Z), Barat (-X).</summary>
        public static readonly GridPosition[] CardinalOffsets =
        {
            new GridPosition(0, 1),
            new GridPosition(1, 0),
            new GridPosition(0, -1),
            new GridPosition(-1, 0)
        };

        /// <summary>
        /// Ambang dot product agar sebuah sisi cover dianggap melindungi.
        /// dot(arahSisi, arahKePenyerang) = cos(sudut). 0.25 ≈ 75°: penyerang yang berada lebih dari ~75°
        /// dari arah tembok dianggap "flanking" sehingga tembok itu tidak dihitung.
        /// </summary>
        public const float FlankDotThreshold = 0.25f;

        /// <summary>Cover di sisi tile ke arah cardinal dirIndex (0..3).</summary>
        public static CoverType GetCoverInDirection(LevelGrid levelGrid, GridPosition tile, int dirIndex)
        {
            GridPosition neighbour = tile + CardinalOffsets[dirIndex];
            return levelGrid.TryGetGridObject(neighbour, out GridObject gridObject) ? gridObject.ObstacleCover : CoverType.None;
        }

        /// <summary>Cover terbaik yang dimiliki tile ke arah mana pun (untuk ikon "unit ini sedang berlindung").</summary>
        public static CoverType GetBestCover(LevelGrid levelGrid, GridPosition tile)
        {
            CoverType best = CoverType.None;
            for (int i = 0; i < CardinalOffsets.Length; i++)
            {
                CoverType cover = GetCoverInDirection(levelGrid, tile, i);
                if (cover > best)
                {
                    best = cover;
                }
            }

            return best;
        }

        /// <summary>
        /// Cover yang dinikmati defender terhadap serangan dari attackerWorldPosition.
        ///
        /// Matematika:
        ///   toAttacker = normalisasi(posisiPenyerang - posisiDefender) di bidang XZ.
        ///   Untuk tiap sisi cardinal d (vektor satuan), dot(d, toAttacker) = cos(sudut antara sisi dan penyerang).
        ///   dot &gt; ambang berarti tembok di sisi itu berada di antara defender dan penyerang.
        ///   Penyerang diagonal (45°) bisa terhalang dua sisi (dot ≈ 0.707 untuk keduanya), diambil yang tertinggi.
        /// </summary>
        public static CoverType GetCoverAgainst(LevelGrid levelGrid, GridPosition defender, Vector3 attackerWorldPosition)
        {
            Vector3 defenderWorld = levelGrid.GetWorldPosition(defender);
            Vector3 toAttacker = attackerWorldPosition - defenderWorld;
            toAttacker.y = 0f;

            if (toAttacker.sqrMagnitude < 0.0001f)
            {
                return CoverType.None;
            }

            toAttacker.Normalize();
            CoverType best = CoverType.None;

            for (int i = 0; i < CardinalOffsets.Length; i++)
            {
                GridPosition offset = CardinalOffsets[i];
                float dot = offset.x * toAttacker.x + offset.z * toAttacker.z;
                if (dot <= FlankDotThreshold)
                {
                    continue;
                }

                CoverType cover = GetCoverInDirection(levelGrid, defender, i);
                if (cover > best)
                {
                    best = cover;
                }
            }

            return best;
        }
    }
}
