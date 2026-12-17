using TurnBasedTactics.Abilities;
using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Palet warna satu tekstur (atlas 256x256) untuk SEMUA unit: 16 baris x 16 kolom sel 16x16 px.
    ///   - Baris  = varian warna (0 = alien, 1..10 = kelas prajurit sesuai urutan classOrder, 15 = netral).
    ///   - Kolom  = "slot" warna yang sama di semua baris (0 kulit, 1 kain utama, 2 kain kedua, 3 pelat armor,
    ///              4 logam, 5 kulit/strap, 6 visor/emisif, 7 aksen tim, 8-15 bebas).
    /// Di Blender, UV setiap face diletakkan di tengah sel kolom yang diinginkan pada BARIS 0 (pojok bawah
    /// atlas, ruang UV 0..1/16). Saat runtime controller menggeser UV ke baris kelas lewat MaterialPropertyBlock
    /// (_MainTex_ST / _BaseMap_ST). Hasilnya: satu Material + satu tekstur untuk semua kelas → SRP/dynamic batching
    /// tetap jalan dan VRAM cuma ±256 KB.
    /// </summary>
    [CreateAssetMenu(menuName = "Turn Based Tactics/Visuals/Class Palette", fileName = "PAL_Units")]
    public class ClassPalette : ScriptableObject
    {
        public const int Rows = 16;
        public const int AlienRow = 0;
        public const int NeutralRow = 15;

        [Tooltip("Atlas palet 256x256 (Filter Point, tanpa mipmap). Dibuat otomatis oleh Setup Tahap 17.")]
        [SerializeField] private Texture2D atlas;

        [Tooltip("true = MaterialPropertyBlock (Built-in tanpa SRP Batcher). false = material varian per baris (disarankan untuk URP).")]
        [SerializeField] private bool usePropertyBlock;

        [Tooltip("Urutan kelas → baris 1..N. Kelas yang tidak terdaftar memakai baris netral.")]
        [SerializeField] private UnitClassDefinition[] classOrder = new UnitClassDefinition[0];

        public Texture2D Atlas => atlas;
        public bool UsePropertyBlock => usePropertyBlock;

        public void Configure(Texture2D paletteAtlas, UnitClassDefinition[] order)
        {
            atlas = paletteAtlas;
            classOrder = order;
        }

        /// <summary>Baris palet untuk kelas & pihak. Alien selalu baris 0 (mutasi diberi aksen lewat kolom 7).</summary>
        public int GetRow(UnitClassDefinition unitClass, bool enemy)
        {
            if (enemy && unitClass == null)
            {
                return AlienRow;
            }

            for (int i = 0; i < classOrder.Length; i++)
            {
                if (classOrder[i] == unitClass)
                {
                    return Mathf.Min(i + 1, Rows - 2);
                }
            }

            return NeutralRow;
        }

        /// <summary>
        /// Nilai _MainTex_ST untuk baris tertentu dari tiling/offset bawaan material (baris 0):
        /// skala & offset X dipertahankan, offset Y digeser baris / jumlah baris. Vector4 = (scaleX, scaleY, offsetX, offsetY).
        /// </summary>
        public static Vector4 RowScaleOffset(Vector4 baseScaleOffset, int row)
        {
            return new Vector4(baseScaleOffset.x, baseScaleOffset.y, baseScaleOffset.z, baseScaleOffset.w + row / (float)Rows);
        }
    }
}
