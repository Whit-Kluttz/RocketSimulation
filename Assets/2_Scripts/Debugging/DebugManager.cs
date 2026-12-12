using Unity.Collections;
using UnityEngine;

public class DebugManager : MonoBehaviour
{
    public SimulationManager SimulationManager;

    [Header("Weathercock References")]
    [ReadOnlyField] public float angleOfAttack;
    [ReadOnlyField] public Vector3 velocity;
    [ReadOnlyField] public float speed;
    [ReadOnlyField] public Vector3 travelDir;
    [ReadOnlyField] public Vector3 noseDir;
    [ReadOnlyField] public Vector3 relativeAir;
    [ReadOnlyField] public float windSpeed;
    [ReadOnlyField] public Vector3 windDirection;

    [Header("Debug Lines")]
    [Min(0.1f)] public float debugLineLength = 5f;
    [Min(0f)] public float velocityLineTime = 0.05f;
    [Min(0f)] public float windLineTime = 0.05f;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        SimulationManager = SimulationManager.Instance;
    }

    // Update is called once per frame
    void Update()
    {
        if (!CheckManagers()) return;

        // Grab references
        Weathercock weathercock = SimulationManager.rocketManager.weathercock;
        WindField windfield = SimulationManager.windfield;
        angleOfAttack = weathercock.angleOfAttack;
        velocity = weathercock.velocity;
        speed = weathercock.speed;
        travelDir = weathercock.travelDir;
        noseDir = weathercock.noseDir;
        relativeAir = weathercock.relativeAir;
        windSpeed = windfield.currSpeed;
        windDirection = windfield.currDirection;

        DrawRocketTrajectory(weathercock);
        DrawWindVector(windfield, weathercock.transform.position);

        //Debug.Log($"Angle of Attack: {angleOfAttack:F2}°, Velocity: {velocity}, Speed: {speed:F2}, " +
        //    $"Travel Direction: {travelDir}, Nose Direction: {noseDir}, Relative Air: {relativeAir}, " +
        //    $"Wind Speed: {windSpeed:F2}, Wind Direction: {windDirection}");
    }
    
    /// <summary>
    /// Draws the rocket's trajectory and relevant vectors for debugging purposes.
    /// Velocity is drawn in green, nose direction in blue, and relative air direction in red.
    /// Velocity and nose direction will not be drawn if their magnitude is too small
    /// </summary>
    /// <param name="weathercock"></param>
    public void DrawRocketTrajectory(Weathercock weathercock)
    {
        Vector3 origin = weathercock.transform.position;
        if (velocity.sqrMagnitude > 1e-6f)
        {
            Debug.DrawLine(origin, origin + velocity * velocityLineTime, Color.green);
        }
        Debug.DrawLine(origin, origin + noseDir * debugLineLength, Color.blue);

        if (relativeAir.sqrMagnitude > 1e-6f)
        {
            Debug.DrawLine(origin, origin + relativeAir.normalized * debugLineLength, Color.red);
        }
    }

    /// <summary>
    /// Draws the current wind direction and speed from the rocket's position.
    /// The line points in the wind direction and its length represents wind speed.
    /// </summary>
    /// <param name="windfield">The active wind field.</param>
    /// <param name="origin">The world position where the wind vector is drawn.</param>
    public void DrawWindVector(WindField windfield, Vector3 origin)
    {
        if (windfield.currSpeed <= 1e-6f || windfield.currDirection.sqrMagnitude <= 1e-6f)
        {
            return;
        }

        Vector3 windVector = windfield.currDirection.normalized * windfield.currSpeed * windLineTime;
        Debug.DrawLine(origin, origin + windVector, Color.yellow);
    }

    /// <summary>
    /// A simple method that checks to ensure we have all required managers up for the debug menu
    /// </summary>
    /// <returns></returns>
    public bool CheckManagers()
    {
        if (SimulationManager == null || SimulationManager.rocketManager == null ||
            SimulationManager.rocketManager.weathercock == null ||
            SimulationManager.windfield == null)
        {
            return false;
        }
        return true;
    }
}
