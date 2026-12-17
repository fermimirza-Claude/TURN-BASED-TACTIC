using UnityEngine;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Tema visual + kepadatan prop satu biome (Haven, Wasteland, Sarang Alien, Markas Pemain).
    /// Warna dipakai untuk primitive prototipe; slot prefab opsional diisi model Blender nanti
    /// (lihat Docs/BlenderToUnity_Guide.md bagian 7). Prefab hanya visual: collider/cover tetap dari primitive.
    /// </summary>
    [CreateAssetMenu(menuName = "Turn Based Tactics/Map/Biome Theme", fileName = "BIO_Wasteland")]
    public class BiomeThemeDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Wasteland";

        [Header("Warna (prototipe)")]
        [Tooltip("3 varian lantai (A/B/C) dipilih per tile dengan noise.")]
        [SerializeField] private Color[] floorColors = { new Color(0.55f, 0.5f, 0.42f), new Color(0.5f, 0.46f, 0.38f), new Color(0.6f, 0.55f, 0.45f) };
        [SerializeField] private Color halfCoverColor = new Color(0.45f, 0.42f, 0.38f);
        [SerializeField] private Color fullCoverColor = new Color(0.38f, 0.35f, 0.32f);
        [SerializeField] private Color blockedColor = new Color(0.3f, 0.28f, 0.26f);
        [SerializeField] private Color barrelColor = new Color(0.85f, 0.3f, 0.1f);
        [SerializeField] private Color nestColor = new Color(0.45f, 0.2f, 0.5f);
        [SerializeField] private Color groundColor = new Color(0.25f, 0.23f, 0.2f);

        [Header("Kepadatan")]
        [Tooltip("Peluang barel di layout tetap jadi barel (sisanya lantai).")]
        [SerializeField, Range(0f, 1f)] private float barrelKeepChance = 0.6f;
        [Tooltip("Peluang tile lantai biasa diberi sarang alien (biome Sarang).")]
        [SerializeField, Range(0f, 0.2f)] private float extraNestChance;
        [Tooltip("Peluang half cover diganti full cover (biome lebih tertutup).")]
        [SerializeField, Range(0f, 1f)] private float halfToFullChance;
        [SerializeField] private bool destructibleCover = true;

        [Header("Tahap 20: tekstur lantai")]
        [Tooltip("Tekstur detail grayscale tileable (256 px, dibuat Stage20VisualPassSetup). Dikalikan warna varian lantai.")]
        [SerializeField] private Texture2D floorDetail;
        [Tooltip("Satu ulangan tekstur menutup berapa tile (UV ruang dunia → tanpa sambungan antar tile).")]
        [SerializeField, Range(1f, 4f)] private float floorTilesPerTexture = 2f;
        [Tooltip("Variasi terang-gelap halus antar sudut tile (Perlin), 0 = rata.")]
        [SerializeField, Range(0f, 0.4f)] private float floorShadeVariation = 0.14f;
        [Tooltip("Skala noise variasi (kecil = petak besar).")]
        [SerializeField, Range(0.02f, 0.5f)] private float floorShadeScale = 0.13f;

        [Header("Tahap 20: decal permukaan")]
        [Tooltip("Atlas decal 2x2 (512 px, grayscale + alpha): 0 retakan, 1 rumput/lumut, 2 lendir alien, 3 noda/bekas bakar.")]
        [SerializeField] private Texture2D decalAtlas;
        [Tooltip("Bobot pilihan tiap sel atlas (x = retakan, y = rumput, z = lendir, w = noda).")]
        [SerializeField] private Vector4 decalWeights = new Vector4(0.5f, 0.2f, 0f, 0.3f);
        [Tooltip("Warna tiap jenis decal (dikalikan atlas grayscale).")]
        [SerializeField] private Color[] decalColors =
        {
            new Color(0.3f, 0.27f, 0.24f), new Color(0.42f, 0.58f, 0.28f), new Color(0.55f, 0.95f, 0.35f), new Color(0.25f, 0.22f, 0.2f)
        };
        [Tooltip("Peluang tile berjalan mendapat decal.")]
        [SerializeField, Range(0f, 0.6f)] private float decalDensity = 0.18f;
        [Tooltip("Ukuran decal relatif cellSize (min, maks).")]
        [SerializeField] private Vector2 decalSize = new Vector2(0.55f, 1.15f);

        [Header("Tahap 20: cahaya biome")]
        [Tooltip("Ditambahkan ke ambient waktu (biome gelap seperti Wasteland/Sarang dibuat lebih terbaca).")]
        [SerializeField] private Color ambientBoost = Color.black;
        [Tooltip("Batas bawah cahaya global (_TBT_MinLightGlobal) minimum untuk biome ini.")]
        [SerializeField, Range(0f, 0.8f)] private float minLight;

        [Header("Tahap 20 Pass 2: color grading biome (URP Color Adjustments)")]
        [Tooltip("Filter warna seluruh layar (putih = netral). Contoh: Wasteland oranye berdebu, Sarang ungu.")]
        [SerializeField] private Color gradeFilter = Color.white;
        [SerializeField, Range(-50f, 50f)] private float gradeSaturation = 12f;
        [SerializeField, Range(-30f, 40f)] private float gradeContrast = 5f;
        [SerializeField, Range(-1f, 1f)] private float gradeExposure = 0.15f;

        [Header("Prefab model (opsional)")]
        [SerializeField] private GameObject[] halfCoverPrefabs = new GameObject[0];
        [SerializeField] private GameObject[] fullCoverPrefabs = new GameObject[0];
        [SerializeField] private GameObject barrelPrefab;
        [SerializeField] private GameObject nestPrefab;
        [SerializeField] private GameObject[] floorPrefabs = new GameObject[0];

        public string DisplayName => displayName;
        public Color GetFloorColor(int variant) => floorColors[Mathf.Clamp(variant, 0, floorColors.Length - 1)];
        public int FloorVariantCount => floorColors.Length;
        public Color HalfCoverColor => halfCoverColor;
        public Color FullCoverColor => fullCoverColor;
        public Color BlockedColor => blockedColor;
        public Color BarrelColor => barrelColor;
        public Color NestColor => nestColor;
        public Color GroundColor => groundColor;
        public float BarrelKeepChance => barrelKeepChance;
        public float ExtraNestChance => extraNestChance;
        public float HalfToFullChance => halfToFullChance;
        public bool DestructibleCover => destructibleCover;
        public GameObject[] HalfCoverPrefabs => halfCoverPrefabs;
        public GameObject[] FullCoverPrefabs => fullCoverPrefabs;
        public GameObject BarrelPrefab => barrelPrefab;
        public GameObject NestPrefab => nestPrefab;
        public GameObject[] FloorPrefabs => floorPrefabs;
        public Texture2D FloorDetail => floorDetail;
        public float FloorTilesPerTexture => floorTilesPerTexture;
        public float FloorShadeVariation => floorShadeVariation;
        public float FloorShadeScale => floorShadeScale;
        public Texture2D DecalAtlas => decalAtlas;
        public Vector4 DecalWeights => decalWeights;
        public float DecalDensity => decalDensity;
        public Vector2 DecalSize => decalSize;
        public Color AmbientBoost => ambientBoost;
        public float MinLight => minLight;
        public Color GradeFilter => gradeFilter;
        public float GradeSaturation => gradeSaturation;
        public float GradeContrast => gradeContrast;
        public float GradeExposure => gradeExposure;
        public Color GetDecalColor(int kind) => decalColors != null && decalColors.Length > 0
            ? decalColors[Mathf.Clamp(kind, 0, decalColors.Length - 1)]
            : Color.gray;

        /// <summary>Tahap 20 (dipanggil Stage20VisualPassSetup).</summary>
        public void ConfigureVisualPass(Texture2D detail, Texture2D decals, Vector4 weights, Color[] decalTints, float density,
            Color ambient, float minimumLight, float shadeVariation)
        {
            floorDetail = detail;
            decalAtlas = decals;
            decalWeights = weights;
            decalColors = decalTints;
            decalDensity = density;
            ambientBoost = ambient;
            minLight = minimumLight;
            floorShadeVariation = shadeVariation;
        }

        /// <summary>Tahap 20 Pass 2 (dipanggil Stage20bCommercialSetup).</summary>
        public void ConfigureGrading(Color filter, float saturation, float contrast, float exposure)
        {
            gradeFilter = filter;
            gradeSaturation = saturation;
            gradeContrast = contrast;
            gradeExposure = exposure;
        }

        public void Configure(string title, Color[] floors, Color half, Color full, Color blocked, Color barrel, Color nest, Color ground,
            float barrelKeep, float extraNest, float halfToFull, bool destructible)
        {
            displayName = title;
            floorColors = floors;
            halfCoverColor = half;
            fullCoverColor = full;
            blockedColor = blocked;
            barrelColor = barrel;
            nestColor = nest;
            groundColor = ground;
            barrelKeepChance = barrelKeep;
            extraNestChance = extraNest;
            halfToFullChance = halfToFull;
            destructibleCover = destructible;
        }
    }
}
