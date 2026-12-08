using TurnBasedTactics.Core;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    public enum HazardType
    {
        None = 0,
        Fire = 1,
        Acid = 2
    }

    /// <summary>
    /// Tile berbahaya (api / asam) dari Acid/Fire Barrage.
    ///   - Unit yang MASUK tile (event OnAnyUnitTileReached) atau BERDIRI di tile saat awal fasenya terkena status
    ///     (api → Burn: HP terbakar + peluang Panic; asam → Acid: armor terkikis tiap giliran).
    ///   - Umur hazard berkurang tiap awal fase Pemain (sekali per ronde), lalu visualnya disembunyikan.
    ///
    /// Data per tile disimpan di array datar [x + z * width] → akses O(1), tanpa Dictionary/alokasi.
    /// Visual: satu Quad per tile, dibuat saat pertama dibutuhkan lalu dipakai ulang (pool per tile);
    /// material dibagi per jenis hazard sehingga tetap bisa di-batch.
    /// </summary>
    public class HazardSystem : MonoBehaviour
    {
        public static HazardSystem Instance { get; private set; }

        [SerializeField] private StatusEffectDefinition burnStatus;
        [SerializeField] private StatusEffectDefinition acidStatus;
        [SerializeField] private Color fireColor = new Color(1f, 0.4f, 0.05f, 0.55f);
        [SerializeField] private Color acidColor = new Color(0.45f, 1f, 0.1f, 0.5f);

        private LevelGrid levelGrid;
        private HazardType[] types;
        private int[] remaining;
        private Unit[] sources;
        private GameObject[] visuals;
        private Material fireMaterial;
        private Material acidMaterial;
        private int activeCount;

        public int ActiveHazardCount => activeCount;

        private void Awake()
        {
            Instance = this;
            Shader shader = Shader.Find("Sprites/Default");
            fireMaterial = new Material(shader) { name = "HazardFire (Runtime)", color = fireColor };
            acidMaterial = new Material(shader) { name = "HazardAcid (Runtime)", color = acidColor };
        }

        private void Start()
        {
            levelGrid = LevelGrid.Instance;
            int count = levelGrid.Width * levelGrid.Height;
            types = new HazardType[count];
            remaining = new int[count];
            sources = new Unit[count];
            visuals = new GameObject[count];
        }

        private void OnEnable()
        {
            Unit.OnAnyUnitTileReached += HandleUnitTileReached;
        }

        private void OnDisable()
        {
            Unit.OnAnyUnitTileReached -= HandleUnitTileReached;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            Destroy(fireMaterial);
            Destroy(acidMaterial);
        }

        private int Index(GridPosition tile) => tile.x + tile.z * levelGrid.Width;

        public HazardType GetHazard(GridPosition tile)
        {
            if (types == null || !levelGrid.IsValidGridPosition(tile))
            {
                return HazardType.None;
            }

            return types[Index(tile)];
        }

        /// <summary>Pasang hazard di tile (menimpa yang lama). rounds = jumlah awal fase Pemain sebelum padam.</summary>
        public void CreateHazard(GridPosition tile, HazardType type, int rounds, Unit source)
        {
            if (types == null || type == HazardType.None || !levelGrid.IsValidGridPosition(tile))
            {
                return;
            }

            int index = Index(tile);
            if (types[index] == HazardType.None)
            {
                activeCount++;
            }

            types[index] = type;
            remaining[index] = Mathf.Max(1, rounds);
            sources[index] = source;
            ShowVisual(index, tile, type);
        }

        /// <summary>Jumlah tile hazard dalam radius (tile) dari posisi (dipakai AI).</summary>
        public int CountHazardsNear(GridPosition center, int radius)
        {
            if (types == null || activeCount == 0)
            {
                return 0;
            }

            int count = 0;
            for (int x = center.x - radius; x <= center.x + radius; x++)
            {
                for (int z = center.z - radius; z <= center.z + radius; z++)
                {
                    GridPosition tile = new GridPosition(x, z);
                    if (levelGrid.IsValidGridPosition(tile) && types[Index(tile)] != HazardType.None)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        /// <summary>Terapkan status hazard ke unit di tile (dipakai juga oleh skill barrage saat mendarat).</summary>
        public void ExposeUnit(Unit unit)
        {
            if (unit == null || unit.IsDead || unit.Abilities == null)
            {
                return;
            }

            HazardType type = GetHazard(unit.GridPosition);
            StatusEffectDefinition status = type == HazardType.Fire ? burnStatus : type == HazardType.Acid ? acidStatus : null;
            if (status != null)
            {
                unit.Abilities.ApplyStatus(status, sources[Index(unit.GridPosition)]);
            }
        }

        private void HandleUnitTileReached(Unit unit)
        {
            if (activeCount > 0)
            {
                ExposeUnit(unit);
            }
        }

        /// <summary>Dipanggil AbilitySystem di awal fase: unit faksi itu yang berdiri di hazard terkena lagi; umur berkurang tiap fase Pemain.</summary>
        public void OnPhaseStart(TurnPhase phase)
        {
            if (types == null || activeCount == 0)
            {
                return;
            }

            bool enemies = phase == TurnPhase.Enemy;
            var units = Unit.AllUnits;
            for (int i = units.Count - 1; i >= 0; i--)
            {
                if (i < units.Count && !units[i].IsDead && units[i].IsEnemy == enemies)
                {
                    ExposeUnit(units[i]);
                }
            }

            if (phase != TurnPhase.Player)
            {
                return;
            }

            for (int index = 0; index < types.Length; index++)
            {
                if (types[index] == HazardType.None)
                {
                    continue;
                }

                remaining[index]--;
                if (remaining[index] <= 0)
                {
                    types[index] = HazardType.None;
                    sources[index] = null;
                    activeCount--;
                    if (visuals[index] != null)
                    {
                        visuals[index].SetActive(false);
                    }
                }
            }
        }

        private void ShowVisual(int index, GridPosition tile, HazardType type)
        {
            GameObject visual = visuals[index];
            if (visual == null)
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Quad);
                visual.name = $"Hazard_{tile.x}_{tile.z}";
                Destroy(visual.GetComponent<Collider>()); // visual saja, tidak menghalangi tap/peluru
                visual.transform.SetParent(transform, false);
                visual.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                float size = levelGrid.CellSize * 0.92f;
                visual.transform.localScale = new Vector3(size, size, 1f);
                MeshRenderer renderer = visual.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                visuals[index] = visual;
            }

            visual.transform.position = levelGrid.GetWorldPosition(tile) + Vector3.up * 0.04f;
            visual.GetComponent<MeshRenderer>().sharedMaterial = type == HazardType.Fire ? fireMaterial : acidMaterial;
            visual.SetActive(true);
        }
    }
}
