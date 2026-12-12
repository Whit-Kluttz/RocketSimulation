using UnityEngine;

public class UIManager : MonoBehaviour
{
    RocketManager rocketManager;
    WindField windField;
    GUIStyle statsStyle;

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
    }

    string FormatPosition(Vector3 position)
    {
        return $"({position.x:F1}, {position.y:F1}, {position.z:F1})";
    }
}
