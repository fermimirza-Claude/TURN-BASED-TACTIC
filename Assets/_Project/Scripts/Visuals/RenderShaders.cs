using UnityEngine;
using UnityEngine.Rendering;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Satu tempat untuk memilih shader material yang dibuat lewat kode, supaya proyek tetap benar
    /// baik di Built-in RP maupun URP (Tahap 17b).
    ///
    /// Urutan pilihan shader "lit" (permukaan padat):
    ///  1. <c>TBT/Toon</c>  — cel-shading 2/3 tingkat + rim light (hanya jalan di URP).
    ///  2. <c>Universal Render Pipeline/Lit</c>.
    ///  3. <c>Standard</c> — Built-in RP (sebelum migrasi).
    ///
    /// Catatan build Android: <see cref="Shader.Find"/> hanya menemukan shader yang ikut ke build. TBT/Toon ikut karena
    /// dipakai material aset (dan dimasukkan ke "Always Included Shaders" oleh Stage17bUrpSetup).
    /// Hasil dicache agar Shader.Find (lambat, berbasis string) hanya dipanggil sekali per jenis.
    /// </summary>
    public static class RenderShaders
    {
        public const string ToonShaderName = "TBT/Toon";
        public const string UrpLitName = "Universal Render Pipeline/Lit";
        public const string UrpParticlesUnlitName = "Universal Render Pipeline/Particles/Unlit";

        private static Shader lit;
        private static Shader particlesUnlit;

        /// <summary>True bila render pipeline aktif adalah SRP (URP).</summary>
        public static bool IsScriptablePipeline => GraphicsSettings.currentRenderPipeline != null;

        /// <summary>Shader untuk permukaan padat (unit, cover, lantai, aksesori).</summary>
        public static Shader Lit
        {
            get
            {
                if (lit != null)
                {
                    return lit;
                }

                if (IsScriptablePipeline)
                {
                    lit = Shader.Find(ToonShaderName);
                    if (lit == null || !lit.isSupported)
                    {
                        lit = Shader.Find(UrpLitName);
                    }
                }

                if (lit == null)
                {
                    lit = Shader.Find("Standard");
                }

                if (lit == null)
                {
                    lit = Shader.Find("Diffuse");
                }

                return lit;
            }
        }

        /// <summary>Shader partikel tanpa cahaya (pecahan VFX).</summary>
        public static Shader ParticlesUnlit
        {
            get
            {
                if (particlesUnlit != null)
                {
                    return particlesUnlit;
                }

                particlesUnlit = IsScriptablePipeline ? Shader.Find(UrpParticlesUnlitName) : null;
                if (particlesUnlit == null)
                {
                    particlesUnlit = Shader.Find("Particles/Standard Unlit");
                }

                if (particlesUnlit == null)
                {
                    particlesUnlit = Shader.Find("Unlit/Color");
                }

                return particlesUnlit;
            }
        }

        /// <summary>
        /// Material lit baru berwarna <paramref name="color"/>. <c>material.color</c> bekerja di ketiga shader karena
        /// TBT/Toon & URP/Lit menandai _BaseColor sebagai [MainColor].
        /// </summary>
        public static Material CreateLit(Color color, string name)
        {
            Material material = new Material(Lit) { name = name, color = color, enableInstancing = true };
            if (material.HasProperty("_Glossiness"))
            {
                material.SetFloat("_Glossiness", 0.1f); // Standard: kurangi kilap agar tidak terlihat plastik.
            }

            if (material.HasProperty("_Smoothness") && material.shader.name == UrpLitName)
            {
                material.SetFloat("_Smoothness", 0.1f);
            }

            return material;
        }

        /// <summary>Kosongkan cache (dipanggil Editor setelah pipeline diganti).</summary>
        public static void ResetCache()
        {
            lit = null;
            particlesUnlit = null;
        }
    }
}
