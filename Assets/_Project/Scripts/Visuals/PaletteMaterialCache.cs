using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Menerapkan baris palet kelas ke renderer.
    ///
    /// Dua strategi (dipilih di ClassPalette.usePropertyBlock):
    ///  - Material varian (default): satu salinan Material per (material dasar, baris) dibuat sekali lalu dibagi
    ///    semua unit kelas itu. Cocok dengan SRP Batcher URP (MaterialPropertyBlock membuat renderer keluar dari
    ///    SRP Batcher) dan dynamic batching Built-in. Biaya: maks 16 material per material dasar.
    ///  - MaterialPropertyBlock: tanpa material tambahan, tapi tiap renderer jadi draw call sendiri di URP.
    ///    Masuk akal di Built-in RP tanpa SRP Batcher.
    /// Hanya renderer yang material-nya memakai atlas palet yang diubah; aksesori dengan material lain dibiarkan.
    /// </summary>
    public static class PaletteMaterialCache
    {
        private static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        // Material dasar → varian per baris (index = baris). Dikunci referensi Material, bukan instance ID
        // (GetInstanceID usang di Unity 6.6).
        private static readonly Dictionary<Material, Material[]> variants = new Dictionary<Material, Material[]>(8);
        private static MaterialPropertyBlock block;

        public static void Apply(Renderer renderer, ClassPalette palette, int row)
        {
            if (renderer == null || palette == null || palette.Atlas == null)
            {
                return;
            }

            Material[] shared = renderer.sharedMaterials; // alokasi kecil, hanya saat spawn
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                Material material = shared[i];
                if (material == null || !UsesAtlas(material, palette.Atlas))
                {
                    continue;
                }

                if (palette.UsePropertyBlock)
                {
                    block ??= new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block, i);
                    Vector4 st = ClassPalette.RowScaleOffset(GetScaleOffset(material), row);
                    block.SetVector(MainTexStId, st);
                    block.SetVector(BaseMapStId, st);
                    renderer.SetPropertyBlock(block, i);
                    continue;
                }

                shared[i] = GetVariant(material, row);
                changed = true;
            }

            if (changed)
            {
                renderer.sharedMaterials = shared;
            }
        }

        private static bool UsesAtlas(Material material, Texture atlas)
        {
            return (material.HasProperty(MainTexId) && material.GetTexture(MainTexId) == atlas) ||
                   (material.HasProperty(BaseMapId) && material.GetTexture(BaseMapId) == atlas);
        }

        /// <summary>Tiling/offset bawaan material (x,y = skala, z,w = offset). Placeholder memakai skala 1/16 per sel.</summary>
        private static Vector4 GetScaleOffset(Material material)
        {
            int id = material.HasProperty(MainTexId) ? MainTexId : BaseMapId;
            Vector2 scale = material.GetTextureScale(id);
            Vector2 offset = material.GetTextureOffset(id);
            return new Vector4(scale.x, scale.y, offset.x, offset.y);
        }

        private static Material GetVariant(Material source, int row)
        {
            if (!variants.TryGetValue(source, out Material[] rows))
            {
                rows = new Material[ClassPalette.Rows];
                variants[source] = rows;
            }

            row = Mathf.Clamp(row, 0, ClassPalette.Rows - 1);
            if (rows[row] != null)
            {
                return rows[row];
            }

            Material variant = new Material(source) { name = $"{source.name}_Row{row}" };
            Vector4 st = ClassPalette.RowScaleOffset(GetScaleOffset(source), row);
            Vector2 offset = new Vector2(st.z, st.w);
            if (variant.HasProperty(MainTexId))
            {
                variant.SetTextureOffset(MainTexId, offset);
            }

            if (variant.HasProperty(BaseMapId))
            {
                variant.SetTextureOffset(BaseMapId, offset);
            }

            rows[row] = variant;
            return variant;
        }
    }
}
