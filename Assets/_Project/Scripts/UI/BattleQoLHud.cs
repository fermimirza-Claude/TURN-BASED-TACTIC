using TurnBasedTactics.Actions;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Core;
using TurnBasedTactics.Debugging;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Tombol kenyamanan mobile (Tahap 15), dibangun saat runtime di bawah "SafeArea" canvas HUD pertempuran:
    ///  - SPEED 1x/2x (kiri atas, di bawah label giliran) → BattleSpeed.
    ///  - UNDO GERAK (kiri, di atas panel unit) → UnitActionSystem.TryUndoMove; hanya tampil bila undo sah.
    ///  - Label "dari tujuan: N musuh bisa ditembak" saat preview gerak (tap pertama), dari CombatPreviewVisual.
    /// Hanya bereaksi pada event (tanpa Update), target sentuh ≥ 90 px pada referensi 1920x1080.
    /// </summary>
    public class BattleQoLHud : MonoBehaviour
    {
        private static readonly Color ButtonColor = new Color(0.16f, 0.22f, 0.3f, 0.95f);
        private static readonly Color UndoColor = new Color(0.55f, 0.4f, 0.12f, 0.95f);

        private Font font;
        private Button speedButton;
        private Text speedLabel;
        private Button undoButton;
        private Text graphicsLabel;
        private Text shootableLabel;
        private UnitActionSystem actionSystem;

        private void Start()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Transform safeArea = transform.Find("SafeArea");
            Transform parent = safeArea != null ? safeArea : transform;

            speedButton = NewButton("SpeedToggle", parent, new Vector2(0f, 1f), new Vector2(120f, -165f), new Vector2(200f, 90f), ButtonColor, string.Empty, 30, out speedLabel);
            speedButton.onClick.AddListener(BattleSpeed.Toggle);

            // Preset grafis (Tahap 19): RENDAH/SEDANG/TINGGI, tersimpan di PlayerPrefs.
            Button graphicsButton = NewButton("GraphicsToggle", parent, new Vector2(0f, 1f), new Vector2(340f, -165f), new Vector2(220f, 90f), ButtonColor, string.Empty, 26, out graphicsLabel);
            graphicsButton.onClick.AddListener(TurnBasedTactics.Visuals.GraphicsQuality.Cycle);
            TurnBasedTactics.Visuals.GraphicsQuality.OnChanged += HandleGraphicsChanged;
            HandleGraphicsChanged(TurnBasedTactics.Visuals.GraphicsQuality.Level);

            undoButton = NewButton("UndoMove", parent, new Vector2(0f, 0f), new Vector2(140f, 340f), new Vector2(240f, 95f), UndoColor, "UNDO GERAK", 30, out _);
            undoButton.onClick.AddListener(() => actionSystem?.TryUndoMove());
            undoButton.gameObject.SetActive(false);

            RectTransform labelRect = NewRect("ShootableHint", parent, new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(1000f, 60f));
            shootableLabel = labelRect.gameObject.AddComponent<Text>();
            shootableLabel.font = font;
            shootableLabel.fontSize = 32;
            shootableLabel.alignment = TextAnchor.MiddleCenter;
            shootableLabel.raycastTarget = false;
            Outline outline = labelRect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shootableLabel.gameObject.SetActive(false);

            actionSystem = UnitActionSystem.Instance;
            if (actionSystem != null)
            {
                actionSystem.OnUndoAvailabilityChanged += HandleUndoAvailability;
            }

            CombatPreviewVisual.OnShootableCountChanged += HandleShootableCount;
            BattleSpeed.OnChanged += HandleSpeedChanged;
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged += HandlePhaseChanged;
            }

            BattleSpeed.ExternalControl = AutoBattleSimulator.IsRunning || PerfTestRunner.IsRunning;
            BattleSpeed.Apply();
            HandleSpeedChanged(BattleSpeed.Multiplier);
        }

        private void OnDestroy()
        {
            if (actionSystem != null)
            {
                actionSystem.OnUndoAvailabilityChanged -= HandleUndoAvailability;
            }

            CombatPreviewVisual.OnShootableCountChanged -= HandleShootableCount;
            BattleSpeed.OnChanged -= HandleSpeedChanged;
            TurnBasedTactics.Visuals.GraphicsQuality.OnChanged -= HandleGraphicsChanged;
            if (TurnSystem.Instance != null)
            {
                TurnSystem.Instance.OnPhaseChanged -= HandlePhaseChanged;
            }

            BattleSpeed.Reset();
            BattleSpeed.ExternalControl = false;
        }

        private void HandlePhaseChanged(TurnPhase phase) => BattleSpeed.Apply();

        private void HandleSpeedChanged(float speed)
        {
            speedLabel.text = speed >= 1.5f ? "SPEED 2x" : "SPEED 1x";
            speedButton.image.color = speed >= 1.5f ? new Color(0.2f, 0.5f, 0.85f, 0.95f) : ButtonColor;
        }

        private void HandleUndoAvailability(bool available) => undoButton.gameObject.SetActive(available);

        private void HandleShootableCount(int count, bool fromPreview)
        {
            bool show = fromPreview && count >= 0;
            shootableLabel.gameObject.SetActive(show);
            if (show)
            {
                shootableLabel.text = count > 0
                    ? $"Dari tujuan: {count} musuh bisa ditembak"
                    : "Dari tujuan: tidak ada musuh yang bisa ditembak";
                shootableLabel.color = count > 0 ? new Color(0.45f, 1f, 0.5f) : new Color(1f, 0.6f, 0.45f);
            }
        }

        private Button NewButton(string objectName, Transform parent, Vector2 corner, Vector2 position, Vector2 size, Color color, string text, int fontSize, out Text label)
        {
            RectTransform rect = NewRect(objectName, parent, corner, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            RectTransform labelRect = NewRect("Label", rect, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(6f, 6f);
            labelRect.offsetMax = new Vector2(-6f, -6f);
            label = labelRect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            label.text = text;
            return button;
        }

        private static RectTransform NewRect(string objectName, Transform parent, Vector2 corner, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = corner;
            rect.anchorMax = corner;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private void HandleGraphicsChanged(int level)
        {
            graphicsLabel.text = "GFX\n" + TurnBasedTactics.Visuals.GraphicsQuality.LevelName;
        }
    }
}
