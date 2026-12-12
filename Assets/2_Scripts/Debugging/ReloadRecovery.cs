using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>
/// Keeps scene singletons usable after a script reload while in Play mode (recompiling while playing).
/// A reload clears static fields (like WindField.Instance) and non-serialized fields (like the turbulence generator)
/// without running Awake again, so scripts that read them would fail until Play mode is restarted.
///
/// Scripts ask for the object through this class (ReloadRecovery.Wind) instead of the static Instance.
/// If the object has been lost it is found again in the scene and re-initialized. Costs one null check per call otherwise.
/// </summary>
public static partial class ReloadRecovery
{
    [AutoStaticsCleanup] static WindField wind;

    /// <summary>The scene's WindField, re-found and re-initialized if a script reload lost it. Null only if the scene has none.</summary>
    public static WindField Wind
    {
        get
        {
            if (wind != null && WindField.Instance == wind) return wind;

            bool lost = WindField.Instance == null;
            WindField found = lost ? Object.FindAnyObjectByType<WindField>() : WindField.Instance;
            if (found != null)
            {
                found.EnsureInitialized();
                if (lost) Debug.Log("ReloadRecovery: wind field was lost (script reload during Play mode) and has been re-initialized.", found);
            }
            wind = WindField.Instance;
            return wind;
        }
    }
}
