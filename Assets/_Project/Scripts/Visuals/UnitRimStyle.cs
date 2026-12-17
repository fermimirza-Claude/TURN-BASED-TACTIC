using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Tahap 20: rim light khusus unit supaya siluet prajurit & alien tetap terbaca di peta gelap (senja, malam,
    /// Wasteland), dan sekaligus memberi kode tim: pemain = rim biru muda, musuh = rim oranye-merah.
    ///
    /// Cara kerja: setiap material unit (TBT/Toon) diganti salinan "rim" yang dicache per (material sumber, tim).
    /// Dibanding MaterialPropertyBlock, salinan material tetap kompatibel dengan SRP Batcher URP (MPB membuat setiap
    /// renderer keluar dari batch). Biaya: maks 2 material tambahan per material sumber, dibuat sekali saat spawn.
    /// Kekuatan rim akhir di layar = _RimStrength unit × (1 + _TBT_RimBoost global dari waktu/biome).
    /// </summary>
    public static class UnitRimStyle
    {
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");

        public static readonly Color PlayerRim = new Color(0.55f, 0.85f, 1f);
        public static readonly Color EnemyRim = new Color(1f, 0.5f, 0.3f);

        /// <summary>Rim unit lebih kuat & lebih lebar daripada default material (0,35 / power 3).</summary>
        public const float RimStrength = 0.7f;
        public const float RimPower = 2.2f;

        private static readonly Dictionary<Material, Material> playerVariants = new Dictionary<Material, Material>(16);
        private static readonly Dictionary<Material, Material> enemyVariants = new Dictionary<Material, Material>(16);
        private static readonly List<Renderer> rendererBuffer = new List<Renderer>(16);

        /// <summary>Terapkan rim ke semua renderer di bawah <paramref name="root"/> (dipanggil sekali saat spawn).</summary>
        public static void Apply(GameObject root, bool enemy)
        {
            if (root == null)
            {
                return;
            }

            rendererBuffer.Clear();
            root.GetComponentsInChildren(true, rendererBuffer);
            for (int r = 0; r < rendererBuffer.Count; r++)
            {
                Renderer renderer = rendererBuffer[r];
                if (renderer is ParticleSystemRenderer || renderer is LineRenderer || renderer is TrailRenderer)
                {
                    continue;
                }

                Material[] shared = renderer.sharedMaterials; // alokasi kecil, hanya saat spawn
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material variant = GetVariant(shared[i], enemy);
                    if (variant != shared[i])
                    {
                        shared[i] = variant;
                        changed = true;
                    }
                }

                if (changed)
                {
                    renderer.sharedMaterials = shared;
                }
            }

            rendererBuffer.Clear();
        }

        private static Material GetVariant(Material source, bool enemy)
        {
            if (source == null || !source.HasProperty(RimStrengthId) || !source.HasProperty(RimColorId))
            {
                return source; // bukan TBT/Toon (mis. URP/Lit fallback, VFX) → biarkan
            }

            Dictionary<Material, Material> cache = enemy ? enemyVariants : playerVariants;
            if (playerVariants.ContainsValue(source) || enemyVariants.ContainsValue(source))
            {
                return source; // sudah varian rim (Apply dipanggil dua kali)
            }

            if (cache.TryGetValue(source, out Material variant) && variant != null)
            {
                return variant;
            }

            variant = new Material(source) { name = $"{source.name}_Rim{(enemy ? "E" : "P")}" };
            variant.SetColor(RimColorId, enemy ? EnemyRim : PlayerRim);
            variant.SetFloat(RimStrengthId, RimStrength);
            if (variant.HasProperty(RimPowerId))
            {
                variant.SetFloat(RimPowerId, RimPower);
            }

            cache[source] = variant;
            return variant;
        }
    }
}
