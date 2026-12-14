using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Rocket Sim > Add Pause Menu To Launch Scenes: puts a PauseMenu object (with its UI built) in each launch
/// scene and saves them. Running it again rebuilds the pause UI from scratch (PauseCanvas is replaced), so layout
/// changes in PauseMenu.cs reach the scenes; the PauseMenu component's settings are kept.
/// </summary>
static class PauseMenuInstaller
{
    static readonly string[] LaunchScenes =
    {
        "Assets/0_Scenes/BasicLaunch.unity",
        "Assets/0_Scenes/CityLaunch.unity",
        "Assets/0_Scenes/MountainLaunch.unity",
    };

    [MenuItem("Tools/Rocket Sim/Add Pause Menu To Launch Scenes")]
    static void Install()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string startScene = SceneManager.GetActiveScene().path;

        foreach (string path in LaunchScenes)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            PauseMenu menu = Object.FindAnyObjectByType<PauseMenu>(FindObjectsInactive.Include);
            bool added = menu == null;
            if (added) menu = new GameObject("PauseMenu").AddComponent<PauseMenu>();

            Transform oldCanvas = menu.transform.Find("PauseCanvas");
            if (oldCanvas != null) Object.DestroyImmediate(oldCanvas.gameObject);
            menu.BuildUI();
            EditorUtility.SetDirty(menu);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"Pause menu {(added ? "added to" : "updated in")} {scene.name}.");
        }

        if (!string.IsNullOrEmpty(startScene)) EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
    }
}
