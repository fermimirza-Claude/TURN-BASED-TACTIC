using TurnBasedTactics.Grid;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Combat
{
    /// <summary>Hasil pengecekan LoS dari satu posisi ke satu target.</summary>
    public readonly struct VisibilityResult
    {
        public readonly int VisiblePoints;
        public readonly int TotalPoints;
        public readonly CoverType TargetCover;

        public VisibilityResult(int visiblePoints, int totalPoints, CoverType targetCover)
        {
            VisiblePoints = visiblePoints;
            TotalPoints = totalPoints;
            TargetCover = targetCover;
        }

        public bool HasLineOfSight => VisiblePoints > 0;
        public bool IsFullyVisible => VisiblePoints == TotalPoints;

        /// <summary>Persentase tubuh target yang terlihat (0..1).</summary>
        public float VisibleFraction => TotalPoints > 0 ? (float)VisiblePoints / TotalPoints : 0f;
    }

    /// <summary>
    /// Line of Sight berbasis Physics, gaya Phoenix Point: bukan satu raycast tengah-ke-tengah,
    /// melainkan beberapa garis dari mata penembak ke titik-titik tubuh target (kepala, dada, pinggang,
    /// kaki, bahu kiri/kanan). Hasilnya "berapa bagian tubuh yang terlihat", yang nanti dipakai
    /// limb system dan free-aim (bagian yang tertutup tembok akan menyerap peluru).
    ///
    /// Half cover (tembok setinggi ~1 m) menutup kaki/pinggang tapi kepala & dada tetap terlihat dari jauh.
    /// Performa: 6 Physics.Linecast per pasangan (tanpa alokasi). Untuk 8 musuh = 48 linecast,
    /// hanya dijalankan saat seleksi/preview berubah (event-driven), bukan per frame.
    /// </summary>
    public class LineOfSightSystem : MonoBehaviour
    {
        public static LineOfSightSystem Instance { get; private set; }

        [Tooltip("Layer yang menghalangi pandangan (tembok/obstacle).")]
        [SerializeField] private LayerMask blockingLayers;

        [Tooltip("Tinggi mata penembak di atas lantai.")]
        [SerializeField, Min(0.1f)] private float eyeHeight = 1.6f;

        [Tooltip("Titik tubuh target relatif terhadap kaki target. X = samping (tegak lurus garis tembak), Y = tinggi.")]
        [SerializeField] private Vector2[] bodySamplePoints =
        {
            new Vector2(0f, 1.7f),    // kepala
            new Vector2(0f, 1.3f),    // dada
            new Vector2(-0.3f, 1.3f), // bahu kiri
            new Vector2(0.3f, 1.3f),  // bahu kanan
            new Vector2(0f, 0.9f),    // pinggang
            new Vector2(0f, 0.4f)     // kaki
        };

        [Tooltip("Jarak pandang maksimum (unit dunia).")]
        [SerializeField, Min(1f)] private float maxSightRange = 40f;

        public LayerMask BlockingLayers => blockingLayers;
        public float EyeHeight => eyeHeight;
        public int SamplePointCount => bodySamplePoints.Length;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("Ada lebih dari satu LineOfSightSystem di Scene.", this);
                Destroy(this);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Posisi mata penembak bila berdiri di tile tersebut.</summary>
        public Vector3 GetEyePosition(GridPosition tile)
        {
            return LevelGrid.Instance.GetWorldPosition(tile) + Vector3.up * eyeHeight;
        }

        /// <summary>
        /// Hitung visibilitas target dari tile 'fromTile' (penembak berdiri di sana; dipakai juga untuk preview gerak).
        /// </summary>
        public VisibilityResult Evaluate(GridPosition fromTile, Unit target)
        {
            LevelGrid levelGrid = LevelGrid.Instance;
            Vector3 eye = GetEyePosition(fromTile);
            Vector3 targetFeet = levelGrid.GetWorldPosition(target.GridPosition);
            CoverType cover = CoverSystem.GetCoverAgainst(levelGrid, target.GridPosition, eye);

            // Vektor arah tembak di bidang XZ; 'right' tegak lurus arah itu, untuk menggeser titik bahu.
            Vector3 flatDirection = targetFeet - new Vector3(eye.x, targetFeet.y, eye.z);
            if (flatDirection.sqrMagnitude > maxSightRange * maxSightRange)
            {
                return new VisibilityResult(0, bodySamplePoints.Length, cover);
            }

            Vector3 right = flatDirection.sqrMagnitude > 0.0001f
                ? Vector3.Cross(Vector3.up, flatDirection.normalized)
                : Vector3.right;

            int visible = 0;
            for (int i = 0; i < bodySamplePoints.Length; i++)
            {
                Vector2 sample = bodySamplePoints[i];
                Vector3 point = targetFeet + right * sample.x + Vector3.up * sample.y;

                // Linecast = raycast dari A ke B; true bila ada collider di 'blockingLayers' di antaranya.
                if (!Physics.Linecast(eye, point, blockingLayers, QueryTriggerInteraction.Ignore))
                {
                    visible++;
                }
            }

            return new VisibilityResult(visible, bodySamplePoints.Length, cover);
        }

        /// <summary>Titik tubuh target ke-i di dunia (untuk debug/visual).</summary>
        public Vector3 GetSamplePoint(GridPosition fromTile, Unit target, int index)
        {
            LevelGrid levelGrid = LevelGrid.Instance;
            Vector3 eye = GetEyePosition(fromTile);
            Vector3 targetFeet = levelGrid.GetWorldPosition(target.GridPosition);
            Vector3 flatDirection = targetFeet - new Vector3(eye.x, targetFeet.y, eye.z);
            Vector3 right = flatDirection.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, flatDirection.normalized) : Vector3.right;
            Vector2 sample = bodySamplePoints[index];
            return targetFeet + right * sample.x + Vector3.up * sample.y;
        }
    }
}
