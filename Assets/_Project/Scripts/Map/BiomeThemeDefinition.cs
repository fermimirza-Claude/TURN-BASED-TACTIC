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
