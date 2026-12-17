using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Actions;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Bar tombol skill dinamis di zona jempol kanan, tepat di atas bar item.
    ///
    /// - Dibangun saat runtime (tidak bergantung pada urutan setup Canvas) di bawah "SafeArea" canvas HUD.
    /// - Tombol di-POOL: dibuat sekali (maxButtons), lalu hanya diisi ulang saat unit/AP/cooldown berubah.
    /// - Bila skill lebih banyak dari lebar bar, bar jadi ScrollRect horizontal (geser jempol).
    /// - Polesan akhir: tombol disusun HorizontalLayoutGroup (rata kanan) dan LEBAR BAR mengikuti jumlah tombol aktif
    ///   (maks. barSize.x), sehingga dock kanan bawah (BattleHudThemer) tidak menyisakan ruang kosong di kiri.
    ///   Biaya AP tidak ditulis di label; dikirim ke TacticalButtonDecor.SetApCost → pip seragam / badge FREE.
    /// - Panel passive kecil di bawah tombol menunjukkan nama passive kelas.
    /// - Mode sasaran skill: bar & HUD utama disembunyikan, muncul teks preview + PAKAI (kanan) / BATAL (kiri),
    ///   posisi sama dengan mode item/bidik supaya memori otot jempol konsisten.
    ///
    /// Semua refresh dipicu event (pilih unit, AP berubah, status berubah, fase) — tidak ada kerja di Update
    /// kecuali Update kosong tidak ada sama sekali.
    /// Trade-off Android: ScrollRect + Mask menambah 1 draw call stencil; dipilih daripada grid multi-baris
    /// karena tinggi layar landscape terbatas dan zona jempol kanan sudah berisi 2 baris tombol.
    /// </summary>
    public class AbilityBarView : MonoBehaviour
    {
        [SerializeField] private BattleHud hud;

        [Header("Layout (unit referensi 1920x1080)")]
        [SerializeField] private Vector2 barOffset = new Vector2(-24f, 326f);
        [SerializeField] private Vector2 barSize = new Vector2(724f, 118f);
        [SerializeField] private Vector2 buttonSize = new Vector2(176f, 104f);
        [SerializeField, Min(0f)] private float buttonGap = 12f;
        [SerializeField, Range(2, 10)] private int maxButtons = 6;

        [Header("Warna")]
        [SerializeField] private Color disabledTint = new Color(0.35f, 0.35f, 0.38f, 1f);
        [SerializeField] private Color panelColor = new Color(0.08f, 0.1f, 0.14f, 0.82f);
        [SerializeField] private Color confirmColor = new Color(0.55f, 0.3f, 0.85f, 1f);
        [SerializeField] private Color cancelColor = new Color(0.32f, 0.34f, 0.38f, 1f);

        private struct SkillButton
        {
            public GameObject root;
            public Button button;
            public Image image;
            public Text label;
            public TacticalButtonDecor decor;
        }

        private readonly List<SkillButton> buttons = new List<SkillButton>(8);
        private readonly List<ActiveAbilitySlot> shownSlots = new List<ActiveAbilitySlot>(8);

        private Font font;
        private GameObject passivePlate;
        private RectTransform barRoot;
        private RectTransform actionBarRect; // baris NEXT UNIT/OVERWATCH/END TURN: lebar acuan dock
        private RectTransform content;
        private ScrollRect scroll;
        private Text passiveText;

        private GameObject targetPanel;
        private Text targetText;
        private Button confirmButton;
        private Text confirmText;
        private Button cancelButton;

        private UnitActionSystem actionSystem;
        private AbilityActionSystem abilityActions;
        private FreeAimController freeAim;
        private TurnSystem turnSystem;
        private Unit selected;

        private void Start()
        {
            actionSystem = UnitActionSystem.Instance;
            abilityActions = AbilityActionSystem.Instance;
            freeAim = FreeAimController.Instance;
            turnSystem = TurnSystem.Instance;
            if (hud == null)
            {
                hud = GetComponent<BattleHud>();
            }

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Transform parent = transform.Find("SafeArea");
            BuildBar(parent != null ? parent : transform);
            actionBarRect = (parent != null ? parent : transform).Find("ActionBar") as RectTransform;
            BuildTargetPanel(parent != null ? parent : transform);

            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged += HandleSelected;
                actionSystem.OnBusyChanged += HandleBusy;
                selected = actionSystem.SelectedUnit;
            }

            if (abilityActions != null)
            {
                abilityActions.OnTargetingStarted += HandleTargetingStarted;
                abilityActions.OnTargetingEnded += HandleTargetingEnded;
                abilityActions.OnPreviewChanged += HandlePreviewChanged;
            }

            if (freeAim != null)
            {
                freeAim.OnAimStarted += HandleAimStarted;
                freeAim.OnAimEnded += Refresh;
            }

            if (turnSystem != null)
            {
                turnSystem.OnPhaseChanged += HandlePhase;
                turnSystem.OnPhaseStartResolved += HandlePhase;
                turnSystem.OnBattleEnded += HandleBattleEnded;
            }

            Unit.OnAnyActionPointsChanged += HandleUnitEvent;
            Unit.OnAnyFactionChanged += HandleUnitEvent;
            UnitAbilities.OnAnyStatusChanged += HandleUnitEvent;
            UnitAbilities.OnAnyAbilityExecuting += HandleExecuting;
            Refresh();
        }

        private void OnDestroy()
        {
            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged -= HandleSelected;
                actionSystem.OnBusyChanged -= HandleBusy;
            }

            if (abilityActions != null)
            {
                abilityActions.OnTargetingStarted -= HandleTargetingStarted;
                abilityActions.OnTargetingEnded -= HandleTargetingEnded;
                abilityActions.OnPreviewChanged -= HandlePreviewChanged;
            }

            if (freeAim != null)
            {
                freeAim.OnAimStarted -= HandleAimStarted;
                freeAim.OnAimEnded -= Refresh;
            }

            if (turnSystem != null)
            {
                turnSystem.OnPhaseChanged -= HandlePhase;
                turnSystem.OnPhaseStartResolved -= HandlePhase;
                turnSystem.OnBattleEnded -= HandleBattleEnded;
            }

            Unit.OnAnyActionPointsChanged -= HandleUnitEvent;
            Unit.OnAnyFactionChanged -= HandleUnitEvent;
            UnitAbilities.OnAnyStatusChanged -= HandleUnitEvent;
            UnitAbilities.OnAnyAbilityExecuting -= HandleExecuting;
        }

        // ------------------------------------------------------------------
        // Event
        // ------------------------------------------------------------------

        private void HandleSelected(Unit unit)
        {
            selected = unit;
            Refresh();
        }

        private void HandleBusy(bool busy) => Refresh();
        private void HandlePhase(TurnPhase phase) => Refresh();
        private void HandleBattleEnded(bool playerWon) => Refresh();
        private void HandleExecuting(bool executing) => Refresh();
        private void HandleAimStarted(Unit shooter, Unit target) => barRoot.gameObject.SetActive(false);

        private void HandleUnitEvent(Unit unit)
        {
            if (unit == selected)
            {
                Refresh();
            }
        }

        private void HandleTargetingStarted(Unit user, ActiveAbilitySlot slot)
        {
            barRoot.gameObject.SetActive(false);
            targetPanel.SetActive(true);
            if (hud != null)
            {
                hud.SetMainBarsVisible(false);
            }

            confirmText.text = $"USE\n{user.Abilities.GetCost(slot)} AP";
            confirmButton.interactable = false;
            cancelButton.interactable = true;
        }

        private void HandleTargetingEnded()
        {
            targetPanel.SetActive(false);
            if (hud != null)
            {
                hud.SetMainBarsVisible(true);
            }

            Refresh();
        }

        private void HandlePreviewChanged(string text, bool valid)
        {
            targetText.text = text;
            confirmButton.interactable = valid && !abilityActions.IsUsing;
            cancelButton.interactable = !abilityActions.IsUsing;
        }

        // ------------------------------------------------------------------
        // Isi tombol
        // ------------------------------------------------------------------

        private void Refresh()
        {
            if (barRoot == null)
            {
                return;
            }

            bool targeting = abilityActions != null && abilityActions.IsTargeting;
            bool visible = !targeting && selected != null && selected.IsSoldier && !selected.IsEnemy &&
                           selected.Abilities != null && selected.Abilities.Actives.Count > 0 &&
                           turnSystem != null && turnSystem.IsPlayerPhase &&
                           (freeAim == null || !freeAim.IsAiming);
            barRoot.gameObject.SetActive(visible);
            if (!visible)
            {
                return;
            }

            UnitAbilities abilities = selected.Abilities;
            bool canAct = actionSystem != null && !actionSystem.IsBusy && !selected.IsMoving;
            shownSlots.Clear();
            for (int i = 0; i < abilities.Actives.Count && shownSlots.Count < maxButtons; i++)
            {
                shownSlots.Add(abilities.Actives[i]);
            }

            int shown = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                SkillButton b = buttons[i];
                if (i >= shownSlots.Count)
                {
                    b.root.SetActive(false);
                    continue;
                }

                ActiveAbilitySlot slot = shownSlots[i];
                ActiveAbilityDefinition def = slot.Definition;
                bool usable = canAct && abilities.CanUse(slot, out _);
                b.root.SetActive(true);
                // Tahap 20: semua tombol skill memakai gaya taktis seragam (latar gelap + aksen); warna kelas tidak lagi
                // dipakai sebagai latar (teks putih di atas kuning/hijau terang sulit dibaca). Status nonaktif = ColorBlock.
                b.image.color = TacticalTheme.PanelColor;
                b.button.interactable = usable;

                // Label = nama saja (+ "CD n" bila cooldown). Biaya AP → pip/FREE lewat decor, bukan teks.
                if (b.decor == null)
                {
                    b.decor = b.root.GetComponent<TacticalButtonDecor>();
                    buttons[i] = b;
                }

                if (b.decor != null)
                {
                    b.decor.SetApCost(abilities.GetCost(slot));
                }

                b.label.text = slot.Cooldown > 0 ? $"{def.ButtonLabel}\nCD {slot.Cooldown}" : def.ButtonLabel;
                shown++;
            }

            // Lebar konten = jumlah tombol aktif (HorizontalLayoutGroup menyusun posisinya). Bar ikut menyempit
            // (anchor kanan) agar dock tidak punya ruang kosong; bila lebih lebar dari barSize.x → bisa digeser.
            float contentWidth = shown > 0 ? shown * buttonSize.x + (shown - 1) * buttonGap : 0f;
            // Baris skill minimal selebar baris aksi di bawahnya: bila skill sedikit (1-2), tombol MELEBAR mengisi
            // baris (childForceExpandWidth) sehingga dock tidak punya celah kosong di kiri atas.
            float rowWidth = actionBarRect != null ? actionBarRect.rect.width : 0f;
            if (shown > 0 && rowWidth > contentWidth && rowWidth <= barSize.x)
            {
                contentWidth = rowWidth;
            }
            content.sizeDelta = new Vector2(contentWidth, buttonSize.y);
            bool overflow = contentWidth > barSize.x;
            scroll.horizontal = overflow;
            float barWidth = Mathf.Min(contentWidth, barSize.x);
            barRoot.sizeDelta = new Vector2(barWidth, barSize.y);
            content.anchoredPosition = overflow ? content.anchoredPosition : Vector2.zero;

            passiveText.text = BuildPassiveLine(abilities);
            passivePlate.SetActive(passiveText.text.Length > 0);
        }

        private static string BuildPassiveLine(UnitAbilities abilities)
        {
            if (abilities.Passives.Count == 0)
            {
                return string.Empty;
            }

            // Dipanggil hanya saat refresh event-driven; string kecil, alokasi diterima.
            string line = abilities.UnitClass != null ? abilities.UnitClass.DisplayName.ToUpperInvariant() + "  •  PASSIVE: " : "PASSIVE: ";
            for (int i = 0; i < abilities.Passives.Count; i++)
            {
                line += (i > 0 ? ", " : string.Empty) + abilities.Passives[i].DisplayName;
            }

            return line;
        }

        /// <summary>Teks tooltip skill (dibangun hanya saat tooltip muncul).</summary>
        private string DescribeSkill(int index)
        {
            if (selected == null || selected.Abilities == null || index >= shownSlots.Count)
            {
                return string.Empty;
            }

            ActiveAbilitySlot slot = shownSlots[index];
            ActiveAbilityDefinition def = slot.Definition;
            System.Text.StringBuilder text = new System.Text.StringBuilder(256);
            text.Append("<b>").Append(def.DisplayName).Append("</b>   ").Append(selected.Abilities.GetCost(slot)).Append(" AP");
            if (def.CooldownTurns > 0)
            {
                text.Append(" · cooldown ").Append(def.CooldownTurns).Append(" turns");
            }

            if (def.MaxUsesPerBattle > 0)
            {
                text.Append(" · ").Append(def.MaxUsesPerBattle - slot.Uses).Append('/').Append(def.MaxUsesPerBattle).Append(" uses");
            }

            if (def.RangeTiles > 0f)
            {
                text.Append("\nRange ").Append(def.RangeTiles.ToString("0.#")).Append(" tiles");
                if (def.AreaRadiusTiles > 0f)
                {
                    text.Append(", radius ").Append(def.AreaRadiusTiles.ToString("0.#"));
                }
            }

            if (!string.IsNullOrEmpty(def.Description))
            {
                text.Append('\n').Append(def.Description);
            }

            if (slot.Cooldown > 0)
            {
                text.Append("\n<color=#ffb347>Ready in ").Append(slot.Cooldown).Append(" turns.</color>");
            }
            else if (!selected.Abilities.CanUse(slot, out string reason) && !string.IsNullOrEmpty(reason))
            {
                text.Append("\n<color=#ff8080>").Append(reason).Append("</color>");
            }

            return text.ToString();
        }

        private string DescribePassives()
        {
            if (selected == null || selected.Abilities == null || selected.Abilities.Passives.Count == 0)
            {
                return string.Empty;
            }

            System.Text.StringBuilder text = new System.Text.StringBuilder(256);
            var passives = selected.Abilities.Passives;
            for (int i = 0; i < passives.Count; i++)
            {
                text.Append(i > 0 ? "\n" : string.Empty).Append("<b>").Append(passives[i].DisplayName).Append("</b>");
                if (!string.IsNullOrEmpty(passives[i].Description))
                {
                    text.Append(": ").Append(passives[i].Description);
                }
            }

            return text.ToString();
        }

        private void OnSkillPressed(int index)
        {
            if (abilityActions == null || index >= shownSlots.Count)
            {
                return;
            }

            abilityActions.BeginTargeting(shownSlots[index]);
        }

        // ------------------------------------------------------------------
        // Pembangunan UI (sekali)
        // ------------------------------------------------------------------

        private void BuildBar(Transform parent)
        {
            barRoot = NewRect("AbilityBar", parent, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), barOffset, barSize);

            // Viewport dengan RectMask2D (lebih murah dari Mask berbasis stencil di GPU mobile).
            RectTransform viewport = NewRect("Viewport", barRoot, Vector2.zero, Vector2.one, new Vector2(0f, 0f), Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0.001f); // area geser ikut memblokir tap ke grid

            content = NewRect("Content", viewport, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero,
                new Vector2(barSize.x, buttonSize.y));

            scroll = barRoot.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.vertical = false;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;

            // Susunan tombol otomatis (hanya dihitung ulang saat anak aktif/nonaktif berubah, bukan per frame).
            HorizontalLayoutGroup row = content.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = buttonGap;
            row.childAlignment = TextAnchor.MiddleRight;
            row.childControlWidth = true;       // lebar tombol = sisa baris dibagi rata (min. buttonSize.x via LayoutElement)
            row.childControlHeight = false;
            row.childForceExpandWidth = true;
            row.childForceExpandHeight = false;

            for (int i = 0; i < maxButtons; i++)
            {
                int index = i;
                RectTransform rect = NewRect($"SkillButton{i}", content, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, buttonSize);
                Image image = rect.gameObject.AddComponent<Image>();
                Button button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => OnSkillPressed(index));
                LayoutElement element = rect.gameObject.AddComponent<LayoutElement>();
                element.minWidth = buttonSize.x;
                element.preferredWidth = buttonSize.x;
                element.flexibleWidth = 1f;
                // Tahap 16: tekan-lama = info skill (klik dibatalkan bila tooltip muncul).
                rect.gameObject.AddComponent<LongPressTooltip>().SetProvider(() => DescribeSkill(index));
                Text label = NewText("Label", rect, 26, TextAnchor.MiddleCenter);
                Stretch(label.rectTransform, 6f);
                buttons.Add(new SkillButton { root = rect.gameObject, button = button, image = image, label = label });
                rect.gameObject.SetActive(false);
            }

            // Tahap 20: teks pasif di atas plat gelap (tidak lagi bertabrakan langsung dengan lantai peta).
            // Plat melebar mengikuti teks lewat HorizontalLayoutGroup + ContentSizeFitter (layout dihitung ulang
            // hanya saat teks berubah, bukan per frame).
            RectTransform plate = NewRect("PassivePlate", barRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f),
                new Vector2(0f, 6f), new Vector2(200f, 34f));
            passivePlate = plate.gameObject;
            Image plateImage = plate.gameObject.AddComponent<Image>();
            plateImage.raycastTarget = false;
            TacticalTheme.StylePanel(plateImage, TacticalTheme.FrameDim);
            HorizontalLayoutGroup layout = plate.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 4, 4);
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            ContentSizeFitter fitter = plate.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            passiveText = NewText("PassiveText", plate, 24, TextAnchor.MiddleRight);
            passiveText.resizeTextForBestFit = false;
            passiveText.horizontalOverflow = HorizontalWrapMode.Overflow;
            passiveText.verticalOverflow = VerticalWrapMode.Overflow;
            passiveText.color = TacticalTheme.TextDim;
            passiveText.raycastTarget = true; // bisa ditekan-lama untuk info pasif
            passiveText.gameObject.AddComponent<LongPressTooltip>().SetProvider(DescribePassives);
        }

        private void BuildTargetPanel(Transform parent)
        {
            RectTransform panel = NewRect("AbilityTargetPanel", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            targetPanel = panel.gameObject;

            RectTransform textBack = NewRect("TextBack", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -110f), new Vector2(1500f, 100f));
            Image back = textBack.gameObject.AddComponent<Image>();
            back.color = panelColor;
            back.raycastTarget = false;
            targetText = NewText("TargetText", textBack, 32, TextAnchor.MiddleCenter);
            Stretch(targetText.rectTransform, 10f);

            confirmButton = NewButton("AbilityConfirm", panel, new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(320f, 190f), confirmColor,
                "USE", 42, out confirmText);
            confirmButton.onClick.AddListener(() => abilityActions?.ConfirmPreview());
            cancelButton = NewButton("AbilityCancel", panel, Vector2.zero, new Vector2(24f, 24f), new Vector2(260f, 150f), cancelColor,
                "CANCEL", 38, out _);
            cancelButton.onClick.AddListener(() => abilityActions?.Cancel());
            targetPanel.SetActive(false);
        }

        private Button NewButton(string name, Transform parent, Vector2 corner, Vector2 position, Vector2 size, Color color, string text, int fontSize,
            out Text label)
        {
            RectTransform rect = NewRect(name, parent, corner, corner, corner, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            label = NewText("Label", rect, fontSize, TextAnchor.MiddleCenter);
            label.text = text;
            Stretch(label.rectTransform, 6f);
            TouchTargets.Ensure(rect); // Tahap 19: area sentuh minimal ±48dp
            return button;
        }

        private Text NewText(string name, Transform parent, int fontSize, TextAnchor anchor)
        {
            RectTransform rect = NewRect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = fontSize;
            return text;
        }

        private static void Stretch(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
