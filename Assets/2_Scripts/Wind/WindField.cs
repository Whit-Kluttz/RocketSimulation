using System.Collections.Generic;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>
/// Wind field (part 1 of the wind structure). Answers one question:
/// "what is the wind velocity at this world position and time?"
/// Layer 2.1: a steady mean wind that changes with altitude (profile table, or power-law fallback).
/// Layer 2.2: optional turbulence added on top (see WindTurbulence).
/// Units: meters and seconds. World Y = 0 is ground level, so altitude = world Y.
/// Put one of these in the scene. With no profile and referenceSpeed = 0 the mean wind is zero everywhere.
/// </summary>
public partial class WindField : MonoBehaviour
{
    [AutoStaticsCleanup] public static WindField Instance { get; private set; }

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

    [Header("Turbulence")]
    [Tooltip("Adds gusts on top of the mean wind.")]
    public bool enableTurbulence = false;

    [Tooltip("Multiplies every turbulence intensity. 1 = as computed.")]
    [Min(0f)] public float intensityScale = 1f;

    [Tooltip("Gust intensity (RMS, m/s) above about 610 m (2000 ft). Placeholder for the military handbooks' probability-of-exceedance table, which is not implemented.")]
    [Min(0f)] public float highAltitudeIntensity = 1f;

    [Tooltip("Turbulence scale length in meters above about 610 m. 533.4 m = 1750 ft from the military specifications.")]
    [Min(0.1f)] public float highAltitudeScaleLength = 533.4f;

    [Tooltip("Random seed. Same seed = same gusts every run. Changing it while playing rebuilds the gust field.")]
    public int seed = 12345;

    [Tooltip("Number of random waves per gust component. More = smoother, less repetitive, slower.")]
    [Range(8, 64)] public int modeCount = 32;

    [Header("Wind Effects")]
    [Tooltip("Authored wind effects whose velocity contributions are added to the base wind.")]
    public List<WindEffectZone> zones = new List<WindEffectZone>();

    [Header("References")]
    [ReadOnlyField] public float currSpeed = 0f;
    [ReadOnlyField] public Vector3 currDirection = Vector3.zero;
    [ReadOnlyField] public Vector3 currGust = Vector3.zero;

    const float FeetToMeters = 0.3048f;
    const float LowAltitudeTop = 1000f * FeetToMeters;      // 304.8 m
    const float HighAltitudeBottom = 2000f * FeetToMeters;  // 609.6 m
    const float TurbulenceReferenceHeight = 6f;             // m, "wind speed at 20 ft" in the specifications

    WindTurbulence turbulence;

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
        turbulence = new WindTurbulence(seed, modeCount);
    }

    /// <summary>Restores the singleton and the gust generator if a script reload cleared them. Safe to call any time. Used by ReloadRecovery.</summary>
    public void EnsureInitialized()
    {
        if (Instance == null) Instance = this;
        if (turbulence == null) turbulence = new WindTurbulence(seed, modeCount);
    }

    void OnValidate()
    {
        if (Application.isPlaying) turbulence = new WindTurbulence(seed, modeCount);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Wind velocity (world space, m/s) at a position and time.</summary>
    public Vector3 GetWind(Vector3 worldPosition, float time)
    {
        float height = Mathf.Max(worldPosition.y, 0f);

        MeanWind(height, out float speed, out float yaw);
        currSpeed = speed;
        currDirection = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 wind = currDirection * currSpeed;

        currGust = Vector3.zero;
        if (enableTurbulence && turbulence != null)
        {
            // Low-altitude gust strength is set by the mean wind speed at 6 m (20 ft).
            MeanWind(TurbulenceReferenceHeight, out float speed6, out float yaw6);
            TurbulenceParameters(height, speed6, out Vector3 sigma, out Vector3 scale);
            sigma *= intensityScale;

            // Frozen turbulence: the gust pattern is carried along by the mean wind at 6 m.
            Vector3 advection = Quaternion.Euler(0f, yaw6, 0f) * Vector3.forward * speed6;
            Vector3 gust = turbulence.Sample(worldPosition, time, advection, sigma, scale);

            // Gust axes: along the mean wind, sideways (horizontal), and up.
            Vector3 lateral = Vector3.Cross(Vector3.up, currDirection);
            currGust = currDirection * gust.x + lateral * gust.y + Vector3.up * gust.z;
            wind += currGust;
        }

        wind += GetZoneWind(worldPosition, time);
        return wind;
    }

    public void RegisterZone(WindEffectZone zone)
    {
        if (zone != null && !zones.Contains(zone))
        {
            zones.Add(zone);
        }
    }

    public void UnregisterZone(WindEffectZone zone)
    {
        if (zone != null)
        {
            zones.Remove(zone);
        }
    }

    Vector3 GetZoneWind(Vector3 worldPosition, float time)
    {
        Vector3 zoneWind = Vector3.zero;
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            WindEffectZone zone = zones[i];
            if (zone == null)
            {
                zones.RemoveAt(i);
                continue;
            }

            if (zone.IsActive)
            {
                zoneWind += zone.GetWindContribution(worldPosition, time);
            }
        }

        return zoneWind;
    }

    void MeanWind(float height, out float speed, out float yaw)
    {
        if (profile != null)
        {
            profile.Evaluate(height, out speed, out yaw);
        }
        else
        {
            speed = referenceSpeed * Mathf.Pow(height / referenceHeight, shearExponent);
            yaw = directionDegrees;
        }
    }

    // Turbulence intensity (m/s) and scale length (m) as (along-wind, lateral, vertical).
    // Low altitude (10 ft to 1000 ft): MIL-F-8785C formulas. 1000 ft to 2000 ft: blended. Above 2000 ft: Inspector values.
    void TurbulenceParameters(float heightMeters, float windSpeed6m, out Vector3 sigma, out Vector3 scale)
    {
        float hFt = Mathf.Clamp(heightMeters, 10f * FeetToMeters, LowAltitudeTop) / FeetToMeters;
        float d = 0.177f + 0.000823f * hFt;

        float sigmaW = 0.1f * windSpeed6m;
        float sigmaU = sigmaW / Mathf.Pow(d, 0.4f);
        float lengthW = hFt * FeetToMeters;
        float lengthU = hFt / Mathf.Pow(d, 1.2f) * FeetToMeters;

        Vector3 lowSigma = new Vector3(sigmaU, sigmaU, sigmaW);
        Vector3 lowScale = new Vector3(lengthU, lengthU, lengthW);

        if (heightMeters <= LowAltitudeTop)
        {
            sigma = lowSigma;
            scale = lowScale;
            return;
        }

        float t = Mathf.InverseLerp(LowAltitudeTop, HighAltitudeBottom, heightMeters);
        sigma = Vector3.Lerp(lowSigma, Vector3.one * highAltitudeIntensity, t);
        scale = Vector3.Lerp(lowScale, Vector3.one * highAltitudeScaleLength, t);
    }
}