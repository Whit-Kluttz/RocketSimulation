using UnityEngine;

public class UIManager : MonoBehaviour
{
    RocketManager rocketManager;
    WindField windField;
    public AtmosphereLuts atmosphereLuts;
    GUIStyle statsStyle;
    GUIStyle skyViewTableStyle;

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
            atmosphereLuts = FindFirstObjectByType<AtmosphereLuts>();
        }
    }

    void OnGUI()
    {
        if (rocketManager == null)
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

        DrawSkyViewTable();
    }

    void DrawSkyViewTable()
    {
        if (atmosphereLuts == null || atmosphereLuts.multiScatteringLut == null)
        {
            return;
        }

        float padding = Screen.width * 0.03f;
        float tableSize = 256f * 0.7f;
        Rect tableRect = new Rect(Screen.width - tableSize - padding, padding, tableSize, tableSize);
        Rect textureRect = new Rect(tableRect.x + 8f, tableRect.y + 28f, tableRect.width - 16f, tableRect.height - 52f);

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

        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(tableRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        Matrix4x4 previousMatrix = GUI.matrix;
        GUIUtility.ScaleAroundPivot(new Vector2(1f, -1f), textureRect.center);
        GUI.DrawTexture(textureRect, atmosphereLuts.multiScatteringLut, ScaleMode.StretchToFill, false);
        GUI.matrix = previousMatrix;

        GUI.Label(new Rect(tableRect.x + 8f, tableRect.y + 4f, tableRect.width - 16f, 20f),
            "Sky-view preview (multi-scattering)", skyViewTableStyle);
        GUI.Label(new Rect(tableRect.x + 8f, tableRect.y + tableRect.height - 25f, tableRect.width - 16f, 20f),
            "x = cos(θsun): -1 ← horizon → +1", skyViewTableStyle);

        string topAltitude = atmosphereLuts.settings != null
            ? $"{atmosphereLuts.settings.atmosphereHeightKm:F0} km"
            : "H";
        GUI.Label(new Rect(tableRect.x + 4f, tableRect.y + 22f, tableRect.width - 8f, 18f),
            $"y: altitude 0 km ground → {topAltitude} space", skyViewTableStyle);
        GUI.color = previousColor;
    }

    string FormatPosition(Vector3 position)
    {
        return $"({position.x:F1}, {position.y:F1}, {position.z:F1})";
    }
}
