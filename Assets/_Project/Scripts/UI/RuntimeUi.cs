using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Helper membangun uGUI saat runtime (dipakai HUD Tahap 16: boss, tutorial, tooltip) supaya tiap view
    /// tidak menyalin kode pembuatan RectTransform/Text/Button. Semua dipanggil sekali saat Start (bukan per frame).
    /// Ukuran dalam unit referensi CanvasScaler 1920x1080.
    /// </summary>
    public static class RuntimeUi
    {
        private static Font font;

        public static Font Font => font != null ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        /// <summary>Induk standar HUD: child "SafeArea" bila ada (notch Android), selain itu canvas itu sendiri.</summary>
        public static Transform SafeAreaOf(Transform canvas)
        {
            Transform safeArea = canvas.Find("SafeArea");
            return safeArea != null ? safeArea : canvas;
        }

        public static RectTransform NewRect(string objectName, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform)) { layer = 5 };
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>Rect yang mengisi penuh induknya dengan margin.</summary>
        public static RectTransform Stretch(RectTransform rect, float margin)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(margin, margin);
            rect.offsetMax = new Vector2(-margin, -margin);
            return rect;
        }

        public static Image NewPanel(string objectName, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color, bool raycast)
        {
            Image image = NewRect(objectName, parent, anchor, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        public static Text NewText(string objectName, Transform parent, int fontSize, TextAnchor alignment, Color color)
        {
            RectTransform rect = Stretch(NewRect(objectName, parent, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 10f);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static Button NewButton(string objectName, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color,
            string label, int fontSize, out Text text)
        {
            Image image = NewPanel(objectName, parent, anchor, position, size, color, true);
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            text = NewText("Label", image.transform, fontSize, TextAnchor.MiddleCenter, Color.white);
            text.text = label;
            TouchTargets.Ensure((RectTransform)image.transform); // minimal ±48dp di HP (lihat TouchTargets)
            return button;
        }
    }
}
