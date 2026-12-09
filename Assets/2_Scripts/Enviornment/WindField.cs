using Unity.Collections;
using UnityEngine;

/// <summary>
/// Wind field (part 1 of the wind structure). Answers one question:
/// "what is the wind velocity at this world position and time?"
/// Layer 2.1 only: a steady mean wind that changes with altitude.
/// If a WindProfile is assigned, its altitude table is used. Otherwise the power-law settings are used.
/// Units: meters and seconds. World Y = 0 is ground level, so altitude = world Y.
/// Put one of these in the scene. With referenceSpeed = 0 (and no profile) the wind is zero everywhere.
/// </summary>
public class WindField : MonoBehaviour
{
    public static WindField Instance { get; private set; }

    [Header("Profile table")]
    [Tooltip("Optional. If assigned, wind comes from this altitude table and the power-law settings below are ignored.")]
    public WindProfile profile;

    [Header("Mean wind (power-law fallback)")]
    [Tooltip("Wind speed in m/s measured at the reference height. 0 = no wind.")]
    [Min(0f)] public float referenceSpeed = 0f;

    [Tooltip("Height in meters above ground (world Y) where referenceSpeed applies.")]
    [Min(0.1f)] public float referenceHeight = 10f;

    [Tooltip("Power-law shear exponent: v(h) = referenceSpeed * (h / referenceHeight)^exponent. ~0.143 (1/7) is a common open-terrain value. 0 = same speed at every height.")]
    [Range(0f, 1f)] public float shearExponent = 0.143f;

    [Tooltip("Direction the wind blows TOWARD, as a yaw in degrees. 0 = toward +Z, 90 = toward +X.")]
    public float directionDegrees = 0f;

    [Header("References")]
    [ReadOnlyField] public float currSpeed = 0f;
    [ReadOnlyField] public Vector3 currDirection = Vector3.zero;

    // Keeps the static reference clean if Enter Play Mode skips domain reload.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("More than one WindField in the scene. Using the first one.", this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Wind velocity (world space, m/s) at a position and time.</summary>
    public Vector3 GetWind(Vector3 worldPosition, float time)
    {
        // 'time' is unused until gusts/turbulence (layer 2.2) are added.
        float height = Mathf.Max(worldPosition.y, 0f);

        float speed;
        float yaw;
        if (profile != null)
        {
            profile.Evaluate(height, out speed, out yaw);
        }
        else
        {
            speed = referenceSpeed * Mathf.Pow(height / referenceHeight, shearExponent);
            yaw = directionDegrees;
        }

        currSpeed = speed;
        currDirection = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        return currDirection * currSpeed;
    }
}