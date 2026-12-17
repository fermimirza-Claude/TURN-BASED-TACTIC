using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Tahap 20 Pass 2: menerapkan Dark Tactical UI Kit ke Canvas "BattleHUD" yang sudah ada, tanpa membangun ulang
    /// scene (BattleHud dibuat Stage7SceneSetup; AbilityBarView/BattleQoLHud membangun bagiannya di Start).
    ///
    /// Urutan eksekusi 1000 → Start berjalan SETELAH semua view selesai membuat tombolnya, lalu sekali saja:
    ///  1. Semua Button → latar gelap #121820 85% + bingkai aksen + TacticalButtonDecor (ikon, label Inggris, pip AP).
    ///  2. Panel info (UnitPanel, TargetPanel, Toast, PhaseBanner, TextBack) → panel taktis.
    ///  3. Teks statis hasil Stage7 (Kepala, UNIT BERIKUT, …) → Bahasa Inggris.
    ///  4. Dock kanan bawah: satu panel latar yang menyatukan ActionBar + ItemBar + AbilityBar; tinggi menyesuaikan
    ///     apakah bar skill tampil (dicek di LateUpdate dengan perbandingan bool, tanpa alokasi).
    /// Dipasang oleh menu "Setup Tahap 20b (UI & Aset)".
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class BattleHudThemer : MonoBehaviour
    {
        [Tooltip("Margin dock dari tombol di dalamnya (unit referensi 1920x1080).")]
        [SerializeField] private float dockPadding = 14f;

        private static readonly HashSet<string> PanelNames = new HashSet<string>
        {
            "UnitPanel", "TargetPanel", "Toast", "PhaseBanner", "TextBack", "BossPanel", "TooltipPanel"
        };

        private RectTransform safeArea;
        private RectTransform dock;
        private RectTransform actionBar;
        private RectTransform itemBar;
        private RectTransform abilityBar;
        private RectTransform passivePlate;
        private float lastAbilityWidth = -1f;
        private float lastPlateWidth = -1f;
        private bool lastActionVisible;
        private bool lastAbilityVisible;
        private bool lastItemVisible;
        private bool dockDirty = true;

        private void Start()
        {
            Transform area = transform.Find("SafeArea");
            safeArea = (RectTransform)(area != null ? area : transform);

            StylePanels();
            TranslateStaticTexts();
            StyleButtons();
            CompactTopLeft();
            BuildDock();
        }

        private void LateUpdate()
        {
            if (dock == null)
            {
                return;
            }

            bool actionVisible = actionBar != null && actionBar.gameObject.activeInHierarchy;
            bool abilityVisible = abilityBar != null && abilityBar.gameObject.activeInHierarchy;
            bool itemVisible = itemBar != null && itemBar.gameObject.activeInHierarchy;
            // Polesan akhir: bar skill menyempit/melebar mengikuti jumlah tombol → dock ikut dipas ulang.
            float abilityWidth = abilityBar != null ? abilityBar.rect.width : 0f;
            float plateWidth = passivePlate != null && passivePlate.gameObject.activeInHierarchy ? passivePlate.rect.width : 0f;
            if (!Mathf.Approximately(abilityWidth, lastAbilityWidth) || !Mathf.Approximately(plateWidth, lastPlateWidth))
            {
                lastAbilityWidth = abilityWidth;
                lastPlateWidth = plateWidth;
                dockDirty = true;
            }

            if (dockDirty || actionVisible != lastActionVisible || abilityVisible != lastAbilityVisible || itemVisible != lastItemVisible)
            {
                lastActionVisible = actionVisible;
                lastAbilityVisible = abilityVisible;
                lastItemVisible = itemVisible;
                dockDirty = false;
                FitDock();
            }
        }

        // ------------------------------------------------------------------

        private void StylePanels()
        {
            Image[] images = GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image image = images[i];
                if (PanelNames.Contains(image.name) && image.GetComponent<Button>() == null)
                {
                    TacticalTheme.StylePanel(image, image.name == "PhaseBanner" ? TacticalTheme.Amber : TacticalTheme.FrameDim);
                }
            }
        }

        private void TranslateStaticTexts()
        {
            Text[] texts = GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].GetComponentInParent<Button>(true) != null)
                {
                    continue; // label tombol ditangani TacticalButtonDecor
                }

                texts[i].text = TacticalTheme.Translate(texts[i].text);
                if (texts[i].name.StartsWith("LimbLabel") || texts[i].name == "HpLabel" || texts[i].name == "ApLabel")
                {
                    texts[i].color = TacticalTheme.TextDim;
                    texts[i].fontStyle = FontStyle.Bold;
                }
            }
        }

        private void StyleButtons()
        {
            Button[] buttons = GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                Text label = button.GetComponentInChildren<Text>(true);
                string translated = label != null ? TacticalTheme.Translate(label.text) : string.Empty;
                TacticalTheme.StyleButton(button, TacticalTheme.AccentFor(translated));
                bool compact = button.name == "SpeedToggle" || button.name == "GraphicsToggle";
                TacticalButtonDecor.Attach(button, compact);
            }
        }

        /// <summary>Indikator TURN dipersempit supaya tombol utilitas ringkas muat sejajar di kanannya.</summary>
        private void CompactTopLeft()
        {
            Transform turn = safeArea.Find("TurnText");
            if (turn != null)
            {
                RectTransform rect = (RectTransform)turn;
                rect.sizeDelta = new Vector2(230f, rect.sizeDelta.y);
                Text text = turn.GetComponent<Text>();
                if (text != null)
                {
                    text.color = TacticalTheme.TextPrimary;
                    text.fontStyle = FontStyle.Bold;
                }
            }
        }

        private void BuildDock()
        {
            actionBar = safeArea.Find("ActionBar") as RectTransform;
            itemBar = safeArea.Find("ItemBar") as RectTransform;
            abilityBar = safeArea.Find("AbilityBar") as RectTransform;
            passivePlate = abilityBar != null ? abilityBar.Find("PassivePlate") as RectTransform : null;
            if (actionBar == null)
            {
                return;
            }

            StretchItemBar();

            GameObject go = new GameObject("ActionDock", typeof(RectTransform)) { layer = gameObject.layer };
            dock = (RectTransform)go.transform;
            dock.SetParent(safeArea, false);
            // Di belakang SEMUA bar (indeks sibling terkecil di antara ketiganya).
            int index = actionBar.GetSiblingIndex();
            if (itemBar != null) index = Mathf.Min(index, itemBar.GetSiblingIndex());
            if (abilityBar != null) index = Mathf.Min(index, abilityBar.GetSiblingIndex());
            dock.SetSiblingIndex(index);
            dock.anchorMin = new Vector2(1f, 0f);
            dock.anchorMax = new Vector2(1f, 0f);
            dock.pivot = new Vector2(1f, 0f);
            Image image = go.AddComponent<Image>();
            // Menghalangi tap tembus ke peta di sela-sela tombol (mencegah gerak tak sengaja).
            image.raycastTarget = true;
            TacticalTheme.StylePanel(image, TacticalTheme.FrameDim, true);
            dockDirty = true;
        }

        /// <summary>
        /// Polesan akhir: bar item (GRENADE/MEDKIT) selebar baris aksi di bawahnya. HorizontalLayoutGroup membagi lebar
        /// rata ke tombol yang AKTIF (1 atau 2 slot), jadi tidak ada celah kosong di kiri dock. Layout hanya dihitung
        /// ulang saat tombol aktif/nonaktif berubah.
        /// </summary>
        private void StretchItemBar()
        {
            if (itemBar == null || itemBar.GetComponent<HorizontalLayoutGroup>() != null)
            {
                return;
            }

            const float gap = 16f;
            itemBar.sizeDelta = new Vector2(actionBar.sizeDelta.x, itemBar.sizeDelta.y);
            HorizontalLayoutGroup row = itemBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = gap;
            row.childAlignment = TextAnchor.LowerRight;
            row.childControlWidth = true;
            row.childControlHeight = false;
            row.childForceExpandWidth = true;
            row.childForceExpandHeight = false;
            for (int i = 0; i < itemBar.childCount; i++)
            {
                if (itemBar.GetChild(i).GetComponent<Button>() == null)
                {
                    continue;
                }

                LayoutElement element = itemBar.GetChild(i).gameObject.AddComponent<LayoutElement>();
                element.minWidth = 160f;
                element.flexibleWidth = 1f;
            }

            dockDirty = true;
        }

        /// <summary>Dock = gabungan rect bar yang tampil (ruang lokal SafeArea) + padding.</summary>
        private void FitDock()
        {
            bool any = false;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            Include(actionBar, lastActionVisible, ref min, ref max, ref any);
            Include(itemBar, lastItemVisible, ref min, ref max, ref any);
            Include(abilityBar, lastAbilityVisible, ref min, ref max, ref any);
            dock.gameObject.SetActive(any);
            if (!any)
            {
                return;
            }

            // Bar skill punya plat pasif di atasnya: ikut dimasukkan (lebar plat bisa melebihi bar yang menyempit).
            if (lastAbilityVisible)
            {
                if (passivePlate != null && passivePlate.gameObject.activeInHierarchy)
                {
                    Include(passivePlate, true, ref min, ref max, ref any);
                }
                else
                {
                    max.y += 40f;
                }
            }

            Rect area = safeArea.rect;
            min -= new Vector2(dockPadding, dockPadding);
            max += new Vector2(dockPadding, dockPadding);
            // Posisi relatif sudut kanan-bawah SafeArea (anchor & pivot dock = (1,0)).
            dock.anchoredPosition = new Vector2(max.x - area.xMax, min.y - area.yMin);
            dock.sizeDelta = new Vector2(max.x - min.x, max.y - min.y);
        }

        private readonly Vector3[] corners = new Vector3[4];

        private void Include(RectTransform rect, bool visible, ref Vector2 min, ref Vector2 max, ref bool any)
        {
            if (rect == null || !visible)
            {
                return;
            }

            rect.GetWorldCorners(corners);
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = safeArea.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            any = true;
        }
    }
}
