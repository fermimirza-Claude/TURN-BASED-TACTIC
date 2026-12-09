using UnityEngine;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Potongan peta buatan tangan (10x10 atau 12x12 tile) yang dirangkai MapGenerator menjadi peta 30x30..48x48.
    /// Layout ditulis sebagai teks, baris pertama = z tertinggi (utara), kolom = x:
    ///   '.' lantai   'h' half cover   'F' full cover   'b' barel   'n' sarang alien   '#' batu (tak bisa lewat)
    ///   'P' spawn pemain   'E' spawn musuh   'O' objektif (semuanya lantai + penanda zona)
    /// Pertahankan tepi chunk sebagian besar '.' supaya chunk tetangga tersambung setelah diputar acak.
    /// </summary>
    [CreateAssetMenu(menuName = "Turn Based Tactics/Map/Map Chunk", fileName = "CHK_New")]
    public class MapChunkDefinition : ScriptableObject
    {
        [SerializeField] private ChunkType chunkType = ChunkType.TacticalFiller;
        [Tooltip("Bobot peluang terpilih di antara chunk bertipe & ukuran sama.")]
        [SerializeField, Min(0.01f)] private float weight = 1f;
        [Tooltip("Baris layout (semua panjangnya sama = ukuran chunk). Baris 0 = sisi utara (z tertinggi).")]
        [SerializeField, TextArea(1, 1)] private string[] rows = new string[0];

        public ChunkType ChunkType => chunkType;
        public float Weight => weight;
        public int Size => rows != null ? rows.Length : 0;

        public void Configure(ChunkType type, float chunkWeight, string[] layoutRows)
        {
            chunkType = type;
            weight = chunkWeight;
            rows = layoutRows;
        }

        /// <summary>Karakter di koordinat lokal (x ke timur, z ke utara) sebelum rotasi.</summary>
        public char GetChar(int x, int z)
        {
            int size = Size;
            string row = rows[size - 1 - z];
            return x < row.Length ? row[x] : '.';
        }

        /// <summary>Validasi bentuk: persegi dan ukuran 10..12.</summary>
        public bool IsValid(out string error)
        {
            int size = Size;
            if (size < 6 || size > 16)
            {
                error = $"ukuran {size} di luar 6..16";
                return false;
            }

            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] == null || rows[i].Length != size)
                {
                    error = $"baris {i} panjangnya {(rows[i] == null ? 0 : rows[i].Length)}, harus {size}";
                    return false;
                }
            }

            error = null;
            return true;
        }
    }
}
