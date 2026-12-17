using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>Apa pun yang bisa "ditutup" oleh tombol Back Android (panel, mode bidik, dsb).</summary>
    public interface IBackHandler
    {
        /// <summary>Tangani Back. Kembalikan false bila saat ini tidak bisa (router lanjut ke handler di bawahnya).</summary>
        bool HandleBack();
    }

    /// <summary>
    /// Tombol Back Android (Tahap 19). Di Unity, Back = KeyCode.Escape (juga Esc di keyboard Editor).
    ///
    /// Aturan (pola standar game Android):
    ///  1. Handler yang terakhir didaftarkan menangani Back lebih dulu (LIFO): panel paling atas ditutup duluan,
    ///     mode Free-Aim dibatalkan, dst.
    ///  2. Bila tidak ada yang bisa ditutup: muncul toast "Tekan Kembali sekali lagi untuk keluar". Back kedua
    ///     dalam <see cref="ExitWindow"/> detik → Application.Quit(). Ini mencegah keluar tidak sengaja di tengah misi.
    ///
    /// Satu-satunya pembaca Escape di game ini (FreeAimController tidak membaca Escape sendiri lagi), jadi tidak ada
    /// dua aksi untuk satu tekan. Update() hanya memanggil Input.GetKeyDown (tanpa alokasi).
    ///
    /// Bonus Android: layar tidak ikut padam saat pemain berpikir lama di giliran (Screen.sleepTimeout = NeverSleep).
    /// Trade-off baterai kecil, dan OS tetap mematikan layar saat app di background.
    /// </summary>
    public class BackButtonRouter : MonoBehaviour
    {
        public const float ExitWindow = 2f;

        private static readonly List<IBackHandler> Handlers = new List<IBackHandler>(8);
        private static BackButtonRouter instance;

        private GameObject toast;
        private float exitArmedUntil = -1f;

        /// <summary>Daftarkan handler (biasanya di OnEnable). Dipanggil ulang = dipindah ke paling atas.</summary>
        public static void Register(IBackHandler handler)
        {
            if (handler == null)
            {
                return;
            }

            Handlers.Remove(handler);
            Handlers.Add(handler);
        }

        public static void Unregister(IBackHandler handler)
        {
            Handlers.Remove(handler);
        }

        public static int HandlerCount => Handlers.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (instance != null)
            {
                return;
            }

            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            GameObject root = new GameObject("BackButtonRouter");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<BackButtonRouter>();
        }

        private void Awake()
        {
            // Canvas overlay sendiri untuk toast, di bawah PerfOverlay (32000) tapi di atas semua HUD.
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Image panel = RuntimeUi.NewPanel("ExitToast", transform, new Vector2(0.5f, 0f), new Vector2(0f, 220f), new Vector2(820f, 90f),
                new Color(0f, 0f, 0f, 0.78f), false);
            Text text = RuntimeUi.NewText("Text", panel.transform, 30, TextAnchor.MiddleCenter, Color.white);
            text.text = "Tekan Kembali sekali lagi untuk keluar";
            toast = panel.gameObject;
            toast.SetActive(false);
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void Update()
        {
            if (toast.activeSelf && Time.unscaledTime > exitArmedUntil)
            {
                toast.SetActive(false);
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                OnBack();
            }
        }

        /// <summary>Logika Back; public supaya bisa dipanggil tombol UI "kembali" atau uji otomatis.</summary>
        public static void OnBack()
        {
            // Dari atas ke bawah. Handler yang sudah hancur (Unity fake-null) dibuang di sini.
            for (int i = Handlers.Count - 1; i >= 0; i--)
            {
                IBackHandler handler = Handlers[i];
                if (handler == null || (handler is Object unityObject && unityObject == null))
                {
                    Handlers.RemoveAt(i);
                    continue;
                }

                if (handler.HandleBack())
                {
                    if (instance != null)
                    {
                        instance.Disarm();
                    }

                    return;
                }
            }

            if (instance != null)
            {
                instance.ArmOrQuit();
            }
        }

        private void Disarm()
        {
            exitArmedUntil = -1f;
            toast.SetActive(false);
        }

        private void ArmOrQuit()
        {
            if (Time.unscaledTime <= exitArmedUntil)
            {
                // OnApplicationQuit di GeoscapeManager menyimpan kampanye; battle sudah auto-save tiap giliran.
                Debug.Log("[Back] Keluar aplikasi.");
                Application.Quit();
                return;
            }

            exitArmedUntil = Time.unscaledTime + ExitWindow;
            toast.SetActive(true);
        }
    }
}
