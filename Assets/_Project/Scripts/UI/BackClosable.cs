using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Pasang di root panel modal: selama panel aktif, tombol Back Android menutupnya.
    /// Bila <see cref="closeButton"/> diisi, Back "menekan" tombol itu (logika tutup yang sama persis, mis. SELESAI
    /// yang juga me-refresh panel lain). Tanpa tombol: panel cukup di-SetActive(false).
    /// Registrasi lewat OnEnable/OnDisable → panel yang terakhir dibuka = yang pertama ditutup.
    /// </summary>
    public class BackClosable : MonoBehaviour, IBackHandler
    {
        [SerializeField] private Button closeButton;

        public void SetCloseButton(Button button)
        {
            closeButton = button;
        }

        private void OnEnable()
        {
            BackButtonRouter.Register(this);
        }

        private void OnDisable()
        {
            BackButtonRouter.Unregister(this);
        }

        public bool HandleBack()
        {
            if (!isActiveAndEnabled)
            {
                return false;
            }

            if (closeButton != null && closeButton.isActiveAndEnabled && closeButton.interactable)
            {
                closeButton.onClick.Invoke();
            }
            else
            {
                gameObject.SetActive(false);
            }

            return true;
        }
    }
}
