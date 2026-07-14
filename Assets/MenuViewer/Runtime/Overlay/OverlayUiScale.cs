using UnityEngine;

namespace MenuViewer.Overlay
{
    /// <summary>
    /// Shared IMGUI scale factor for overlay UI. Prefers physical screen density
    /// (Screen.dpi) so text stays legible on phones that render at a lower pixel
    /// resolution than their physical size/density would suggest; falls back to a
    /// pixel-based heuristic when dpi is unreported (0) or clearly bogus.
    /// </summary>
    internal static class OverlayUiScale
    {
        private const float ReferenceDpi = 160f;
        private const float MinScale = 1.3f;
        private const float MaxScale = 3f;
        private const float MinPlausibleDpi = 100f;
        private const float MaxPlausibleDpi = 800f;

        public static float Current
        {
            get
            {
                var dpi = Screen.dpi;
                var scale = dpi >= MinPlausibleDpi && dpi <= MaxPlausibleDpi
                    ? dpi / ReferenceDpi
                    : Mathf.Min(Screen.width, Screen.height) / 550f;

                return Mathf.Clamp(scale, MinScale, MaxScale);
            }
        }
    }
}
