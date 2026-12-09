using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Visual dropship: mengikuti posisi di GameSessionData (logika gerak ada di GeoscapeRules).
    /// Saat bergerak, badan menghadap arah tujuan dan sedikit naik-turun (hover); garis rute digambar LineRenderer.
    /// </summary>
    public class DropshipView : MonoBehaviour
    {
        private GameSessionData data;
        private Transform body;
        private LineRenderer route;

        public static DropshipView Create(GameSessionData data, Transform parent)
        {
            GameObject root = new GameObject("Dropship");
            root.transform.SetParent(parent, false);
            DropshipView view = root.AddComponent<DropshipView>();
            view.Build(data);
            return view;
        }

        private void Build(GameSessionData sessionData)
        {
            data = sessionData;
            GameObject bodyObject = new GameObject("Body");
            body = bodyObject.transform;
            body.SetParent(transform, false);
            body.localPosition = new Vector3(0f, 6f, 0f);
            Material material = GeoscapeVisuals.Opaque(GeoscapeVisuals.DropshipColor);
            GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cube, body, Vector3.zero, new Vector3(1.6f, 0.8f, 4f), material, "Hull");
            GeoscapeVisuals.CreatePrimitive(PrimitiveType.Cube, body, new Vector3(0f, 0f, -0.4f), new Vector3(5f, 0.2f, 1.4f), material, "Wings");

            route = gameObject.AddComponent<LineRenderer>();
            route.positionCount = 2;
            route.widthMultiplier = 0.6f;
            route.useWorldSpace = true;
            route.sharedMaterial = GeoscapeVisuals.Transparent(new Color(0.6f, 0.9f, 1f, 0.7f));
            route.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            route.enabled = false;

            transform.localPosition = new Vector3(data.dropshipX, 0f, data.dropshipY);
        }

        private void LateUpdate()
        {
            Vector3 position = new Vector3(data.dropshipX, 0f, data.dropshipY);
            transform.localPosition = position;

            WorldNodeState target = data.dropshipTargetNodeId >= 0 ? data.FindNode(data.dropshipTargetNodeId) : null;
            route.enabled = target != null;
            if (target != null)
            {
                Vector3 targetPosition = new Vector3(target.x, 0.3f, target.y);
                route.SetPosition(0, transform.position + Vector3.up * 0.3f);
                route.SetPosition(1, transform.parent != null ? transform.parent.TransformPoint(targetPosition) : targetPosition);

                Vector3 direction = targetPosition - position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.01f)
                {
                    body.rotation = Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), 8f * Time.unscaledDeltaTime);
                }
            }

            // Hover kecil supaya terlihat "hidup" walau waktu di-pause.
            body.localPosition = new Vector3(0f, 6f + Mathf.Sin(Time.unscaledTime * 2f) * 0.3f, 0f);
        }
    }
}
