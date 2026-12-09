using System.Collections.Generic;
using TurnBasedTactics.Actions;
using TurnBasedTactics.Core;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.Pool;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Visual taktis untuk unit terpilih, atau untuk tile tujuan saat preview gerak:
    ///   - Perisai cover di sisi tile (kuning = Half, biru = Full).
    ///   - Garis Line of Sight ke setiap musuh (hijau = terlihat penuh, kuning = sebagian, merah = tertutup)
    ///     + label "bagian tubuh terlihat | cover musuh".
    /// Jadi pemain bisa menilai posisi SEBELUM bergerak (tap pertama = preview + info, tap kedua = jalan).
    ///
    /// Polesan akhir: garis LoS TIDAK digambar saat idle/standby/preview gerak (arena tetap bersih). Garis muncul hanya:
    ///   - saat mode membidik skill/item aktif (AbilityActionSystem / ItemActionSystem targeting) → ke semua musuh yang bisa ditembak;
    ///   - saat satu musuh disorot (tap di HP, hover mouse di Editor/PC) → hanya ke musuh itu (merah bila tertutup).
    /// Jumlah musuh yang bisa ditembak tetap dihitung dan dikirim lewat OnShootableCountChanged (teks HUD tidak berubah).
    ///
    /// Semua objek visual diambil dari ObjectPool (UnityEngine.Pool) dan dikembalikan saat refresh,
    /// jadi tidak ada Instantiate/Destroy berulang. Refresh hanya saat event (seleksi/preview/giliran berubah).
    /// </summary>
    public class CombatPreviewVisual : MonoBehaviour
    {
        [Header("Perisai Cover")]
        [SerializeField] private Color halfCoverColor = new Color(1f, 0.8f, 0.1f, 0.8f);
        [SerializeField] private Color fullCoverColor = new Color(0.2f, 0.6f, 1f, 0.8f);
        [SerializeField] private float halfCoverHeight = 0.6f;
        [SerializeField] private float fullCoverHeight = 1.2f;

        [Header("Line of Sight")]
        [SerializeField] private Color fullyVisibleColor = new Color(0.2f, 1f, 0.3f, 0.9f);
        [SerializeField] private Color partiallyVisibleColor = new Color(1f, 0.85f, 0.1f, 0.9f);
        [SerializeField] private Color blockedColor = new Color(1f, 0.2f, 0.2f, 0.6f);
        [SerializeField] private float lineWidth = 0.06f;

        [Tooltip("Tahap 15: hanya gambar garis ke musuh yang BISA DITEMBAK (terlihat & dalam jangkauan senjata). " +
                 "Musuh lain tidak diberi garis/label supaya layar HP tidak penuh teks.")]
        [SerializeField] private bool onlyShootableTargets = true;

        [Tooltip("Polesan akhir: sembunyikan garis LoS saat idle; tampilkan hanya saat membidik atau musuh disorot.")]
        [SerializeField] private bool linesOnlyWhenAiming = true;

        [Tooltip("Hover mouse di atas musuh (Editor/PC) = sorot. Dicek maksimal tiap interval ini, hanya bila mouse bergerak.")]
        [SerializeField] private float hoverCheckInterval = 0.08f;

        /// <summary>Parameter: jumlah musuh yang bisa ditembak dari tile fokus, true bila tile fokus = preview tujuan gerak.</summary>
        public static event System.Action<int, bool> OnShootableCountChanged;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Material sharedMaterial;
        private MaterialPropertyBlock propertyBlock;

        private ObjectPool<MeshRenderer> shieldPool;
        private ObjectPool<LineRenderer> linePool;
        private ObjectPool<TextMesh> labelPool;

        private readonly List<MeshRenderer> activeShields = new List<MeshRenderer>(4);
        private readonly List<LineRenderer> activeLines = new List<LineRenderer>(8);
        private readonly List<TextMesh> activeLabels = new List<TextMesh>(8);

        private UnitActionSystem actionSystem;
        private LevelGrid levelGrid;
        private LineOfSightSystem lineOfSight;

        private Unit focusedEnemy;          // musuh yang disorot (tap / hover)
        private bool targetingActive;       // mode membidik skill/item
        private Vector3 lastMousePosition;
        private float nextHoverCheck;

        private void Awake()
        {
            sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "CombatPreview (Runtime)" };
            propertyBlock = new MaterialPropertyBlock();

            shieldPool = new ObjectPool<MeshRenderer>(CreateShield, OnGet, OnRelease, DestroyComponentObject, false, 4, 32);
            linePool = new ObjectPool<LineRenderer>(CreateLine, OnGet, OnRelease, DestroyComponentObject, false, 8, 64);
            labelPool = new ObjectPool<TextMesh>(CreateLabel, OnGet, OnRelease, DestroyComponentObject, false, 8, 64);
        }

        private void Start()
        {
            actionSystem = UnitActionSystem.Instance;
            levelGrid = LevelGrid.Instance;
            lineOfSight = LineOfSightSystem.Instance;

            if (actionSystem == null || levelGrid == null || lineOfSight == null)
            {
                Debug.LogError("CombatPreviewVisual: butuh UnitActionSystem, LevelGrid, dan LineOfSightSystem di Scene.", this);
                enabled = false;
                return;
            }

            actionSystem.OnSelectedUnitChanged += HandleSelectedUnitChanged;
            actionSystem.OnPreviewTargetChanged += HandlePreviewTargetChanged;
            actionSystem.OnBusyChanged += HandleBusyChanged;
            actionSystem.OnEnemyTapped += HandleEnemyTapped;
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnTurnChanged += HandleTurnChanged;
            }

            if (Abilities.AbilityActionSystem.Instance != null)
            {
                Abilities.AbilityActionSystem.Instance.OnTargetingStarted += HandleAbilityTargetingStarted;
                Abilities.AbilityActionSystem.Instance.OnTargetingEnded += HandleTargetingEnded;
            }

            if (ItemActionSystem.Instance != null)
            {
                ItemActionSystem.Instance.OnTargetingStarted += HandleItemTargetingStarted;
                ItemActionSystem.Instance.OnTargetingEnded += HandleTargetingEnded;
            }

            Refresh();
        }

        private void OnDestroy()
        {
            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged -= HandleSelectedUnitChanged;
                actionSystem.OnPreviewTargetChanged -= HandlePreviewTargetChanged;
                actionSystem.OnBusyChanged -= HandleBusyChanged;
                actionSystem.OnEnemyTapped -= HandleEnemyTapped;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnTurnChanged -= HandleTurnChanged;
            }

            if (Abilities.AbilityActionSystem.Instance != null)
            {
                Abilities.AbilityActionSystem.Instance.OnTargetingStarted -= HandleAbilityTargetingStarted;
                Abilities.AbilityActionSystem.Instance.OnTargetingEnded -= HandleTargetingEnded;
            }

            if (ItemActionSystem.Instance != null)
            {
                ItemActionSystem.Instance.OnTargetingStarted -= HandleItemTargetingStarted;
                ItemActionSystem.Instance.OnTargetingEnded -= HandleTargetingEnded;
            }

            if (sharedMaterial != null)
            {
                Destroy(sharedMaterial);
            }
        }

        private void HandleSelectedUnitChanged(Unit unit) { focusedEnemy = null; Refresh(); }
        private void HandlePreviewTargetChanged(GridPosition? target) => Refresh();
        private void HandleBusyChanged(bool busy) { if (busy) focusedEnemy = null; Refresh(); }
        private void HandleTurnChanged(int turn) { focusedEnemy = null; targetingActive = false; Refresh(); }
        private void HandleAbilityTargetingStarted(Unit user, Abilities.ActiveAbilitySlot slot) { targetingActive = true; Refresh(); }
        private void HandleItemTargetingStarted(Unit user, Data.ItemDefinition item) { targetingActive = true; Refresh(); }
        private void HandleTargetingEnded() { targetingActive = false; Refresh(); }

        /// <summary>Sorot satu musuh (null = lepas). Garis LoS hanya ke musuh ini selama tidak dalam mode membidik.</summary>
        public void SetFocusedEnemy(Unit enemy)
        {
            if (focusedEnemy == enemy)
            {
                return;
            }

            focusedEnemy = enemy;
            Refresh();
        }

        private void Update()
        {
            // Hover hanya relevan di Editor/PC (HP tidak punya hover). Raycast hanya bila mouse bergerak dan
            // paling sering tiap hoverCheckInterval, jadi tidak ada raycast per frame saat diam.
            if (!linesOnlyWhenAiming || !Input.mousePresent || Input.touchCount > 0 || Time.unscaledTime < nextHoverCheck)
            {
                return;
            }

            Vector3 mouse = Input.mousePosition;
            if ((mouse - lastMousePosition).sqrMagnitude < 4f)
            {
                return;
            }

            lastMousePosition = mouse;
            nextHoverCheck = Time.unscaledTime + hoverCheckInterval;
            if (actionSystem.SelectedUnit == null || actionSystem.IsBusy)
            {
                return;
            }

            Unit hovered = null;
            if (!InputHandling.ScreenInputBlocker.IsOverUI(mouse) && actionSystem.TryGetUnitAtScreen(mouse, out Unit unit) &&
                unit.IsEnemy && !unit.IsHiddenFromPlayer)
            {
                hovered = unit;
            }

            SetFocusedEnemy(hovered);
        }

        // ------------------------------------------------------------------
        // Refresh
        // ------------------------------------------------------------------

        public void Refresh()
        {
            ReleaseAll();

            Unit selected = actionSystem.SelectedUnit;
            if (selected == null || actionSystem.IsBusy)
            {
                OnShootableCountChanged?.Invoke(-1, false);
                return;
            }

            GridPosition focus = actionSystem.PreviewTarget ?? selected.GridPosition;
            ShowCoverShields(focus);
            int shootable = ShowLineOfSight(focus, selected);
            OnShootableCountChanged?.Invoke(shootable, actionSystem.PreviewTarget.HasValue);
        }

        private void ShowCoverShields(GridPosition tile)
        {
            Vector3 center = levelGrid.GetWorldPosition(tile);
            float cell = levelGrid.CellSize;

            for (int i = 0; i < CoverSystem.CardinalOffsets.Length; i++)
            {
                CoverType cover = CoverSystem.GetCoverInDirection(levelGrid, tile, i);
                if (cover == CoverType.None)
                {
                    continue;
                }

                GridPosition offset = CoverSystem.CardinalOffsets[i];
                Vector3 direction = new Vector3(offset.x, 0f, offset.z);
                float shieldHeight = cover == CoverType.Full ? fullCoverHeight : halfCoverHeight;

                MeshRenderer shield = shieldPool.Get();
                Transform shieldTransform = shield.transform;

                // Letakkan di tepi tile (45% cell ke arah tembok), setengah tinggi di atas lantai,
                // menghadap ke arah tembok. Skala X = lebar sisi tile.
                shieldTransform.position = center + direction * (cell * 0.45f) + Vector3.up * (shieldHeight * 0.5f);
                shieldTransform.rotation = Quaternion.LookRotation(direction);
                shieldTransform.localScale = new Vector3(cell * 0.8f, shieldHeight, 1f);

                SetColor(shield, cover == CoverType.Full ? fullCoverColor : halfCoverColor);
                activeShields.Add(shield);
            }
        }

        /// <summary>Gambar garis LoS; mengembalikan jumlah musuh yang bisa ditembak dari 'fromTile'.</summary>
        private int ShowLineOfSight(GridPosition fromTile, Unit shooter)
        {
            bool drawAll = !linesOnlyWhenAiming || targetingActive;
            IReadOnlyList<Unit> units = Unit.AllUnits;
            Vector3 eye = lineOfSight.GetEyePosition(fromTile);
            float maxRange = shooter != null && shooter.Weapon != null ? shooter.Weapon.MaxRange : float.MaxValue;
            int shootable = 0;

            for (int i = 0; i < units.Count; i++)
            {
                Unit enemy = units[i];
                if (!enemy.IsEnemy || enemy.IsHiddenFromPlayer)
                {
                    continue; // musuh di balik kabut tidak boleh "dibocorkan" lewat garis LoS
                }

                VisibilityResult result = lineOfSight.Evaluate(fromTile, enemy);
                bool inRange = Vector3.Distance(eye, enemy.transform.position) <= maxRange;
                bool canShoot = result.HasLineOfSight && inRange;
                if (canShoot)
                {
                    shootable++;
                }

                bool focused = enemy == focusedEnemy;
                if (!focused && (!drawAll || (onlyShootableTargets && !canShoot)))
                {
                    continue; // idle: tidak ada garis; membidik: hanya target yang bisa ditembak
                }

                Color color = result.IsFullyVisible ? fullyVisibleColor
                    : result.HasLineOfSight ? partiallyVisibleColor
                    : blockedColor;

                // Garis ditarik ke dada target (sample index 1).
                Vector3 chest = lineOfSight.GetSamplePoint(fromTile, enemy, Mathf.Min(1, lineOfSight.SamplePointCount - 1));

                LineRenderer line = linePool.Get();
                line.SetPosition(0, eye);
                line.SetPosition(1, chest);
                line.startColor = color;
                line.endColor = color;
                line.startWidth = lineWidth;
                line.endWidth = lineWidth;
                activeLines.Add(line);

                // Tahap 20: label teks "x/6 terlihat | Cover" adalah alat debug. Warna garis LoS sudah membawa info yang sama
                // untuk pemain; label hanya ada di Editor/Development dan default mati (menu "Label Debug Dunia").
#if UNITY_EDITOR || DEBUG
                if (Debugging.DebugWorldLabels.Enabled)
                {
                    TextMesh label = labelPool.Get();
                    label.transform.position = levelGrid.GetWorldPosition(enemy.GridPosition) + Vector3.up * 2.4f;
                    label.text = result.HasLineOfSight
                        ? $"{result.VisiblePoints}/{result.TotalPoints} visible\nCover: {CoverLabel(result.TargetCover)}"
                        : "Not visible";
                    label.color = color;
                    activeLabels.Add(label);
                }
#endif
            }

            return shootable;
        }

        private void LateUpdate()
        {
            // Label menghadap kamera (billboard). Hanya beberapa label aktif, murah.
            Camera cam = Camera.main;
            if (cam == null || activeLabels.Count == 0)
            {
                return;
            }

            Quaternion rotation = cam.transform.rotation;
            for (int i = 0; i < activeLabels.Count; i++)
            {
                activeLabels[i].transform.rotation = rotation;
            }
        }

        private void HandleEnemyTapped(Unit enemy)
        {
            Unit selected = actionSystem.SelectedUnit;
            if (selected == null)
            {
                return;
            }

            GridPosition from = actionSystem.PreviewTarget ?? selected.GridPosition;
            SetFocusedEnemy(enemy);
            VisibilityResult result = lineOfSight.Evaluate(from, enemy);
            CoverType myCover = CoverSystem.GetCoverAgainst(levelGrid, from, lineOfSight.GetEyePosition(enemy.GridPosition));
            Debug.Log($"[LoS] Dari {from} ke '{enemy.name}' {enemy.GridPosition}: {result.VisiblePoints}/{result.TotalPoints} titik tubuh terlihat, " +
                      $"cover musuh: {CoverLabel(result.TargetCover)}, cover kamu terhadap musuh: {CoverLabel(myCover)}.");
        }

        private static string CoverLabel(CoverType cover) => cover switch
        {
            CoverType.Full => "Penuh",
            CoverType.Half => "Setengah",
            _ => "Tidak ada"
        };

        // ------------------------------------------------------------------
        // Pool
        // ------------------------------------------------------------------

        private void ReleaseAll()
        {
            for (int i = 0; i < activeShields.Count; i++) shieldPool.Release(activeShields[i]);
            for (int i = 0; i < activeLines.Count; i++) linePool.Release(activeLines[i]);
            for (int i = 0; i < activeLabels.Count; i++) labelPool.Release(activeLabels[i]);
            activeShields.Clear();
            activeLines.Clear();
            activeLabels.Clear();
        }

        private void SetColor(Renderer target, Color color)
        {
            // MaterialPropertyBlock: warna per objek tanpa membuat instance Material baru.
            target.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(ColorId, color);
            target.SetPropertyBlock(propertyBlock);
        }

        private MeshRenderer CreateShield()
        {
            GameObject shield = GameObject.CreatePrimitive(PrimitiveType.Quad);
            shield.name = "CoverShield";
            shield.transform.SetParent(transform, false);
            Destroy(shield.GetComponent<Collider>()); // visual saja, jangan ikut kena raycast
            MeshRenderer meshRenderer = shield.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = sharedMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            return meshRenderer;
        }

        private LineRenderer CreateLine()
        {
            GameObject lineObject = new GameObject("LoSLine");
            lineObject.transform.SetParent(transform, false);
            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.sharedMaterial = sharedMaterial;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private TextMesh CreateLabel()
        {
            GameObject labelObject = new GameObject("LoSLabel");
            labelObject.transform.SetParent(transform, false);
            TextMesh text = labelObject.AddComponent<TextMesh>();
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 48;
            text.characterSize = 0.12f;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                text.font = font;
                labelObject.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }

            return text;
        }

        private static void OnGet<T>(T component) where T : Component => component.gameObject.SetActive(true);

        private static void OnRelease<T>(T component) where T : Component => component.gameObject.SetActive(false);

        private static void DestroyComponentObject<T>(T component) where T : Component
        {
            if (component != null)
            {
                Destroy(component.gameObject);
            }
        }
    }
}
