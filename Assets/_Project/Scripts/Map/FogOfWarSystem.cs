using System.Collections.Generic;
using TurnBasedTactics.Core;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Fog of war grid (Tahap 18), aktif hanya di peta prosedural.
    ///   Unexplored (belum pernah terlihat) → gelap pekat, Seen (pernah terlihat) → redup, Visible → terang.
    /// Tile terlihat = dalam radius pandang (dari TimeOfDay: siang 12, senja 9, malam 6 tile) dari prajurit hidup DAN
    /// garis grid ke tile itu tidak terhalang cover penuh/sarang/batu (supercover line, tile target sendiri boleh tembok).
    /// Musuh di tile tidak terlihat: renderer disembunyikan dan tidak bisa dibidik (IsHiddenFromPlayer).
    ///
    /// Biaya: hitung ulang hanya saat event (prajurit tiba di tile, unit mati, fase berganti, faksi berubah, unit baru),
    /// bukan per frame. ±4 prajurit × ±450 tile × ≤12 langkah garis ≈ 20k cek tile; tanpa alokasi (buffer tetap).
    /// Visual: ChunkedTileMesh 16x16 di atas lantai (kabut hitam transparan).
    /// </summary>
    public class FogOfWarSystem : MonoBehaviour
    {
        public const byte Unexplored = 0;
        public const byte Seen = 1;
        public const byte Visible = 2;

        public static FogOfWarSystem Instance { get; private set; }

        [SerializeField] private Material fogMaterial;
        [SerializeField] private Color unexploredColor = new Color(0f, 0f, 0.02f, 0.82f);
        [SerializeField] private Color seenColor = new Color(0f, 0f, 0.02f, 0.45f);
        [SerializeField, Min(0f)] private float fogHeight = 0.06f;

        private readonly Dictionary<Unit, Renderer[]> rendererCache = new Dictionary<Unit, Renderer[]>(32);
        private byte[] state;
        private bool[] sightBlocker;
        private ChunkedTileMesh fogMesh;
        private LevelGrid grid;
        private MapLayout layout;
        private TurnSystem turnSystem;
        private int width;
        private int height;
        private int sightRange;
        private bool active;
        private bool dirty;
        private int lastUnitCount = -1;

        public bool IsActive => active;
        public int SightRange => sightRange;

        /// <summary>true bila musuh ini sedang tertutup kabut (tidak boleh dibidik/ditampilkan).</summary>
        public static bool IsHiddenFromPlayer(Unit unit)
        {
            FogOfWarSystem fog = Instance;
            return fog != null && fog.active && unit != null && unit.IsEnemy && !fog.IsTileVisible(unit.GridPosition);
        }

        public bool IsTileVisible(GridPosition tile)
        {
            if (!active)
            {
                return true;
            }

            return tile.x >= 0 && tile.z >= 0 && tile.x < width && tile.z < height && state[tile.x * height + tile.z] == Visible;
        }

        public byte GetState(int x, int z) => state[x * height + z];

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            MapBuilder map = MapBuilder.Current;
            grid = LevelGrid.Instance;
            if (map == null || map.Layout == null || grid == null)
            {
                enabled = false; // peta uji buatan tangan: tanpa fog
                return;
            }

            layout = map.Layout;
            width = grid.Width;
            height = grid.Height;
            sightRange = map.SightRangeTiles;
            state = new byte[width * height];
            sightBlocker = new bool[width * height];
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    sightBlocker[x * height + z] = TileKinds.BlocksSight(layout.GetKind(x, z));
                }
            }

            if (fogMaterial == null)
            {
                fogMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Fog (Runtime)" };
            }

            fogMesh = new ChunkedTileMesh(transform, "FogBlock", grid, fogMaterial, 1f, fogHeight);
            active = true;
            dirty = true;

            Unit.OnAnyUnitTileReached += HandleUnitTileReached;
            Unit.OnAnyUnitDied += HandleUnitChanged;
            Unit.OnAnyFactionChanged += HandleUnitChanged;
            turnSystem = TurnSystem.Instance;
            if (turnSystem != null)
            {
                turnSystem.OnPhaseChanged += HandlePhaseChanged;
            }

            Unit.HiddenFromPlayerQuery = IsHiddenFromPlayer;
            GridSystemVisual.OccupantHiddenQuery = occupant => occupant is Unit unit && IsHiddenFromPlayer(unit);
            Debug.Log($"[Fog] Fog of war aktif: jarak pandang {sightRange} tile.");
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (!active)
            {
                return;
            }

            Unit.HiddenFromPlayerQuery = null;
            GridSystemVisual.OccupantHiddenQuery = null;
            Unit.OnAnyUnitTileReached -= HandleUnitTileReached;
            Unit.OnAnyUnitDied -= HandleUnitChanged;
            Unit.OnAnyFactionChanged -= HandleUnitChanged;
            if (turnSystem != null)
            {
                turnSystem.OnPhaseChanged -= HandlePhaseChanged;
            }

            fogMesh?.Destroy();
        }

        private void HandleUnitTileReached(Unit unit)
        {
            if (unit.IsEnemy)
            {
                ApplyUnitVisibility(unit); // musuh bergerak: cukup cek tile-nya
            }
            else
            {
                dirty = true; // prajurit bergerak: medan pandang berubah
            }
        }

        private void HandleUnitChanged(Unit unit) => dirty = true;

        private void HandlePhaseChanged(TurnPhase phase) => dirty = true;

        private void LateUpdate()
        {
            // Unit baru (minion menetas, reinforcement) → cek ulang visibilitas unit. Hitungan, bukan alokasi.
            int count = Unit.AllUnits.Count;
            if (count != lastUnitCount)
            {
                lastUnitCount = count;
                dirty = true;
            }

            if (!dirty)
            {
                return;
            }

            dirty = false;
            Recalculate();
        }

        // ------------------------------------------------------------------
        // Perhitungan
        // ------------------------------------------------------------------

        private void Recalculate()
        {
            // Visible → Seen (yang tetap terlihat akan dinaikkan lagi di bawah).
            for (int i = 0; i < state.Length; i++)
            {
                if (state[i] == Visible)
                {
                    state[i] = Seen;
                }
            }

            IReadOnlyList<Unit> units = Unit.AllUnits;
            int r2 = sightRange * sightRange;
            for (int u = 0; u < units.Count; u++)
            {
                Unit unit = units[u];
                if (unit == null || unit.IsDead || unit.IsEnemy || !unit.IsRegistered)
                {
                    continue;
                }

                GridPosition origin = unit.GridPosition;
                int minX = Mathf.Max(0, origin.x - sightRange);
                int maxX = Mathf.Min(width - 1, origin.x + sightRange);
                int minZ = Mathf.Max(0, origin.z - sightRange);
                int maxZ = Mathf.Min(height - 1, origin.z + sightRange);
                for (int x = minX; x <= maxX; x++)
                {
                    for (int z = minZ; z <= maxZ; z++)
                    {
                        int dx = x - origin.x;
                        int dz = z - origin.z;
                        int index = x * height + z;
                        if (dx * dx + dz * dz > r2 || state[index] == Visible)
                        {
                            continue;
                        }

                        if (HasGridSight(origin.x, origin.z, x, z))
                        {
                            state[index] = Visible;
                        }
                    }
                }
            }

            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    byte s = state[x * height + z];
                    fogMesh.SetTileColor(x, z, s == Visible ? (Color32)Color.clear : s == Seen ? seenColor : unexploredColor);
                }
            }

            fogMesh.Flush();

            for (int u = 0; u < units.Count; u++)
            {
                ApplyUnitVisibility(units[u]);
            }

            // Warna "terisi" tile musuh ikut kabut.
            GridSystemVisual.Instance?.RefreshAllColors();
        }

        /// <summary>
        /// Garis Bresenham dari pusat tile asal ke tujuan; tile di antaranya tidak boleh penghalang pandang.
        /// Tile tujuan boleh penghalang (tembok yang dilihat tetap tampak). Langkah diagonal yang melewati dua tile
        /// penghalang sekaligus dianggap tertutup (tidak bisa mengintip lewat celah sudut).
        /// </summary>
        private bool HasGridSight(int x0, int z0, int x1, int z1)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dz = Mathf.Abs(z1 - z0);
            int sx = x0 < x1 ? 1 : -1;
            int sz = z0 < z1 ? 1 : -1;
            int error = dx - dz;
            int x = x0;
            int z = z0;
            while (x != x1 || z != z1)
            {
                int e2 = 2 * error;
                bool stepX = e2 > -dz;
                bool stepZ = e2 < dx;
                if (stepX && stepZ && sightBlocker[(x + sx) * height + z] && sightBlocker[x * height + z + sz])
                {
                    return false; // celah sudut di antara dua tembok
                }

                if (stepX)
                {
                    error -= dz;
                    x += sx;
                }

                if (stepZ)
                {
                    error += dx;
                    z += sz;
                }

                if ((x != x1 || z != z1) && sightBlocker[x * height + z])
                {
                    return false;
                }
            }

            return true;
        }

        private void ApplyUnitVisibility(Unit unit)
        {
            if (unit == null || unit.IsDead)
            {
                return;
            }

            bool visible = !unit.IsEnemy || IsTileVisible(unit.GridPosition);
            if (!rendererCache.TryGetValue(unit, out Renderer[] renderers))
            {
                // Sekali per unit (bukan per frame). Renderer yang sengaja dimatikan (hitbox di mode model) dicatat
                // agar tidak dinyalakan kembali.
                renderers = unit.GetComponentsInChildren<Renderer>(true);
                rendererCache[unit] = renderers;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (!renderers[i].enabled)
                    {
                        renderers[i] = null;
                    }
                }
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].enabled != visible)
                {
                    renderers[i].enabled = visible;
                }
            }
        }
    }
}
