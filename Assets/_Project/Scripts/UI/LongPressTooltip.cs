using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Tekan-lama (≥ holdSeconds) pada elemen UI → tooltip (TooltipView). Lepas jari → tooltip hilang.
    /// Tap biasa tetap berfungsi normal; bila tooltip sempat muncul, klik Button di bawahnya DIBATALKAN
    /// (Button dinonaktifkan sesaat), jadi melihat info skill tidak ikut memakai skill.
    ///
    /// Sengaja TIDAK memakai IDragHandler (akan "mencuri" drag dari ScrollRect bar skill); geseran jari > 24 px
    /// dibaca dari PointerEventData.position dan membatalkan tekan-lama.
    /// Update hanya membaca beberapa field (tanpa alokasi); teks tooltip dibangun lewat provider saat muncul saja.
    /// </summary>
    public class LongPressTooltip : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField, Min(0.1f)] private float holdSeconds = 0.45f;
        [SerializeField, Min(1f)] private float cancelMovePixels = 24f;

        private Func<string> provider;
        private Button button;
        private PointerEventData pointer;
        private Vector2 pressPosition;
        private float pressTime;
        private bool pressed;
        private bool shown;
        private int reenableFrame = -1;

        /// <summary>Sumber teks tooltip (dipanggil hanya saat tooltip akan muncul).</summary>
        public void SetProvider(Func<string> textProvider) => provider = textProvider;

        private void Awake()
        {
            button = GetComponent<Button>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pointer = eventData;
            pressPosition = eventData.position;
            pressTime = Time.unscaledTime;
            pressed = true;
            shown = false;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            pressed = false;
            pointer = null;
            if (shown)
            {
                shown = false;
                TooltipView.Hide();
                reenableFrame = Time.frameCount + 1; // Button diaktifkan lagi SETELAH event klik frame ini lewat
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!shown)
            {
                pressed = false; // jari bergeser keluar sebelum waktu tahan → batal
            }
        }

        private void OnDisable()
        {
            if (shown)
            {
                TooltipView.Hide();
            }

            pressed = false;
            shown = false;
            pointer = null;
            if (button != null)
            {
                button.enabled = true;
            }
        }

        private void Update()
        {
            if (reenableFrame >= 0 && Time.frameCount >= reenableFrame)
            {
                reenableFrame = -1;
                if (button != null)
                {
                    button.enabled = true;
                }
            }

            if (!pressed || shown)
            {
                return;
            }

            if (pointer != null && (pointer.position - pressPosition).sqrMagnitude > cancelMovePixels * cancelMovePixels)
            {
                pressed = false; // sedang menggeser (scroll), bukan menahan
                return;
            }

            if (Time.unscaledTime - pressTime < holdSeconds)
            {
                return;
            }

            string text = provider != null ? provider() : string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                pressed = false;
                return;
            }

            shown = true;
            if (button != null)
            {
                button.enabled = false; // batalkan klik saat jari dilepas
            }

            TooltipView.Show(text, (RectTransform)transform);
        }
    }
}
