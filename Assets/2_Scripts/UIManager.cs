using UnityEngine;
using UnityEngine.InputSystem;

public class UIManager : MonoBehaviour
{
    [Header("Hover Zoom")]
    [Tooltip("Top-left stats box: how large it gets while the mouse is over it (2 = 200%, double size).")]
    [Min(1f)] public float statsHoverScale = 2f;
    [Tooltip("Top-right sky-view chart: how large it gets while the mouse is over it (3 = 300%).")]
    [Min(1f)] public float skyViewHoverScale = 3f;
    [Tooltip("Bottom-left multi-scattering chart: how large it gets while the mouse is over it (3.5 = 350%).")]
    [Min(1f)] public float multiScatteringHoverScale = 3.5f;
    [Tooltip("How quickly a box grows and shrinks. Higher = snappier.")]
    [Min(0.1f)] public float hoverZoomSpeed = 14f;

    // Each box's normal on-screen rect (recorded while drawing), the corner it grows from (0,0 = top-left,
    // 1,1 = bottom-right, so boxes grow inward from the screen edge) and its current zoom.
    Rect statsRect, multiScatteringRect, skyViewRect;
    static readonly Vector2 StatsPivot = new Vector2(0f, 0f), MultiScatteringPivot = new Vector2(0f, 1f), SkyViewPivot = new Vector2(1f, 0f);
    float statsZoom = 1f, multiScatteringZoom = 1f, skyViewZoom = 1f;

    RocketManager rocketManager;
    WindField windField;
    public AtmosphereLuts atmosphereLuts;
    public AtmosphereCameraLuts atmosphereCameraLuts;
    GUIStyle statsStyle;
    GUIStyle skyViewTableStyle;
    GUIStyle multiScatteringTableStyle;

    void Start()
    {
        SimulationManager simulationManager = SimulationManager.Instance;
        if (simulationManager == null || simulationManager.rocketManager == null)
        {
            Debug.LogError("UIManager requires a SimulationManager with a RocketManager reference.", this);
            enabled = false;
            return;
        }

        rocketManager = simulationManager.rocketManager;
        windField = simulationManager.windfield;
        if (atmosphereLuts == null)
        {
            atmosphereLuts = FindAnyObjectByType<AtmosphereLuts>();
        }
        if (atmosphereCameraLuts == null)
        {
            atmosphereCameraLuts = FindAnyObjectByType<AtmosphereCameraLuts>();
        }
    }

    void Update()
    {
        // Mouse in IMGUI coordinates (origin top-left). No mouse = off screen, so everything shrinks back.
        Vector2 mouse = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1f, -1f);
        Vector2 guiMouse = new Vector2(mouse.x, Screen.height - mouse.y);

        statsZoom = UpdateZoom(statsZoom, statsRect, StatsPivot, statsHoverScale, guiMouse);
        multiScatteringZoom = UpdateZoom(multiScatteringZoom, multiScatteringRect, MultiScatteringPivot, multiScatteringHoverScale, guiMouse);
        skyViewZoom = UpdateZoom(skyViewZoom, skyViewRect, SkyViewPivot, skyViewHoverScale, guiMouse);
    }

    // Grows toward hoverScale while the mouse is over the box as currently drawn (so it doesn't flicker at the edge of
    // the small box once it's large), shrinks back to 1 otherwise. Uses unscaled time so it also works while paused.
    float UpdateZoom(float zoom, Rect rect, Vector2 pivot, float hoverScale, Vector2 guiMouse)
    {
        bool hovered = rect.width > 0f && ZoomedRect(rect, pivot, zoom).Contains(guiMouse);
        float target = hovered ? hoverScale : 1f;
        return Mathf.Lerp(zoom, target, 1f - Mathf.Exp(-hoverZoomSpeed * Time.unscaledDeltaTime));
    }

    static Vector2 PivotPoint(Rect rect, Vector2 pivot) =>
        new Vector2(rect.x + rect.width * pivot.x, rect.y + rect.height * pivot.y);

    static Rect ZoomedRect(Rect rect, Vector2 pivot, float zoom)
    {
        Vector2 p = PivotPoint(rect, pivot);
        return new Rect(p.x - (p.x - rect.x) * zoom, p.y - (p.y - rect.y) * zoom, rect.width * zoom, rect.height * zoom);
    }

    // Scales everything drawn after it (box, text, textures) around the box's pivot corner. Returns the matrix to restore.
    static Matrix4x4 BeginZoom(Rect rect, Vector2 pivot, float zoom)
    {
        Matrix4x4 previous = GUI.matrix;
        if (zoom > 1.001f) GUIUtility.ScaleAroundPivot(new Vector2(zoom, zoom), PivotPoint(rect, pivot));
        return previous;
    }

    void OnGUI()
    {
        // Hidden while paused: OnGUI draws over the canvas, so it would cover the pause screen.
        if (rocketManager == null || PauseMenu.IsPaused)
        {
            return;
        }

        string speedText = rocketManager.weathercock != null
            ? $"{rocketManager.weathercock.speed:F1} m/s"
            : "Unavailable";
        string fuelText = rocketManager.propulsion != null
            ? $"{rocketManager.propulsion.fuelAmount:F1} kg"
            : "Unavailable";
        string positionText = rocketManager.weathercock != null
            ? FormatPosition(rocketManager.weathercock.transform.position)
            : "Unavailable";

        string windText = "Unavailable";
        string turbulenceText = "Unavailable";
        if (windField != null)
        {
            Vector3 position = rocketManager.weathercock != null
                ? rocketManager.weathercock.transform.position
                : rocketManager.transform.position;
            Vector3 windVelocity = windField.GetWind(position, Time.time);
            Vector3 windDirection = windField.currDirection;
            float direction = Mathf.Repeat(
                Mathf.Atan2(windDirection.x, windDirection.z) * Mathf.Rad2Deg,
                360f);
            windText = $"{windVelocity.magnitude:F1} m/s toward {direction:F0}°";
            turbulenceText = windField.enableTurbulence
                ? $"{windField.currGust.magnitude:F1} m/s gust"
                : "Disabled";
        }

        Rect panelRect = new Rect(16f, 16f, 320f, 160f);
        statsRect = panelRect;
        Matrix4x4 unzoomed = BeginZoom(panelRect, StatsPivot, statsZoom);
        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(panelRect, Texture2D.whiteTexture);
        GUI.color = previousColor;

        if (statsStyle == null)
        {
            statsStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 18,
                padding = new RectOffset(12, 12, 10, 10)
            };
            statsStyle.normal.textColor = Color.white;
        }

        GUI.Label(
            panelRect,
            $"Speed: {speedText}\nFuel: {fuelText}\nPosition: {positionText}\n" +
            $"Wind: {windText}\nTurbulence: {turbulenceText}",
            statsStyle);
        GUI.matrix = unzoomed;

        DrawMultiScatteringTable();
        DrawSkyViewTable();
    }

    void DrawMultiScatteringTable()
    {
        if (atmosphereLuts == null || atmosphereLuts.multiScatteringLut == null)
        {
            return;
        }

        float padding = Screen.width * 0.03f;
        float tableSize = 256f * 0.7f * 0.5f;
        Rect tableRect = new Rect(padding, Screen.height - tableSize - padding, tableSize, tableSize);
        multiScatteringRect = tableRect;

        if (multiScatteringTableStyle == null)
        {
            multiScatteringTableStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 5,
                wordWrap = true
            };
            multiScatteringTableStyle.normal.textColor = Color.white;
        }

        Matrix4x4 unzoomed = BeginZoom(tableRect, MultiScatteringPivot, multiScatteringZoom);
        DrawLutPreview(
            atmosphereLuts.multiScatteringLut,
            tableRect,
            "Multi-scattering LUT",
            "x: cos(θsun) -1..+1",
            "y: altitude: ground → space",
            multiScatteringTableStyle);
        GUI.matrix = unzoomed;
    }

    void DrawSkyViewTable()
    {
        if (atmosphereCameraLuts == null || atmosphereCameraLuts.skyViewLut == null)
        {
            return;
        }

        float padding = Screen.width * 0.03f;
        float tableSize = 256f * 0.7f;
        Rect tableRect = new Rect(Screen.width - tableSize - padding, padding, tableSize, tableSize);
        skyViewRect = tableRect;

        if (skyViewTableStyle == null)
        {
            skyViewTableStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 9,
                wordWrap = true
            };
            skyViewTableStyle.normal.textColor = Color.white;
        }

        Matrix4x4 unzoomed = BeginZoom(tableRect, SkyViewPivot, skyViewZoom);
        DrawLutPreview(
            atmosphereCameraLuts.skyViewLut,
            tableRect,
            "Atmosphere Sky-View LUT",
            "x: longitude u = 0..2π (wraps)",
            "y: latitude: -90° ground | 0° horizon | +90° space",
            skyViewTableStyle);
        GUI.matrix = unzoomed;
    }

    void DrawLutPreview(RenderTexture texture, Rect tableRect, string title, string xAxis, string yAxis, GUIStyle labelStyle)
    {
        float border = Mathf.Max(4f, tableRect.width * 0.03f);
        float titleHeight = Mathf.Max(12f, tableRect.height * 0.1f);
        float axisHeight = Mathf.Max(10f, tableRect.height * 0.1f);
        Rect textureRect = new Rect(
            tableRect.x + border,
            tableRect.y + titleHeight + border,
            tableRect.width - border * 2f,
            tableRect.height - titleHeight - axisHeight - border * 2f);

        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(tableRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        Matrix4x4 previousMatrix = GUI.matrix;
        // Flip vertically around the texture's centre. The pivot is given in screen space so the flip still lines up
        // when the box is zoomed (GUI.matrix already holds the zoom).
        GUIUtility.ScaleAroundPivot(new Vector2(1f, -1f), GUI.matrix.MultiplyPoint3x4(textureRect.center));
        GUI.DrawTexture(textureRect, texture, ScaleMode.StretchToFill, false);
        GUI.matrix = previousMatrix;

        GUI.Label(new Rect(tableRect.x + border, tableRect.y + 1f, tableRect.width - border * 2f, titleHeight),
            title, labelStyle);
        GUI.Label(new Rect(tableRect.x + border, tableRect.y + tableRect.height - axisHeight, tableRect.width - border * 2f, axisHeight),
            xAxis, labelStyle);
        GUI.Label(new Rect(textureRect.x, textureRect.y, textureRect.width, axisHeight), yAxis, labelStyle);
        GUI.color = previousColor;
    }

    string FormatPosition(Vector3 position)
    {
        return $"({position.x:F1}, {position.y:F1}, {position.z:F1})";
    }
}
