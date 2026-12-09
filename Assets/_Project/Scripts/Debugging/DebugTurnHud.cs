using TurnBasedTactics.Actions;
using TurnBasedTactics.Core;
using TurnBasedTactics.Data;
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

        [Tooltip("Gambar HUD IMGUI. Matikan bila HUD uGUI (BattleHud) sudah dipasang; shortcut keyboard & cheat tetap aktif.")]
        [SerializeField] private bool drawGui = true;

        private GUIStyle labelStyle;
        private GUIStyle buttonStyle;
        private GUIStyle bannerStyle;
        private bool battleWon;
        private int previewCost;
        private bool subscribed;
        private string blockedMessage;
        private float blockedMessageUntil;

        private void Update()
        {
            if (!subscribed && UnitActionSystem.Instance != null)
            {
                UnitActionSystem.Instance.OnPathPreviewChanged += cost => previewCost = cost;
                UnitActionSystem.Instance.OnActionBlocked += reason =>
                {
                    blockedMessage = reason;
                    blockedMessageUntil = Time.time + 2.5f;
                };
                if (TurnSystem.Instance != null)
                {
                    TurnSystem.Instance.OnBattleEnded += won => battleWon = won;
                }

                subscribed = true;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                EndTurn();
            }

            if (Input.GetKeyDown(KeyCode.O) && UnitActionSystem.Instance != null)
            {
                UnitActionSystem.Instance.TryOverwatchSelected();
            }

#if UNITY_EDITOR
            // Cheat tes limb system (Editor saja): tombol 1-5 memberi 25 damage ke bagian tubuh unit terpilih.
            // 1 = Kepala, 2 = Badan, 3 = Tangan Kiri, 4 = Tangan Kanan, 5 = Kaki.
            Unit selected = UnitActionSystem.Instance != null ? UnitActionSystem.Instance.SelectedUnit : null;
            if (selected != null && selected.Limbs != null && !UnitActionSystem.Instance.IsBusy)
            {
                for (int i = 0; i < BodyPartTypes.Count; i++)
                {
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                    {
                        selected.Limbs.ApplyDamage((BodyPartType)i, 25, selected.transform.position, Vector3.down);
                    }
                }
            }

            // Uji socket visual (Tahap 17): H helm, J ransel, K senjata (unit terpilih); M penanda sumbu semua socket.
            HandleSocketTestKeys(selected);

            // Cheat boss (Tahap 16): B = hancurkan organ boss berikutnya.
            if (Input.GetKeyDown(KeyCode.B) && TurnBasedTactics.Boss.BossAnatomy.Current != null)
            {
                TurnBasedTactics.Boss.BossAnatomy.Current.DebugBreakNextLimb();
            }
#endif
        }

#if UNITY_EDITOR
        private bool socketMarkersVisible;

        private void HandleSocketTestKeys(Unit selected)
        {
            if (Input.GetKeyDown(KeyCode.M))
            {
                socketMarkersVisible = !socketMarkersVisible;
                TurnBasedTactics.Visuals.UnitVisualController[] controllers =
                    FindObjectsByType<TurnBasedTactics.Visuals.UnitVisualController>(FindObjectsInactive.Exclude
#if !UNITY_6000_6_OR_NEWER
                        , FindObjectsSortMode.None
#endif
                    );
                for (int i = 0; i < controllers.Length; i++)
                {
                    controllers[i].DebugSetSocketMarkers(socketMarkersVisible);
                }

                Debug.Log($"[Socket] Penanda socket {(socketMarkersVisible ? "tampil" : "disembunyikan")} di {controllers.Length} unit (merah X, hijau Y, biru Z = depan).");
            }

            if (selected == null)
            {
                return;
            }

            TurnBasedTactics.Visuals.VisualSocket? socket =
                Input.GetKeyDown(KeyCode.H) ? TurnBasedTactics.Visuals.VisualSocket.Head
                : Input.GetKeyDown(KeyCode.J) ? TurnBasedTactics.Visuals.VisualSocket.Back
                : Input.GetKeyDown(KeyCode.K) ? TurnBasedTactics.Visuals.VisualSocket.Weapon
                : (TurnBasedTactics.Visuals.VisualSocket?)null;
            if (socket == null)
            {
                return;
            }

            TurnBasedTactics.Visuals.UnitVisualController visuals = selected.GetComponent<TurnBasedTactics.Visuals.UnitVisualController>();
            string attached = visuals != null ? visuals.DebugCycleAccessory(socket.Value) : null;
            Debug.Log($"[Socket] {selected.name} {socket.Value}: {(attached ?? "tidak ada pilihan di profil")}");
        }
#endif

        private void OnDisable()
        {
            ScreenInputBlocker.RemoveBlocker(this);
        }

        private void EndTurn()
        {
            if (TurnSystem.Instance != null && TurnSystem.Instance.IsPlayerPhase &&
                (UnitActionSystem.Instance == null || !UnitActionSystem.Instance.IsBusy))
            {
                TurnSystem.Instance.EndTurn();
            }
        }

        private void OnGUI()
        {
            if (!drawGui)
            {
                ScreenInputBlocker.RemoveBlocker(this);
                return;
            }

            // Skala berdasarkan tinggi layar supaya ukuran tombol konsisten di HP & monitor.
            float scale = Screen.height / 720f * uiScale;
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
                bannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 32, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                bannerStyle.normal.textColor = new Color(1f, 0.45f, 0.35f);
            }

            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;

            int turn = TurnSystem.Instance != null ? TurnSystem.Instance.TurnNumber : 0;
            Unit unit = UnitActionSystem.Instance != null ? UnitActionSystem.Instance.SelectedUnit : null;

            GUI.Label(new Rect(16, 12, 600, 30), $"Giliran {turn}", labelStyle);
            bool busy = UnitActionSystem.Instance != null && UnitActionSystem.Instance.IsBusy;

            // Saat mode bidik, info unit disembunyikan supaya tidak bertumpuk dengan teks FreeAim.
            if (unit != null && !busy)
            {
                string name = unit.Definition != null ? unit.Definition.DisplayName : unit.name;
                GUI.Label(new Rect(16, 42, 600, 30), $"{name}  |  AP {unit.ActionPoints}/{unit.MaxActionPoints}  |  HP {unit.HitPoints}/{unit.MaxHitPoints}", labelStyle);

                // Bagian tubuh yang hancur (limb system) + efeknya.
                if (unit.Limbs != null && unit.Limbs.StatusText.Length > 0)
                {
                    GUI.Label(new Rect(16, 102, 700, 30), $"Luka: {unit.Limbs.StatusText}", labelStyle);
                }
            }

            if (blockedMessage != null && Time.time < blockedMessageUntil)
            {
                GUI.Label(new Rect(16, 132, 700, 30), $"Tidak bisa: {blockedMessage}", labelStyle);
            }

            if (previewCost > 0)
            {
                GUI.Label(new Rect(16, 72, 600, 30), $"Gerak: {previewCost} AP  (tap lagi untuk konfirmasi)", labelStyle);
            }

            bool playerPhase = TurnSystem.Instance == null || TurnSystem.Instance.IsPlayerPhase;
            if (TurnSystem.Instance != null && TurnSystem.Instance.BattleEnded)
            {
                GUI.Label(new Rect(0, 300, width, 60), battleWon ? "MENANG!" : "KALAH!", bannerStyle);
            }
            else if (!playerPhase)
            {
                GUI.Label(new Rect(0, 12, width, 40), "FASE MUSUH...", bannerStyle);
            }

            Rect buttonRect = new Rect(width - 196, 16, 180, 64);
            Rect overwatchRect = new Rect(width - 196, 88, 180, 64);

            // Daftarkan area kedua tombol (dikonversi ke pixel layar, sumbu Y dibalik: GUI y-down, Input y-up)
            // supaya tap di tombol tidak dianggap tap tile.
            ScreenInputBlocker.SetBlocker(this, new Rect(buttonRect.x * scale, Screen.height - (overwatchRect.yMax * scale),
                buttonRect.width * scale, (overwatchRect.yMax - buttonRect.y) * scale));

            GUI.enabled = playerPhase && !busy;
            if (GUI.Button(buttonRect, "END TURN", buttonStyle))
            {
                EndTurn();
            }

            if (unit != null && GUI.Button(overwatchRect, unit.IsOnOverwatch ? "SIAGA" : "OVERWATCH", buttonStyle))
            {
                UnitActionSystem.Instance.TryOverwatchSelected();
            }

            GUI.enabled = true;

            GUI.matrix = previousMatrix;
        }
    }
}
