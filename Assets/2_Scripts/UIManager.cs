using UnityEngine;

public class UIManager : MonoBehaviour
{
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

        DrawLutPreview(
            atmosphereLuts.multiScatteringLut,
            tableRect,
            "Multi-scattering LUT",
            "x: cos(θsun) -1..+1",
            "y: altitude: ground → space",
            multiScatteringTableStyle);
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

        DrawLutPreview(
            atmosphereCameraLuts.skyViewLut,
            tableRect,
            "Atmosphere Sky-View LUT",
            "x: longitude u = 0..2π (wraps)",
            "y: latitude: -90° ground | 0° horizon | +90° space",
            skyViewTableStyle);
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
        GUIUtility.ScaleAroundPivot(new Vector2(1f, -1f), textureRect.center);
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
