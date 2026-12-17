using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Satu panel tooltip bersama untuk seluruh HUD (dibuat sekali, dipakai ulang = "pool" ukuran 1).
    /// Muncul di atas elemen yang ditekan, dijepit di dalam layar. Tinggi panel mengikuti preferredHeight teks.
    /// Dipasang Setup Tahap 16 pada canvas BattleHUD; LongPressTooltip memanggil Show/Hide statis.
    /// </summary>
    public class TooltipView : MonoBehaviour
    {
        private static TooltipView instance;

        [SerializeField] private float width = 680f;
        [SerializeField] private Color panelColor = new Color(0.05f, 0.07f, 0.1f, 0.96f);

        private RectTransform panel;
        private RectTransform canvasRect;
        private Text text;
        private readonly Vector3[] corners = new Vector3[4];

        private void Awake()
        {
            instance = this;
        }

        private void Start()
        {
            canvasRect = (RectTransform)transform;
            Image image = RuntimeUi.NewPanel("Tooltip", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 100f), panelColor, false);
            panel = image.rectTransform;
            panel.pivot = new Vector2(0.5f, 0f);
            Outline outline = image.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.85f, 0.3f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);
            text = RuntimeUi.NewText("Text", panel, 26, TextAnchor.UpperLeft, Color.white);
            text.rectTransform.offsetMin = new Vector2(16f, 12f);
            text.rectTransform.offsetMax = new Vector2(-16f, -12f);
            panel.SetAsLastSibling();
            panel.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        public static void Show(string message, RectTransform anchor)
        {
            if (instance != null && instance.panel != null)
            {
                instance.ShowInternal(message, anchor);
            }
        }

        public static void Hide()
        {
            if (instance != null && instance.panel != null)
            {
                instance.panel.gameObject.SetActive(false);
            }
        }

        private void ShowInternal(string message, RectTransform anchor)
        {
            text.text = message;
            float height = text.preferredHeight + 28f;
            panel.sizeDelta = new Vector2(width, height);
            panel.gameObject.SetActive(true);
            panel.SetAsLastSibling();

            // Titik atas-tengah elemen → ruang lokal canvas, lalu jepit supaya panel tidak keluar layar.
            anchor.GetWorldCorners(corners);
            Vector3 topCenter = (corners[1] + corners[2]) * 0.5f;
            Camera eventCamera = null; // canvas HUD = Screen Space Overlay
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(eventCamera, topCenter);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, eventCamera, out Vector2 local);

            Rect bounds = canvasRect.rect;
            float halfWidth = width * 0.5f;
            local.x = Mathf.Clamp(local.x, bounds.xMin + halfWidth + 10f, bounds.xMax - halfWidth - 10f);
            local.y = Mathf.Min(local.y + 12f, bounds.yMax - height - 10f);
            panel.anchoredPosition = local;
        }
    }
}
