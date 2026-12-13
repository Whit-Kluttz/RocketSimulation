using Unity.Scripting.LifecycleManagement;
using UnityEngine;

// Runs before the rocket and wind scripts, so the menu data is in place before their own Awake uses it
// (Propulsion sets the Rigidbody mass from dryMass + fuelAmount in Awake).
[DefaultExecutionOrder(-100)]
public partial class SimulationManager : MonoBehaviour
{
    [AutoStaticsCleanup] public static SimulationManager Instance { get; private set; }

    // Hold all of our other scripts in scene so we can refer to them in game
    [Header("Manager Reference")]
    public RocketManager rocketManager;
    public WindField windfield;
    public DebugManager debugManager;
    public DataManager dataManager;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("More than one WindField in the scene. Using the first one.", this);
            return;
        }
        Instance = this;

        LoadMenuData();
    }

    /// <summary>
    /// Grabs the settings chosen in the main menu from the DataManager (kept alive across the scene load) and passes them
    /// to the rocket and wind. If the scene was started directly (no DataManager), the scene's own values are kept.
    /// </summary>
    void LoadMenuData()
    {
        if (dataManager == null) dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            Debug.Log("SimulationManager: no menu data (scene started directly); using the scene's own rocket and wind settings.", this);
            return;
        }

        // Rocket -> Propulsion
        Propulsion propulsion = rocketManager != null ? rocketManager.propulsion : null;
        if (propulsion != null)
        {
            RocketData rocket = dataManager.rocket;
            propulsion.dryMass = rocket.dryMass;
            propulsion.fuelAmount = rocket.fuelAmount;
            propulsion.fuelConsumption = rocket.fuelConsumption;
            propulsion.exhaustVelocity = rocket.exhaustVelocity;
        }
        else Debug.LogWarning("SimulationManager: no RocketManager / Propulsion reference, so the menu's rocket data was not applied.", this);

        // Environment -> WindField
        if (windfield != null)
        {
            WindData wind = dataManager.environment.wind;
            if (windfield.profile != null)
            {
                // A profile table overrides the speed and direction below, so drop it for this run (the asset is unchanged).
                Debug.Log($"SimulationManager: ignoring wind profile '{windfield.profile.name}' so the menu's wind speed and direction apply.", this);
                windfield.profile = null;
            }
            windfield.referenceSpeed = wind.referenceSpeed;
            windfield.directionDegrees = wind.directionDegrees;
            windfield.enableTurbulence = wind.enableTurbulence;
            windfield.intensityScale = wind.intensityScale;
        }
        else Debug.LogWarning("SimulationManager: no WindField reference, so the menu's wind data was not applied.", this);

        Debug.Log($"SimulationManager: loaded menu data.\n{dataManager.Describe()}", this);
    }
}
