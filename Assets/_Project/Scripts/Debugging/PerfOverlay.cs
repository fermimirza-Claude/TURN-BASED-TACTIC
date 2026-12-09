using System.Text;
using TurnBasedTactics.Visuals;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// Overlay performa untuk uji di HP (Tahap 19). Hanya ada di Development Build dan Editor (Debug.isDebugBuild).
    ///  - FPS rata-rata dan frame terburuk (ms) per jendela 0,5 detik.
    ///  - Memori: total dialokasikan / dicadangkan Unity, heap managed (Mono/IL2CPP).
    ///  - Preset grafis aktif + resolusi.
    /// Muncul otomatis di Development Build; di Editor tersembunyi (tekan F10). Di HP: ketuk dengan 3 jari untuk
    /// tampil/sembunyi. Teks hanya ditulis ulang 2x per detik (alokasi string kecil, bukan per frame).
    /// </summary>
    public class PerfOverlay : MonoBehaviour
    {
        private const float Window = 0.5f;

        private readonly StringBuilder builder = new StringBuilder(256);
        private Text label;
        private GameObject panel;
        private float elapsed;
        private int frames;
        private float worstFrame;
        private bool threeFingerHeld;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (!Debug.isDebugBuild)
            {
                return;
            }

            GameObject root = new GameObject("PerfOverlay");
            DontDestroyOnLoad(root);
            root.AddComponent<PerfOverlay>();
        }

        private void Awake()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000; // di atas semua HUD
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            RectTransform rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -8f);
            rect.sizeDelta = new Vector2(1000f, 44f);
            Image background = panel.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.6f);
            background.raycastTarget = false; // tidak boleh memblokir tap ke game

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(panel.transform, false);
            RectTransform textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 4f);
            textRect.offsetMax = new Vector2(-12f, -4f);
            label = textObject.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 22;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;

            panel.SetActive(!Application.isEditor);
            SceneManager.sceneLoaded += (scene, mode) => worstFrame = 0f; // lonjakan saat load bukan ukuran gameplay
        }

        private void Update()
        {
            HandleToggle();

            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            frames++;
            if (dt > worstFrame)
            {
                worstFrame = dt;
            }

            if (elapsed < Window)
            {
                return;
            }

            if (panel.activeSelf)
            {
                float fps = frames / elapsed;
                const float mb = 1f / (1024f * 1024f);
                builder.Clear();
                builder.Append("FPS ").Append(fps.ToString("F0"))
                    .Append("  terburuk ").Append((worstFrame * 1000f).ToString("F0")).Append(" ms")
                    .Append("  |  RAM ").Append((Profiler.GetTotalAllocatedMemoryLong() * mb).ToString("F0"))
                    .Append("/").Append((Profiler.GetTotalReservedMemoryLong() * mb).ToString("F0")).Append(" MB")
                    .Append("  heap ").Append((Profiler.GetMonoUsedSizeLong() * mb).ToString("F0")).Append(" MB")
                    .Append("  |  GFX ").Append(GraphicsQuality.LevelName)
                    .Append("  ").Append(Screen.width).Append("x").Append(Screen.height);
                label.text = builder.ToString();
                label.color = fps >= Application.targetFrameRate * 0.9f ? Color.white : fps >= 24f ? Color.yellow : new Color(1f, 0.4f, 0.4f);
            }

            elapsed = 0f;
            frames = 0;
            worstFrame = 0f;
        }

        private void HandleToggle()
        {
            if (Input.GetKeyDown(KeyCode.F10))
            {
                panel.SetActive(!panel.activeSelf);
            }

            // 3 jari: toggle sekali saat jari ketiga menyentuh (bukan tiap frame selama ditahan).
            bool three = Input.touchCount >= 3;
            if (three && !threeFingerHeld)
            {
                panel.SetActive(!panel.activeSelf);
            }

            threeFingerHeld = three;
        }
    }
}
