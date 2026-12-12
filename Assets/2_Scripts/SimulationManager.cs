using Unity.Scripting.LifecycleManagement;
using UnityEngine;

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
    }

}
