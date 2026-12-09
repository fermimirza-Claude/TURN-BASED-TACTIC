using UnityEngine;

namespace TurnBasedTactics.Feedback
{
    /// <summary>
    /// Angka damage melayang (world-space TextMesh) dengan object pool tetap ukuran 'poolSize'.
    /// Semua TextMesh dibuat sekali di Awake; Show() hanya mengambil slot bebas (atau yang tertua bila penuh)
    /// → nol alokasi per hit. Update menggerakkan slot aktif saja: naik, memudar (alpha), dan menghadap kamera.
    /// Teks string dibuat oleh pemanggil (event damage, bukan per frame).
    /// </summary>
    public class FloatingTextPool : MonoBehaviour
    {
        private struct Entry
        {
            public TextMesh Text;
            public Transform Transform;
            public float Age;
            public float Life;
            public Color Color;
            public float Scale;
            public bool Active;
            public Vector3 Origin; // posisi permintaan (sebelum offset tumpukan) untuk mendeteksi teks berdekatan
        }

        public static FloatingTextPool Instance { get; private set; }

        /// <summary>Jarak vertikal antar teks yang ditumpuk (meter dunia, ± tinggi satu baris teks).</summary>
        private const float StackSpacing = 0.5f;

        [SerializeField] private GameFeelConfig config;

        private Entry[] entries;
        private Transform cameraTransform;
        private int activeCount;

        public void Initialize(GameFeelConfig feelConfig)
        {
            config = feelConfig;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            int size = config != null ? config.poolSize : 24;
            entries = new Entry[size];
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < size; i++)
            {
                GameObject go = new GameObject($"FloatText{i}");
                go.transform.SetParent(transform, false);
                TextMesh text = go.AddComponent<TextMesh>();
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.fontSize = 64;
                text.fontStyle = FontStyle.Bold;
                text.characterSize = config != null ? config.characterSize : 0.06f;
                if (font != null)
                {
                    text.font = font;
                    go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                }

                go.SetActive(false);
                entries[i] = new Entry { Text = text, Transform = go.transform };
            }

            if (Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Tampilkan teks di posisi dunia. scale 1 = normal, 1.5 = penting (limb hancur).</summary>
        public void Show(Vector3 worldPosition, string message, Color color, float scale = 1f)
        {
            if (entries == null || entries.Length == 0)
            {
                return;
            }

            // Cari slot bebas; bila penuh, pakai slot paling tua (Age terbesar).
            int slot = -1;
            float oldest = -1f;
            int oldestIndex = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                if (!entries[i].Active)
                {
                    slot = i;
                    break;
                }

                if (entries[i].Age > oldest)
                {
                    oldest = entries[i].Age;
                    oldestIndex = i;
                }
            }

            if (slot < 0)
            {
                slot = oldestIndex;
                activeCount--;
            }

            // Tahap 20 Pass 4: antrean vertikal. Teks yang masih "muda" (umur < 55%) di dekat titik yang sama
            // (jarak horizontal < 1 m) dihitung; teks baru diletakkan di atasnya sejauh StackSpacing per teks,
            // sehingga "-27", "TORSO BROKEN!", "-5 armor" tersusun ke atas, bukan saling menimpa.
            int stacked = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                if (i == slot || !entries[i].Active || entries[i].Age > entries[i].Life * 0.55f)
                {
                    continue;
                }

                Vector3 delta = entries[i].Origin - worldPosition;
                delta.y = 0f;
                if (delta.sqrMagnitude < 1f)
                {
                    stacked++;
                }
            }

            // Sebar sedikit horizontal (kecil) supaya angka burst tetap terbaca sebagai beberapa pukulan.
            Vector3 jitter = new Vector3(Random.Range(-0.15f, 0.15f), stacked * StackSpacing, Random.Range(-0.15f, 0.15f));
            ref Entry entry = ref entries[slot];
            entry.Origin = worldPosition;
            entry.Active = true;
            entry.Age = 0f;
            entry.Life = config != null ? config.lifetime : 1.1f;
            entry.Color = color;
            entry.Scale = scale;
            entry.Text.text = message;
            entry.Text.color = color;
            entry.Transform.position = worldPosition + jitter;
            entry.Transform.localScale = Vector3.one * scale;
            entry.Transform.gameObject.SetActive(true);
            activeCount++;
        }

        private void Update()
        {
            if (activeCount <= 0)
            {
                return;
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            // unscaledDeltaTime: angka tetap bergerak selama hit-stop (timeScale ~0).
            float dt = Time.unscaledDeltaTime;
            float rise = (config != null ? config.riseSpeed : 1.2f) * dt;
            Quaternion facing = cameraTransform != null ? cameraTransform.rotation : Quaternion.identity;
            for (int i = 0; i < entries.Length; i++)
            {
                ref Entry entry = ref entries[i];
                if (!entry.Active)
                {
                    continue;
                }

                entry.Age += dt;
                if (entry.Age >= entry.Life)
                {
                    entry.Active = false;
                    entry.Transform.gameObject.SetActive(false);
                    activeCount--;
                    continue;
                }

                float t = entry.Age / entry.Life;
                entry.Transform.position += Vector3.up * rise;
                entry.Transform.rotation = facing; // billboard: sejajar dengan bidang layar

                // "Pop": membesar 1.3x di awal lalu kembali 1x dalam 15% umur pertama.
                float pop = t < 0.15f ? Mathf.Lerp(1.3f, 1f, t / 0.15f) : 1f;
                entry.Transform.localScale = Vector3.one * (entry.Scale * pop);

                // Pudar di 40% akhir umur.
                Color color = entry.Color;
                color.a = t > 0.6f ? Mathf.Lerp(1f, 0f, (t - 0.6f) / 0.4f) : 1f;
                entry.Text.color = color;
            }
        }
    }
}
