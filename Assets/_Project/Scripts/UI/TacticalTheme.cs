using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Tahap 20 Pass 2 — "Dark Tactical UI Kit": satu sumber warna, sprite, dan teks untuk seluruh HUD pertempuran.
    ///
    /// Aturan desain:
    ///  - Latar tombol/panel gelap semi-transparan #121820 (alpha 85%), sudut kanan-atas & kiri-bawah dipotong 45° (gaya militer).
    ///  - Garis tepi tipis 2 px dalam warna aksen. Hanya 2 aksen: Cyan #00E5FF (aksi standar / gerak / utilitas) dan
    ///    Amber #FF9800 (aksi serang, End Turn). Teks selalu terang di atas latar gelap → kontras tinggi (tidak ada
    ///    teks putih di atas kuning).
    ///  - Sprite dibuat prosedural sekali (Texture2D 32 px, 9-slice) → tanpa aset gambar, tanpa alokasi per frame.
    ///  - Teks UI berbahasa Inggris standar genre taktis (lihat <see cref="Translate"/>).
    /// </summary>
    public static class TacticalTheme
    {
        public enum Accent
        {
            Standard,
            Attack
        }

        public static readonly Color PanelColor = new Color32(0x12, 0x18, 0x20, 0xD9);       // #121820, 85%
        public static readonly Color PanelSoftColor = new Color32(0x12, 0x18, 0x20, 0x99);   // dock/latar besar, 60%
        public static readonly Color Cyan = new Color32(0x00, 0xE5, 0xFF, 0xFF);
        public static readonly Color Amber = new Color32(0xFF, 0x98, 0x00, 0xFF);
        public static readonly Color TextPrimary = new Color32(0xE8, 0xF4, 0xFA, 0xFF);
        public static readonly Color TextDim = new Color32(0x9F, 0xB3, 0xC2, 0xFF);
        public static readonly Color FrameDim = new Color32(0x3A, 0x4A, 0x5A, 0xFF);

        private static Sprite fillSprite;
        private static Sprite frameSprite;

        public static Color AccentColor(Accent accent) => accent == Accent.Attack ? Amber : Cyan;

        // ------------------------------------------------------------------
        // Sprite 9-slice prosedural
        // ------------------------------------------------------------------

        /// <summary>Isi panel: putih penuh dengan sudut kanan-atas & kiri-bawah terpotong (diwarnai lewat Image.color).</summary>
        public static Sprite FillSprite => fillSprite != null ? fillSprite : (fillSprite = BuildSprite(false));

        /// <summary>Bingkai 2 px mengikuti bentuk yang sama (diwarnai warna aksen).</summary>
        public static Sprite FrameSprite => frameSprite != null ? frameSprite : (frameSprite = BuildSprite(true));

        /// <summary>
        /// Tekstur 32x32: piksel di dalam bentuk bila tidak berada di segitiga potongan sudut.
        /// Potongan sudut: x + y &lt; cut (kiri-bawah) dan (31−x) + (31−y) &lt; cut (kanan-atas), cut = 9 px.
        /// Bingkai = piksel dalam bentuk yang jaraknya ke tepi bentuk &lt; 2 px (tepi lurus atau diagonal potongan).
        /// Border 9-slice 12 px → sudut tetap tajam berapa pun ukuran tombol.
        /// </summary>
        private static Sprite BuildSprite(bool frame)
        {
            const int size = 32;
            const float cut = 9f;
            const float thickness = 2f;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = frame ? "TacticalFrame" : "TacticalFill",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    // Jarak bertanda ke tepi bentuk (positif = di dalam). Tepi diagonal: (x + y − cut)/√2.
                    float edge = Mathf.Min(Mathf.Min(px, size - px), Mathf.Min(py, size - py));
                    float diagBottomLeft = (px + py - cut) * 0.7071f;
                    float diagTopRight = ((size - px) + (size - py) - cut) * 0.7071f;
                    float inside = Mathf.Min(edge, Mathf.Min(diagBottomLeft, diagTopRight));

                    float alpha;
                    if (frame)
                    {
                        // Pita selebar thickness di dalam tepi, anti-alias 1 px di kedua sisi.
                        alpha = Mathf.Clamp01(inside + 0.5f) * Mathf.Clamp01(thickness + 0.5f - inside);
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(inside + 0.5f);
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true); // tidak dibaca lagi → buang salinan CPU
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(12f, 12f, 12f, 12f));
        }

        // ------------------------------------------------------------------
        // Gaya
        // ------------------------------------------------------------------

        /// <summary>Panel gelap bersudut potong + bingkai tipis.</summary>
        public static void StylePanel(Image image, Color frameColor, bool soft = false)
        {
            if (image == null)
            {
                return;
            }

            image.sprite = FillSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f;
            image.color = soft ? PanelSoftColor : PanelColor;
            EnsureFrame(image.rectTransform, frameColor);
        }

        /// <summary>
        /// Tombol taktis: latar gelap, bingkai aksen, label terang. ColorBlock: ditekan = sedikit lebih terang,
        /// nonaktif = redup (alpha) agar tetap terbaca tapi jelas tidak bisa ditekan.
        /// </summary>
        public static void StyleButton(Button button, Accent accent)
        {
            if (button == null)
            {
                return;
            }

            Image image = button.targetGraphic as Image;
            if (image != null)
            {
                image.sprite = FillSprite;
                image.type = Image.Type.Sliced;
                image.color = PanelColor;
            }

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(1.5f, 1.6f, 1.7f, 1f);
            colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.55f);
            colors.colorMultiplier = 1.5f;
            colors.fadeDuration = 0.06f;
            button.colors = colors;

            EnsureFrame((RectTransform)button.transform, AccentColor(accent));

            Text[] texts = button.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i].color = TextPrimary;
                Outline outline = texts[i].GetComponent<Outline>();
                if (outline != null)
                {
                    outline.enabled = false; // latar sudah gelap; outline hitam membuat teks kecil buram
                }
            }
        }

        /// <summary>Bingkai = child Image "Frame" (sliced, tanpa raycast) di atas latar, di bawah label.</summary>
        public static Image EnsureFrame(RectTransform target, Color color)
        {
            Transform existing = target.Find("Frame");
            Image frame;
            if (existing != null)
            {
                frame = existing.GetComponent<Image>();
            }
            else
            {
                GameObject go = new GameObject("Frame", typeof(RectTransform)) { layer = target.gameObject.layer };
                RectTransform rect = (RectTransform)go.transform;
                rect.SetParent(target, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.SetAsFirstSibling(); // digambar sebelum label/ikon
                frame = go.AddComponent<Image>();
                frame.raycastTarget = false;
            }

            frame.sprite = FrameSprite;
            frame.type = Image.Type.Sliced;
            frame.color = color;
            return frame;
        }

        // ------------------------------------------------------------------
        // Teks (Bahasa Inggris standar genre taktis)
        // ------------------------------------------------------------------

        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            { "UNIT BERIKUT", "NEXT UNIT" },
            { "UNIT\nBERIKUT", "NEXT UNIT" },
            { "END\nTURN", "END TURN" },
            { "GRANAT", "GRENADE" },
            { "MEDKIT", "MEDKIT" },
            { "TEMBAK", "FIRE" },
            { "LEMPAR", "THROW" },
            { "PAKAI", "USE" },
            { "BATAL", "CANCEL" },
            { "MAIN LAGI", "PLAY AGAIN" },
            { "FASE MUSUH", "ENEMY PHASE" },
            { "SIAGA", "ON WATCH" },
            { "UNDO GERAK", "UNDO MOVE" },
            { "KEBAL", "IMMUNE" },
            { "KEBAL HAZARD", "HAZARD IMMUNE" },
            { "KEBAL\nHAZARD", "HAZARD IMMUNE" },
            { "RENDAH", "LOW" },
            { "SEDANG", "MED" },
            { "TINGGI", "HIGH" },
            { "PANIK", "PANIC" },
            { "RACUN", "POISON" },
            { "GENTAR", "SHAKEN" },
            { "LEMAS", "WEAK" },
            { "Kepala", "HEAD" },
            { "Badan", "TORSO" },
            { "Tgn Ki", "L. ARM" },
            { "Tgn Ka", "R. ARM" },
            { "Kaki", "LEGS" },
            { "MENANG!", "VICTORY" },
            { "KALAH!", "DEFEAT" },
            { "MUNDUR", "RETREAT" },
            { "Unit", "UNIT" }
        };

        /// <summary>Terjemahkan label UI yang dikenal; teks lain dikembalikan apa adanya (tanpa alokasi).</summary>
        public static string Translate(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            return Words.TryGetValue(text, out string english) ? english : text;
        }

        // Kata kunci aksi serang → aksen Amber. Lainnya Cyan.
        private static readonly string[] AttackWords =
        {
            "END TURN", "FIRE", "THROW", "GRENADE", "OVERWATCH", "ON WATCH", "BARRAGE", "BASH", "SHRED", "CLUSTER", "RAPID", "PDW",
            "BURN", "ACID", "BREAK", "MARK", "RETREAT"
        };

        public static Accent AccentFor(string label)
        {
            if (string.IsNullOrEmpty(label))
            {
                return Accent.Standard;
            }

            for (int i = 0; i < AttackWords.Length; i++)
            {
                if (label.StartsWith(AttackWords[i], System.StringComparison.Ordinal))
                {
                    return Accent.Attack;
                }
            }

            return Accent.Standard;
        }
    }
}
