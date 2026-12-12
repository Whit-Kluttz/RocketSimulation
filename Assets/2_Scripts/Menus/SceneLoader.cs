using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Knows which scenes the menu can load and loads them. The menu reaches this through GameManager.Instance.sceneLoader.
/// Scenes must be listed in File > Build Profiles (Build Settings) to be loadable.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    [Serializable]
    public class SceneEntry
    {
        [Tooltip("Text shown in the menu.")]
        public string label;
        [Tooltip("Exact scene name (the file name without .unity).")]
        public string sceneName;
    }

    [Header("Scenes")]
    public SceneEntry[] scenes =
    {
        new SceneEntry { label = "Scene 1", sceneName = "BasicLaunch" },
        new SceneEntry { label = "Scene 2", sceneName = "CityLaunch" },
        new SceneEntry { label = "Scene 3", sceneName = "MountainLaunch" },
    };

    public int Count => scenes != null ? scenes.Length : 0;

    public string GetLabel(int index) => IsValid(index) ? scenes[index].label : string.Empty;

    public string GetSceneName(int index) => IsValid(index) ? scenes[index].sceneName : string.Empty;

    /// <summary>Loads the scene at this index. Returns false (and logs why) if it can't be loaded.</summary>
    public bool LoadScene(int index)
    {
        if (!IsValid(index))
        {
            Debug.LogError($"SceneLoader: no scene at index {index}.", this);
            return false;
        }

        string sceneName = scenes[index].sceneName;
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"SceneLoader: scene '{sceneName}' is not in the Build Settings scene list.", this);
            return false;
        }

        SceneManager.LoadScene(sceneName);
        return true;
    }

    bool IsValid(int index) => scenes != null && index >= 0 && index < scenes.Length;
}
