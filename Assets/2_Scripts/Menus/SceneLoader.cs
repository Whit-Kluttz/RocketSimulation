using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Loads scenes by name. The menu reaches this through GameManager.Instance.sceneLoader; which scenes the menu offers
/// is set on MainMenuManager.sceneNames. Scenes must be listed in File > Build Profiles (Build Settings) to be loadable.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    /// <summary>Loads the scene with this name. Returns false (and logs a warning saying why) if no scene was loaded.</summary>
    public bool LoadScene(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogWarning("SceneLoader: no scene loaded, the scene name is empty.", this);
            return false;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogWarning($"SceneLoader: no scene loaded, '{sceneName}' is not a scene in the Build Settings scene list.", this);
            return false;
        }

        SceneManager.LoadScene(sceneName);
        return true;
    }
}
