using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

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

    [Header("Lines In Game View / Builds")]
    [Tooltip("Also draw the debug lines as real lines, so they show in the Game view and in builds. " +
             "Debug.DrawLine alone only shows in the editor.")]
    public bool showLinesInGame = true;
    [Min(0.001f)] public float lineWidth = 0.08f;

    [Header("Testing Keys")]
    public Key resetRocketKey = Key.R;
    public Key toggleLinesKey = Key.L;

    LineRenderer velocityLine, noseLine, relativeAirLine, windLine;
    Material lineMaterial;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        SimulationManager = SimulationManager.Instance;
    }

    // Update is called once per frame
    void Update()
    {
        HandleTestingKeys();
        if (!CheckManagers())
        {
            SetGameLinesVisible(false);
            return;
        }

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
        DrawLine(ref velocityLine, "VelocityLine", origin, origin + velocity * velocityLineTime, Color.green,
            velocity.sqrMagnitude > 1e-6f);
        DrawLine(ref noseLine, "NoseLine", origin, origin + noseDir * debugLineLength, Color.blue, true);
        DrawLine(ref relativeAirLine, "RelativeAirLine", origin, origin + relativeAir.normalized * debugLineLength, Color.red,
            relativeAir.sqrMagnitude > 1e-6f);
    }

    /// <summary>
    /// Draws the current wind direction and speed from the rocket's position.
    /// The line points in the wind direction and its length represents wind speed.
    /// </summary>
    /// <param name="windfield">The active wind field.</param>
    /// <param name="origin">The world position where the wind vector is drawn.</param>
    public void DrawWindVector(WindField windfield, Vector3 origin)
    {
        bool hasWind = windfield.currSpeed > 1e-6f && windfield.currDirection.sqrMagnitude > 1e-6f;
        Vector3 windVector = hasWind ? windfield.currDirection.normalized * windfield.currSpeed * windLineTime : Vector3.zero;
        DrawLine(ref windLine, "WindLine", origin, origin + windVector, Color.yellow, hasWind);
    }

    /// <summary>
    /// Draws one debug line: always with Debug.DrawLine (Scene view), and also with a LineRenderer when
    /// showLinesInGame is on, so it shows in the Game view and in builds. Hidden when visible is false.
    /// </summary>
    void DrawLine(ref LineRenderer line, string lineName, Vector3 start, Vector3 end, Color color, bool visible)
    {
        if (visible) Debug.DrawLine(start, end, color);

        if (line == null)
        {
            if (!showLinesInGame || !visible) return;
            line = CreateLine(lineName);
        }

        line.enabled = showLinesInGame && visible;
        if (!line.enabled) return;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        line.startColor = line.endColor = color;
        line.widthMultiplier = lineWidth;
    }

    LineRenderer CreateLine(string lineName)
    {
        if (lineMaterial == null)
        {
            // Sprites/Default is in the project's Always Included Shaders, so it exists in builds; it is unlit and uses
            // the line's vertex colour.
            lineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "DebugLines" };
        }

        var line = new GameObject(lineName).AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.sharedMaterial = lineMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 2;
        return line;
    }

    void SetGameLinesVisible(bool visible)
    {
        foreach (LineRenderer line in new[] { velocityLine, noseLine, relativeAirLine, windLine })
            if (line != null) line.enabled = visible;
    }

    void OnDestroy()
    {
        if (lineMaterial != null) Destroy(lineMaterial);
    }

    /// <summary>
    /// Keyboard shortcuts for testing: R puts the rocket back on the pad (same reset as after a crash),
    /// L toggles the debug lines in the Game view / builds.
    /// </summary>
    public void HandleTestingKeys()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || PauseMenu.BlocksInput) return;

        if (keyboard[resetRocketKey].wasPressedThisFrame)
        {
            if (SimulationManager != null && SimulationManager.rocketManager != null)
                SimulationManager.rocketManager.ResetRocket();
            else
                Debug.LogWarning("DebugManager: no RocketManager to reset.", this);
        }

        if (keyboard[toggleLinesKey].wasPressedThisFrame)
        {
            showLinesInGame = !showLinesInGame;
            if (!showLinesInGame) SetGameLinesVisible(false);
        }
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
