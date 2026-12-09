using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Menjamin area sentuh minimum untuk semua tombol uGUI (Tahap 19, UI/UX Android).
    ///
    /// Kenapa: pedoman Android = target sentuh minimal 48dp (± 7-9 mm). Canvas kita memakai CanvasScaler 1920x1080,
    /// match 0,5. Di HP 6,5" (2400x1080, ±420 dpi): scale = sqrt(2400/1920 * 1080/1080) ≈ 1,118, dan 48dp ≈ 126 px fisik
    /// → 126 / 1,118 ≈ 113 unit referensi. Jadi batas minimum = <see cref="MinTouchSize"/> = 110 unit.
    ///
    /// Cara: tombol yang visualnya lebih kecil tidak dibesarkan (tata letak tetap), tetapi diberi child "HitArea"
    /// berupa Image transparan (raycastTarget) yang melebar ke luar. uGUI meneruskan klik dari child ke Button induk
    /// (ExecuteEvents mencari handler ke atas hierarki), jadi tidak perlu kode tambahan.
    ///
    /// Trade-off Android: Image transparan biasa tetap digambar (overdraw + vertex). Dengan
    /// CanvasRenderer.cullTransparentMesh = true, mesh alpha 0 tidak dikirim ke GPU sama sekali, tetapi raycast uGUI
    /// tetap memakai RectTransform → biaya render nol, hanya 1 GameObject per tombol kecil.
    ///
    /// Diterapkan otomatis sekali setiap scene dimuat (bukan per frame) dan oleh <see cref="RuntimeUi.NewButton"/>
    /// untuk tombol yang dibuat saat runtime.
    /// </summary>
    public static class TouchTargets
    {
        /// <summary>Sisi minimum area sentuh dalam unit referensi CanvasScaler 1920x1080.</summary>
        public const float MinTouchSize = 110f;

        public const string HitAreaName = "HitArea";

        private static readonly List<Selectable> Buffer = new List<Selectable>(64);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyToScene(SceneManager.GetActiveScene());
            ScheduleDeferredPass();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyToScene(scene);
            ScheduleDeferredPass();
        }

        /// <summary>
        /// Banyak HUD (Geoscape, battle) membangun tombolnya di Start(), yang berjalan SETELAH sceneLoaded.
        /// Maka satu pass lagi dijalankan tepat sebelum canvas pertama digambar (Canvas.willRenderCanvases, setelah
        /// semua Start/Update frame pertama). Callback melepas dirinya sendiri → biaya nol di frame berikutnya.
        /// </summary>
        private static void ScheduleDeferredPass()
        {
            Canvas.willRenderCanvases -= DeferredPass;
            Canvas.willRenderCanvases += DeferredPass;
        }

        private static void DeferredPass()
        {
            // Lepas dulu: ApplyToScene memanggil Canvas.ForceUpdateCanvases yang memicu willRenderCanvases lagi.
            Canvas.willRenderCanvases -= DeferredPass;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                ApplyToScene(SceneManager.GetSceneAt(i));
            }
        }

        /// <summary>Terapkan ke semua Selectable (termasuk nonaktif) di scene. Dipanggil saat load, bukan per frame.</summary>
        public static int ApplyToScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return 0;
            }

            Canvas.ForceUpdateCanvases(); // rect.rect hanya valid setelah layout dihitung
            int padded = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                Buffer.Clear();
                roots[r].GetComponentsInChildren(true, Buffer);
                for (int i = 0; i < Buffer.Count; i++)
                {
                    if (Ensure((RectTransform)Buffer[i].transform))
                    {
                        padded++;
                    }
                }
            }

            Buffer.Clear();
            return padded;
        }

        /// <summary>
        /// Pastikan rect punya area sentuh minimal MinTouchSize di kedua sumbu.
        /// Mengembalikan true bila HitArea dibuat/diperbarui (rect terlalu kecil).
        /// </summary>
        public static bool Ensure(RectTransform rect)
        {
            if (rect == null || rect.GetComponentInParent<Canvas>(true) == null)
            {
                return false; // Selectable non-UI (mis. world-space tanpa canvas) tidak disentuh
            }

            Vector2 size = rect.rect.size;
            if (size.x <= 0f && size.y <= 0f)
            {
                size = rect.sizeDelta; // rect stretch yang belum di-layout: pakai sizeDelta sebagai perkiraan
            }

            // Padding per sisi = setengah kekurangan terhadap ukuran minimum (0 bila sudah cukup besar).
            float padX = Mathf.Max(0f, (MinTouchSize - size.x) * 0.5f);
            float padY = Mathf.Max(0f, (MinTouchSize - size.y) * 0.5f);

            Transform existing = rect.Find(HitAreaName);
            if (padX <= 0.5f && padY <= 0.5f)
            {
                if (existing != null)
                {
                    existing.gameObject.SetActive(false); // tombol sudah dibesarkan: hit area tidak perlu
                }

                return false;
            }

            RectTransform hit;
            if (existing != null)
            {
                hit = (RectTransform)existing;
                hit.gameObject.SetActive(true);
            }
            else
            {
                GameObject go = new GameObject(HitAreaName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement))
                {
                    layer = rect.gameObject.layer
                };
                hit = (RectTransform)go.transform;
                hit.SetParent(rect, false);
                hit.SetAsFirstSibling(); // di belakang visual tombol

                Image image = go.GetComponent<Image>();
                image.color = new Color(0f, 0f, 0f, 0f);
                image.raycastTarget = true;
                go.GetComponent<CanvasRenderer>().cullTransparentMesh = true; // alpha 0 → tidak digambar
                go.GetComponent<LayoutElement>().ignoreLayout = true;          // tidak mengganggu LayoutGroup
            }

            // Stretch ke ukuran induk lalu melebar keluar sebesar padding → ikut bila tombol di-resize.
            hit.anchorMin = Vector2.zero;
            hit.anchorMax = Vector2.one;
            hit.pivot = new Vector2(0.5f, 0.5f);
            hit.offsetMin = new Vector2(-padX, -padY);
            hit.offsetMax = new Vector2(padX, padY);
            return true;
        }
    }
}
