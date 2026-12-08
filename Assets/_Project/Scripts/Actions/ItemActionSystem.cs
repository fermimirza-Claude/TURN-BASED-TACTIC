using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.InputHandling;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Actions
{
    /// <summary>Satu unit yang terkena ledakan (hasil simulasi, dipakai preview, AI, dan eksekusi).</summary>
    public struct BlastHit
    {
        public Unit unit;
        public int damage;
        public int limbDamage;
        public bool covered;
    }

    /// <summary>
    /// Pemakaian item (granat, medkit) untuk pemain maupun AI.
    ///
    /// Alur pemain (ramah sentuh, sama dengan aksi gerak):
    ///   1. Tombol item di HUD → BeginTargeting: tile dalam jangkauan disorot.
    ///   2. Tap tile/unit → preview: lintasan parabola + lingkaran & tile radius ledakan + daftar unit yang kena.
    ///   3. Tap tile yang SAMA lagi (atau tombol LEMPAR/PAKAI) → item dipakai. BATAL keluar dari mode ini.
    ///
    /// Simulasi lintasan & ledakan (SimulateGrenade) deterministik dan sama persis dengan eksekusi, jadi angka
    /// di preview = angka yang terjadi. Cover nyata: lintasan yang menabrak obstacle meledak di titik tabrakan,
    /// dan obstacle di antara pusat ledakan dan badan target memotong damage.
    ///
    /// Trade-off Android: preview dihitung ulang hanya saat tile sasaran berubah (bukan tiap frame):
    /// 24 Linecast lintasan + 1 Linecast per unit. Visual (LineRenderer, bola granat, bola ledakan) dibuat
    /// sekali di Awake lalu dipakai ulang (pool berukuran 1), material dibagi.
    /// </summary>
    public class ItemActionSystem : MonoBehaviour
    {
        public static ItemActionSystem Instance { get; private set; }

        /// <summary>Parameter: pemakai, item.</summary>
        public event Action<Unit, ItemDefinition> OnTargetingStarted;
        public event Action OnTargetingEnded;

        /// <summary>Parameter: teks preview, apakah sasaran valid (tombol konfirmasi aktif).</summary>
        public event Action<string, bool> OnPreviewChanged;

        /// <summary>Parameter: pemakai, item, ringkasan hasil (untuk toast).</summary>
        public event Action<Unit, ItemDefinition, string> OnItemUsed;

        /// <summary>true saat animasi lemparan/penyembuhan berjalan (tombol HUD dikunci).</summary>
        public event Action<bool> OnUsingChanged;

        [SerializeField] private CameraController cameraController;

        [Tooltip("Layer penghalang lintasan & ledakan (Obstacle).")]
        [SerializeField] private LayerMask obstacleMask = 1 << 7;

        [Tooltip("Layer hitbox unit, untuk tap di badan unit (medkit ke kawan).")]
        [SerializeField] private LayerMask unitTapMask = 1 << 8;

        [Header("Warna")]
        [SerializeField] private Color rangeColor = new Color(0.3f, 0.75f, 1f, 0.35f);
        [SerializeField] private Color blastColor = new Color(1f, 0.35f, 0.15f, 0.6f);
        [SerializeField] private Color arcColor = new Color(1f, 0.9f, 0.3f, 0.9f);
        [SerializeField] private Color blockedArcColor = new Color(1f, 0.3f, 0.3f, 0.9f);
        [SerializeField] private Color explosionColor = new Color(1f, 0.55f, 0.15f, 0.7f);
        [SerializeField] private Color healColor = new Color(0.3f, 1f, 0.45f, 0.6f);

        [Header("Visual")]
        [SerializeField, Range(8, 64)] private int arcSegments = 24;
        [SerializeField, Range(16, 96)] private int ringSegments = 48;
        [SerializeField, Min(0.05f)] private float explosionDuration = 0.4f;

        private TacticalInputReader input;
        private LevelGrid levelGrid;
        private GridSystemVisual gridVisual;
        private UnitActionSystem actionSystem;

        private LineRenderer arcLine;
        private LineRenderer ringLine;
        private Transform grenadeVisual;
        private Transform blastVisual;
        private Material blastMaterial;
        private Material sharedLineMaterial;

        private Vector3[] arcPoints;
        private int arcPointCount;
        private readonly List<GridPosition> rangeTiles = new List<GridPosition>(64);
        private readonly List<GridPosition> blastTiles = new List<GridPosition>(32);
        private readonly List<BlastHit> previewHits = new List<BlastHit>(8);
        private readonly List<BlastHit> executeHits = new List<BlastHit>(8);
        private readonly StringBuilder textBuilder = new StringBuilder(256);

        private bool isTargeting;
        private bool isUsing;
        private Unit targetingUser;
        private ItemDefinition targetingItem;
        private bool hasPreview;
        private bool previewValid;
        private GridPosition previewTile;
        private string previewText = string.Empty;

        public bool IsTargeting => isTargeting;
        public bool IsUsing => isUsing;
        public ItemDefinition CurrentItem => targetingItem;
        public bool PreviewValid => previewValid;
        public string PreviewText => previewText;

        private void Awake()
        {
            Instance = this;
            arcPoints = new Vector3[arcSegments + 1];

            sharedLineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "ItemLines (Runtime)" };
            arcLine = CreateLine("GrenadeArc", 0.07f);
            ringLine = CreateLine("BlastRing", 0.06f);
            ringLine.loop = true;
            ringLine.positionCount = ringSegments;

            blastMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Blast (Runtime)" };
            grenadeVisual = CreateSphere("GrenadeVisual", new Color(0.2f, 0.3f, 0.15f, 1f), sharedLineMaterial).transform;
            grenadeVisual.localScale = Vector3.one * 0.3f;
            blastVisual = CreateSphere("BlastVisual", explosionColor, blastMaterial).transform;
        }

        private void Start()
        {
            input = TacticalInputReader.Instance;
            levelGrid = LevelGrid.Instance;
            gridVisual = GridSystemVisual.Instance;
            actionSystem = UnitActionSystem.Instance;

            if (input != null)
            {
                input.OnTap += HandleTap;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged += HandlePhaseChanged;
                TurnSystem.Instance.OnBattleEnded += HandleBattleEnded;
            }
        }

        private void OnDestroy()
        {
            if (input != null)
            {
                input.OnTap -= HandleTap;
            }

            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged -= HandlePhaseChanged;
                TurnSystem.Instance.OnBattleEnded -= HandleBattleEnded;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        // ------------------------------------------------------------------
        // Aturan
        // ------------------------------------------------------------------

        /// <summary>Apakah unit boleh memakai item ini sekarang (AP, sisa item, tangan).</summary>
        public bool CanUse(Unit user, ItemDefinition item, out string reason)
        {
            reason = string.Empty;
            if (user == null || user.IsDead || item == null)
            {
                reason = "Tidak ada unit";
                return false;
            }

            if (user.Inventory.GetCharges(item) <= 0)
            {
                reason = $"{item.DisplayName} habis";
                return false;
            }

            int cost = user.GetItemCost(item);
            if (!user.CanSpendActionPoints(cost))
            {
                reason = $"AP kurang ({cost} AP)";
                return false;
            }

            if (item is GrenadeDefinition && user.Abilities != null && !user.Abilities.CanAttack)
            {
                reason = "Panik: tidak bisa menyerang";
                return false;
            }

            if (item.RequiresFreeArm && user.Limbs != null && user.Limbs.FunctionalArms == 0)
            {
                reason = "Kedua tangan hancur";
                return false;
            }

            return true;
        }

        /// <summary>Apakah tile ini sasaran yang sah untuk item (jangkauan & jenis sasaran).</summary>
        public bool IsValidTarget(Unit user, ItemDefinition item, GridPosition tile, out string reason)
        {
            reason = string.Empty;
            if (!levelGrid.IsValidGridPosition(tile))
            {
                reason = "Di luar peta";
                return false;
            }

            if (item.Targeting == ItemTargeting.FriendlyUnit)
            {
                // Jangkauan medkit pakai jarak Chebyshev (diagonal = 1), cocok dengan "tile sebelah".
                int chebyshev = Mathf.Max(Mathf.Abs(tile.x - user.GridPosition.x), Mathf.Abs(tile.z - user.GridPosition.z));
                Unit target = levelGrid.GetOccupant(tile) as Unit;
                if (target == null || target.IsDead || target.IsEnemy != user.IsEnemy)
                {
                    reason = "Pilih unit kawan (atau diri sendiri)";
                    return false;
                }

                if (chebyshev > Mathf.FloorToInt(item.MaxRangeTiles))
                {
                    reason = "Terlalu jauh (harus di tile sebelah)";
                    return false;
                }

                return true;
            }

            float distanceTiles = FlatDistance(user.transform.position, levelGrid.GetWorldPosition(tile)) / levelGrid.CellSize;
            if (distanceTiles > item.MaxRangeTiles + 0.01f)
            {
                reason = $"Terlalu jauh (maks {item.MaxRangeTiles:0} tile)";
                return false;
            }

            if (tile == user.GridPosition)
            {
                reason = "Jangan lempar ke kaki sendiri";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Simulasi lemparan: lintasan parabola dari tangan ke tile, dipotong di obstacle pertama yang ditabrak,
        /// lalu hitung siapa saja yang kena ledakan. Mengisi arcPoints (untuk LineRenderer & animasi).
        /// Mengembalikan true bila lintasan bebas (granat jatuh tepat di tile).
        /// </summary>
        public bool SimulateGrenade(Unit thrower, GrenadeDefinition grenade, GridPosition tile, List<BlastHit> hits, out Vector3 impact)
        {
            Vector3 start = thrower.transform.position + Vector3.up * 0.8f; // pivot di tengah badan → kira-kira tinggi bahu
            Vector3 end = levelGrid.GetWorldPosition(tile) + Vector3.up * 0.15f;

            arcPoints[0] = start;
            arcPointCount = 1;
            impact = end;
            bool clear = true;

            for (int i = 1; i <= arcSegments; i++)
            {
                Vector3 previous = arcPoints[i - 1];
                Vector3 next = grenade.EvaluateArc(start, end, (float)i / arcSegments);

                // Segmen lintasan menabrak obstacle → granat memantul jatuh di situ (disederhanakan: meledak di titik tabrak).
                if (Physics.Linecast(previous, next, out RaycastHit hit, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    impact = hit.point + hit.normal * 0.15f;
                    arcPoints[i] = impact;
                    arcPointCount = i + 1;
                    clear = false;
                    break;
                }

                arcPoints[i] = next;
                arcPointCount = i + 1;
            }

            CollectBlastHits(grenade, impact, hits);
            return clear;
        }

        private void CollectBlastHits(GrenadeDefinition grenade, Vector3 impact, List<BlastHit> hits)
        {
            hits.Clear();
            Vector3 blastOrigin = impact + Vector3.up * 0.5f;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                Unit unit = units[i];
                if (unit.IsDead)
                {
                    continue;
                }

                // Jarak horizontal: unit setinggi apa pun di tile tetangga tetap kena (radius 3 m ≈ 1 tile + diagonal).
                float distance = FlatDistance(impact, unit.transform.position);
                int damage = grenade.GetDamageAtDistance(distance);
                if (damage <= 0)
                {
                    continue;
                }

                Vector3 torso = unit.transform.position + Vector3.up * 0.2f;
                bool covered = Physics.Linecast(blastOrigin, torso, obstacleMask, QueryTriggerInteraction.Ignore);
                if (covered)
                {
                    damage = Mathf.RoundToInt(damage * grenade.CoverDamageMultiplier);
                }

                if (damage <= 0)
                {
                    continue;
                }

                hits.Add(new BlastHit
                {
                    unit = unit,
                    damage = damage,
                    limbDamage = Mathf.RoundToInt(damage * grenade.LimbDamageFraction),
                    covered = covered
                });
            }
        }

        // ------------------------------------------------------------------
        // Mode sasaran (pemain)
        // ------------------------------------------------------------------

        /// <summary>Dipanggil tombol item di HUD.</summary>
        public void BeginTargeting(ItemDefinition item)
        {
            Unit user = actionSystem != null ? actionSystem.SelectedUnit : null;
            if (isTargeting || isUsing)
            {
                return;
            }

            if (!CanUse(user, item, out string reason))
            {
                actionSystem?.ReportBlocked(reason);
                return;
            }

            if (actionSystem == null || !actionSystem.TryBeginExternalAction())
            {
                return;
            }

            isTargeting = true;
            targetingUser = user;
            targetingItem = item;
            hasPreview = false;

            CollectRangeTiles(user, item);
            RefreshOverlay();

            // Medkit: diri sendiri langsung jadi preview (kasus paling umum, cukup sekali tap konfirmasi).
            if (item.Targeting == ItemTargeting.FriendlyUnit)
            {
                SetPreview(user.GridPosition);
            }
            else
            {
                SetPreviewText($"{item.DisplayName}: tap tile sasaran (maks {item.MaxRangeTiles:0} tile)", false);
            }

            OnTargetingStarted?.Invoke(user, item);
        }

        public void Cancel()
        {
            if (!isTargeting || isUsing)
            {
                return;
            }

            EndTargeting();
        }

        /// <summary>Tombol LEMPAR/PAKAI di HUD (alternatif tap kedua).</summary>
        public void ConfirmPreview()
        {
            if (!isTargeting || isUsing || !hasPreview || !previewValid)
            {
                return;
            }

            StartCoroutine(PlayerUse());
        }

        private IEnumerator PlayerUse()
        {
            HidePreviewVisuals();
            yield return Use(targetingUser, targetingItem, previewTile);
            EndTargeting();
        }

        private void EndTargeting()
        {
            isTargeting = false;
            hasPreview = false;
            previewValid = false;
            targetingUser = null;
            targetingItem = null;
            HidePreviewVisuals();
            gridVisual.ClearOverlay();
            actionSystem?.EndExternalAction();
            OnTargetingEnded?.Invoke();
        }

        private void HandleTap(Vector2 screenPosition)
        {
            if (!isTargeting || isUsing || ScreenInputBlocker.IsBlocked(screenPosition))
            {
                return;
            }

            if (!TryGetTappedTile(screenPosition, out GridPosition tile))
            {
                return;
            }

            if (hasPreview && previewValid && tile == previewTile)
            {
                StartCoroutine(PlayerUse()); // tap kedua di sasaran yang sama = konfirmasi
                return;
            }

            SetPreview(tile);
        }

        private bool TryGetTappedTile(Vector2 screenPosition, out GridPosition tile)
        {
            Camera targetCamera = cameraController != null && cameraController.Camera != null ? cameraController.Camera : Camera.main;
            Ray ray = targetCamera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, unitTapMask, QueryTriggerInteraction.Ignore))
            {
                Unit unit = hit.collider.GetComponentInParent<Unit>(); // hanya saat tap, bukan per frame
                if (unit != null && !unit.IsDead)
                {
                    tile = unit.GridPosition;
                    return true;
                }
            }

            return levelGrid.TryGetGridPositionFromScreen(targetCamera, screenPosition, out tile);
        }

        private void SetPreview(GridPosition tile)
        {
            hasPreview = true;
            previewTile = tile;
            blastTiles.Clear();
            textBuilder.Clear();

            if (!IsValidTarget(targetingUser, targetingItem, tile, out string reason))
            {
                previewValid = false;
                HidePreviewVisuals();
                RefreshOverlay();
                SetPreviewText($"Tidak bisa: {reason}", false);
                return;
            }

            previewValid = true;
            if (targetingItem is GrenadeDefinition grenade)
            {
                bool clear = SimulateGrenade(targetingUser, grenade, tile, previewHits, out Vector3 impact);
                DrawArc(clear);
                DrawRing(impact, grenade.BlastRadius);
                CollectBlastTiles(impact, grenade.BlastRadius);

                textBuilder.Append(grenade.DisplayName).Append(clear ? ": " : " (MENABRAK obstacle!): ");
                AppendHits(previewHits, targetingUser);
                textBuilder.Append("  -  tap lagi / LEMPAR");
            }
            else if (targetingItem is MedkitDefinition medkit)
            {
                HidePreviewVisuals();
                Unit target = levelGrid.GetOccupant(tile) as Unit;
                int heal = Mathf.Min(medkit.HealAmount, target.MaxHitPoints - target.HitPoints);
                textBuilder.Append(medkit.DisplayName).Append(" → ").Append(target.name)
                    .Append(": +").Append(heal).Append(" HP");
                if (target.Limbs != null && target.Limbs.StatusText.Length > 0 && medkit.RestoresDisabledParts)
                {
                    textBuilder.Append(", pulihkan ").Append(target.Limbs.StatusText.Replace("X ", string.Empty));
                }

                textBuilder.Append("  -  tap lagi / PAKAI");
                blastTiles.Add(tile);
            }

            RefreshOverlay();
            SetPreviewText(textBuilder.ToString(), true);
        }

        private void AppendHits(List<BlastHit> hits, Unit user)
        {
            if (hits.Count == 0)
            {
                textBuilder.Append("tidak ada yang kena");
                return;
            }

            for (int i = 0; i < hits.Count; i++)
            {
                if (i > 0)
                {
                    textBuilder.Append(", ");
                }

                BlastHit hit = hits[i];
                textBuilder.Append(hit.unit.name).Append(" -").Append(hit.damage);
                if (hit.covered)
                {
                    textBuilder.Append(" (cover)");
                }

                if (hit.unit.IsEnemy == user.IsEnemy)
                {
                    textBuilder.Append(" (KAWAN!)");
                }
            }
        }

        private void SetPreviewText(string text, bool valid)
        {
            previewText = text;
            previewValid = valid;
            OnPreviewChanged?.Invoke(text, valid);
        }

        private void CollectRangeTiles(Unit user, ItemDefinition item)
        {
            rangeTiles.Clear();
            int range = Mathf.CeilToInt(item.MaxRangeTiles);
            GridPosition origin = user.GridPosition;
            for (int x = origin.x - range; x <= origin.x + range; x++)
            {
                for (int z = origin.z - range; z <= origin.z + range; z++)
                {
                    GridPosition tile = new GridPosition(x, z);
                    if (levelGrid.IsValidGridPosition(tile) && IsValidTarget(user, item, tile, out _))
                    {
                        rangeTiles.Add(tile);
                    }
                }
            }
        }

        private void CollectBlastTiles(Vector3 impact, float radius)
        {
            blastTiles.Clear();
            int reach = Mathf.CeilToInt(radius / levelGrid.CellSize);
            GridPosition center = levelGrid.GetGridPosition(impact);
            for (int x = center.x - reach; x <= center.x + reach; x++)
            {
                for (int z = center.z - reach; z <= center.z + reach; z++)
                {
                    GridPosition tile = new GridPosition(x, z);
                    if (levelGrid.IsValidGridPosition(tile) && FlatDistance(levelGrid.GetWorldPosition(tile), impact) <= radius)
                    {
                        blastTiles.Add(tile);
                    }
                }
            }
        }

        private void RefreshOverlay()
        {
            gridVisual.ClearOverlay();
            gridVisual.ShowOverlay(rangeTiles, rangeColor);
            if (blastTiles.Count > 0)
            {
                gridVisual.ShowOverlay(blastTiles, targetingItem is MedkitDefinition ? healColor : blastColor);
            }
        }

        // ------------------------------------------------------------------
        // Eksekusi (pemain & AI)
        // ------------------------------------------------------------------

        /// <summary>
        /// Pakai item ke tile. AP & item dipotong di sini (satu tempat untuk aturan biaya).
        /// Coroutine selesai setelah animasi & efek selesai.
        /// </summary>
        public IEnumerator Use(Unit user, ItemDefinition item, GridPosition tile)
        {
            if (!CanUse(user, item, out string reason) || !IsValidTarget(user, item, tile, out reason))
            {
                Debug.Log($"[Item] '{(user != null ? user.name : "-")}' gagal memakai {item?.DisplayName}: {reason}.");
                yield break;
            }

            if (!user.TrySpendActionPoints(user.GetItemCost(item)) || !user.Inventory.TryConsume(item))
            {
                yield break;
            }

            SetUsing(true);
            Vector3 lookTarget = levelGrid.GetWorldPosition(tile);
            Vector3 flat = new Vector3(lookTarget.x - user.transform.position.x, 0f, lookTarget.z - user.transform.position.z);
            if (flat.sqrMagnitude > 0.01f)
            {
                user.transform.rotation = Quaternion.LookRotation(flat);
            }

            if (item is GrenadeDefinition grenade)
            {
                yield return ThrowGrenade(user, grenade, tile);
                if (!user.IsDead && user.Abilities != null)
                {
                    user.Abilities.NotifyAttackPerformed(); // granat membuka Stealth, menghabiskan Quick Aim, dsb.
                }

                yield return CombatReactions.ResolvePending();
            }
            else if (item is MedkitDefinition medkit)
            {
                yield return ApplyMedkit(user, medkit, levelGrid.GetOccupant(tile) as Unit);
            }

            SetUsing(false);
        }

        private IEnumerator ThrowGrenade(Unit thrower, GrenadeDefinition grenade, GridPosition tile)
        {
            SimulateGrenade(thrower, grenade, tile, executeHits, out Vector3 impact);
            if (cameraController != null)
            {
                cameraController.FocusOn(impact);
            }

            // Animasi: gerakkan bola granat menyusuri titik-titik lintasan yang sudah disimulasikan.
            grenadeVisual.gameObject.SetActive(true);
            float totalTime = grenade.FlightTime * (arcPointCount - 1) / arcSegments;
            float elapsed = 0f;
            while (elapsed < totalTime)
            {
                elapsed += Time.deltaTime;
                float f = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, totalTime)) * (arcPointCount - 1);
                int index = Mathf.Min(Mathf.FloorToInt(f), arcPointCount - 2);
                grenadeVisual.position = Vector3.Lerp(arcPoints[index], arcPoints[index + 1], f - index);
                yield return null;
            }

            grenadeVisual.gameObject.SetActive(false);

            // Ledakan: hitung ulang korban di posisi sekarang (bisa berubah sejak preview, mis. ada yang mati).
            CollectBlastHits(grenade, impact, executeHits);
            textBuilder.Clear();
            textBuilder.Append(thrower.name).Append(" melempar ").Append(grenade.DisplayName).Append(": ");
            AppendHits(executeHits, thrower);
            string summary = textBuilder.ToString();
            Debug.Log($"[Item] {summary}");

            for (int i = 0; i < executeHits.Count; i++)
            {
                BlastHit hit = executeHits[i];
                if (hit.unit.IsDead)
                {
                    continue;
                }

                // Damage ledakan lewat pipeline (armor, Marked, Phalanx, ...) dengan pelempar sebagai penyerang.
                Vector3 away = hit.unit.transform.position - impact;
                away.y = 0f;
                DamageInfo info = new DamageInfo(hit.damage, DamageType.Explosive, thrower, impact,
                    away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.down);
                if (hit.unit.Limbs != null && hit.unit.Limbs.HasBodyPlan)
                {
                    hit.unit.Limbs.ApplyBlastDamage(info, hit.limbDamage);
                }
                else
                {
                    hit.unit.TakeDamage(info);
                }
            }

            // Tahap 14: ledakan granat menggoyang kamera, memicu barel & mengikis cover di radius.
            TurnBasedTactics.WorldObjects.Explosion.Notify(impact, grenade.BlastRadius);
            TurnBasedTactics.WorldObjects.Explosion.DamageEnvironment(impact, grenade.BlastRadius, grenade.DamageAtCenter, thrower);

            OnItemUsed?.Invoke(thrower, grenade, summary);
            yield return PlayBlastVisual(impact, grenade.BlastRadius, explosionColor);
        }

        private IEnumerator ApplyMedkit(Unit user, MedkitDefinition medkit, Unit target)
        {
            if (target == null || target.IsDead)
            {
                yield break;
            }

            int healed = target.Heal(medkit.HealAmount);
            if (target.Limbs != null)
            {
                target.Limbs.HealAll(medkit.LimbHealAmount, medkit.RestoresDisabledParts);
            }

            string summary = target == user
                ? $"{user.name} memakai {medkit.DisplayName}: +{healed} HP"
                : $"{user.name} merawat {target.name}: +{healed} HP";
            Debug.Log($"[Item] {summary}");
            OnItemUsed?.Invoke(user, medkit, summary);
            yield return PlayBlastVisual(target.transform.position, 1.2f, healColor);
        }

        /// <summary>Bola transparan membesar lalu memudar (satu objek dipakai ulang, warna lewat material bersama).</summary>
        private IEnumerator PlayBlastVisual(Vector3 center, float radius, Color color)
        {
            blastVisual.gameObject.SetActive(true);
            blastVisual.position = center;
            float elapsed = 0f;
            while (elapsed < explosionDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / explosionDuration);
                blastVisual.localScale = Vector3.one * (radius * 2f * Mathf.Sqrt(t)); // cepat membesar di awal
                Color c = color;
                c.a *= 1f - t;
                blastMaterial.color = c;
                yield return null;
            }

            blastVisual.gameObject.SetActive(false);
        }

        private void SetUsing(bool value)
        {
            isUsing = value;
            OnUsingChanged?.Invoke(value);
        }

        // ------------------------------------------------------------------
        // Event giliran
        // ------------------------------------------------------------------

        private void HandlePhaseChanged(TurnPhase phase)
        {
            if (isTargeting && !isUsing)
            {
                EndTargeting();
            }
        }

        private void HandleBattleEnded(bool playerWon) => HandlePhaseChanged(TurnPhase.Player);

        // ------------------------------------------------------------------
        // Visual
        // ------------------------------------------------------------------

        private void DrawArc(bool clear)
        {
            arcLine.enabled = true;
            arcLine.positionCount = arcPointCount;
            for (int i = 0; i < arcPointCount; i++)
            {
                arcLine.SetPosition(i, arcPoints[i]);
            }

            Color color = clear ? arcColor : blockedArcColor;
            arcLine.startColor = color;
            arcLine.endColor = color;
        }

        private void DrawRing(Vector3 center, float radius)
        {
            ringLine.enabled = true;
            for (int i = 0; i < ringSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / ringSegments;
                ringLine.SetPosition(i, new Vector3(center.x + Mathf.Cos(angle) * radius, 0.08f, center.z + Mathf.Sin(angle) * radius));
            }

            ringLine.startColor = blastColor;
            ringLine.endColor = blastColor;
        }

        private void HidePreviewVisuals()
        {
            arcLine.enabled = false;
            ringLine.enabled = false;
        }

        private LineRenderer CreateLine(string lineName, float width)
        {
            GameObject go = new GameObject(lineName);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = sharedLineMaterial;
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        private GameObject CreateSphere(string sphereName, Color color, Material material)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = sphereName;
            sphere.transform.SetParent(transform, false);
            Destroy(sphere.GetComponent<Collider>()); // visual saja, tidak boleh menghalangi peluru/LoS
            MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material == blastMaterial)
            {
                renderer.sharedMaterial = material;
            }
            else
            {
                renderer.material.color = color; // granat: material sendiri, dibuat sekali
            }

            sphere.SetActive(false);
            return sphere;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
