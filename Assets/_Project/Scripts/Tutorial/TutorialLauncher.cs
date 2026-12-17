using System.Collections;
using TurnBasedTactics.Strategy;
using TurnBasedTactics.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.Tutorial
{
    /// <summary>
    /// Tombol TUTORIAL di World Map (Tahap 16). Dipasang Setup Tahap 16 di objek canvas Geoscape HUD.
    /// Selama tutorial belum selesai, tombol berwarna hijau terang supaya pemain baru melihatnya.
    /// Tidak bisa dipakai saat ada misi tertunda (squad sedang di lokasi), supaya tidak bentrok dengan MissionBridge.
    /// </summary>
    public class TutorialLauncher : MonoBehaviour
    {
        [SerializeField] private string battleSceneName = "Battle_Test";

        private IEnumerator Start()
        {
            yield return null; // GeoscapeHud membuat "SafeArea" di Start-nya; tunggu satu frame
            Transform parent = RuntimeUi.SafeAreaOf(transform);
            GameSessionData session = GameSession.Current;
            bool done = session != null && session.tutorialDone;
            Color color = done ? new Color(0.2f, 0.28f, 0.36f, 0.95f) : new Color(0.2f, 0.7f, 0.4f, 0.95f);
            // Kiri bawah di atas tombol MARKAS (Tahap 19: dulu di kiri atas dan menimpa banner darurat).
            Button button = RuntimeUi.NewButton("TutorialButton", parent, new Vector2(0f, 0f), new Vector2(20f, 316f), new Vector2(240f, 110f),
                color, "TUTORIAL", 30, out _);
            button.onClick.AddListener(Launch);
        }

        private void Launch()
        {
            GameSessionData session = GameSession.Current;
            if (session != null && session.hasPendingMission)
            {
                Debug.Log("[Tutorial] Ada misi tertunda; tutorial ditunda.");
                return;
            }

            if (session != null)
            {
                GameSession.Save(); // jam dunia & roster aman sebelum pindah scene
            }

            TutorialDirector.Requested = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(battleSceneName);
        }
    }
}
