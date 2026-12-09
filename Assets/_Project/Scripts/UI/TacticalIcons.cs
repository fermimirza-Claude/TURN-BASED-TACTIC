using UnityEngine;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Tahap 20 Pass 2: ikon tombol aksi dibuat prosedural (tanpa file gambar) dari bentuk sederhana bergaya garis:
    /// tiap piksel dihitung jarak ke bentuk (signed distance) lalu diberi alpha dengan anti-alias 1 px.
    ///   segmen  d = |p − proj(p, AB)| − tebal/2         lingkaran-garis  d = ||p − c| − r| − tebal/2
    /// Sprite putih (diwarnai Image.color = warna aksen), 64 px, dibuat sekali per jenis lalu dicache.
    /// </summary>
    public static class TacticalIcons
    {
        public enum Kind
        {
            Skill,
            Move,
            NextUnit,
            Overwatch,
            EndTurn,
            Attack,
            Grenade,
            Heal,
            Deploy,
            Cancel,
            Confirm,
            Speed,
            Graphics,
            Undo
        }

        private const int Size = 64;
        private static readonly Sprite[] Cache = new Sprite[System.Enum.GetValues(typeof(Kind)).Length];

        /// <summary>Pilih ikon dari label tombol (sudah diterjemahkan ke Inggris).</summary>
        public static Kind KindFor(string label)
        {
            if (string.IsNullOrEmpty(label)) return Kind.Skill;
            if (label.StartsWith("NEXT")) return Kind.NextUnit;
            if (label.StartsWith("OVERWATCH") || label.StartsWith("ON WATCH")) return Kind.Overwatch;
            if (label.StartsWith("END TURN")) return Kind.EndTurn;
            if (label.StartsWith("FIRE") || label.StartsWith("BARRAGE") || label.StartsWith("RAPID") || label.StartsWith("SHRED") ||
                label.StartsWith("PDW") || label.StartsWith("BASH") || label.StartsWith("MARK")) return Kind.Attack;
            if (label.StartsWith("GRENADE") || label.StartsWith("THROW") || label.StartsWith("CLUSTER")) return Kind.Grenade;
            if (label.StartsWith("MEDKIT") || label.StartsWith("REPAIR") || label.StartsWith("ADRN")) return Kind.Heal;
            if (label.StartsWith("TURRET") || label.StartsWith("DECOY") || label.StartsWith("BULWARK")) return Kind.Deploy;
            if (label.StartsWith("DASH") || label.StartsWith("JET") || label.StartsWith("VANISH")) return Kind.Move;
            if (label.StartsWith("CANCEL")) return Kind.Cancel;
            if (label.StartsWith("USE")) return Kind.Confirm;
            if (label.StartsWith("SPEED")) return Kind.Speed;
            if (label.StartsWith("GFX")) return Kind.Graphics;
            if (label.StartsWith("UNDO")) return Kind.Undo;
            return Kind.Skill;
        }

        public static Sprite Get(Kind kind)
        {
            int index = (int)kind;
            if (Cache[index] != null)
            {
                return Cache[index];
            }

            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = $"Icon_{kind}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // Koordinat ternormalisasi -1..1 (pusat 0), y ke atas.
                    Vector2 p = new Vector2((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
                    float d = Distance(kind, p);
                    float alpha = Mathf.Clamp01(0.5f - d * Size * 0.5f); // d dalam satuan normal → piksel
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Cache[index] = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            return Cache[index];
        }

        /// <summary>Jarak bertanda ke bentuk ikon (negatif = di dalam), satuan koordinat -1..1.</summary>
        private static float Distance(Kind kind, Vector2 p)
        {
            const float w = 0.13f; // tebal garis
            switch (kind)
            {
                case Kind.Move: // dua chevron ">>"
                    return Mathf.Min(Chevron(p + new Vector2(0.3f, 0f), w), Chevron(p - new Vector2(0.25f, 0f), w));
                case Kind.NextUnit: // panah ke kanan dengan batang "→|"
                    return Mathf.Min(Mathf.Min(Segment(p, new Vector2(-0.7f, 0f), new Vector2(0.35f, 0f), w), Chevron(p - new Vector2(0.1f, 0f), w)),
                        Segment(p, new Vector2(0.65f, -0.6f), new Vector2(0.65f, 0.6f), w));
                case Kind.Overwatch: // mata: dua busur (lingkaran besar terpotong) + pupil
                {
                    float upper = Ring(p - new Vector2(0f, -0.55f), 0.95f, w);
                    float lower = Ring(p - new Vector2(0f, 0.55f), 0.95f, w);
                    float lens = Mathf.Max(upper, Mathf.Abs(p.x) - 0.8f);
                    float lensLow = Mathf.Max(lower, Mathf.Abs(p.x) - 0.8f);
                    float pupil = p.magnitude - 0.2f;
                    return Mathf.Min(Mathf.Min(Mathf.Max(lens, -p.y), Mathf.Max(lensLow, p.y)), pupil);
                }
                case Kind.EndTurn: // jam pasir
                    return Mathf.Min(Mathf.Min(Segment(p, new Vector2(-0.55f, 0.75f), new Vector2(0.55f, 0.75f), w),
                            Segment(p, new Vector2(-0.55f, -0.75f), new Vector2(0.55f, -0.75f), w)),
                        Mathf.Min(Segment(p, new Vector2(-0.5f, 0.75f), new Vector2(0.5f, -0.75f), w),
                            Segment(p, new Vector2(0.5f, 0.75f), new Vector2(-0.5f, -0.75f), w)));
                case Kind.Attack: // crosshair: cincin + 4 garis
                {
                    float ring = Ring(p, 0.55f, w);
                    float ticks = Mathf.Min(Mathf.Min(Segment(p, new Vector2(0f, 0.35f), new Vector2(0f, 0.9f), w), Segment(p, new Vector2(0f, -0.35f), new Vector2(0f, -0.9f), w)),
                        Mathf.Min(Segment(p, new Vector2(0.35f, 0f), new Vector2(0.9f, 0f), w), Segment(p, new Vector2(-0.35f, 0f), new Vector2(-0.9f, 0f), w)));
                    return Mathf.Min(ring, ticks);
                }
                case Kind.Grenade: // bola + tuas
                    return Mathf.Min(Mathf.Min((p - new Vector2(0f, -0.15f)).magnitude - 0.55f, Segment(p, new Vector2(-0.15f, 0.45f), new Vector2(0.15f, 0.75f), w)),
                        Segment(p, new Vector2(0.15f, 0.75f), new Vector2(0.55f, 0.6f), w));
                case Kind.Heal: // tanda plus tebal
                    return Mathf.Min(Box(p, new Vector2(0.2f, 0.7f)), Box(p, new Vector2(0.7f, 0.2f)));
                case Kind.Deploy: // kotak + laras
                    return Mathf.Min(Box(p - new Vector2(0f, -0.25f), new Vector2(0.55f, 0.4f)), Segment(p, new Vector2(0f, 0.15f), new Vector2(0.7f, 0.7f), w * 1.3f));
                case Kind.Cancel:
                    return Mathf.Min(Segment(p, new Vector2(-0.6f, -0.6f), new Vector2(0.6f, 0.6f), w * 1.2f), Segment(p, new Vector2(-0.6f, 0.6f), new Vector2(0.6f, -0.6f), w * 1.2f));
                case Kind.Confirm:
                    return Mathf.Min(Segment(p, new Vector2(-0.65f, 0f), new Vector2(-0.2f, -0.5f), w * 1.2f), Segment(p, new Vector2(-0.2f, -0.5f), new Vector2(0.7f, 0.55f), w * 1.2f));
                case Kind.Speed: // segitiga play ganda
                    return Mathf.Min(Triangle(p + new Vector2(0.35f, 0f), 0.45f), Triangle(p - new Vector2(0.35f, 0f), 0.45f));
                case Kind.Graphics: // monitor
                    return Mathf.Min(Mathf.Abs(Box(p - new Vector2(0f, 0.15f), new Vector2(0.75f, 0.5f))) - w * 0.5f,
                        Segment(p, new Vector2(-0.35f, -0.65f), new Vector2(0.35f, -0.65f), w));
                case Kind.Undo: // panah melengkung ke kiri
                {
                    float arc = Mathf.Max(Ring(p - new Vector2(0.1f, -0.1f), 0.5f, w), -(p.y + 0.1f) - 0.0f);
                    return Mathf.Min(arc, Chevron(new Vector2(-(p.x + 0.4f), p.y + 0.1f) * 1.6f, w * 1.6f) / 1.6f);
                }
                default: // belah ketupat (skill umum)
                    return Mathf.Abs(Mathf.Abs(p.x) + Mathf.Abs(p.y) - 0.65f) - w * 0.6f;
            }
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b, float width)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude - width * 0.5f;
        }

        private static float Ring(Vector2 p, float radius, float width) => Mathf.Abs(p.magnitude - radius) - width * 0.5f;

        private static float Box(Vector2 p, Vector2 half)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x) - half.x, Mathf.Abs(p.y) - half.y);
            return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
        }

        private static float Chevron(Vector2 p, float width)
        {
            return Mathf.Min(Segment(p, new Vector2(-0.25f, 0.5f), new Vector2(0.2f, 0f), width), Segment(p, new Vector2(0.2f, 0f), new Vector2(-0.25f, -0.5f), width));
        }

        /// <summary>Segitiga menunjuk ke kanan (pendekatan: perpotongan 3 bidang).</summary>
        private static float Triangle(Vector2 p, float size)
        {
            float left = -p.x - size * 0.6f;
            float top = (p.x * 0.5f + p.y * 0.866f) - size * 0.45f;
            float bottom = (p.x * 0.5f - p.y * 0.866f) - size * 0.45f;
            return Mathf.Max(left, Mathf.Max(top, bottom));
        }
    }
}
