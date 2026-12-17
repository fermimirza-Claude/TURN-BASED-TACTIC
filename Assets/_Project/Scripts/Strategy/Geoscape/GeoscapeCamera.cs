using TurnBasedTactics.InputHandling;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Kamera World Map: sudut tetap (pitch), pan 1 jari (teknik "grab the ground"), pinch/scroll untuk zoom,
    /// FocusOn() untuk lompat ke node darurat. Semua input dibaca dari TacticalInputReader (satu sumber input).
    ///
    /// Grab the ground: titik peta di bawah jari pada frame sebelumnya harus tetap di bawah jari frame ini.
    /// Kedua posisi layar diproyeksikan ke bidang y=0 (Plane.Raycast), selisihnya menggeser pivot.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class GeoscapeCamera : MonoBehaviour
    {
        [SerializeField] private float pitch = 58f;
        [SerializeField] private float minDistance = 35f;
        [SerializeField] private float maxDistance = 170f;
        [SerializeField] private float startDistance = 110f;
        [SerializeField] private float pinchZoomSpeed = 140f;
        [SerializeField] private float scrollZoomSpeed = 12f;
        [SerializeField] private float keyboardPanSpeed = 60f;
        [SerializeField] private float smoothing = 10f;

        private Camera cachedCamera;
        private TacticalInputReader input;
        private Vector3 pivot;
        private Vector3 targetPivot;
        private float distance;
        private float targetDistance;
        private Rect bounds = new Rect(0f, 0f, 160f, 100f);
        private Plane ground = new Plane(Vector3.up, Vector3.zero);

        public float Pitch => pitch;
        public Camera Camera => cachedCamera;

        private void Awake()
        {
            cachedCamera = GetComponent<Camera>();
            distance = targetDistance = startDistance;
        }

        private void Start()
        {
            input = TacticalInputReader.Instance;
        }

        /// <summary>Batas pivot = ukuran peta (x,z).</summary>
        public void SetBounds(Vector2 mapSize)
        {
            bounds = new Rect(0f, 0f, mapSize.x, mapSize.y);
        }

        public void FocusOn(Vector3 worldPosition, bool instant)
        {
            targetPivot = new Vector3(worldPosition.x, 0f, worldPosition.z);
            if (instant)
            {
                pivot = targetPivot;
                Apply();
            }
        }

        private void LateUpdate()
        {
            if (input == null)
            {
                input = TacticalInputReader.Instance;
                if (input == null)
                {
                    return;
                }
            }

            float deltaTime = Time.unscaledDeltaTime;

            // --- Pan jari / mouse (langsung, tanpa smoothing supaya "menempel" di jari)
            Vector2 panDelta = input.PanDelta;
            if (panDelta.sqrMagnitude > 0f &&
                TryProjectToGround(input.PanScreenPosition - panDelta, out Vector3 previous) &&
                TryProjectToGround(input.PanScreenPosition, out Vector3 current))
            {
                Vector3 delta = previous - current;
                delta.y = 0f;
                pivot += delta;
                targetPivot += delta;
            }

            // --- Keyboard (Editor/PC)
            Vector2 keyboard = input.KeyboardPan;
            if (keyboard.sqrMagnitude > 0f)
            {
                float zoomFactor = distance / startDistance;
                targetPivot += new Vector3(keyboard.x, 0f, keyboard.y) * (keyboardPanSpeed * zoomFactor * deltaTime);
            }

            // --- Zoom (positif = mendekat)
            float zoomIn = input.PinchDelta * pinchZoomSpeed + input.ScrollDelta * scrollZoomSpeed + input.KeyboardZoom * 60f * deltaTime;
            targetDistance = Mathf.Clamp(targetDistance - zoomIn, minDistance, maxDistance);

            targetPivot.x = Mathf.Clamp(targetPivot.x, bounds.xMin, bounds.xMax);
            targetPivot.z = Mathf.Clamp(targetPivot.z, bounds.yMin, bounds.yMax);
            pivot.x = Mathf.Clamp(pivot.x, bounds.xMin, bounds.xMax);
            pivot.z = Mathf.Clamp(pivot.z, bounds.yMin, bounds.yMax);

            // Smoothing eksponensial yang tidak bergantung frame rate: t = 1 - e^(-k·dt).
            float t = 1f - Mathf.Exp(-smoothing * deltaTime);
            pivot = Vector3.Lerp(pivot, targetPivot, t);
            distance = Mathf.Lerp(distance, targetDistance, t);
            Apply();
        }

        private void Apply()
        {
            Quaternion rotation = Quaternion.Euler(pitch, 0f, 0f);
            transform.SetPositionAndRotation(pivot - rotation * Vector3.forward * distance, rotation);
        }

        public bool TryProjectToGround(Vector2 screenPosition, out Vector3 point)
        {
            Ray ray = cachedCamera.ScreenPointToRay(screenPosition);
            if (ground.Raycast(ray, out float enter))
            {
                point = ray.GetPoint(enter);
                return true;
            }

            point = Vector3.zero;
            return false;
        }
    }
}
