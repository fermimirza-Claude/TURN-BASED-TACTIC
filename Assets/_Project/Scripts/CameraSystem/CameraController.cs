using TurnBasedTactics.Grid;
using TurnBasedTactics.InputHandling;
using UnityEngine;

namespace TurnBasedTactics.CameraSystem
{
    /// <summary>
    /// Kamera taktis gaya "orbit rig":
    ///
    ///   CameraRig (script ini)      &lt;- pivot di lantai: posisi = titik fokus, rotasi Y = yaw
    ///     └── Main Camera           &lt;- di-offset ke belakang & atas pivot sesuai jarak zoom dan pitch
    ///
    /// Kontrol:
    ///   Android : 1 jari drag = geser, 2 jari putar = rotasi, pinch = zoom.
    ///   Editor  : drag kiri/tengah = geser, drag kanan = rotasi, scroll = zoom,
    ///             WASD/panah = geser, Q/E = rotasi, R/F = zoom.
    ///
    /// Semua gerakan menuju nilai "target", lalu nilai saat ini mengejarnya dengan smoothing
    /// eksponensial yang tidak bergantung frame rate. Tidak ada GetComponent/alokasi di LateUpdate.
    /// </summary>
    public class CameraController : MonoBehaviour
    {
        [Header("Referensi")]
        [Tooltip("Transform kamera (anak dari rig ini).")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("Kosongkan untuk memakai TacticalInputReader.Instance.")]
        [SerializeField] private TacticalInputReader input;

        [Tooltip("Kosongkan untuk memakai LevelGrid.Instance (untuk batas geser).")]
        [SerializeField] private LevelGrid levelGrid;

        [Header("Geser (Pan)")]
        [Tooltip("Kecepatan geser keyboard (unit/detik) pada zoom tengah.")]
        [SerializeField, Min(0f)] private float keyboardPanSpeed = 15f;

        [Tooltip("Batas geser maksimum per frame (unit dunia), mencegah lompatan saat drag dekat horizon.")]
        [SerializeField, Min(0.1f)] private float maxPanPerFrame = 10f;

        [Tooltip("Batasi pivot kamera di dalam area grid.")]
        [SerializeField] private bool clampToGridBounds = true;

        [Tooltip("Jarak ekstra di luar tepi grid yang masih boleh dituju pivot.")]
        [SerializeField] private float boundsPadding = 2f;

        [Header("Rotasi (Yaw)")]
        [Tooltip("Pengali rotasi dua jari. 1 = peta berputar persis mengikuti jari.")]
        [SerializeField] private float twistSensitivity = 1f;

        [Tooltip("Derajat per pixel saat drag mouse kanan.")]
        [SerializeField] private float mouseRotateSensitivity = 0.3f;

        [Tooltip("Derajat per detik untuk tombol Q/E.")]
        [SerializeField] private float keyboardRotateSpeed = 120f;

        [Tooltip("Balik arah rotasi dua jari bila terasa terbalik di perangkat.")]
        [SerializeField] private bool invertTwist;

        [Header("Zoom")]
        [SerializeField, Min(1f)] private float minDistance = 6f;
        [SerializeField, Min(1f)] private float maxDistance = 30f;
        [SerializeField, Min(1f)] private float startDistance = 16f;

        [Tooltip("Unit jarak per fraksi tinggi layar saat pinch (pinch selebar 1 layar = 40 unit).")]
        [SerializeField] private float pinchZoomSpeed = 40f;

        [Tooltip("Unit jarak per satu 'klik' scroll wheel.")]
        [SerializeField] private float scrollZoomSpeed = 2.5f;

        [Tooltip("Unit jarak per detik untuk tombol R/F.")]
        [SerializeField] private float keyboardZoomSpeed = 15f;

        [Header("Pitch (Sudut Pandang)")]
        [Tooltip("Pitch saat zoom paling dekat (lebih landai, terlihat lebih sinematik).")]
        [SerializeField, Range(10f, 89f)] private float pitchAtMinDistance = 40f;

        [Tooltip("Pitch saat zoom paling jauh (lebih top-down, terlihat lebih taktis).")]
        [SerializeField, Range(10f, 89f)] private float pitchAtMaxDistance = 65f;

        [Header("Smoothing")]
        [Tooltip("Semakin besar, semakin cepat kamera mengejar target (0 = tanpa smoothing).")]
        [SerializeField, Min(0f)] private float positionSharpness = 18f;
        [SerializeField, Min(0f)] private float rotationSharpness = 14f;
        [SerializeField, Min(0f)] private float zoomSharpness = 12f;

        // Nilai target (hasil input) dan nilai saat ini (yang dirender).
        private Vector3 targetPivot;
        private float targetYaw;
        private float targetDistance;

        private Vector3 currentPivot;
        private float currentYaw;
        private float currentDistance;

        [Header("Override (mode bidik)")]
        [Tooltip("Kecepatan transisi ke/dari kamera bidik (per detik).")]
        [SerializeField, Min(0.1f)] private float overrideBlendSpeed = 4f;

        private bool overrideActive;
        private float overrideWeight;
        private Vector3 overridePosition;
        private Quaternion overrideRotation;

        private Camera cachedCamera;
        private bool hasBounds;
        private Bounds pivotBounds;

        public Camera Camera => cachedCamera;

        /// <summary>True selama kamera dikendalikan sistem lain (mis. FreeAimController).</summary>
        public bool IsOverridden => overrideActive;

        private void Awake()
        {
            if (cameraTransform == null)
            {
                Camera childCamera = GetComponentInChildren<Camera>();
                if (childCamera != null)
                {
                    cameraTransform = childCamera.transform;
                }
            }

            if (cameraTransform == null)
            {
                Debug.LogError("CameraController: assign 'Camera Transform' (Main Camera sebagai anak rig).", this);
                enabled = false;
                return;
            }

            // GetComponent hanya sekali di Awake, lalu di-cache.
            cachedCamera = cameraTransform.GetComponent<Camera>();

            targetPivot = currentPivot = transform.position;
            targetYaw = currentYaw = transform.eulerAngles.y;
            targetDistance = currentDistance = Mathf.Clamp(startDistance, minDistance, maxDistance);

            ApplyTransform();
        }

        private void Start()
        {
            if (input == null)
            {
                input = TacticalInputReader.Instance;
            }

            if (input == null)
            {
                Debug.LogError("CameraController: TacticalInputReader tidak ditemukan di Scene.", this);
            }

            if (levelGrid == null)
            {
                levelGrid = LevelGrid.Instance;
            }

            if (levelGrid != null)
            {
                pivotBounds = levelGrid.GetWorldBounds();
                pivotBounds.Expand(new Vector3(boundsPadding * 2f, 0f, boundsPadding * 2f));
                hasBounds = true;
            }
        }

        private void OnValidate()
        {
            if (maxDistance < minDistance)
            {
                maxDistance = minDistance;
            }
        }

        // LateUpdate: input sudah dibaca di Update (TacticalInputReader), dan kamera bergerak
        // setelah semua unit bergerak sehingga tidak ada jitter.
        private void LateUpdate()
        {
            float deltaTime = Time.unscaledDeltaTime; // kamera tetap responsif walau game di-pause (timeScale 0)

            // Saat mode bidik, input kamera taktis dimatikan (drag dipakai untuk membidik).
            if (input != null && !overrideActive && overrideWeight <= 0f)
            {
                HandlePan(deltaTime);
                HandleRotation(deltaTime);
                HandleZoom(deltaTime);
            }

            ClampTarget();
            Smooth(deltaTime);
            ApplyTransform();
            ApplyOverride(deltaTime);
            ApplyShake(deltaTime);
        }

        // ------------------------------------------------------------------
        // Screen shake (Tahap 14)
        // ------------------------------------------------------------------

        /// <summary>Matikan shake global (opsi aksesibilitas / pengaturan).</summary>
        public static bool ShakeEnabled = true;

        private float shakeAmplitude;
        private float shakeDuration;
        private float shakeTimeLeft;
        private float shakeSeed;

        /// <summary>
        /// Guncang kamera. amplitude dalam meter (0.05 = halus, 0.3 = ledakan). Guncangan yang lebih besar
        /// menimpa yang lebih kecil; yang lebih kecil diabaikan selama guncangan besar masih berjalan.
        /// </summary>
        public void AddShake(float amplitude, float duration)
        {
            if (!ShakeEnabled || amplitude <= 0f || duration <= 0f)
            {
                return;
            }

            float current = shakeTimeLeft > 0f ? shakeAmplitude * (shakeTimeLeft / shakeDuration) : 0f;
            if (amplitude < current)
            {
                return;
            }

            shakeAmplitude = amplitude;
            shakeDuration = duration;
            shakeTimeLeft = duration;
            shakeSeed = Random.value * 100f;
        }

        /// <summary>
        /// Offset kamera = PerlinNoise 2 sumbu (lebih halus daripada Random per frame, tidak membuat pusing),
        /// dikali amplitudo yang meluruh kuadratik (falloff^2) supaya akhir guncangan terasa lembut.
        /// Dipakai setelah ApplyTransform, jadi tidak mengubah state kamera taktis (tidak ada drift).
        /// </summary>
        private void ApplyShake(float deltaTime)
        {
            if (shakeTimeLeft <= 0f)
            {
                return;
            }

            shakeTimeLeft = Mathf.Max(0f, shakeTimeLeft - deltaTime);
            float falloff = shakeTimeLeft / shakeDuration;
            float strength = shakeAmplitude * falloff * falloff;
            float time = Time.unscaledTime * 25f;
            float x = (Mathf.PerlinNoise(shakeSeed, time) - 0.5f) * 2f;
            float y = (Mathf.PerlinNoise(shakeSeed + 37f, time) - 0.5f) * 2f;
            cameraTransform.position += (cameraTransform.right * x + cameraTransform.up * y) * strength;
        }

        /// <summary>
        /// Ambil alih pose kamera (posisi & rotasi dunia). Dipanggil tiap frame selama mode bidik.
        /// Transisi masuk/keluar di-blend dengan bobot 0..1 supaya tidak meloncat.
        /// </summary>
        public void SetOverridePose(Vector3 worldPosition, Quaternion worldRotation)
        {
            overrideActive = true;
            overridePosition = worldPosition;
            overrideRotation = worldRotation;
        }

        public void ClearOverride()
        {
            overrideActive = false;
        }

        private void ApplyOverride(float deltaTime)
        {
            float targetWeight = overrideActive ? 1f : 0f;
            overrideWeight = Mathf.MoveTowards(overrideWeight, targetWeight, overrideBlendSpeed * deltaTime);
            if (overrideWeight <= 0f)
            {
                return;
            }

            // SmoothStep membuat awal & akhir transisi lebih halus daripada linear.
            float t = Mathf.SmoothStep(0f, 1f, overrideWeight);

            // ApplyTransform barusan menaruh kamera di pose taktis; campur dengan pose override.
            cameraTransform.SetPositionAndRotation(
                Vector3.Lerp(cameraTransform.position, overridePosition, t),
                Quaternion.Slerp(cameraTransform.rotation, overrideRotation, t));
        }

        // ------------------------------------------------------------------
        // API publik
        // ------------------------------------------------------------------

        /// <summary>Arahkan kamera ke posisi dunia (mis. unit yang dipilih). instant = tanpa animasi.</summary>
        public void FocusOn(Vector3 worldPosition, bool instant = false)
        {
            targetPivot = new Vector3(worldPosition.x, transform.position.y, worldPosition.z);
            ClampTarget();

            if (instant)
            {
                currentPivot = targetPivot;
                ApplyTransform();
            }
        }

        // ------------------------------------------------------------------
        // Input -> target
        // ------------------------------------------------------------------

        private void HandlePan(float deltaTime)
        {
            // 1) Drag jari / mouse: teknik "grab the ground".
            //    Titik lantai di bawah jari frame lalu harus tetap di bawah jari frame ini.
            //    Kita proyeksikan dua posisi layar (sebelum & sesudah) ke bidang lantai,
            //    lalu geser pivot sebesar selisihnya (arah dibalik: jari ke kanan = dunia ikut ke kanan
            //    = kamera bergerak ke kiri).
            Vector2 panDelta = input.PanDelta;
            if (panDelta.sqrMagnitude > 0f && cachedCamera != null)
            {
                Vector2 currentScreen = input.PanScreenPosition;
                Vector2 previousScreen = currentScreen - panDelta;

                if (TryProjectToGround(previousScreen, out Vector3 previousWorld) &&
                    TryProjectToGround(currentScreen, out Vector3 currentWorld))
                {
                    Vector3 worldDelta = previousWorld - currentWorld;
                    worldDelta.y = 0f;
                    worldDelta = Vector3.ClampMagnitude(worldDelta, maxPanPerFrame);

                    targetPivot += worldDelta;

                    // Saat drag, pivot langsung mengikuti jari (tanpa lag smoothing) supaya terasa "menempel".
                    currentPivot += worldDelta;
                }
            }

            // 2) Keyboard: arah relatif terhadap yaw kamera (W selalu "maju" sesuai arah pandang).
            Vector2 keyboardPan = input.KeyboardPan;
            if (keyboardPan.sqrMagnitude > 0f)
            {
                Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);
                Vector3 forward = yawRotation * Vector3.forward;
                Vector3 right = yawRotation * Vector3.right;

                // Semakin jauh zoom, semakin cepat geser (proporsional terhadap jarak).
                float zoomFactor = currentDistance / ((minDistance + maxDistance) * 0.5f);
                targetPivot += (right * keyboardPan.x + forward * keyboardPan.y) * (keyboardPanSpeed * zoomFactor * deltaTime);
            }
        }

        private void HandleRotation(float deltaTime)
        {
            float twist = input.TwistDelta * twistSensitivity * (invertTwist ? -1f : 1f);
            float mouse = input.MouseRotateDelta * mouseRotateSensitivity;
            float keyboard = input.KeyboardRotate * keyboardRotateSpeed * deltaTime;

            targetYaw += twist + mouse + keyboard;
        }

        private void HandleZoom(float deltaTime)
        {
            // Positif = mendekat (jarak berkurang).
            float zoomIn = input.PinchDelta * pinchZoomSpeed
                           + input.ScrollDelta * scrollZoomSpeed
                           + input.KeyboardZoom * keyboardZoomSpeed * deltaTime;

            targetDistance = Mathf.Clamp(targetDistance - zoomIn, minDistance, maxDistance);
        }

        private void ClampTarget()
        {
            if (!clampToGridBounds || !hasBounds)
            {
                return;
            }

            targetPivot.x = Mathf.Clamp(targetPivot.x, pivotBounds.min.x, pivotBounds.max.x);
            targetPivot.z = Mathf.Clamp(targetPivot.z, pivotBounds.min.z, pivotBounds.max.z);
            currentPivot.x = Mathf.Clamp(currentPivot.x, pivotBounds.min.x, pivotBounds.max.x);
            currentPivot.z = Mathf.Clamp(currentPivot.z, pivotBounds.min.z, pivotBounds.max.z);
        }

        // ------------------------------------------------------------------
        // Smoothing & transform
        // ------------------------------------------------------------------

        private void Smooth(float deltaTime)
        {
            currentPivot = Vector3.Lerp(currentPivot, targetPivot, SmoothFactor(positionSharpness, deltaTime));
            currentYaw = Mathf.Lerp(currentYaw, targetYaw, SmoothFactor(rotationSharpness, deltaTime));
            currentDistance = Mathf.Lerp(currentDistance, targetDistance, SmoothFactor(zoomSharpness, deltaTime));
        }

        /// <summary>
        /// Faktor Lerp yang independen terhadap frame rate: 1 - e^(-sharpness * dt).
        /// Lerp(a, b, konstanta) biasa akan bergerak lebih cepat di 60 FPS daripada 30 FPS;
        /// rumus eksponensial ini memberi hasil yang sama di FPS berapa pun.
        /// </summary>
        private static float SmoothFactor(float sharpness, float deltaTime)
        {
            return sharpness <= 0f ? 1f : 1f - Mathf.Exp(-sharpness * deltaTime);
        }

        private void ApplyTransform()
        {
            transform.SetPositionAndRotation(currentPivot, Quaternion.Euler(0f, currentYaw, 0f));

            // Pitch mengikuti zoom: t = 0 di jarak terdekat, 1 di jarak terjauh.
            float t = Mathf.InverseLerp(minDistance, maxDistance, currentDistance);
            float pitch = Mathf.Lerp(pitchAtMinDistance, pitchAtMaxDistance, t);
            Quaternion pitchRotation = Quaternion.Euler(pitch, 0f, 0f);

            // Offset (0, 0, -jarak) diputar sebesar pitch:
            // hasilnya (0, jarak*sin(pitch), -jarak*cos(pitch)) => di belakang dan di atas pivot.
            // Rotasi kamera yang sama (pitch) membuatnya tepat menghadap pivot.
            cameraTransform.localPosition = pitchRotation * new Vector3(0f, 0f, -currentDistance);
            cameraTransform.localRotation = pitchRotation;
        }

        /// <summary>Proyeksikan posisi layar ke bidang lantai horizontal setinggi pivot.</summary>
        private bool TryProjectToGround(Vector2 screenPosition, out Vector3 worldPoint)
        {
            Ray ray = cachedCamera.ScreenPointToRay(screenPosition);
            Plane ground = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));

            if (ground.Raycast(ray, out float enter))
            {
                worldPoint = ray.GetPoint(enter);
                return true;
            }

            worldPoint = default;
            return false;
        }
    }
}
