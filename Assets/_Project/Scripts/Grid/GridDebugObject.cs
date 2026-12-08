using UnityEngine;

namespace TurnBasedTactics.Grid
{
    /// <summary>
    /// Label teks 3D di atas tile yang menampilkan koordinat + status (obstacle/occupant).
    /// Event-driven: teks hanya di-update saat GridObject memicu OnChanged, tidak ada Update().
    /// Memakai TextMesh bawaan (tanpa package TextMeshPro) supaya langsung jalan di proyek kosong.
    /// Hanya untuk debugging; matikan 'Show Debug Labels' di LevelGrid untuk build.
    /// </summary>
    public class GridDebugObject : MonoBehaviour
    {
        [SerializeField] private TextMesh textMesh;

        private GridObject gridObject;

        /// <summary>
        /// Membuat label lewat kode, dipakai bila tidak ada prefab di LevelGrid.
        /// </summary>
        public static GridDebugObject CreateRuntime(Vector3 position, Transform parent, float cellSize)
        {
            GameObject root = new GameObject("GridDebugObject");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            GameObject textObject = new GameObject("Text");
            textObject.transform.SetParent(root.transform, false);

            // Rotasi 90° di X membuat teks rebah menghadap ke atas (terbaca dari kamera top-down).
            // Dinaikkan 0.02 supaya tidak z-fighting dengan lantai/visual tile.
            textObject.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            textObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            TextMesh text = textObject.AddComponent<TextMesh>();
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 48;                       // resolusi font tinggi...
            text.characterSize = 0.05f * cellSize;    // ...lalu diperkecil supaya tajam
            text.color = Color.white;

            // Unity 2022.2+ memakai "LegacyRuntime.ttf" sebagai font bawaan.
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                text.font = font;
                textObject.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }

            GridDebugObject debugObject = root.AddComponent<GridDebugObject>();
            debugObject.textMesh = text;
            return debugObject;
        }

        public void SetGridObject(GridObject newGridObject)
        {
            if (gridObject != null)
            {
                gridObject.OnChanged -= HandleGridObjectChanged;
            }

            gridObject = newGridObject;

            if (gridObject != null)
            {
                gridObject.OnChanged += HandleGridObjectChanged;
                Refresh();
            }
        }

        private void OnDestroy()
        {
            if (gridObject != null)
            {
                gridObject.OnChanged -= HandleGridObjectChanged;
            }
        }

        private void HandleGridObjectChanged(GridObject changed)
        {
            Refresh();
        }

        private void Refresh()
        {
            if (textMesh == null || gridObject == null)
            {
                return;
            }

            textMesh.text = gridObject.ToDebugString();
            textMesh.color = gridObject.IsObstacle ? new Color(1f, 0.4f, 0.4f)
                : gridObject.HasOccupant ? new Color(1f, 0.9f, 0.3f)
                : Color.white;
        }
    }
}
