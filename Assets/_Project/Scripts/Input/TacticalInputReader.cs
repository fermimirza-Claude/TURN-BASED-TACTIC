using System;
using UnityEngine;

namespace TurnBasedTactics.InputHandling
{
    /// <summary>
    /// Satu-satunya tempat yang membaca input mentah (touch, mouse, keyboard).
    /// Script lain (kamera, seleksi tile, UI) hanya membaca hasil olahannya:
    ///   - PanDelta / PanScreenPosition : geser satu jari atau drag mouse kiri/tengah.
    ///   - TwistDelta                   : putar dua jari (derajat) / drag mouse kanan (pixel -> dikonversi kamera).
    ///   - PinchDelta                   : cubit dua jari (fraksi tinggi layar).
    ///   - ScrollDelta                  : scroll wheel mouse.
    ///   - KeyboardPan / KeyboardRotate / KeyboardZoom : sumbu keyboard (-1..1).
    ///   - OnTap                        : event tap/klik singkat tanpa drag.
    /// Dengan memisahkan ini, mengganti ke package Input System baru nanti cukup di file ini saja.
    ///
    /// Proyek saat ini memakai Active Input Handling = "Input Manager (Old)", jadi kelas UnityEngine.Input dipakai.
    /// Script ini berjalan lebih awal (-100) supaya data input sudah siap sebelum Update/LateUpdate lain.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TacticalInputReader : MonoBehaviour
    {
        public enum TwoFingerGesture
        {
            None,
            Pinch,
            Twist,
            Both
        }

        public static TacticalInputReader Instance { get; private set; }

        /// <summary>Tap jari / klik kiri singkat. Parameter: posisi layar (pixel).</summary>
        public event Action<Vector2> OnTap;

        [Header("Tap vs Drag")]
        [Tooltip("Jarak gerak (dalam inci layar) sebelum sentuhan dianggap drag, bukan tap. Pakai inci supaya konsisten di layar HP dengan DPI berbeda.")]
        [SerializeField, Min(0.01f)] private float dragThresholdInches = 0.08f;

        [Tooltip("Durasi maksimum (detik) sentuhan masih dianggap tap.")]
        [SerializeField, Min(0.05f)] private float maxTapDuration = 0.35f;

        [Header("Gesture Dua Jari")]
        [Tooltip("Jika false, gesture pertama yang melewati ambang (pinch atau twist) dikunci sampai jari diangkat. Mencegah kamera berputar tanpa sengaja saat zoom.")]
        [SerializeField] private bool allowSimultaneousPinchAndTwist;

        [Tooltip("Perubahan jarak dua jari (fraksi tinggi layar) sebelum dianggap pinch.")]
        [SerializeField, Range(0f, 0.2f)] private float pinchStartThreshold = 0.03f;

        [Tooltip("Perubahan sudut dua jari (derajat) sebelum dianggap twist/putar.")]
        [SerializeField, Range(0f, 45f)] private float twistStartThreshold = 8f;

        // ---------------- Hasil olahan per frame ----------------
        public Vector2 PanDelta { get; private set; }
        public Vector2 PanScreenPosition { get; private set; }
        public float TwistDelta { get; private set; }
        public float MouseRotateDelta { get; private set; }
        public float PinchDelta { get; private set; }
        public float ScrollDelta { get; private set; }
        public Vector2 KeyboardPan { get; private set; }
        public float KeyboardRotate { get; private set; }
        public float KeyboardZoom { get; private set; }

        /// <summary>Posisi pointer saat ini (mouse atau jari pertama).</summary>
        public Vector2 PointerPosition { get; private set; }

        /// <summary>True bila input berasal dari mouse (dipakai untuk efek hover yang tidak ada di touch).</summary>
        public bool IsUsingMouse { get; private set; } = true;

        /// <summary>Shift ditekan (khusus Editor/PC, untuk tool debug).</summary>
        public bool IsModifierHeld { get; private set; }

        public bool IsDragging => isDragging;

        // ---------------- State internal ----------------
        private Vector2 pressStartPosition;
        private float pressStartTime;
        private bool isPressing;

        // Sentuhan/klik yang DIMULAI di atas UI diabaikan seluruhnya (tidak jadi pan/tap) sampai dilepas.
        private bool pressStartedOnUI;
        private bool isDragging;
        private bool tapCancelled;
        private Vector2 lastMousePosition;

        private TwoFingerGesture activeGesture;
        private float accumulatedPinch;
        private float accumulatedTwist;
        private bool wasMultiTouch;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("Ada lebih dari satu TacticalInputReader di Scene.", this);
                Destroy(this);
                return;
            }

            Instance = this;

            // Di HP, Unity secara default juga mensimulasikan event mouse dari sentuhan.
            // Dimatikan supaya satu sentuhan tidak diproses dua kali (sebagai touch DAN mouse).
            Input.simulateMouseWithTouches = false;
            Input.multiTouchEnabled = true;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            // Reset nilai per frame.
            PanDelta = Vector2.zero;
            TwistDelta = 0f;
            MouseRotateDelta = 0f;
            PinchDelta = 0f;
            ScrollDelta = 0f;

            if (Input.touchCount > 0)
            {
                IsUsingMouse = false;
                ReadTouch();
            }
            else
            {
                if (wasMultiTouch || (!IsUsingMouse && isPressing))
                {
                    // Semua jari terangkat: bersihkan state gesture.
                    ResetPress();
                    wasMultiTouch = false;
                    activeGesture = TwoFingerGesture.None;
                }

                ReadMouse();
            }

            ReadKeyboard();
        }

        // ------------------------------------------------------------------
        // Touch (Android)
        // ------------------------------------------------------------------

        private void ReadTouch()
        {
            if (Input.touchCount >= 2)
            {
                ReadTwoFingers(Input.GetTouch(0), Input.GetTouch(1));
                return;
            }

            // Satu jari.
            Touch touch = Input.GetTouch(0);
            PointerPosition = touch.position;

            if (activeGesture != TwoFingerGesture.None)
            {
                // Baru saja turun dari dua jari ke satu jari: jangan langsung pan supaya kamera tidak melompat.
                activeGesture = TwoFingerGesture.None;
            }

            switch (touch.phase)
            {
                case TouchPhase.Began:
                    if (ScreenInputBlocker.IsBlocked(touch.position))
                    {
                        pressStartedOnUI = true;
                        break;
                    }

                    BeginPress(touch.position);
                    if (wasMultiTouch)
                    {
                        tapCancelled = true;
                    }

                    break;

                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (pressStartedOnUI)
                    {
                        break;
                    }

                    if (!isPressing)
                    {
                        // Sentuhan sisa dari gesture dua jari; mulai tracking tanpa tap.
                        BeginPress(touch.position);
                        tapCancelled = true;
                    }

                    UpdateDrag(touch.position, touch.deltaPosition);
                    break;

                case TouchPhase.Ended:
                    if (!pressStartedOnUI)
                    {
                        EndPress(touch.position);
                    }

                    pressStartedOnUI = false;
                    break;

                case TouchPhase.Canceled:
                    pressStartedOnUI = false;
                    ResetPress();
                    break;
            }
        }

        private void ReadTwoFingers(Touch t0, Touch t1)
        {
            wasMultiTouch = true;
            tapCancelled = true;
            isDragging = false;
            isPressing = false; // jari yang tersisa nanti mulai press baru, mencegah lompatan pan
            PointerPosition = (t0.position + t1.position) * 0.5f;

            if (activeGesture == TwoFingerGesture.None && (t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began))
            {
                accumulatedPinch = 0f;
                accumulatedTwist = 0f;
            }

            // Vektor antar jari frame ini dan frame sebelumnya (posisi - delta = posisi frame lalu).
            Vector2 current = t1.position - t0.position;
            Vector2 previous = (t1.position - t1.deltaPosition) - (t0.position - t0.deltaPosition);

            if (previous.sqrMagnitude < 1f || current.sqrMagnitude < 1f)
            {
                return; // dua jari menumpuk, sudut tidak stabil
            }

            // Pinch: perubahan jarak antar jari, dinormalisasi dengan tinggi layar
            // supaya kecepatan zoom sama di HP kecil maupun tablet. Positif = jari menjauh = zoom in.
            float pinch = (current.magnitude - previous.magnitude) / Mathf.Max(1f, Screen.height);

            // Twist: sudut bertanda antara vektor lama dan baru (derajat). Positif = berlawanan jarum jam.
            float twist = Vector2.SignedAngle(previous, current);

            if (allowSimultaneousPinchAndTwist)
            {
                activeGesture = TwoFingerGesture.Both;
            }
            else if (activeGesture == TwoFingerGesture.None)
            {
                accumulatedPinch += pinch;
                accumulatedTwist += twist;

                if (Mathf.Abs(accumulatedPinch) >= pinchStartThreshold)
                {
                    activeGesture = TwoFingerGesture.Pinch;
                }
                else if (Mathf.Abs(accumulatedTwist) >= twistStartThreshold)
                {
                    activeGesture = TwoFingerGesture.Twist;
                }
            }

            if (activeGesture == TwoFingerGesture.Pinch || activeGesture == TwoFingerGesture.Both)
            {
                PinchDelta = pinch;
            }

            if (activeGesture == TwoFingerGesture.Twist || activeGesture == TwoFingerGesture.Both)
            {
                TwistDelta = twist;
            }
        }

        // ------------------------------------------------------------------
        // Mouse (Editor / PC)
        // ------------------------------------------------------------------

        private void ReadMouse()
        {
            if (!Input.mousePresent)
            {
                return;
            }

            Vector2 mousePosition = Input.mousePosition;
            Vector2 mouseDelta = mousePosition - lastMousePosition;
            lastMousePosition = mousePosition;

            if (mouseDelta.sqrMagnitude > 0f || Input.anyKeyDown)
            {
                IsUsingMouse = true;
            }

            PointerPosition = mousePosition;

            // Klik kiri: tap atau drag-pan (sama seperti satu jari).
            if (Input.GetMouseButtonDown(0) && !ScreenInputBlocker.IsBlocked(mousePosition))
            {
                BeginPress(mousePosition);
            }
            else if (Input.GetMouseButton(0) && isPressing)
            {
                UpdateDrag(mousePosition, mouseDelta);
            }

            if (Input.GetMouseButtonUp(0) && isPressing)
            {
                EndPress(mousePosition);
            }

            // Tombol tengah: selalu pan.
            if (Input.GetMouseButton(2))
            {
                PanDelta = mouseDelta;
                PanScreenPosition = mousePosition;
            }

            // Tombol kanan: putar kamera berdasarkan gerak horizontal (pixel, dikonversi oleh kamera).
            if (Input.GetMouseButton(1))
            {
                MouseRotateDelta = mouseDelta.x;
            }

            ScrollDelta = Input.mouseScrollDelta.y;
        }

        // ------------------------------------------------------------------
        // Keyboard (Editor / PC)
        // ------------------------------------------------------------------

        private void ReadKeyboard()
        {
            float x = 0f;
            float z = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) z -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) z += 1f;

            Vector2 pan = new Vector2(x, z);
            KeyboardPan = pan.sqrMagnitude > 1f ? pan.normalized : pan;

            float rotate = 0f;
            if (Input.GetKey(KeyCode.Q)) rotate -= 1f;
            if (Input.GetKey(KeyCode.E)) rotate += 1f;
            KeyboardRotate = rotate;

            float zoom = 0f;
            if (Input.GetKey(KeyCode.R) || Input.GetKey(KeyCode.KeypadPlus)) zoom += 1f;
            if (Input.GetKey(KeyCode.F) || Input.GetKey(KeyCode.KeypadMinus)) zoom -= 1f;
            KeyboardZoom = zoom;

            IsModifierHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        // ------------------------------------------------------------------
        // Logika tap vs drag (dipakai touch & mouse)
        // ------------------------------------------------------------------

        private void BeginPress(Vector2 screenPosition)
        {
            isPressing = true;
            isDragging = false;
            tapCancelled = false;
            pressStartPosition = screenPosition;
            pressStartTime = Time.unscaledTime;
            PanScreenPosition = screenPosition;
        }

        private void UpdateDrag(Vector2 screenPosition, Vector2 delta)
        {
            if (!isDragging)
            {
                // Konversi ambang dari inci ke pixel memakai DPI layar (fallback 160 dpi bila tidak diketahui).
                float dpi = Screen.dpi > 0f ? Screen.dpi : 160f;
                float thresholdPixels = dragThresholdInches * dpi;

                if ((screenPosition - pressStartPosition).sqrMagnitude >= thresholdPixels * thresholdPixels)
                {
                    isDragging = true;
                    tapCancelled = true;

                    // Delta frame pertama dihitung dari titik awal sentuhan, jadi kamera
                    // langsung "menempel" di jari tanpa kehilangan jarak ambang.
                    delta = screenPosition - pressStartPosition;
                }
            }

            if (isDragging)
            {
                PanDelta = delta;
                PanScreenPosition = screenPosition;
            }
        }

        private void EndPress(Vector2 screenPosition)
        {
            bool isTap = isPressing && !tapCancelled && !isDragging &&
                         Time.unscaledTime - pressStartTime <= maxTapDuration;

            ResetPress();

            if (isTap)
            {
                OnTap?.Invoke(screenPosition);
            }
        }

        private void ResetPress()
        {
            isPressing = false;
            isDragging = false;
            tapCancelled = false;
        }
    }
}
