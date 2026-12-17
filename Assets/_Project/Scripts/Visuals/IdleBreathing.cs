using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Polesan akhir: gerak "bernapas" prosedural saat unit menunggu giliran (tanpa Animator / klip animasi).
    ///
    /// Bagian atas tubuh (torso, kepala, lengan + socket Head/Back/Weapon beserta helm, ransel, senjata) naik-turun
    /// sedikit di ruang lokal model, kaki tetap menapak:
    ///   s(t)        = sin(2π · t / period + phase)                       // phase acak per unit → tidak serempak
    ///   offset_y    = s · amplitude                                       // dada naik saat tarik napas
    ///   bahu/lengan = offset_y · shoulderFactor + (s² - 0.5) · amplitude · 0.3  // lengan sedikit terlambat/lebih lembut
    ///   kepala      = offset_y · headFactor
    /// Amplitudo dalam meter ruang model (±1 cm) — cukup terlihat di kamera taktis tanpa mengganggu bidikan.
    ///
    /// Mobile: hanya beberapa Transform per unit, tanpa alokasi; posisi dasar dicatat sekali di Setup.
    /// Komponen dinonaktifkan (enabled = false) saat unit mati sehingga Update berhenti.
    /// </summary>
    public class IdleBreathing : MonoBehaviour
    {
        private const int MaxParts = 10;

        [SerializeField] private float period = 3.2f;
        [SerializeField] private float amplitude = 0.012f;
        [SerializeField] private float shoulderFactor = 1.25f;
        [SerializeField] private float headFactor = 0.9f;

        private readonly Transform[] parts = new Transform[MaxParts];
        private readonly Vector3[] basePositions = new Vector3[MaxParts];
        private readonly float[] factors = new float[MaxParts];
        private int count;
        private float phase;
        private float angularSpeed;
        private Units.Unit owner;

        /// <summary>Daftarkan bagian yang ikut bernapas. factor: 1 = badan, &gt;1 = bahu/lengan, &lt;1 = kepala.</summary>
        public void Add(Transform part, float factor)
        {
            if (part == null || count >= MaxParts)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                if (parts[i] == part)
                {
                    return;
                }
            }

            parts[count] = part;
            basePositions[count] = part.localPosition;
            factors[count] = factor;
            count++;
        }

        /// <summary>Pasang pada model unit: nama mesh limb standar (Limb_*) + socket atas tubuh.</summary>
        public static IdleBreathing Setup(GameObject host, Units.Unit owner, Transform torso, Transform head, Transform armLeft, Transform armRight,
            Transform headSocket, Transform backSocket, Transform weaponSocket)
        {
            IdleBreathing breathing = host.GetComponent<IdleBreathing>();
            if (breathing == null)
            {
                breathing = host.AddComponent<IdleBreathing>();
            }

            breathing.owner = owner;
            breathing.Add(torso, 1f);
            breathing.Add(head, breathing.headFactor);
            breathing.Add(armLeft, breathing.shoulderFactor);
            breathing.Add(armRight, breathing.shoulderFactor);

            breathing.Add(headSocket, breathing.headFactor);
            breathing.Add(backSocket, 1f);
            breathing.Add(weaponSocket, breathing.shoulderFactor);
            return breathing;
        }

        private void Awake()
        {
            phase = Random.value * Mathf.PI * 2f;
            // Variasi kecil tempo per unit (±10%) supaya regu tidak terlihat seperti satu mesin.
            angularSpeed = Mathf.PI * 2f / Mathf.Max(0.5f, period * Random.Range(0.9f, 1.1f));
        }

        private void Update()
        {
            if (owner != null && owner.IsDead)
            {
                enabled = false; // napas berhenti; OnDisable mengembalikan pose dasar
                return;
            }

            float s = Mathf.Sin(Time.time * angularSpeed + phase);
            float offset = s * amplitude;
            float lag = (s * s - 0.5f) * amplitude * 0.3f;
            for (int i = 0; i < count; i++)
            {
                Transform part = parts[i];
                if (part == null)
                {
                    continue;
                }

                float factor = factors[i];
                float y = offset * factor + (factor > 1f ? lag : 0f);
                Vector3 p = basePositions[i];
                p.y += y; // model diimpor Y-up (bake_space_transform) → Y lokal = vertikal
                part.localPosition = p;
            }
        }

        private void OnDisable()
        {
            // Kembalikan pose dasar (mis. unit mati / disembunyikan).
            for (int i = 0; i < count; i++)
            {
                if (parts[i] != null)
                {
                    parts[i].localPosition = basePositions[i];
                }
            }
        }
    }
}
