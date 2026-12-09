using TurnBasedTactics.Abilities;
using TurnBasedTactics.Actions;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// HUD pertempuran (uGUI) untuk mobile. Murni lapisan tampilan: TIDAK berisi aturan game,
    /// hanya mendengar event dari sistem gameplay lalu memperbarui teks/bar, dan meneruskan tombol
    /// ke API gameplay (UnitActionSystem, TurnSystem, FreeAimController, ItemActionSystem).
    ///
    /// Performa Android:
    ///   - Event-driven: tidak ada polling di Update (kecuali fade toast saat sedang tampil).
    ///   - String hanya dibangun saat data berubah, bukan tiap frame → tidak ada sampah GC per frame.
    ///   - Mengubah Text/bar membuat Canvas di-rebuild; karena jarang (per event), biayanya kecil.
    ///     Untuk UI yang sering berubah (mis. timer), pisahkan ke Canvas sendiri.
    /// </summary>
    public class BattleHud : MonoBehaviour
    {
        [Header("Atas")]
        [SerializeField] private Text turnText;
        [SerializeField] private GameObject phaseBanner;
        [SerializeField] private Text phaseText;

        [Header("Panel Unit")]
        [SerializeField] private GameObject unitPanel;
        [SerializeField] private Text unitNameText;
        [SerializeField] private UIBar hpBar;
        [SerializeField] private Text hpText;
        [SerializeField] private Image[] apPips;
        [Tooltip("Urutan sama dengan BodyPartType: Kepala, Badan, Tangan Kiri, Tangan Kanan, Kaki.")]
        [SerializeField] private UIBar[] limbBars;
        [SerializeField] private Text statusText;
        [SerializeField] private Text previewText;

        [Header("Tombol Aksi")]
        [SerializeField] private GameObject actionBar;
        [SerializeField] private Button nextUnitButton;
        [SerializeField] private Button overwatchButton;
        [SerializeField] private Text overwatchButtonText;
        [SerializeField] private Button endTurnButton;

        [Header("Item")]
        [Tooltip("Satu tombol per slot inventori unit terpilih (slot lebih = tombol disembunyikan).")]
        [SerializeField] private GameObject itemBar;
        [SerializeField] private Button[] itemButtons;
        [SerializeField] private Text[] itemButtonTexts;
        [SerializeField] private GameObject itemPanel;
        [SerializeField] private Text itemText;
        [SerializeField] private Button itemConfirmButton;
        [SerializeField] private Text itemConfirmText;
        [SerializeField] private Button itemCancelButton;

        [Header("Toast")]
        [SerializeField] private CanvasGroup toastGroup;
        [SerializeField] private Text toastText;
        [SerializeField, Min(0.1f)] private float toastDuration = 2f;

        [Header("Mode Bidik")]
        [SerializeField] private GameObject aimPanel;
        [SerializeField] private Text aimInfoText;
        [SerializeField] private Text aimPartText;
        [SerializeField] private Button fireButton;
        [SerializeField] private Text fireButtonText;
        [SerializeField] private Button cancelButton;
        [SerializeField] private GameObject targetPanel;
        [SerializeField] private Text targetText;

        [Header("Akhir Pertempuran")]
        [SerializeField] private GameObject endPanel;
        [SerializeField] private Text endText;
        [SerializeField] private Button restartButton;

        [Header("Warna")]
        [SerializeField] private Color apFullColor = new Color(1f, 0.82f, 0.25f);
        [SerializeField] private Color apEmptyColor = new Color(1f, 1f, 1f, 0.15f);

        private UnitActionSystem actionSystem;
        private TurnSystem turnSystem;
        private FreeAimController freeAim;
        private OverwatchSystem overwatch;
        private ItemActionSystem itemSystem;
        private Unit selectedUnit;
        private float toastTimer;

        // Tahap 16: dipakai HudTooltips untuk memasang tooltip tekan-lama tanpa mengubah layout HUD.
        public Button[] ItemButtons => itemButtons;
        public Button OverwatchButton => overwatchButton;
        public GameObject UnitPanel => unitPanel;

        private void Start()
        {
            // Tahap 20 Pass 2: tema "Dark Tactical" (panel gelap, aksen Cyan/Amber, dock aksi, ikon + pip AP).
            // Ditambahkan di runtime agar scene lama tidak perlu dibangun ulang; urutan eksekusi themer 1000 → berjalan
            // setelah semua HUD (BattleHud, AbilityBarView, BattleQoLHud) membuat tombolnya.
            if (GetComponent<BattleHudThemer>() == null)
            {
                gameObject.AddComponent<BattleHudThemer>();
            }

            actionSystem = UnitActionSystem.Instance;
            turnSystem = TurnSystem.Instance;
            freeAim = FreeAimController.Instance;
            overwatch = OverwatchSystem.Instance;
            itemSystem = ItemActionSystem.Instance;

            // --- Event gameplay → tampilan
            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged += HandleSelectedUnitChanged;
                actionSystem.OnBusyChanged += HandleBusyChanged;
                actionSystem.OnPathPreviewChanged += HandlePathPreviewChanged;
                actionSystem.OnActionBlocked += HandleActionBlocked;
            }

            if (turnSystem != null)
            {
                turnSystem.OnPhaseChanged += HandlePhaseChanged;
                turnSystem.OnTurnChanged += HandleTurnChanged;
                turnSystem.OnBattleEnded += HandleBattleEnded;
                turnSystem.OnPhaseStartResolved += HandlePhaseStartResolved;
            }

            UnitAbilities.OnAnyAbilityUsed += HandleAnyAbilityUsed;
            UnitAbilities.OnAnyPassiveTriggered += HandleAnyPassiveTriggered;
            UnitAbilities.OnAnyStatusChanged += HandleAnyStatusChanged;

            if (freeAim != null)
            {
                freeAim.OnAimStarted += HandleAimStarted;
                freeAim.OnAimEnded += HandleAimEnded;
                freeAim.OnAimTextChanged += RefreshAimTexts;
            }

            if (overwatch != null)
            {
                overwatch.OnOverwatchChanged += HandleOverwatchChanged;
                overwatch.OnReactionFired += HandleReactionFired;
            }

            if (itemSystem != null)
            {
                itemSystem.OnTargetingStarted += HandleItemTargetingStarted;
                itemSystem.OnTargetingEnded += HandleItemTargetingEnded;
                itemSystem.OnPreviewChanged += HandleItemPreviewChanged;
                itemSystem.OnItemUsed += HandleItemUsed;
                itemSystem.OnUsingChanged += HandleItemUsingChanged;
            }

            Unit.OnAnyActionPointsChanged += HandleAnyActionPointsChanged;
            Unit.OnAnyUnitDied += HandleAnyUnitDied;
            Unit.OnAnyUnitHealed += HandleAnyUnitHealed;
            UnitLimbs.OnAnyLimbDamaged += HandleAnyLimbDamaged;
            UnitLimbs.OnAnyLimbsHealed += HandleAnyLimbsHealed;
            UnitInventory.OnAnyInventoryChanged += HandleAnyInventoryChanged;

            // --- Tombol → gameplay
            nextUnitButton.onClick.AddListener(() => actionSystem?.SelectNextUnit());
            overwatchButton.onClick.AddListener(() => actionSystem?.TryOverwatchSelected());
            endTurnButton.onClick.AddListener(() => turnSystem?.EndTurn());
            fireButton.onClick.AddListener(() => freeAim?.Fire());
            cancelButton.onClick.AddListener(() => freeAim?.Cancel());
            restartButton.onClick.AddListener(RestartBattle);
            for (int i = 0; i < itemButtons.Length; i++)
            {
                int slot = i; // salin index untuk closure (dibuat sekali di Start, bukan per frame)
                itemButtons[i].onClick.AddListener(() => UseItemSlot(slot));
            }

            itemConfirmButton.onClick.AddListener(() => itemSystem?.ConfirmPreview());
            itemCancelButton.onClick.AddListener(() => itemSystem?.Cancel());
            itemPanel.SetActive(false);

            aimPanel.SetActive(false);
            endPanel.SetActive(false);
            phaseBanner.SetActive(false);
            previewText.gameObject.SetActive(false);
            toastGroup.alpha = 0f;

            HandleTurnChanged(turnSystem != null ? turnSystem.TurnNumber : 1);
            HandleSelectedUnitChanged(actionSystem != null ? actionSystem.SelectedUnit : null);
        }

        private void OnDestroy()
        {
            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged -= HandleSelectedUnitChanged;
                actionSystem.OnBusyChanged -= HandleBusyChanged;
                actionSystem.OnPathPreviewChanged -= HandlePathPreviewChanged;
                actionSystem.OnActionBlocked -= HandleActionBlocked;
            }

            if (turnSystem != null)
            {
                turnSystem.OnPhaseChanged -= HandlePhaseChanged;
                turnSystem.OnTurnChanged -= HandleTurnChanged;
                turnSystem.OnBattleEnded -= HandleBattleEnded;
                turnSystem.OnPhaseStartResolved -= HandlePhaseStartResolved;
            }

            UnitAbilities.OnAnyAbilityUsed -= HandleAnyAbilityUsed;
            UnitAbilities.OnAnyPassiveTriggered -= HandleAnyPassiveTriggered;
            UnitAbilities.OnAnyStatusChanged -= HandleAnyStatusChanged;

            if (freeAim != null)
            {
                freeAim.OnAimStarted -= HandleAimStarted;
                freeAim.OnAimEnded -= HandleAimEnded;
                freeAim.OnAimTextChanged -= RefreshAimTexts;
            }

            if (overwatch != null)
            {
                overwatch.OnOverwatchChanged -= HandleOverwatchChanged;
                overwatch.OnReactionFired -= HandleReactionFired;
            }

            if (itemSystem != null)
            {
                itemSystem.OnTargetingStarted -= HandleItemTargetingStarted;
                itemSystem.OnTargetingEnded -= HandleItemTargetingEnded;
                itemSystem.OnPreviewChanged -= HandleItemPreviewChanged;
                itemSystem.OnItemUsed -= HandleItemUsed;
                itemSystem.OnUsingChanged -= HandleItemUsingChanged;
            }

            Unit.OnAnyActionPointsChanged -= HandleAnyActionPointsChanged;
            Unit.OnAnyUnitDied -= HandleAnyUnitDied;
            Unit.OnAnyUnitHealed -= HandleAnyUnitHealed;
            UnitLimbs.OnAnyLimbDamaged -= HandleAnyLimbDamaged;
            UnitLimbs.OnAnyLimbsHealed -= HandleAnyLimbsHealed;
            UnitInventory.OnAnyInventoryChanged -= HandleAnyInventoryChanged;
            SetObservedUnit(null);
        }

        private void Update()
        {
            // Satu-satunya kerja per frame: memudarkan toast, dan hanya saat toast tampil.
            if (toastTimer <= 0f)
            {
                return;
            }

            toastTimer -= Time.unscaledDeltaTime;
            toastGroup.alpha = Mathf.Clamp01(toastTimer / 0.4f); // pudar di 0.4 detik terakhir
        }

        // ------------------------------------------------------------------
        // Handler event
        // ------------------------------------------------------------------

        private void HandleSelectedUnitChanged(Unit unit)
        {
            SetObservedUnit(unit);
            RefreshUnitPanel();
            RefreshActionButtons();
        }

        /// <summary>Pindah langganan OnDamaged ke unit yang sedang ditampilkan.</summary>
        private void SetObservedUnit(Unit unit)
        {
            if (selectedUnit != null)
            {
                selectedUnit.OnDamaged -= HandleSelectedUnitDamaged;
            }

            selectedUnit = unit;
            if (selectedUnit != null)
            {
                selectedUnit.OnDamaged += HandleSelectedUnitDamaged;
            }
        }

        private void HandleSelectedUnitDamaged(Unit unit, int amount) => RefreshUnitPanel();

        private void HandleAnyActionPointsChanged(Unit unit)
        {
            if (unit == selectedUnit)
            {
                RefreshUnitPanel();
                RefreshActionButtons();
            }
        }

        private void HandleAnyLimbDamaged(UnitLimbs limbs, BodyPartType part, int damage, int remaining)
        {
            if (limbs.Unit == selectedUnit)
            {
                RefreshUnitPanel();
            }
        }

        private void HandleAnyUnitHealed(Unit unit, int amount)
        {
            if (unit == selectedUnit)
            {
                RefreshUnitPanel();
            }
        }

        private void HandleAnyLimbsHealed(UnitLimbs limbs)
        {
            if (limbs.Unit == selectedUnit)
            {
                RefreshUnitPanel();
            }
        }

        private void HandleAnyInventoryChanged(Unit unit)
        {
            if (unit == selectedUnit)
            {
                RefreshActionButtons();
            }
        }

        private void HandleBusyChanged(bool busy) => RefreshActionButtons();

        private void HandlePathPreviewChanged(int apCost)
        {
            previewText.gameObject.SetActive(apCost > 0);
            if (apCost > 0)
            {
                previewText.text = $"MOVE: {apCost} AP  -  tap again to confirm";
            }
        }

        private void HandleActionBlocked(string reason) => ShowToast($"Blocked: {reason}");

        private void HandlePhaseChanged(TurnPhase phase)
        {
            bool enemyPhase = phase == TurnPhase.Enemy;
            phaseBanner.SetActive(enemyPhase);
            phaseText.text = "ENEMY PHASE";
            RefreshActionButtons();
        }

        private void HandlePhaseStartResolved(TurnPhase phase)
        {
            RefreshUnitPanel();
            RefreshActionButtons();
        }

        private void HandleAnyAbilityUsed(Unit user, ActiveAbilityDefinition ability, string summary)
        {
            ShowToast(summary);
            RefreshUnitPanel();
            RefreshActionButtons();
        }

        private void HandleAnyPassiveTriggered(Unit owner, string passiveName, string detail) =>
            ShowToast($"{passiveName}: {owner.ClassName} {detail}");

        private void HandleAnyStatusChanged(Unit unit)
        {
            if (unit == selectedUnit)
            {
                RefreshUnitPanel();
                RefreshActionButtons();
            }
        }

        private void HandleTurnChanged(int turnNumber)
        {
            turnText.text = $"TURN {turnNumber}";
            ShowToast($"TURN {turnNumber}: YOUR MOVE");
            RefreshUnitPanel();
            RefreshActionButtons();
        }

        private void HandleOverwatchChanged(Unit unit)
        {
            if (unit == selectedUnit)
            {
                RefreshUnitPanel();
                RefreshActionButtons();
            }
        }

        private void HandleReactionFired(Unit watcher, Unit target) =>
            ShowToast($"OVERWATCH! {watcher.ClassName} fires at {target.ClassName}");

        private void HandleAnyUnitDied(Unit unit) => ShowToast($"{unit.ClassName} KIA");

        private string endDetail = string.Empty;

        /// <summary>
        /// Ganti fungsi tombol akhir pertempuran (default: MAIN LAGI = reload scene).
        /// MissionBridge memakainya untuk "KE PETA" saat misi Geoscape.
        /// </summary>
        public void ConfigureEndButton(string label, UnityEngine.Events.UnityAction action)
        {
            restartButton.onClick.RemoveAllListeners();
            restartButton.onClick.AddListener(action ?? RestartBattle);
            Text labelText = restartButton.GetComponentInChildren<Text>(true);
            if (labelText != null && !string.IsNullOrEmpty(label))
            {
                labelText.text = label;
            }
        }

        /// <summary>Teks tambahan di bawah MENANG/KALAH (mis. ringkasan misi). Aman dipanggil sebelum/sesudah event akhir.</summary>
        public void SetEndDetail(string detail)
        {
            endDetail = detail ?? string.Empty;
            if (!string.IsNullOrEmpty(endDetail))
            {
                // Ringkasan misi beberapa baris: perbesar area teks ke atas tombol (sekali, bukan per frame).
                RectTransform rect = endText.rectTransform;
                rect.sizeDelta = new Vector2(1400f, 560f);
                rect.anchoredPosition = new Vector2(0f, 250f);
                endText.verticalOverflow = VerticalWrapMode.Overflow;
                endText.supportRichText = true;
            }

            if (endPanel.activeSelf)
            {
                endText.text = BuildEndText(TurnSystem.Instance == null || lastBattleWon);
            }
        }

        private bool lastBattleWon;

        private string BuildEndText(bool playerWon)
        {
            string title = playerWon ? "VICTORY" : "DEFEAT";
            return string.IsNullOrEmpty(endDetail) ? title : $"{title}\n<size=30>{endDetail}</size>";
        }

        private void HandleBattleEnded(bool playerWon)
        {
            lastBattleWon = playerWon;
            endPanel.SetActive(true);
            endText.text = BuildEndText(playerWon);
            endText.color = playerWon ? new Color(0.45f, 1f, 0.5f) : new Color(1f, 0.4f, 0.35f);
            phaseBanner.SetActive(false);
            RefreshActionButtons();
        }

        // ------------------------------------------------------------------
        // Mode bidik
        // ------------------------------------------------------------------

        private void HandleAimStarted(Unit shooter, Unit target)
        {
            aimPanel.SetActive(true);
            unitPanel.SetActive(false);
            actionBar.SetActive(false);
            itemBar.SetActive(false);
            previewText.gameObject.SetActive(false);

            WeaponDefinition weapon = freeAim.CurrentWeapon;
            fireButtonText.text = weapon != null ? $"FIRE\n{shooter.ShotCost} AP" : "FIRE";
            RefreshAimTexts();
        }

        private void HandleAimEnded()
        {
            aimPanel.SetActive(false);
            actionBar.SetActive(true);
            itemBar.SetActive(true);
            RefreshUnitPanel();
            RefreshActionButtons();
        }

        private void RefreshAimTexts()
        {
            if (freeAim == null || !aimPanel.activeSelf)
            {
                return;
            }

            aimInfoText.text = freeAim.InfoText;
            aimPartText.text = freeAim.IsFiring ? string.Empty : $"{freeAim.PartEstimateText}\nDrag to aim";
            targetText.text = freeAim.TargetLimbText;
            targetPanel.SetActive(freeAim.TargetLimbText.Length > 0);

            bool canPress = freeAim.IsAiming && !freeAim.IsFiring;
            fireButton.interactable = canPress;
            cancelButton.interactable = canPress;
        }

        // ------------------------------------------------------------------
        // Mode item
        // ------------------------------------------------------------------

        private void UseItemSlot(int slot)
        {
            if (itemSystem == null || selectedUnit == null || slot >= selectedUnit.Inventory.SlotCount)
            {
                return;
            }

            itemSystem.BeginTargeting(selectedUnit.Inventory.GetItem(slot));
        }

        private void HandleItemTargetingStarted(Unit user, ItemDefinition item)
        {
            itemPanel.SetActive(true);
            actionBar.SetActive(false);
            itemBar.SetActive(false);
            unitPanel.SetActive(false);
            previewText.gameObject.SetActive(false);
            string verb = item.Targeting == ItemTargeting.GroundTile ? "THROW" : "USE";
            itemConfirmText.text = $"{verb}\n{user.GetItemCost(item)} AP";
            itemCancelButton.interactable = true;
        }

        private void HandleItemTargetingEnded()
        {
            itemPanel.SetActive(false);
            actionBar.SetActive(true);
            itemBar.SetActive(true);
            RefreshUnitPanel();
            RefreshActionButtons();
        }

        private void HandleItemPreviewChanged(string text, bool valid)
        {
            itemText.text = text;
            itemConfirmButton.interactable = valid && !itemSystem.IsUsing;
        }

        private void HandleItemUsingChanged(bool usingItem)
        {
            itemConfirmButton.interactable = !usingItem && itemSystem.PreviewValid;
            itemCancelButton.interactable = !usingItem;
        }

        private void HandleItemUsed(Unit user, ItemDefinition item, string summary) => ShowToast(summary);

        // ------------------------------------------------------------------
        // Panel unit & tombol
        // ------------------------------------------------------------------

        private void RefreshUnitPanel()
        {
            bool show = selectedUnit != null && !selectedUnit.IsDead && (freeAim == null || !freeAim.IsAiming) &&
                        (itemSystem == null || !itemSystem.IsTargeting);
            unitPanel.SetActive(show);
            if (!show)
            {
                return;
            }

            Unit unit = selectedUnit;
            string displayName = unit.ClassName;
            // Tahap 20: tanpa suffix internal "(Engineer_P1)"; status siaga ditulis dalam Inggris.
            string upperName = displayName.ToUpperInvariant();
            unitNameText.text = unit.IsOnOverwatch ? $"{upperName}   <color=#FF9800>ON WATCH</color>" : upperName;

            hpBar.SetFraction((float)unit.HitPoints / Mathf.Max(1, unit.MaxHitPoints));
            hpText.text = $"{unit.HitPoints}/{unit.MaxHitPoints}";

            for (int i = 0; i < apPips.Length; i++)
            {
                apPips[i].gameObject.SetActive(i < unit.MaxActionPoints);
                apPips[i].color = i < unit.ActionPoints ? apFullColor : apEmptyColor;
            }

            UnitLimbs limbs = unit.Limbs;
            for (int i = 0; i < limbBars.Length; i++)
            {
                BodyPartType part = (BodyPartType)i;
                bool hasPart = limbs != null && limbs.HasPart(part);
                limbBars[i].gameObject.SetActive(hasPart);
                if (hasPart)
                {
                    limbBars[i].SetFraction((float)limbs.GetHitPoints(part) / Mathf.Max(1, limbs.GetMaxHitPoints(part)));
                }
            }

            // Luka limb + status effect/pasif aktif (string dibangun hanya saat event, bukan per frame).
            string wounds = limbs != null && limbs.StatusText.Length > 0 ? $"Luka: {limbs.StatusText}" : string.Empty;
            string statuses = unit.Abilities != null ? unit.Abilities.BuildStatusDescription() : string.Empty;
            statusText.text = wounds.Length > 0 && statuses.Length > 0 ? $"{wounds} | {statuses}" : wounds + statuses;
        }

        private void RefreshActionButtons()
        {
            bool playerPhase = turnSystem == null || turnSystem.IsPlayerPhase;
            bool busy = actionSystem != null && actionSystem.IsBusy;
            bool canAct = playerPhase && !busy;

            endTurnButton.interactable = canAct;
            nextUnitButton.interactable = canAct;

            bool canOverwatch = canAct && selectedUnit != null && overwatch != null &&
                                overwatch.CanEnterOverwatch(selectedUnit, out _);
            overwatchButton.interactable = canOverwatch;
            overwatchButtonText.text = selectedUnit != null && selectedUnit.IsOnOverwatch ? "ON WATCH" : "OVERWATCH";

            // Tombol item: satu per slot inventori unit terpilih, label "GRANAT x2 · 2 AP".
            int slots = selectedUnit != null ? selectedUnit.Inventory.SlotCount : 0;
            for (int i = 0; i < itemButtons.Length; i++)
            {
                bool hasSlot = i < slots;
                itemButtons[i].gameObject.SetActive(hasSlot);
                if (!hasSlot)
                {
                    continue;
                }

                ItemDefinition item = selectedUnit.Inventory.GetItem(i);
                int charges = selectedUnit.Inventory.GetCharges(i);
                itemButtonTexts[i].text = $"{item.ButtonLabel} x{charges}\n{selectedUnit.GetItemCost(item)} AP";
                itemButtons[i].interactable = canAct && itemSystem != null && itemSystem.CanUse(selectedUnit, item, out _);
            }
        }

        /// <summary>Tampilkan/sembunyikan panel unit + bar aksi + bar item (dipakai mode sasaran skill).</summary>
        public void SetMainBarsVisible(bool visible)
        {
            actionBar.SetActive(visible);
            itemBar.SetActive(visible);
            if (visible)
            {
                RefreshUnitPanel();
                RefreshActionButtons();
            }
            else
            {
                unitPanel.SetActive(false);
                previewText.gameObject.SetActive(false);
            }
        }

        public void ShowToast(string message)
        {
            toastText.text = message;
            toastGroup.alpha = 1f;
            toastTimer = toastDuration;
        }

        private static void RestartBattle()
        {
            Scene scene = SceneManager.GetActiveScene();
            SceneManager.LoadScene(scene.name);
        }
    }
}
