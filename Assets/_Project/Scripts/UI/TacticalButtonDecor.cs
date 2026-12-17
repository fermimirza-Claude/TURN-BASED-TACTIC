using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Tahap 20 Pass 2: dekorasi tombol taktis = ikon kiri + label singkat + pip biaya AP di kanan bawah.
    ///
    /// Kenapa komponen terpisah (bukan mengubah setiap view): BattleHud, AbilityBarView, BattleQoLHud masing-masing
    /// menulis label berformat "LABEL\nN AP" di banyak tempat. Decor membaca label itu saat BERUBAH, lalu:
    ///   1. memisah baris "N AP" → N pip (kotak kecil warna aksen), baris lain tetap sebagai teks;
    ///   2. menerjemahkan label ke Inggris (TacticalTheme.Translate);
    ///   3. memilih ikon & aksen (Cyan aksi standar, Amber serang/End Turn) dari label.
    /// Deteksi perubahan = perbandingan REFERENSI string di LateUpdate (tanpa alokasi, tanpa parsing per frame);
    /// parsing (alokasi kecil) hanya terjadi saat label benar-benar diganti oleh view.
    ///
    /// Polesan akhir: biaya AP SELALU tampil sebagai pip seragam di bawah tombol, tidak pernah sebagai teks "N AP"
    /// (baris "N AP" di posisi mana pun dibuang dari label). Biaya 0 = badge kecil "FREE". View yang tahu biayanya
    /// (AbilityBarView) memanggil SetApCost() sehingga tidak bergantung pada format teks sama sekali.
    /// </summary>
    [DisallowMultipleComponent]
    public class TacticalButtonDecor : MonoBehaviour
    {
        private const int MaxPips = 4;

        private Button button;
        private Text label;
        private Image icon;
        private Image frame;
        private readonly Image[] pips = new Image[MaxPips];
        private RectTransform pipRow;
        private string lastSeen;
        private bool lastInteractable = true;
        private int pipCount;
        private Color accent = TacticalTheme.Cyan;
        private bool compact;
        private bool hasCost;              // tombol ini punya biaya AP (pip / FREE ditampilkan)
        private int forcedCost = -1;       // >= 0: biaya dari SetApCost (mengalahkan parsing teks)
        private Text freeBadge;

        /// <summary>Biaya AP dari data (bukan teks). -1 = kembali membaca baris "N AP" dari label.</summary>
        public void SetApCost(int cost)
        {
            if (forcedCost == cost)
            {
                return;
            }

            forcedCost = cost;
            if (label != null)
            {
                Process();
            }
        }

        /// <summary>Pasang pada tombol (idempoten). compact = tombol utilitas kecil (ikon lebih kecil, tanpa pip).</summary>
        public static TacticalButtonDecor Attach(Button button, bool compact = false)
        {
            TacticalButtonDecor decor = button.GetComponent<TacticalButtonDecor>();
            if (decor == null)
            {
                decor = button.gameObject.AddComponent<TacticalButtonDecor>();
            }

            decor.compact = compact;
            decor.Build();
            return decor;
        }

        private void Build()
        {
            button = GetComponent<Button>();
            if (label == null)
            {
                Transform labelTransform = transform.Find("Label");
                label = labelTransform != null ? labelTransform.GetComponent<Text>() : GetComponentInChildren<Text>(true);
            }

            if (label == null)
            {
                enabled = false;
                return;
            }

            RectTransform rect = (RectTransform)transform;
            float height = Mathf.Max(40f, rect.rect.height > 1f ? rect.rect.height : rect.sizeDelta.y);
            float iconSize = Mathf.Min(compact ? height * 0.5f : height * 0.4f, 44f);

            if (icon == null)
            {
                GameObject go = new GameObject("Icon", typeof(RectTransform)) { layer = gameObject.layer };
                RectTransform iconRect = (RectTransform)go.transform;
                iconRect.SetParent(transform, false);
                icon = go.AddComponent<Image>();
                icon.raycastTarget = false;
                icon.preserveAspect = true;
            }

            RectTransform ir = icon.rectTransform;
            ir.anchorMin = new Vector2(0f, 0.5f);
            ir.anchorMax = new Vector2(0f, 0.5f);
            ir.pivot = new Vector2(0f, 0.5f);
            ir.sizeDelta = new Vector2(iconSize, iconSize);
            ir.anchoredPosition = new Vector2(compact ? 10f : 14f, compact ? 0f : 6f);

            if (pipRow == null && !compact)
            {
                GameObject row = new GameObject("ApPips", typeof(RectTransform)) { layer = gameObject.layer };
                pipRow = (RectTransform)row.transform;
                pipRow.SetParent(transform, false);
                pipRow.anchorMin = new Vector2(1f, 0f);
                pipRow.anchorMax = new Vector2(1f, 0f);
                pipRow.pivot = new Vector2(1f, 0f);
                pipRow.anchoredPosition = new Vector2(-12f, 10f);
                pipRow.sizeDelta = new Vector2(MaxPips * 16f, 12f);
                for (int i = 0; i < MaxPips; i++)
                {
                    GameObject pip = new GameObject($"Pip{i}", typeof(RectTransform)) { layer = gameObject.layer };
                    RectTransform pr = (RectTransform)pip.transform;
                    pr.SetParent(pipRow, false);
                    pr.anchorMin = new Vector2(1f, 0f);
                    pr.anchorMax = new Vector2(1f, 0f);
                    pr.pivot = new Vector2(1f, 0f);
                    pr.sizeDelta = new Vector2(12f, 12f);
                    pr.anchoredPosition = new Vector2(-i * 16f, 0f); // pip ke-0 paling kanan
                    pr.localRotation = Quaternion.Euler(0f, 0f, 45f); // belah ketupat
                    pips[i] = pip.AddComponent<Image>();
                    pips[i].raycastTarget = false;
                    pip.SetActive(false);
                }

                // Badge "FREE" untuk skill/aksi 0 AP, di posisi yang sama dengan baris pip.
                GameObject badge = new GameObject("FreeBadge", typeof(RectTransform)) { layer = gameObject.layer };
                RectTransform br = (RectTransform)badge.transform;
                br.SetParent(transform, false);
                br.anchorMin = new Vector2(1f, 0f);
                br.anchorMax = new Vector2(1f, 0f);
                br.pivot = new Vector2(1f, 0f);
                br.anchoredPosition = new Vector2(-10f, 5f);
                br.sizeDelta = new Vector2(64f, 20f);
                freeBadge = badge.AddComponent<Text>();
                freeBadge.font = label.font;
                freeBadge.fontSize = 16;
                freeBadge.fontStyle = FontStyle.Bold;
                freeBadge.alignment = TextAnchor.LowerRight;
                freeBadge.text = "FREE";
                freeBadge.raycastTarget = false;
                badge.SetActive(false);
            }

            // Label: kanan ikon sampai tepi kanan; baris pip di bawah disisakan.
            RectTransform lr = label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2((compact ? 14f : 22f) + iconSize, compact ? 4f : 18f);
            lr.offsetMax = new Vector2(-8f, -4f);
            label.alignment = TextAnchor.MiddleLeft;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = compact ? 22 : Mathf.Min(Mathf.Max(label.fontSize, 22), 28);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.fontStyle = FontStyle.Bold;

            Transform frameTransform = transform.Find("Frame");
            frame = frameTransform != null ? frameTransform.GetComponent<Image>() : null;

            lastSeen = null; // paksa proses ulang label sekarang
            Process();
        }

        private void LateUpdate()
        {
            // Perbandingan referensi: view yang menulis label baru selalu membuat string baru.
            if (!ReferenceEquals(label.text, lastSeen))
            {
                Process();
            }

            bool interactable = button == null || button.IsInteractable();
            if (interactable != lastInteractable)
            {
                lastInteractable = interactable;
                ApplyColors();
            }
        }

        private void Process()
        {
            string raw = label.text ?? string.Empty;
            pipCount = 0;
            hasCost = false;
            string main = raw;
            string extra = null;

            if (raw.IndexOf('\n') >= 0)
            {
                // Pisah per baris: "N AP" → biaya, "CD n" → info kecil, sisanya = nama (digabung satu baris).
                string[] lines = raw.Split('\n');
                main = string.Empty;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    if (line.EndsWith(" AP") && int.TryParse(line.Substring(0, line.Length - 3), out int ap))
                    {
                        pipCount = Mathf.Clamp(ap, 0, MaxPips);
                        hasCost = true;
                    }
                    else if (line.StartsWith("CD "))
                    {
                        extra = line;
                    }
                    else
                    {
                        main = main.Length == 0 ? line : main + " " + line;
                    }
                }

                // Label dua baris yang punya terjemahan utuh (mis. "TEMBAK\nBEBAS") tetap diterjemahkan sebagai satu kesatuan.
                string joined = TacticalTheme.Translate(main);
                if (!ReferenceEquals(joined, main))
                {
                    main = joined;
                }
            }
            else if (raw.EndsWith(" AP"))
            {
                // Satu baris "NAMA N AP" → buang biaya dari nama.
                int cut = raw.LastIndexOf(' ', raw.Length - 4);
                if (cut > 0 && int.TryParse(raw.Substring(cut + 1, raw.Length - cut - 4), out int ap))
                {
                    pipCount = Mathf.Clamp(ap, 0, MaxPips);
                    hasCost = true;
                    main = raw.Substring(0, cut);
                }
            }

            if (forcedCost >= 0)
            {
                pipCount = Mathf.Clamp(forcedCost, 0, MaxPips);
                hasCost = true;
            }

            main = TacticalTheme.Translate(main.Trim());
            // GRANAT x1 → GRENADE x1 (kata pertama diterjemahkan, sisanya dipertahankan).
            int space = main.IndexOf(' ');
            if (space > 0)
            {
                string first = main.Substring(0, space);
                string translated = TacticalTheme.Translate(first);
                if (!ReferenceEquals(translated, first))
                {
                    main = translated + main.Substring(space);
                }
            }

            accent = TacticalTheme.AccentColor(TacticalTheme.AccentFor(main));
            icon.sprite = TacticalIcons.Get(TacticalIcons.KindFor(main));

            string display = extra != null ? $"{main}\n<size=16>{extra}</size>" : main;
            label.supportRichText = true;
            label.text = display;
            lastSeen = label.text;
            ApplyColors();
        }

        private void ApplyColors()
        {
            float alpha = lastInteractable ? 1f : 0.4f;
            Color a = accent;
            a.a = alpha;
            icon.color = a;
            if (frame != null)
            {
                Color f = lastInteractable ? accent : TacticalTheme.FrameDim;
                f.a = lastInteractable ? 0.9f : 0.8f;
                frame.color = f;
            }

            Color text = TacticalTheme.TextPrimary;
            text.a = lastInteractable ? 1f : 0.5f;
            label.color = text;

            for (int i = 0; i < MaxPips; i++)
            {
                if (pips[i] == null)
                {
                    continue;
                }

                bool on = i < pipCount;
                if (pips[i].gameObject.activeSelf != on)
                {
                    pips[i].gameObject.SetActive(on);
                }

                pips[i].color = a;
            }

            if (freeBadge != null)
            {
                bool free = hasCost && pipCount == 0 && !compact;
                if (freeBadge.gameObject.activeSelf != free)
                {
                    freeBadge.gameObject.SetActive(free);
                }

                freeBadge.color = a;
            }
        }
    }
}
