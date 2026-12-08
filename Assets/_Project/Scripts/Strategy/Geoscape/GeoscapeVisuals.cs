using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Pabrik visual sederhana untuk World Map (primitive + material bersama).
    /// Material di-cache per warna → node berwarna sama memakai material yang sama (bisa di-batch, tanpa leak).
    /// Mist memakai shader "Sprites/Default" (transparan, tanpa lighting) karena Standard transparan di
    /// Built-in RP butuh pengaturan keyword manual dan lebih mahal di GPU mobile.
    /// </summary>
    public static class GeoscapeVisuals
    {
        public static readonly Color BaseColor = new Color(0.25f, 0.6f, 1f);
        public static readonly Color HavenColor = new Color(0.35f, 0.85f, 0.45f);
        public static readonly Color HavenAttackColor = new Color(1f, 0.25f, 0.2f);
        public static readonly Color ScavengeColor = new Color(0.95f, 0.75f, 0.25f);
        public static readonly Color NestColor = new Color(0.65f, 0.25f, 0.85f);
        public static readonly Color DestroyedColor = new Color(0.25f, 0.25f, 0.25f);
        public static readonly Color MistColor = new Color(0.55f, 0.15f, 0.7f, 0.28f);
        public static readonly Color GroundColor = new Color(0.12f, 0.2f, 0.22f);
        public static readonly Color DropshipColor = new Color(0.9f, 0.95f, 1f);
        public static readonly Color SelectionColor = new Color(1f, 1f, 1f, 0.55f);

        private static readonly Dictionary<Color, Material> opaque = new Dictionary<Color, Material>();
        private static readonly Dictionary<Color, Material> transparent = new Dictionary<Color, Material>();
        private static Font font;

        public static Font Font
        {
            get
            {
                if (font == null)
                {
                    font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }

                return font;
            }
        }

        public static Material Opaque(Color color)
        {
            if (opaque.TryGetValue(color, out Material material) && material != null)
            {
                return material;
            }

            Shader shader = Shader.Find("Standard");
            material = new Material(shader) { name = $"Geo_{ColorUtility.ToHtmlStringRGB(color)}", color = color };
            opaque[color] = material;
            return material;
        }

        public static Material Transparent(Color color)
        {
            if (transparent.TryGetValue(color, out Material material) && material != null)
            {
                return material;
            }

            material = new Material(Shader.Find("Sprites/Default")) { name = $"GeoFx_{ColorUtility.ToHtmlStringRGBA(color)}", color = color };
            transparent[color] = material;
            return material;
        }

        /// <summary>Primitive tanpa collider (collider pemilihan dipasang terpisah di root node).</summary>
        public static Renderer CreatePrimitive(PrimitiveType type, Transform parent, Vector3 localPosition, Vector3 scale, Material material, string name)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            Renderer renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        /// <summary>Label 3D (TextMesh) yang menghadap kamera top-down bersudut 'pitch'.</summary>
        public static TextMesh CreateLabel(Transform parent, Vector3 localPosition, float pitch, int fontSize, Color color)
        {
            GameObject go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            TextMesh text = go.AddComponent<TextMesh>();
            text.font = Font;
            text.fontSize = fontSize;
            text.characterSize = 0.32f;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.color = color;
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Font.material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return text;
        }
    }
}
