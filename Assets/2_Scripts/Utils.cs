using UnityEngine;
using UnityEngine.UI;

public static class Utils
{
    /// <summary>
    /// True if a screen position (e.g. the mouse) is over this UI element. Works whatever the canvas's render mode:
    /// Screen Space - Overlay needs no camera, Screen Space - Camera / World Space use the canvas's camera.
    /// </summary>
    public static bool IsPointerOver(Graphic graphic, Vector2 screenPosition)
    {
        if (graphic == null) return false;
        Canvas canvas = graphic.canvas != null ? graphic.canvas.rootCanvas : null;
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform, screenPosition, camera);
    }
}
