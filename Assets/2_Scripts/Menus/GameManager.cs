using Unity.Scripting.LifecycleManagement;
using UnityEngine;

public partial class GameManager : MonoBehaviour
{
    [AutoStaticsCleanup] public static GameManager Instance { get; private set; }

    // Hold all of our menu scripts so they can find each other through here instead of directly
    [Header("Manager Reference")]
    public SceneLoader sceneLoader;
    public MainMenuManager mainMenuManager;
    public DataManager dataManager;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("More than one GameManager in the scene. Using the first one.", this);
            return;
        }
        Instance = this;
    }
}
