using TurnBasedTactics.Actions;
using TurnBasedTactics.Core;
using TurnBasedTactics.InputHandling;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Debugging
{
    /// <summary>
    /// HUD debug sementara memakai IMGUI (tanpa package UI): info unit terpilih, AP, biaya preview,
    /// dan tombol End Turn besar yang mudah ditekan jempol. Akan diganti UI proper di tahap UI.
    /// Editor: tombol Enter juga mengakhiri giliran.
    /// </summary>
    public class DebugTurnHud : MonoBehaviour
    {
        [SerializeField, Range(0.5f, 3f)] private float uiScale = 1f;

        private GUIStyle labelStyle;
        private GUIStyle buttonStyle;
        private int previewCost;
        private bool subscribed;

        private void Update()
        {
            if (!subscribed && UnitActionSystem.Instance != null)
            {
                UnitActionSystem.Instance.OnPathPreviewChanged += cost => previewCost = cost;
                subscribed = true;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                EndTurn();
            }
        }

        private void OnDisable()
        {
            ScreenInputBlocker.RemoveBlocker(this);
        }

        private void EndTurn()
        {
            if (TurnSystem.Instance != null && (UnitActionSystem.Instance == null || !UnitActionSystem.Instance.IsBusy))
            {
                TurnSystem.Instance.EndTurn();
            }
        }

        private void OnGUI()
        {
            // Skala berdasarkan tinggi layar supaya ukuran tombol konsisten di HP & monitor.
            float scale = Screen.height / 720f * uiScale;
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
            }

            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;

            int turn = TurnSystem.Instance != null ? TurnSystem.Instance.TurnNumber : 0;
            Unit unit = UnitActionSystem.Instance != null ? UnitActionSystem.Instance.SelectedUnit : null;

            GUI.Label(new Rect(16, 12, 600, 30), $"Giliran {turn}", labelStyle);
            if (unit != null)
            {
                string name = unit.Definition != null ? unit.Definition.DisplayName : unit.name;
                GUI.Label(new Rect(16, 42, 600, 30), $"{name}  |  AP {unit.ActionPoints}/{unit.MaxActionPoints}", labelStyle);
            }

            if (previewCost > 0)
            {
                GUI.Label(new Rect(16, 72, 600, 30), $"Gerak: {previewCost} AP  (tap lagi untuk konfirmasi)", labelStyle);
            }

            Rect buttonRect = new Rect(width - 196, 16, 180, 64);

            // Daftarkan area tombol (dikonversi ke pixel layar, sumbu Y dibalik: GUI y-down, Input y-up)
            // supaya tap di tombol tidak dianggap tap tile.
            ScreenInputBlocker.SetBlocker(this, new Rect(buttonRect.x * scale, Screen.height - (buttonRect.yMax * scale),
                buttonRect.width * scale, buttonRect.height * scale));

            if (GUI.Button(buttonRect, "END TURN", buttonStyle))
            {
                EndTurn();
            }

            GUI.matrix = previousMatrix;
        }
    }
}
