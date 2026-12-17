using TurnBasedTactics.Actions;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Tahap 20: cincin berwarna di kaki unit yang sedang dipilih, berdenyut pelan agar mudah ditemukan di layar HP.
    ///
    /// Desain:
    ///  - Event-driven: hanya mendengar UnitActionSystem.OnSelectedUnitChanged (tidak tahu soal UI/aksi lain).
    ///  - Satu mesh cincin (annulus) dibuat sekali; warna lewat vertex color + shader Sprites/Default (transparan,
    ///    sama dengan grid) → 1 draw call, tanpa tekstur.
    ///  - Cincin TIDAK di-parent ke unit (kalau unit mati & dihancurkan, cincin ikut hilang); posisi disalin di
    ///    LateUpdate (murah, tanpa alokasi) sehingga tetap menempel saat unit berjalan.
    /// Dipasang di GameObject UnitActionSystem oleh menu "Setup Tahap 20".
    /// </summary>
    public class SelectionRingVisual : MonoBehaviour
    {
        [SerializeField] private Color ringColor = new Color(0.35f, 1f, 0.6f, 0.95f);

        [Tooltip("Radius tengah cincin relatif cellSize (0,5 = menyentuh tepi tile).")]
        [SerializeField, Range(0.2f, 0.6f)] private float radius = 0.36f;

        [Tooltip("Lebar cincin relatif cellSize.")]
        [SerializeField, Range(0.02f, 0.2f)] private float width = 0.07f;

        [Tooltip("Tinggi di atas lantai (di atas overlay grid 0,02–0,025 m).")]
        [SerializeField] private float heightOffset = 0.035f;

        [Tooltip("Jarak pivot unit ke kaki (pivot unit di tengah badan, 1 m di atas lantai).")]
        [SerializeField] private float pivotToFeet = 1f;

        [Tooltip("Polesan akhir: pengali HDR warna cincin (> 1 = tertangkap Bloom, cincin terlihat menyala).")]
        [SerializeField, Range(1f, 4f)] private float glowIntensity = 1.8f;
        [SerializeField, Range(0f, 0.2f)] private float pulseAmount = 0.06f;
        [SerializeField, Range(0.5f, 10f)] private float pulseSpeed = 4f;

        private const int Segments = 48;

        private UnitActionSystem actionSystem;
        private Unit target;
        private Transform ring;
        private Mesh mesh;
        private Material material;

        private void Start()
        {
            actionSystem = GetComponent<UnitActionSystem>();
            if (actionSystem == null)
            {
                actionSystem = UnitActionSystem.Instance;
            }

            if (actionSystem == null)
            {
                enabled = false;
                return;
            }

            float cell = TurnBasedTactics.Grid.LevelGrid.Instance != null ? TurnBasedTactics.Grid.LevelGrid.Instance.CellSize : 2f;
            BuildRing(cell);
            actionSystem.OnSelectedUnitChanged += HandleSelectedUnitChanged;
            HandleSelectedUnitChanged(actionSystem.SelectedUnit);
        }

        private void OnDestroy()
        {
            if (actionSystem != null)
            {
                actionSystem.OnSelectedUnitChanged -= HandleSelectedUnitChanged;
            }

            if (mesh != null)
            {
                Destroy(mesh);
            }

            if (material != null)
            {
                Destroy(material);
            }

            if (ring != null)
            {
                Destroy(ring.gameObject);
            }
        }

        private void HandleSelectedUnitChanged(Unit unit)
        {
            target = unit;
            UpdateRing();
        }

        private void LateUpdate()
        {
            UpdateRing();
        }

        private void UpdateRing()
        {
            if (ring == null)
            {
                return;
            }

            // Unit mati/dinonaktifkan → sembunyikan (Unity "fake null" juga tertangkap oleh == null).
            bool visible = target != null && target.isActiveAndEnabled;
            if (ring.gameObject.activeSelf != visible)
            {
                ring.gameObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            Vector3 position = target.transform.position;
            position.y += heightOffset - pivotToFeet;
            ring.position = position;

            // Denyut: skala 1 ± pulseAmount mengikuti sinus waktu (unscaled agar tetap jalan saat hit-stop).
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
            ring.localScale = new Vector3(pulse, 1f, pulse);
        }

        /// <summary>
        /// Annulus 4 lingkaran konsentris: r0 (alpha 0) → r1 (alpha 1) → r2 (alpha 1) → r3 (alpha 0).
        /// Tepi dalam & luar memudar sehingga cincin terlihat lembut/bercahaya tanpa tekstur.
        /// Vertex ke-k pada lingkaran ke-j: (cos θk, 0, sin θk) * r_j, θk = 2πk / Segments.
        /// </summary>
        private void BuildRing(float cellSize)
        {
            float center = radius * cellSize;
            float halfWidth = width * cellSize * 0.5f;
            float feather = halfWidth * 0.6f;
            float[] radii = { center - halfWidth - feather, center - halfWidth, center + halfWidth, center + halfWidth + feather };
            float[] alphas = { 0f, 1f, 1f, 0f };

            int rings = radii.Length;
            Vector3[] vertices = new Vector3[Segments * rings];
            Color32[] colors = new Color32[vertices.Length];
            int[] triangles = new int[Segments * (rings - 1) * 6];

            for (int k = 0; k < Segments; k++)
            {
                float angle = k * Mathf.PI * 2f / Segments;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                for (int j = 0; j < rings; j++)
                {
                    int v = k * rings + j;
                    vertices[v] = direction * radii[j];
                    Color c = ringColor;
                    c.a *= alphas[j];
                    colors[v] = c;
                }
            }

            int t = 0;
            for (int k = 0; k < Segments; k++)
            {
                int next = (k + 1) % Segments;
                for (int j = 0; j < rings - 1; j++)
                {
                    int a = k * rings + j;
                    int b = k * rings + j + 1;
                    int c = next * rings + j;
                    int d = next * rings + j + 1;
                    // Dua segitiga per sel; searah jarum jam dilihat dari atas (+Y) = sisi depan di Unity.
                    triangles[t++] = a;
                    triangles[t++] = d;
                    triangles[t++] = b;
                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = d;
                }
            }

            mesh = new Mesh { name = "SelectionRing" };
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            material = new Material(Shader.Find("Sprites/Default")) { name = "SelectionRing (Runtime)" };
            // Sprites/Default = vertex color × _Color. Vertex color (Color32) terbatas 0..1, jadi intensitas HDR emisi
            // diberikan lewat _Color (RGB > 1, alpha tetap 1) → nilai piksel > threshold Bloom (1.0).
            material.color = new Color(glowIntensity, glowIntensity, glowIntensity, 1f);

            GameObject go = new GameObject("SelectionRing");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ring = go.transform;
            go.SetActive(false);
        }
    }
}
