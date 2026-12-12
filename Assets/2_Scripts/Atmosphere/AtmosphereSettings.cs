using UnityEngine;

/// <summary>
/// Atmosphere description for the sky renderer (Hillaire 2020, "A Scalable and Production Ready
/// Sky and Atmosphere Rendering Technique"). Defaults are the Earth values from the paper.
///
/// UNITS: distances are in kilometers and coefficients are per kilometer. This simulation uses meters, so convert at the boundary
/// (see RadiusFromAltitudeMeters). World Y = 0 is ground level.
///
/// Create via Assets > Create > Atmosphere > Atmosphere Settings.
/// </summary>
[CreateAssetMenu(fileName = "AtmosphereSettings", menuName = "Atmosphere/Atmosphere Settings")]
public class AtmosphereSettings : ScriptableObject
{
    [Header("Planet")]
    [Tooltip("Distance from the planet's center to the ground, in km. Earth = 6360.")]
    public float groundRadiusKm = 6360f;
    [Tooltip("Thickness of the atmosphere layer in km. Earth = 100.")]
    public float atmosphereHeightKm = 100f;
    [Tooltip("How much light the ground reflects (0 to 1). Paper uses 0.3.")]
    [Range(0f, 1f)] public float groundAlbedo = 0.3f;

    [Header("Rayleigh (air molecules)")]
    [Tooltip("Scattering per km for red, green, blue. Paper: 5.802, 13.558, 33.1 (x10^-6 per m), shown here per km.")]
    public Vector3 rayleighScattering = new Vector3(0.005802f, 0.013558f, 0.033100f);
    [Tooltip("Density falls to 1/e every this many km. Earth = 8.")]
    [Min(0.01f)] public float rayleighScaleHeightKm = 8f;
    [Header("Mie (dust, haze, aerosols)")]
    [Tooltip("Scattering per km. Paper: 3.996 (x10^-6 per m). Raise it for a hazier sky.")]
    [Min(0f)] public float mieScattering = 0.003996f;
    [Tooltip("Absorption per km. Reference setup: extinction 0.004440 minus scattering 0.003996 = 0.000444. (The paper's Table 1 prints 4.40, which is the extinction figure, not the absorption.)")]
    [Min(0f)] public float mieAbsorption = 0.000444f;
    [Tooltip("Density falls to 1/e every this many km. Earth = 1.2.")]
    [Min(0.01f)] public float mieScaleHeightKm = 1.2f;
    [Tooltip("Forward-scattering strength of the haze (the glow around the sun). Paper uses 0.8.")]
    [Range(-0.99f, 0.99f)] public float mieAsymmetry = 0.8f;

    [Header("Ozone (absorbs only)")]
    [Tooltip("Absorption per km for red, green, blue. Paper: 0.650, 1.881, 0.085 (x10^-6 per m).")]
    public Vector3 ozoneAbsorption = new Vector3(0.000650f, 0.001881f, 0.000085f);
    [Tooltip("Altitude of the ozone layer's peak in km. Earth = 25.")]
    [Min(0f)] public float ozoneCenterKm = 25f;
    [Tooltip("Ozone layer half-width in km (density rises and falls linearly). Earth = 15, so the layer spans 10 to 40 km.")]
    [Min(0.01f)] public float ozoneHalfWidthKm = 15f;

    /// Atmospheric methods to generate real world effects
    /// <summary>Distance from the planet's center to the top of the atmosphere, in km.</summary>
    public float TopRadiusKm => groundRadiusKm + atmosphereHeightKm;
    /// <summary>Distance from the planet's center in km for an altitude in meters above ground (world Y).</summary>
    public float RadiusFromAltitudeMeters(float altitudeMeters) => groundRadiusKm + altitudeMeters * 0.001f;
    // Relative densities (1 at the ground) at an altitude in km. These match what the shaders will compute.
    public float RayleighDensity(float altitudeKm) => Mathf.Exp(-altitudeKm / rayleighScaleHeightKm);
    public float MieDensity(float altitudeKm) => Mathf.Exp(-altitudeKm / mieScaleHeightKm);
    public float OzoneDensity(float altitudeKm) =>
        Mathf.Max(0f, 1f - Mathf.Abs(altitudeKm - ozoneCenterKm) / ozoneHalfWidthKm);

    /// <summary>Total extinction (scattering + absorption) per km for red, green, blue at an altitude in km.</summary>
    public Vector3 ExtinctionAt(float altitudeKm)
    {
        float mie = (mieScattering + mieAbsorption) * MieDensity(altitudeKm);
        return rayleighScattering * RayleighDensity(altitudeKm)
             + new Vector3(mie, mie, mie)
             + ozoneAbsorption * OzoneDensity(altitudeKm);
    }
}