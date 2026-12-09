using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Bar sederhana (HP / bagian tubuh) tanpa sprite: lebar child "Fill" diatur lewat anchorMax.x = fraksi.
    /// Lebih murah dari Image.Filled (tidak butuh sprite khusus) dan hanya di-update saat nilai berubah.
    /// </summary>
    public class UIBar : MonoBehaviour
    {
        [SerializeField] private RectTransform fill;
        [SerializeField] private Image fillImage;
        [SerializeField] private Gradient colorByFraction;

        private float currentFraction = -1f;

        /// <summary>Dipakai Editor setup.</summary>
        public void Configure(RectTransform fillRect, Image image, Gradient gradient)
        {
            fill = fillRect;
            fillImage = image;
            colorByFraction = gradient;
        }

        public void SetFraction(float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            if (Mathf.Approximately(fraction, currentFraction))
            {
                return;
            }

            currentFraction = fraction;
            fill.anchorMax = new Vector2(fraction, 1f);
            if (fillImage != null && colorByFraction != null)
            {
                fillImage.color = colorByFraction.Evaluate(fraction);
            }
        }
    }
}
