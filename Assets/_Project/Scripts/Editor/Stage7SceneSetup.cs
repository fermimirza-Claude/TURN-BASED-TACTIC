using System.IO;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Debugging;
using TurnBasedTactics.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 7: HUD mobile uGUI (butuh package com.unity.ugui).
    /// Membangun Canvas "BattleHUD" (CanvasScaler 1920x1080, SafeArea), EventSystem, lalu mematikan
    /// HUD IMGUI debug (shortcut keyboard & cheat tetap aktif).
    ///
    /// - Otomatis: berjalan sekali bila file penanda belum ada.
    /// - Manual  : Tools > Turn Based Tactics > Setup Tahap 7 (UI Mobile). Aman dijalankan ulang.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage7SceneSetup
    {
        private const string MarkerPath = "Assets/_Project/Scenes/.stage7_done";
        private const string AutoRunSessionKey = "TBT_Stage7SetupAutoRunChecked";
        private const string CanvasName = "BattleHUD";

        // Palet UI
        private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.1f, 0.85f);
        private static readonly Color AccentTeal = new Color(0.15f, 0.55f, 0.65f, 1f);
        private static readonly Color AccentOrange = new Color(0.85f, 0.45f, 0.12f, 1f);
        private static readonly Color AccentGrey = new Color(0.3f, 0.33f, 0.38f, 1f);
        private static readonly Color AccentRed = new Color(0.78f, 0.16f, 0.14f, 1f);

        private static Font font;
        private static Sprite roundedSprite;

        static Stage7SceneSetup()
        {
            if (SessionState.GetBool(AutoRunSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(AutoRunSessionKey, true);
            EditorApplication.delayCall += TryAutoRun;
        }

        private static void TryAutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                File.Exists(MarkerPath) || !File.Exists(Stage1SceneSetup.ScenePath))
            {
                return;
            }

            Debug.Log("[Stage7SceneSetup] Membangun HUD mobile uGUI di Battle_Test...");
            Build();
        }

        [MenuItem("Tools/Turn Based Tactics/Setup Tahap 7 (UI Mobile)")]
        private static void BuildFromMenu()
        {
            Build();
        }

        /// <summary>Bangun ulang seluruh Canvas HUD (dipakai juga oleh setup tahap berikutnya).</summary>
        internal static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            roundedSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

            Scene scene = EditorSceneManager.OpenScene(Stage1SceneSetup.ScenePath, OpenSceneMode.Single);
            bool hasEventSystem = false;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == CanvasName)
                {
                    Object.DestroyImmediate(root);
                    continue;
                }

                if (root.GetComponent<EventSystem>() != null)
                {
                    hasEventSystem = true;
                }

                // HUD IMGUI lama dimatikan (komponennya tetap ada untuk shortcut keyboard & cheat Editor).
                foreach (DebugTurnHud hud in root.GetComponentsInChildren<DebugTurnHud>(true))
                {
                    SetBool(hud, "drawGui", false);
                }

                foreach (FreeAimController aim in root.GetComponentsInChildren<FreeAimController>(true))
                {
                    SetBool(aim, "drawDebugGui", false);
                }
            }

            if (!hasEventSystem)
            {
                // StandaloneInputModule bekerja dengan Input Manager lama, termasuk sentuhan di Android.
                GameObject eventSystem = new GameObject("EventSystem");
                eventSystem.AddComponent<EventSystem>();
                eventSystem.AddComponent<StandaloneInputModule>();
            }

            BuildCanvas();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, "Tahap 7 setup selesai.");
            Debug.Log("[Stage7SceneSetup] Selesai. Play: panel unit kiri bawah, tombol aksi kanan bawah, tap musuh untuk mode bidik.");
        }

        // ------------------------------------------------------------------
        // Canvas
        // ------------------------------------------------------------------

        private static void BuildCanvas()
        {
            GameObject canvasObject = new GameObject(CanvasName);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            // Scale With Screen Size: layout dirancang di 1920x1080 landscape; match 0.5 = kompromi
            // lebar/tinggi supaya proporsional di HP 16:9 sampai 21:9 maupun tablet 4:3.
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            BattleHud hud = canvasObject.AddComponent<BattleHud>();
            SerializedObject so = new SerializedObject(hud);

            RectTransform safeArea = Rect("SafeArea", canvasObject.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            // --- Atas: nomor giliran & banner fase
            Text turnText = Label("TurnText", safeArea, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -20f), new Vector2(420f, 60f),
                "GILIRAN 1", 40, TextAnchor.MiddleLeft, Color.white, true);
            Set(so, "turnText", turnText);

            Image banner = Panel("PhaseBanner", safeArea, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(620f, 90f),
                new Color(0.6f, 0.1f, 0.08f, 0.88f), false);
            Text phaseText = Label("PhaseText", banner.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600f, 80f),
                "FASE MUSUH", 48, TextAnchor.MiddleCenter, Color.white, false);
            Set(so, "phaseBanner", banner.gameObject);
            Set(so, "phaseText", phaseText);

            // --- Toast (CanvasGroup tidak memblokir tap)
            Image toast = Panel("Toast", safeArea, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(1100f, 80f),
                new Color(0f, 0f, 0f, 0.65f), false);
            CanvasGroup toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastGroup.interactable = false;
            Text toastText = Label("ToastText", toast.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080f, 70f),
                "", 34, TextAnchor.MiddleCenter, Color.white, false);
            Set(so, "toastGroup", toastGroup);
            Set(so, "toastText", toastText);

            // --- Preview biaya gerak
            Text previewText = Label("PreviewText", safeArea, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 300f), new Vector2(900f, 50f),
                "", 32, TextAnchor.MiddleLeft, new Color(1f, 0.9f, 0.4f), true);
            Set(so, "previewText", previewText);

            BuildUnitPanel(safeArea, so);
            BuildActionBar(safeArea, so);
            BuildItemBar(safeArea, so);
            BuildItemPanel(safeArea, so);
            BuildAimPanel(safeArea, so);
            BuildEndPanel(safeArea, so);

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildUnitPanel(RectTransform parent, SerializedObject so)
        {
            Image panel = Panel("UnitPanel", parent, Vector2.zero, Vector2.zero, new Vector2(24f, 24f), new Vector2(640f, 260f), PanelColor, true);
            Transform p = panel.transform;
            Vector2 topLeft = new Vector2(0f, 1f);

            Set(so, "unitPanel", panel.gameObject);
            Set(so, "unitNameText", Label("UnitName", p, topLeft, topLeft, new Vector2(20f, -12f), new Vector2(600f, 44f),
                "Unit", 32, TextAnchor.MiddleLeft, Color.white, false));

            Label("HpLabel", p, topLeft, topLeft, new Vector2(20f, -62f), new Vector2(60f, 36f), "HP", 26, TextAnchor.MiddleLeft, Color.white, false);
            Set(so, "hpBar", Bar("HpBar", p, topLeft, new Vector2(80f, -66f), new Vector2(410f, 28f)));
            Set(so, "hpText", Label("HpText", p, topLeft, topLeft, new Vector2(500f, -60f), new Vector2(130f, 40f),
                "100/100", 28, TextAnchor.MiddleLeft, Color.white, false));

            Label("ApLabel", p, topLeft, topLeft, new Vector2(20f, -110f), new Vector2(60f, 40f), "AP", 26, TextAnchor.MiddleLeft, Color.white, false);
            SerializedProperty pips = so.FindProperty("apPips");
            pips.arraySize = 4;
            for (int i = 0; i < 4; i++)
            {
                Image pip = Panel($"ApPip{i}", p, topLeft, topLeft, new Vector2(80f + i * 58f, -108f), new Vector2(46f, 46f), Color.white, false);
                pips.GetArrayElementAtIndex(i).objectReferenceValue = pip;
            }

            string[] limbNames = { "Kepala", "Badan", "Tgn Ki", "Tgn Ka", "Kaki" };
            SerializedProperty limbBars = so.FindProperty("limbBars");
            limbBars.arraySize = limbNames.Length;
            for (int i = 0; i < limbNames.Length; i++)
            {
                float x = 20f + i * 122f;
                Label($"LimbLabel{i}", p, topLeft, topLeft, new Vector2(x, -166f), new Vector2(116f, 30f), limbNames[i], 22, TextAnchor.MiddleLeft,
                    new Color(0.8f, 0.85f, 0.9f), false);
                limbBars.GetArrayElementAtIndex(i).objectReferenceValue = Bar($"LimbBar{i}", p, topLeft, new Vector2(x, -198f), new Vector2(108f, 16f));
            }

            Set(so, "statusText", Label("StatusText", p, topLeft, topLeft, new Vector2(20f, -220f), new Vector2(600f, 34f),
                "", 24, TextAnchor.MiddleLeft, new Color(1f, 0.55f, 0.3f), false));
        }

        private static void BuildActionBar(RectTransform parent, SerializedObject so)
        {
            // Tombol besar di kanan bawah: zona jempol kanan saat HP dipegang landscape.
            const float width = 230f;
            const float height = 150f;
            const float gap = 16f;
            RectTransform bar = Rect("ActionBar", parent, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 24f),
                new Vector2(width * 3f + gap * 2f, height));
            Vector2 bottomLeft = Vector2.zero;

            Set(so, "actionBar", bar.gameObject);
            Set(so, "nextUnitButton", ButtonWithLabel("NextUnitButton", bar, bottomLeft, Vector2.zero, new Vector2(width, height), AccentGrey,
                "UNIT\nBERIKUT", 30, out _));
            Set(so, "overwatchButton", ButtonWithLabel("OverwatchButton", bar, bottomLeft, new Vector2(width + gap, 0f), new Vector2(width, height), AccentTeal,
                "OVERWATCH", 30, out Text overwatchLabel));
            Set(so, "overwatchButtonText", overwatchLabel);
            Set(so, "endTurnButton", ButtonWithLabel("EndTurnButton", bar, bottomLeft, new Vector2((width + gap) * 2f, 0f), new Vector2(width, height), AccentOrange,
                "END\nTURN", 34, out _));
        }

        private static void BuildItemBar(RectTransform parent, SerializedObject so)
        {
            // Dua tombol item di atas ActionBar, rata kanan (masih zona jempol kanan; tidak menabrak panel unit
            // kiri bawah walau layar 4:3). Tombol disembunyikan BattleHud bila unit tidak punya slot itu.
            const float width = 230f;
            const float height = 120f;
            const float gap = 16f;
            RectTransform bar = Rect("ItemBar", parent, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 24f + 150f + gap), new Vector2(width * 2f + gap, height));

            Set(so, "itemBar", bar.gameObject);
            SerializedProperty buttons = so.FindProperty("itemButtons");
            SerializedProperty texts = so.FindProperty("itemButtonTexts");
            buttons.arraySize = 2;
            texts.arraySize = 2;
            Color itemColor = new Color(0.32f, 0.45f, 0.22f, 1f);
            for (int i = 0; i < 2; i++)
            {
                Button button = ButtonWithLabel($"ItemButton{i}", bar, Vector2.zero, new Vector2(i * (width + gap), 0f), new Vector2(width, height),
                    itemColor, "ITEM", 28, out Text label);
                buttons.GetArrayElementAtIndex(i).objectReferenceValue = button;
                texts.GetArrayElementAtIndex(i).objectReferenceValue = label;
            }
        }

        private static void BuildItemPanel(RectTransform parent, SerializedObject so)
        {
            RectTransform panel = Rect("ItemPanel", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Vector2 top = new Vector2(0.5f, 1f);
            Set(so, "itemPanel", panel.gameObject);
            Set(so, "itemText", Label("ItemText", panel, top, top, new Vector2(0f, -120f), new Vector2(1700f, 110f),
                "", 34, TextAnchor.UpperCenter, Color.white, true));
            Set(so, "itemConfirmButton", ButtonWithLabel("ItemConfirmButton", panel, new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(320f, 190f),
                AccentOrange, "LEMPAR", 44, out Text confirmLabel, new Vector2(1f, 0f)));
            Set(so, "itemConfirmText", confirmLabel);
            Set(so, "itemCancelButton", ButtonWithLabel("ItemCancelButton", panel, Vector2.zero, new Vector2(24f, 24f), new Vector2(260f, 150f), AccentGrey,
                "BATAL", 38, out _));
        }

        private static void BuildAimPanel(RectTransform parent, SerializedObject so)
        {
            RectTransform aim = Rect("AimPanel", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Vector2 top = new Vector2(0.5f, 1f);

            Set(so, "aimPanel", aim.gameObject);
            Set(so, "aimInfoText", Label("AimInfo", aim, top, top, new Vector2(0f, -120f), new Vector2(1500f, 50f),
                "", 36, TextAnchor.MiddleCenter, Color.white, true));
            Set(so, "aimPartText", Label("AimParts", aim, top, top, new Vector2(0f, -170f), new Vector2(1500f, 90f),
                "", 30, TextAnchor.UpperCenter, new Color(1f, 0.92f, 0.6f), true));

            Set(so, "fireButton", ButtonWithLabel("FireButton", aim, new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(320f, 190f), AccentRed,
                "TEMBAK", 44, out Text fireLabel, new Vector2(1f, 0f)));
            Set(so, "fireButtonText", fireLabel);
            Set(so, "cancelButton", ButtonWithLabel("CancelButton", aim, Vector2.zero, new Vector2(24f, 24f), new Vector2(260f, 150f), AccentGrey,
                "BATAL", 38, out _));

            Image target = Panel("TargetPanel", aim, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 60f), new Vector2(380f, 290f), PanelColor, true,
                new Vector2(1f, 0.5f));
            Set(so, "targetPanel", target.gameObject);
            Set(so, "targetText", Label("TargetText", target.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -12f), new Vector2(350f, 270f),
                "", 28, TextAnchor.UpperLeft, Color.white, false));
        }

        private static void BuildEndPanel(RectTransform parent, SerializedObject so)
        {
            Image dim = Panel("EndPanel", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.65f), true,
                new Vector2(0.5f, 0.5f), false);
            Vector2 center = new Vector2(0.5f, 0.5f);
            Set(so, "endPanel", dim.gameObject);
            Set(so, "endText", Label("EndText", dim.transform, center, center, new Vector2(0f, 90f), new Vector2(1000f, 170f),
                "MENANG!", 110, TextAnchor.MiddleCenter, Color.white, true));
            Set(so, "restartButton", ButtonWithLabel("RestartButton", dim.transform, center, new Vector2(0f, -110f), new Vector2(380f, 130f), AccentOrange,
                "MAIN LAGI", 40, out _, center));
        }

        // ------------------------------------------------------------------
        // Pabrik elemen UI
        // ------------------------------------------------------------------

        private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>Panel/gambar. Pivot default = anchor (pojok yang sama), cocok untuk elemen yang ditempel ke tepi.</summary>
        private static Image Panel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, Color color,
            bool raycastTarget, Vector2? pivot = null, bool rounded = true)
        {
            RectTransform rect = Rect(name, parent, anchorMin, anchorMax, pivot ?? anchorMin, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            if (rounded && roundedSprite != null)
            {
                image.sprite = roundedSprite;
                image.type = Image.Type.Sliced;
            }

            image.color = color;
            image.raycastTarget = raycastTarget; // false = tidak menghalangi tap ke grid
            return image;
        }

        private static Text Label(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, string text,
            int fontSize, TextAnchor alignment, Color color, bool withShadow)
        {
            Vector2 pivot = new Vector2(anchorMin.x, anchorMin.y);
            if (alignment == TextAnchor.MiddleCenter || alignment == TextAnchor.UpperCenter)
            {
                pivot.x = 0.5f;
            }

            RectTransform rect = Rect(name, parent, anchorMin, anchorMax, pivot, position, size);
            Text label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = FontStyle.Bold;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            if (withShadow)
            {
                // Outline supaya teks tetap terbaca di atas scene 3D yang terang.
                Outline outline = rect.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                outline.effectDistance = new Vector2(2f, -2f);
            }

            return label;
        }

        private static UIBar Bar(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image background = Panel(name, parent, anchor, anchor, position, size, new Color(1f, 1f, 1f, 0.12f), false, null, false);

            RectTransform fillRect = Rect("Fill", background.transform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            Image fill = fillRect.gameObject.AddComponent<Image>();
            fill.raycastTarget = false;

            // Warna bar: merah (habis) → kuning → hijau (penuh).
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.9f, 0.2f, 0.15f), 0f),
                    new GradientColorKey(new Color(0.95f, 0.8f, 0.2f), 0.5f),
                    new GradientColorKey(new Color(0.3f, 0.85f, 0.35f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });

            UIBar bar = background.gameObject.AddComponent<UIBar>();
            bar.Configure(fillRect, fill, gradient);
            return bar;
        }

        private static Button ButtonWithLabel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color, string text,
            int fontSize, out Text label, Vector2? pivot = null)
        {
            Image image = Panel(name, parent, anchor, anchor, position, size, color, true, pivot ?? anchor);
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
            button.colors = colors;

            label = Label("Label", image.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, text, fontSize, TextAnchor.MiddleCenter,
                Color.white, true);
            RectTransform labelRect = label.rectTransform;
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            return button;
        }

        private static void Set(SerializedObject so, string property, Object value)
        {
            SerializedProperty prop = so.FindProperty(property);
            if (prop == null)
            {
                Debug.LogError($"[Stage7SceneSetup] Property '{property}' tidak ditemukan di BattleHud.");
                return;
            }

            prop.objectReferenceValue = value;
        }

        private static void SetBool(Object target, string property, bool value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(property);
            if (prop != null)
            {
                prop.boolValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
