using System;
using System.Collections;
using TurnBasedTactics.CameraSystem;
using TurnBasedTactics.Data;
using TurnBasedTactics.InputHandling;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Free-aim ala Phoenix Point untuk mobile:
    ///   1. Kamera pindah ke belakang bahu penembak, mengarah ke target.
    ///   2. Drag satu jari / drag mouse kiri = menggeser arah bidikan (yaw/pitch).
    ///   3. Reticle dua lingkaran di titik bidik: luar = batas sebaran peluru, dalam = ~50% peluru.
    ///   4. "Perkiraan kena" dihitung dengan sampling raycast (Monte Carlo) setiap kali bidikan berubah.
    ///   5. TEMBAK: AP dipotong, peluru burst ditembakkan sebagai proyektil nyata (ProjectilePool).
    ///      Hasil ditentukan fisika: peluru bisa kena tembok, kena target, atau meleset.
    /// </summary>
    public class FreeAimController : MonoBehaviour
    {
        public static FreeAimController Instance { get; private set; }

        public event Action<Unit, Unit> OnAimStarted;
        public event Action OnAimEnded;

        /// <summary>Parameter: peluru kena target, total peluru.</summary>
        public event Action<int, int> OnShotResolved;

        [Header("Referensi")]
        [SerializeField] private CameraController cameraController;

        [Tooltip("Layer yang bisa dikenai peluru: Obstacle + Unit + Ground.")]
        [SerializeField] private LayerMask projectileMask = ~0;

        [Header("Kamera Bidik")]
        [Tooltip("Offset kamera dari mata penembak dalam ruang bidikan: X = kanan (bahu), Y = atas, Z = belakang (negatif).")]
        [SerializeField] private Vector3 shoulderOffset = new Vector3(1.1f, 0.45f, -2.4f);

        [Tooltip("Derajat per pixel drag.")]
        [SerializeField, Min(0.01f)] private float aimSensitivity = 0.08f;

        [SerializeField, Range(5f, 80f)] private float maxPitch = 35f;

        [Header("Reticle")]
        [SerializeField] private Color outerCircleColor = new Color(1f, 1f, 1f, 0.9f);
        [SerializeField] private Color innerCircleColor = new Color(1f, 0.3f, 0.2f, 0.9f);
        [SerializeField, Min(8)] private int circleSegments = 48;
        [SerializeField, Min(0.001f)] private float circleWidth = 0.025f;

        [Header("Perkiraan Kena")]
        [Tooltip("Jumlah sampel raycast untuk estimasi persen kena. Lebih banyak = lebih akurat tapi lebih mahal.")]
        [SerializeField, Range(8, 128)] private int hitEstimateSamples = 48;

        private TacticalInputReader input;
        private LineOfSightSystem lineOfSight;

        private Unit shooter;
        private Unit target;
        private WeaponDefinition weapon;
        private Action onAimFinished;

        private bool isAiming;
        private bool isFiring;
        private float aimYaw;
        private float aimPitch;

        private Vector3 muzzlePosition;
        private Vector3 aimDirection;
        private Vector3 aimPoint;
        private Vector3 lastEstimatedDirection;
        private int estimatedHitPercent;
        private int pendingProjectiles;
        private int bulletsOnTarget;

        private LineRenderer outerCircle;
        private LineRenderer innerCircle;
        private Material reticleMaterial;
        private Vector2[] sampleOffsets;

        private GUIStyle labelStyle;
        private GUIStyle buttonStyle;

        public bool IsAiming => isAiming;

        private void Awake()
        {
            Instance = this;
            reticleMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Reticle (Runtime)" };
            outerCircle = CreateCircle("ReticleOuter", outerCircleColor);
            innerCircle = CreateCircle("ReticleInner", innerCircleColor);

            // Offset sampel tetap (seed tetap) supaya estimasi stabil saat bidikan diam dan tanpa alokasi per frame.
            sampleOffsets = new Vector2[hitEstimateSamples];
            System.Random random = new System.Random(1234);
            for (int i = 0; i < sampleOffsets.Length; i++)
            {
                sampleOffsets[i] = RandomSpreadOffset((float)random.NextDouble(), (float)random.NextDouble());
            }
        }

        private void Start()
        {
            input = TacticalInputReader.Instance;
            lineOfSight = LineOfSightSystem.Instance;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (reticleMaterial != null)
            {
                Destroy(reticleMaterial);
            }
        }

        // ------------------------------------------------------------------
        // API
        // ------------------------------------------------------------------

        public bool CanShoot(Unit unit)
        {
            return unit != null && unit.Weapon != null && unit.CanSpendActionPoints(unit.Weapon.ActionPointCost);
        }

        /// <summary>Masuk mode bidik. onFinished dipanggil saat mode bidik selesai (tembak/batal).</summary>
        public bool StartAim(Unit shooterUnit, Unit targetUnit, Action onFinished)
        {
            if (isAiming || !CanShoot(shooterUnit) || targetUnit == null)
            {
                return false;
            }

            shooter = shooterUnit;
            target = targetUnit;
            weapon = shooterUnit.Weapon;
            onAimFinished = onFinished;
            isAiming = true;
            isFiring = false;

            // Arah awal: dari mata penembak ke dada target. Yaw/pitch diturunkan dari vektor arah:
            //   yaw   = atan2(x, z)                  (sudut di bidang XZ dari sumbu +Z)
            //   pitch = -asin(y / |v|)               (positif = menunduk, konvensi Euler Unity)
            Vector3 eye = GetEyePosition();
            Vector3 chest = target.transform.position + Vector3.up * 0.3f;
            Vector3 direction = (chest - eye).normalized;
            aimYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            aimPitch = -Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            lastEstimatedDirection = Vector3.zero;

            outerCircle.gameObject.SetActive(true);
            innerCircle.gameObject.SetActive(true);
            OnAimStarted?.Invoke(shooter, target);
            UpdateAim();
            return true;
        }

        public void Cancel()
        {
            if (isAiming && !isFiring)
            {
                EndAim();
            }
        }

        public void Fire()
        {
            if (!isAiming || isFiring || !shooter.TrySpendActionPoints(weapon.ActionPointCost))
            {
                return;
            }

            StartCoroutine(FireBurst());
        }

        // ------------------------------------------------------------------
        // Update
        // ------------------------------------------------------------------

        private void Update()
        {
            if (!isAiming)
            {
                return;
            }

            if (!isFiring && input != null)
            {
                // Drag ke kanan = bidikan ke kanan; drag ke atas = bidikan naik (pitch berkurang).
                Vector2 drag = input.PanDelta;
                aimYaw += drag.x * aimSensitivity;
                aimPitch = Mathf.Clamp(aimPitch - drag.y * aimSensitivity, -maxPitch, maxPitch);
            }

            if (!isFiring)
            {
                if (Input.GetKeyDown(KeyCode.Space)) Fire();
                else if (Input.GetKeyDown(KeyCode.Escape)) Cancel();
            }

            UpdateAim();
        }

        private void UpdateAim()
        {
            if (shooter == null || shooter.IsDead)
            {
                EndAim();
                return;
            }

            Quaternion aimRotation = Quaternion.Euler(aimPitch, aimYaw, 0f);
            Vector3 eye = GetEyePosition();
            Vector3 forward = aimRotation * Vector3.forward;
            Vector3 right = aimRotation * Vector3.right;

            // 1) Kamera di belakang bahu, sejajar arah bidik.
            Vector3 cameraPosition = eye + aimRotation * shoulderOffset;
            cameraController.SetOverridePose(cameraPosition, aimRotation);

            // 2) Titik bidik = apa yang ada di tengah layar (raycast dari kamera).
            //    Moncong senjata berada di posisi lain (paralaks bahu), jadi arah peluru dihitung
            //    dari moncong ke titik bidik, bukan arah kamera.
            float range = weapon.MaxRange;
            aimPoint = Physics.Raycast(cameraPosition, forward, out RaycastHit hit, range, projectileMask, QueryTriggerInteraction.Ignore)
                && hit.collider != shooter.BodyCollider
                ? hit.point
                : cameraPosition + forward * range;

            muzzlePosition = eye + right * 0.3f + forward * 0.7f;
            Vector3 toAim = aimPoint - muzzlePosition;
            float distance = Mathf.Max(0.5f, toAim.magnitude);
            aimDirection = toAim / distance;

            // 3) Reticle: lingkaran pada bidang tegak lurus arah tembak di titik bidik.
            //    Jari-jari lingkaran luar = jarak * tan(sudut sebaran) (trigonometri kerucut).
            float outerRadius = distance * Mathf.Tan(weapon.SpreadAngle * Mathf.Deg2Rad);
            Quaternion fireRotation = Quaternion.LookRotation(aimDirection);
            DrawCircle(outerCircle, aimPoint, fireRotation, outerRadius);
            DrawCircle(innerCircle, aimPoint, fireRotation, outerRadius * 0.5f);

            // 4) Estimasi persen kena hanya bila arah berubah > ~0.05° (dot < 0.9999996).
            if (Vector3.Dot(lastEstimatedDirection, aimDirection) < 0.9999996f)
            {
                lastEstimatedDirection = aimDirection;
                estimatedHitPercent = EstimateHitPercent();
            }
        }

        private int EstimateHitPercent()
        {
            if (target == null || target.BodyCollider == null)
            {
                return 0;
            }

            int hits = 0;
            for (int i = 0; i < sampleOffsets.Length; i++)
            {
                Vector3 direction = SpreadDirection(aimDirection, sampleOffsets[i], weapon.SpreadAngle);
                if (Physics.Raycast(muzzlePosition, direction, out RaycastHit hit, weapon.MaxRange, projectileMask,
                        QueryTriggerInteraction.Ignore) && hit.collider == target.BodyCollider)
                {
                    hits++;
                }
            }

            return Mathf.RoundToInt(100f * hits / sampleOffsets.Length);
        }

        // ------------------------------------------------------------------
        // Tembak
        // ------------------------------------------------------------------

        private IEnumerator FireBurst()
        {
            isFiring = true;
            pendingProjectiles = 0;
            bulletsOnTarget = 0;
            int bullets = weapon.BulletsPerShot;
            WaitForSeconds interval = new WaitForSeconds(weapon.TimeBetweenBullets);

            for (int i = 0; i < bullets; i++)
            {
                Vector2 offset = RandomSpreadOffset(UnityEngine.Random.value, UnityEngine.Random.value);
                Vector3 direction = SpreadDirection(aimDirection, offset, weapon.SpreadAngle);
                pendingProjectiles++;

                ProjectilePool.Instance.Fire(muzzlePosition, direction, weapon.ProjectileSpeed, weapon.MaxRange,
                    weapon.DamagePerBullet, projectileMask, shooter.BodyCollider, HandleProjectileHit);

                if (i < bullets - 1)
                {
                    yield return interval;
                }
            }

            while (pendingProjectiles > 0)
            {
                yield return null;
            }

            Debug.Log($"[FreeAim] {shooter.name} menembak {bullets} peluru: {bulletsOnTarget} kena '{target.name}'.");
            OnShotResolved?.Invoke(bulletsOnTarget, bullets);

            // Beri waktu pemain melihat hasil sebelum kamera kembali.
            yield return new WaitForSeconds(0.7f);
            EndAim();
        }

        private void HandleProjectileHit(ProjectileHit hit)
        {
            pendingProjectiles--;
            if (target != null && hit.Collider != null && hit.Collider == target.BodyCollider)
            {
                bulletsOnTarget++;
            }
        }

        private void EndAim()
        {
            isAiming = false;
            isFiring = false;
            outerCircle.gameObject.SetActive(false);
            innerCircle.gameObject.SetActive(false);
            cameraController.ClearOverride();

            Action callback = onAimFinished;
            onAimFinished = null;
            shooter = null;
            target = null;
            callback?.Invoke();
            OnAimEnded?.Invoke();
        }

        // ------------------------------------------------------------------
        // Matematika sebaran
        // ------------------------------------------------------------------

        /// <summary>
        /// Titik acak di dalam lingkaran satuan. Jari-jari r = u (linear, bukan sqrt(u)):
        /// distribusi ini memusat ke tengah sehingga P(r &lt; 0.5) = 50%, sesuai arti lingkaran dalam reticle
        /// ("setengah peluru jatuh di lingkaran dalam"). Dengan sqrt(u) (seragam per luas) hanya 25%.
        /// </summary>
        private static Vector2 RandomSpreadOffset(float u1, float u2)
        {
            float angle = u1 * Mathf.PI * 2f;
            float radius = u2;
            return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        /// <summary>
        /// Ubah offset 2D (dalam lingkaran satuan) menjadi arah 3D di dalam kerucut sebaran.
        /// Bayangkan bidang di jarak 1 m di depan moncong: lingkaran luar di bidang itu berjari-jari tan(sudut).
        /// Titik (x * tan, y * tan, 1) di ruang lokal arah tembak, dinormalisasi, adalah arah peluru.
        /// </summary>
        private static Vector3 SpreadDirection(Vector3 forward, Vector2 offset, float spreadAngle)
        {
            float tan = Mathf.Tan(spreadAngle * Mathf.Deg2Rad);
            Vector3 local = new Vector3(offset.x * tan, offset.y * tan, 1f);
            return (Quaternion.LookRotation(forward) * local).normalized;
        }

        private Vector3 GetEyePosition()
        {
            float eyeHeight = lineOfSight != null ? lineOfSight.EyeHeight : 1.6f;
            Vector3 feet = TurnBasedTactics.Grid.LevelGrid.Instance.GetWorldPosition(shooter.GridPosition);
            return feet + Vector3.up * eyeHeight;
        }

        // ------------------------------------------------------------------
        // Visual & UI
        // ------------------------------------------------------------------

        private LineRenderer CreateCircle(string circleName, Color color)
        {
            GameObject circleObject = new GameObject(circleName);
            circleObject.transform.SetParent(transform, false);
            LineRenderer line = circleObject.AddComponent<LineRenderer>();
            line.sharedMaterial = reticleMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = circleSegments;
            line.startColor = color;
            line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            circleObject.SetActive(false);
            return line;
        }

        private void DrawCircle(LineRenderer line, Vector3 center, Quaternion rotation, float radius)
        {
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;

            // Lebar garis ikut jarak supaya tebalnya terlihat konsisten di layar.
            float width = circleWidth * Mathf.Max(1f, Vector3.Distance(center, muzzlePosition) * 0.1f);
            line.startWidth = width;
            line.endWidth = width;

            for (int i = 0; i < circleSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / circleSegments;
                line.SetPosition(i, center + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius);
            }
        }

        private void OnGUI()
        {
            if (!isAiming)
            {
                ScreenInputBlocker.RemoveBlocker(this);
                return;
            }

            float scale = Screen.height / 720f;
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 24, fontStyle = FontStyle.Bold };
            }

            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            const float height = 720f;

            string info = isFiring
                ? "Menembak..."
                : $"{weapon.DisplayName}: {weapon.BulletsPerShot} x {weapon.DamagePerBullet} dmg  |  Perkiraan kena: {estimatedHitPercent}%";
            GUI.Label(new Rect(0, 20, width, 30), info, labelStyle);
            GUI.Label(new Rect(0, 50, width, 30), isFiring ? "" : "Geser jari untuk membidik", labelStyle);

            Rect fireRect = new Rect(width - 236, height - 110, 220, 90);
            Rect cancelRect = new Rect(16, height - 110, 180, 90);

            // Tombol tidak boleh tembus ke grid/drag bidik.
            ScreenInputBlocker.SetBlocker(this, new Rect(0f, 0f, Screen.width, 120f * scale));

            GUI.enabled = !isFiring;
            if (GUI.Button(fireRect, $"TEMBAK\n({weapon.ActionPointCost} AP)", buttonStyle))
            {
                Fire();
            }

            if (GUI.Button(cancelRect, "BATAL", buttonStyle))
            {
                Cancel();
            }

            GUI.enabled = true;
            GUI.matrix = previous;
        }
    }
}
