using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Visual satu node World Map: bentuk per tipe, label nama, cincin seleksi, cincin bahaya berdenyut saat
    /// diserang, dan piringan Mist untuk sarang. Dibuat runtime oleh GeoscapeManager dari data (node acak per kampanye).
    ///
    /// Update hanya menghitung denyut bila node diserang; teks label diganti hanya saat angka jam berubah
    /// (string baru dibuat ≤ 1x per jam dunia, bukan tiap frame).
    /// </summary>
    public class WorldNodeView : MonoBehaviour
    {
        public const float TapRadius = 5f;

        private WorldNodeState state;
        private Renderer body;
        private Renderer selectionRing;
        private Renderer dangerRing;
        private Renderer mistDisc;
        private TextMesh label;
        private int shownHours = int.MinValue;
        private bool shownDestroyed;
        private bool shownAttack;
        private bool shownDepleted;
        private bool shownMist;

        public WorldNodeState State => state;

        public static WorldNodeView Create(WorldNodeState state, Transform parent, float labelPitch)
        {
            GameObject root = new GameObject($"Node_{state.id}_{state.displayName}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(state.x, 0f, state.y);

            // Collider tap dibuat lebih besar dari visual (target sentuh ≥ ~9 mm di layar HP).
            SphereCollider collider = root.AddComponent<SphereCollider>();
            collider.radius = TapRadius;

            WorldNodeView view = root.AddComponent<WorldNodeView>();
            view.Build(state, labelPitch);
            return view;
        }

        private void Build(WorldNodeState nodeState, float labelPitch)
        {
            state = nodeState;
            switch (state.type)
            {
                case WorldNodeType.PlayerBase:
                    body = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cube, transform, new Vector3(0f, 1.5f, 0f), new Vector3(5f, 3f, 5f), GeoscapeVisuals.Opaque(GeoscapeVisuals.BaseColor), "Body");
                    break;
                case WorldNodeType.AlliedHaven:
                    body = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cylinder, transform, new Vector3(0f, 1.2f, 0f), new Vector3(4.5f, 1.2f, 4.5f), GeoscapeVisuals.Opaque(GeoscapeVisuals.HavenColor), "Body");
                    break;
                case WorldNodeType.ScavengeSite:
                    body = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cube, transform, new Vector3(0f, 1f, 0f), new Vector3(3.2f, 2f, 3.2f), GeoscapeVisuals.Opaque(GeoscapeVisuals.ScavengeColor), "Body");
                    body.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                    break;
                default:
                    body = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Sphere, transform, new Vector3(0f, 2f, 0f), new Vector3(5f, 4f, 5f), GeoscapeVisuals.Opaque(GeoscapeVisuals.NestColor), "Body");
                    mistDisc = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.05f, 0f), Vector3.one, GeoscapeVisuals.Transparent(GeoscapeVisuals.MistColor), "Mist");
                    break;
            }

            selectionRing = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.08f, 0f), new Vector3(8f, 0.02f, 8f), GeoscapeVisuals.Transparent(GeoscapeVisuals.SelectionColor), "Selection");
            selectionRing.enabled = false;

            dangerRing = GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.1f, 0f), new Vector3(9f, 0.02f, 9f), GeoscapeVisuals.Transparent(new Color(1f, 0.15f, 0.1f, 0.45f)), "Danger");
            dangerRing.enabled = false;

            label = GeoscapeVisuals.CreateLabel(transform, new Vector3(0f, 4.5f, 0f), labelPitch, 40, Color.white);
            Refresh(true);
        }

        public void SetSelected(bool selected)
        {
            if (selectionRing != null)
            {
                selectionRing.enabled = selected;
            }
        }

        private void Update()
        {
            Refresh(false);

            if (state.underAttack && dangerRing != null)
            {
                // Denyut: skala 7..11 mengikuti sinus waktu nyata (tetap berdenyut saat waktu dunia di-pause).
                float pulse = 9f + Mathf.Sin(Time.unscaledTime * 6f) * 2f;
                dangerRing.transform.localScale = new Vector3(pulse, 0.02f, pulse);
            }

            if (mistDisc != null && !state.destroyed)
            {
                float diameter = state.mistRadius * 2f;
                Transform mist = mistDisc.transform;
                if (!Mathf.Approximately(mist.localScale.x, diameter))
                {
                    mist.localScale = new Vector3(diameter, 0.01f, diameter);
                }
            }
        }

        /// <summary>Perbarui warna/teks hanya bila state yang terlihat berubah.</summary>
        private void Refresh(bool force)
        {
            int hours = state.underAttack ? Mathf.CeilToInt(state.attackHoursLeft) : -1;
            if (!force && hours == shownHours && state.destroyed == shownDestroyed && state.underAttack == shownAttack &&
                state.depleted == shownDepleted && state.inMist == shownMist)
            {
                return;
            }

            shownHours = hours;
            shownDestroyed = state.destroyed;
            shownAttack = state.underAttack;
            shownDepleted = state.depleted;
            shownMist = state.inMist;

            Color color;
            switch (state.type)
            {
                case WorldNodeType.PlayerBase: color = GeoscapeVisuals.BaseColor; break;
                case WorldNodeType.AlliedHaven: color = state.underAttack ? GeoscapeVisuals.HavenAttackColor : GeoscapeVisuals.HavenColor; break;
                case WorldNodeType.ScavengeSite: color = GeoscapeVisuals.ScavengeColor; break;
                default: color = GeoscapeVisuals.NestColor; break;
            }

            if (state.destroyed || state.depleted)
            {
                color = GeoscapeVisuals.DestroyedColor;
            }

            body.sharedMaterial = GeoscapeVisuals.Opaque(color);
            dangerRing.enabled = state.underAttack;
            if (mistDisc != null)
            {
                mistDisc.enabled = !state.destroyed;
            }

            string suffix = string.Empty;
            if (state.destroyed)
            {
                suffix = state.type == WorldNodeType.AlienNest ? "\n(dihancurkan)" : "\n(jatuh)";
            }
            else if (state.underAttack)
            {
                suffix = $"\n<color=#ff5544>DISERANG {hours}j</color>";
            }
            else if (state.depleted)
            {
                suffix = "\n(sudah dijarah)";
            }
            else if (state.inMist)
            {
                suffix = "\n<color=#c080ff>dalam Mist</color>";
            }

            label.richText = true;
            label.text = state.displayName + suffix;
        }
    }
}
