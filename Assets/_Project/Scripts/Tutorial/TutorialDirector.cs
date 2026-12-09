using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Actions;
using TurnBasedTactics.AI;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.UI;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.Tutorial
{
    /// <summary>
    /// Prolog tutorial 3 langkah (Tahap 16) di scene Battle: 1 prajurit vs 3 Crabman yang DIAM (AI musuh dimatikan).
    ///   1. COVER     — jalan ke tile ber-cover (penanda bersinar menunjukkan contoh terdekat).
    ///   2. FREE-AIM  — kenai tangan/kaki/kepala musuh lewat mode bidik (bukan badan).
    ///   3. SKILL     — pakai skill kelas apa pun (tekan-lama tombol untuk penjelasan).
    /// Tiap langkah selesai lewat EVENT gameplay yang sudah ada (OnAnyUnitTileReached, OnAnyPartHit, OnAnyAbilityUsed),
    /// jadi tutorial tidak menyentuh logika inti (Open/Closed). Aktif bila <see cref="Requested"/> (tombol TUTORIAL di
    /// peta) atau menu Editor "Mainkan Tutorial"; selain itu komponen diam.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TutorialDirector : MonoBehaviour, ISquadProvider
    {
        public const string SessionKey = "TBT_Tutorial";

        /// <summary>Di-set tombol TUTORIAL di Geoscape sebelum memuat scene Battle (statis bertahan antar scene).</summary>
        public static bool Requested { get; set; }

        /// <summary>True selama tutorial berjalan (sistem lain bisa menyesuaikan, mis. tidak auto-save).</summary>
        public static bool IsActive { get; private set; }

        [SerializeField] private UnitDefinition playerUnit;
        [SerializeField] private UnitDefinition enemyUnit;
        [SerializeField, Range(1, 4)] private int enemyCount = 3;
        [SerializeField] private string geoscapeSceneName = "Geoscape";
        [SerializeField] private Color markerColor = new Color(0.3f, 1f, 0.55f, 1f);

        private TutorialStep step;
        private Unit player;
        private GameObject marker;
        private Text header;
        private Text body;
        private Text hint;
        private GameObject panel;
        private GameObject donePanel;
        private RectTransform panelRect;
        private string stepTitle = string.Empty;
        private bool collapsed;
        private float collapseAt = -1f;
        private int toggleRequestedFrame = -1;

        // Panel instruksi menutupi baris belakang papan (tempat musuh). Agar tidak menghalangi tap,
        // panel otomatis mengecil jadi satu baris judul setelah beberapa detik; tap judul untuk membuka lagi.
        private const float ExpandedHeight = 190f;
        private const float CollapsedHeight = 56f;
        private const float AutoCollapseSeconds = 7f;

        public void Configure(UnitDefinition playerDefinition, UnitDefinition enemyDefinition)
        {
            playerUnit = playerDefinition;
            enemyUnit = enemyDefinition;
        }

        private void Awake()
        {
            bool requested = Requested;
            Requested = false;
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(SessionKey, false))
            {
                requested = true;
                UnityEditor.SessionState.SetBool(SessionKey, false);
            }
#endif
            IsActive = requested && playerUnit != null && enemyUnit != null;
            if (!IsActive)
            {
                return;
            }

            SquadSpawner.Provider = this;

            // Musuh diam: EnemyAI dimatikan SEBELUM Start-nya → tidak mendaftar sebagai penjalan fase musuh.
            EnemyAI enemyAI = FindAnyObjectByType<EnemyAI>();
            if (enemyAI != null)
            {
                enemyAI.enabled = false;
            }

            Debug.Log("[Tutorial] Prolog dimulai.");
        }

        public bool TrySpawn(SquadSpawner spawner, StringBuilder composition)
        {
            player = spawner.SpawnUnit(playerUnit, false, "Rekrut_P1");
            for (int i = 0; i < enemyCount; i++)
            {
                spawner.SpawnUnit(enemyUnit, true, $"{enemyUnit.DisplayName}_Latihan{i + 1}");
            }

            composition.Append("TUTORIAL P: ").Append(playerUnit.DisplayName).Append(" | E: ").Append(enemyUnit.DisplayName).Append(" x").Append(enemyCount);
            return player != null;
        }

        private void Start()
        {
            if (!IsActive)
            {
                return;
            }

            BuildUi();
            Unit.OnAnyUnitTileReached += HandleTileReached;
            Unit.OnAnyActionPointsChanged += HandleApChanged;
            UnitLimbs.OnAnyPartHit += HandlePartHit;
            UnitAbilities.OnAnyAbilityUsed += HandleAbilityUsed;
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnBattleEnded += HandleBattleEnded;
            }

            if (FreeAimController.Instance != null)
            {
                FreeAimController.Instance.OnShotResolved += HandleShotResolved;
            }

            Invoke(nameof(BeginCoverStep), 0.2f); // tunggu Unit.Start (grid terisi) sebelum mencari tile cover
        }

        private void OnDestroy()
        {
            if (SquadSpawner.Provider == (ISquadProvider)this)
            {
                SquadSpawner.Provider = null;
            }

            if (!IsActive)
            {
                return;
            }

            IsActive = false;
            Unit.OnAnyUnitTileReached -= HandleTileReached;
            Unit.OnAnyActionPointsChanged -= HandleApChanged;
            UnitLimbs.OnAnyPartHit -= HandlePartHit;
            UnitAbilities.OnAnyAbilityUsed -= HandleAbilityUsed;
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnBattleEnded -= HandleBattleEnded;
            }

            if (FreeAimController.Instance != null)
            {
                FreeAimController.Instance.OnShotResolved -= HandleShotResolved;
            }
        }

        private void Update()
        {
            // Penanda cover berdenyut (hanya transform, tanpa alokasi).
            if (marker != null && marker.activeSelf)
            {
                float pulse = 0.85f + Mathf.Sin(Time.unscaledTime * 5f) * 0.15f;
                marker.transform.localScale = new Vector3(pulse, 0.03f, pulse);
            }

            // Toggle ditunda satu frame: bila panel langsung mengecil saat diklik, pemroses tap dunia di frame
            // yang sama tidak lagi melihat UI di bawah jari dan ikut memilih tile di belakang panel.
            if (toggleRequestedFrame >= 0 && Time.frameCount > toggleRequestedFrame)
            {
                toggleRequestedFrame = -1;
                SetCollapsed(!collapsed);
            }

            if (collapseAt > 0f && Time.unscaledTime >= collapseAt)
            {
                SetCollapsed(true);
            }
        }

        // ------------------------------------------------------------------
        // Langkah
        // ------------------------------------------------------------------

        private void BeginCoverStep()
        {
            step = TutorialStep.Cover;
            if (player != null && UnitActionSystem.Instance != null)
            {
                UnitActionSystem.Instance.SelectUnit(player);
            }

            if (TryFindCoverTile(out GridPosition tile))
            {
                marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = "TutorialCoverMarker";
                Destroy(marker.GetComponent<Collider>());
                marker.GetComponent<MeshRenderer>().sharedMaterial = UnitFactory.GetMaterial(markerColor);
                Vector3 world = LevelGrid.Instance.GetWorldPosition(tile);
                marker.transform.position = new Vector3(world.x, 0.05f, world.z);
            }

            ShowStep("LANGKAH 1/3 — COVER",
                "Tap tile yang BERSINAR hijau (di balik dinding/peti), lalu tap lagi untuk berjalan.\n" +
                "Cover menghalangi peluru musuh: Full cover melindungi seluruh tubuh, Half cover hanya kaki.");
        }

        private void HandleTileReached(Unit unit)
        {
            if (step != TutorialStep.Cover || unit != player)
            {
                return;
            }

            Unit enemy = FindNearestEnemy(unit.transform.position);
            if (enemy == null || CoverSystem.GetCoverAgainst(LevelGrid.Instance, unit.GridPosition, enemy.transform.position) == CoverType.None)
            {
                SetHint("Tile ini TANPA cover dari musuh. Coba tile bersinar.");
                return;
            }

            if (marker != null)
            {
                marker.SetActive(false);
            }

            step = TutorialStep.FreeAimLimb;
            Debug.Log("[Tutorial] Langkah 1 (cover) selesai.");
            ShowStep("LANGKAH 2/3 — FREE-AIM",
                "Tap Crabman untuk masuk mode bidik. Geser bidikan ke TANGAN, KAKI, atau KEPALA lalu tekan TEMBAK.\n" +
                "Tangan hancur = musuh sulit menembak. Kaki hancur = gerak lambat. Kepala = damage x1.5.");
        }

        private void HandlePartHit(UnitLimbs limbs, BodyPartType type, DamageInfo info)
        {
            if (step != TutorialStep.FreeAimLimb || info.Attacker != player || limbs.Unit == null || !limbs.Unit.IsEnemy)
            {
                return;
            }

            if (type == BodyPartType.Torso)
            {
                SetHint("Kena BADAN. Bidik tangan/kaki/kepala untuk efek taktis!");
                return;
            }

            step = TutorialStep.Skill;
            Debug.Log($"[Tutorial] Langkah 2 (free-aim {BodyPartTypes.DisplayName(type)}) selesai.");
            ShowStep("LANGKAH 3/3 — SKILL",
                "Tekan tombol SKILL berwarna di kanan bawah (mis. BULWARK) untuk memakainya.\n" +
                "Tip: TEKAN-LAMA tombol skill, item, atau panel unit untuk melihat penjelasannya.");
            HandleApChanged(player);
        }

        /// <summary>
        /// Tembakan latihan yang tidak mengenai tangan/kaki/kepala (meleset atau kena badan): AP dipulihkan
        /// supaya pemain langsung mencoba lagi, bukan terjebak menunggu giliran berikutnya.
        /// </summary>
        private void HandleShotResolved(int onTarget, int fired)
        {
            if (step != TutorialStep.FreeAimLimb || player == null || player.IsDead)
            {
                return;
            }

            player.ResetActionPoints();
            SetHint(onTarget == 0
                ? "Meleset! AP dipulihkan. Dekati musuh dulu atau bidik lebih teliti, lalu coba lagi."
                : "Kena BADAN. AP dipulihkan: bidik tangan/kaki/kepala lalu coba lagi!");
        }

        private void HandleAbilityUsed(Unit unit, ActiveAbilityDefinition ability, string detail)
        {
            if (step != TutorialStep.Skill || unit != player)
            {
                return;
            }

            Debug.Log($"[Tutorial] Langkah 3 (skill {ability.DisplayName}) selesai.");
            Finish();
        }

        private void HandleApChanged(Unit unit)
        {
            if (unit != player || step == TutorialStep.Done)
            {
                return;
            }

            SetHint(unit.ActionPoints <= 0 ? "AP habis: tekan END TURN. Musuh latihan tidak menyerang." : string.Empty);
        }

        private void HandleBattleEnded(bool playerWon)
        {
            if (step != TutorialStep.Done)
            {
                Finish(); // semua Crabman latihan tumbang lebih dulu: anggap selesai
            }
        }

        private void Finish()
        {
            step = TutorialStep.Done;
            if (marker != null)
            {
                marker.SetActive(false);
            }

            panel.SetActive(false);
            donePanel.SetActive(true);
            GameSessionData session = GameSession.Current;
            if (session != null)
            {
                session.tutorialDone = true;
                GameSession.Save();
            }

            Debug.Log("[Tutorial] SELESAI.");
        }

        private void ReturnToMap()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(geoscapeSceneName);
        }

        // ------------------------------------------------------------------
        // Helper
        // ------------------------------------------------------------------

        private bool TryFindCoverTile(out GridPosition best)
        {
            best = default;
            if (player == null)
            {
                return false;
            }

            LevelGrid grid = LevelGrid.Instance;
            Unit enemy = FindNearestEnemy(player.transform.position);
            if (enemy == null)
            {
                return false;
            }

            GridPosition from = player.GridPosition;
            float bestScore = float.MaxValue;
            bool found = false;
            for (int x = from.x - 5; x <= from.x + 5; x++)
            {
                for (int z = from.z - 1; z <= from.z + 5; z++)
                {
                    GridPosition tile = new GridPosition(x, z);
                    if (!grid.IsValidGridPosition(tile) || !grid.IsWalkable(tile) || grid.HasAnyOccupant(tile))
                    {
                        continue;
                    }

                    CoverType cover = CoverSystem.GetCoverAgainst(grid, tile, enemy.transform.position);
                    if (cover == CoverType.None)
                    {
                        continue;
                    }

                    // Dekat lebih baik; Full cover diberi bonus 2 tile.
                    float score = Mathf.Abs(x - from.x) + Mathf.Abs(z - from.z) - (cover == CoverType.Full ? 2f : 0f);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = tile;
                        found = true;
                    }
                }
            }

            return found;
        }

        private static Unit FindNearestEnemy(Vector3 position)
        {
            Unit best = null;
            float bestDistance = float.MaxValue;
            var units = Unit.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (!units[i].IsEnemy || units[i].IsDead)
                {
                    continue;
                }

                float distance = (units[i].transform.position - position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = units[i];
                }
            }

            return best;
        }

        private void ShowStep(string title, string text)
        {
            stepTitle = title;
            body.text = text;
            SetHint(string.Empty);
            panel.SetActive(true);
            SetCollapsed(false);
        }

        /// <summary>Kecilkan panel ke satu baris (judul + "tap untuk buka") atau tampilkan lengkap.</summary>
        private void SetCollapsed(bool value)
        {
            if (panelRect == null)
            {
                return;
            }

            collapsed = value;
            collapseAt = value ? -1f : Time.unscaledTime + AutoCollapseSeconds;
            panelRect.sizeDelta = new Vector2(panelRect.sizeDelta.x, value ? CollapsedHeight : ExpandedHeight);
            body.gameObject.SetActive(!value);
            hint.gameObject.SetActive(!value);
            header.text = value ? stepTitle + "   <size=22>(tap untuk instruksi)</size>" : stepTitle;
        }

        private void TogglePanel()
        {
            toggleRequestedFrame = Time.frameCount;
        }

        private void SetHint(string text)
        {
            if (hint != null)
            {
                hint.text = text;
                // Petunjuk baru (mis. "tile ini tanpa cover") harus terlihat: buka panel bila sedang kecil.
                if (collapsed && !string.IsNullOrEmpty(text))
                {
                    SetCollapsed(false);
                }
            }
        }

        private void BuildUi()
        {
            BattleHud hud = FindAnyObjectByType<BattleHud>();
            Transform parent = hud != null ? RuntimeUi.SafeAreaOf(hud.transform) : transform;

            Image background = RuntimeUi.NewPanel("TutorialPanel", parent, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1100f, 190f),
                new Color(0.05f, 0.12f, 0.1f, 0.85f), true);
            panel = background.gameObject;
            panelRect = background.rectTransform;
            // Panel bisa di-tap (raycast aktif) untuk buka/tutup; dalam keadaan kecil hanya menutupi satu baris.
            Button toggle = panel.AddComponent<Button>();
            toggle.transition = Selectable.Transition.None;
            toggle.onClick.AddListener(TogglePanel);
            header = RuntimeUi.NewText("Header", panel.transform, 32, TextAnchor.UpperLeft, new Color(0.45f, 1f, 0.6f));
            body = RuntimeUi.NewText("Body", panel.transform, 26, TextAnchor.UpperLeft, Color.white);
            body.rectTransform.offsetMax = new Vector2(-10f, -48f);
            hint = RuntimeUi.NewText("Hint", panel.transform, 24, TextAnchor.LowerLeft, new Color(1f, 0.75f, 0.35f));

            Image done = RuntimeUi.NewPanel("TutorialDone", parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 360f),
                new Color(0.05f, 0.12f, 0.1f, 0.95f), true);
            donePanel = done.gameObject;
            Text doneText = RuntimeUi.NewText("Text", done.transform, 30, TextAnchor.UpperCenter, Color.white);
            doneText.text = "<b><size=44>TUTORIAL SELESAI!</size></b>\n\nCover, Free-Aim ke bagian tubuh, dan skill kelas adalah inti taktik.\n" +
                            "Tekan-lama tombol mana pun untuk penjelasan.";
            Button back = RuntimeUi.NewButton("BackToMap", done.transform, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(360f, 100f),
                new Color(0.95f, 0.55f, 0.15f, 1f), "KE PETA", 36, out _);
            back.onClick.AddListener(ReturnToMap);
            donePanel.SetActive(false);
        }
    }
}
