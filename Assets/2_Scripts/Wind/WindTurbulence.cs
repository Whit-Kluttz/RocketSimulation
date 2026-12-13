using UnityEngine;

// Dev Note
// Review this script to ensure all math matches real world simulation expectation
// It is a placeholder for now, but the AI admitted to generate by its own choice, so human eyes are needed

/// <summary>
/// Builds a smooth, repeatable gust field by summing random
/// cosine waves (random Fourier modes) whose strengths follow the von Karman spectra used in
/// MIL-F-8785C / MIL-HDBK-1797.
///
/// Approximations to be aware of:
/// - Each gust component (along-wind, lateral, vertical) is generated independently.
/// - The 1D von Karman spectra are used directly for the modes' strengths. This does not enforce
///   full 3D isotropy or incompressibility.
///
/// Units: meters, seconds, m/s. Not a MonoBehaviour: WindField owns one instance.
/// </summary>
public class WindTurbulence
{
    const float MinWavelength = 1f;      // m, smallest eddy wavelength represented
    const float MaxWavelength = 20000f;  // m, largest eddy wavelength represented

    readonly int modeCount;
    readonly float[] wavenumber;   // rad/m, one per mode per component
    readonly float[] binWidth;     // rad/m, width of the wavenumber band each mode stands for
    readonly float[] phase;        // rad
    readonly Vector3[] direction;  // unit vector each wave travels along

    public WindTurbulence(int seed, int modeCount)
    {
        this.modeCount = Mathf.Max(4, modeCount);
        int total = 3 * this.modeCount;
        wavenumber = new float[total];
        binWidth = new float[total];
        phase = new float[total];
        direction = new Vector3[total];

        var rng = new System.Random(seed);
        float kMin = 2f * Mathf.PI / MaxWavelength;
        float kMax = 2f * Mathf.PI / MinWavelength;
        float ratio = Mathf.Pow(kMax / kMin, 1f / this.modeCount);

        for (int c = 0; c < 3; c++)
        {
            for (int i = 0; i < this.modeCount; i++)
            {
                int idx = c * this.modeCount + i;
                float lo = kMin * Mathf.Pow(ratio, i);
                float hi = lo * ratio;

                // Random position inside the (log-spaced) band so the field isn't periodic.
                wavenumber[idx] = lo * Mathf.Pow(ratio, (float)rng.NextDouble());
                binWidth[idx] = hi - lo;
                phase[idx] = (float)(rng.NextDouble() * 2.0 * System.Math.PI);
                direction[idx] = RandomUnitVector(rng);
            }
        }
    }

    /// <summary>
    /// Gust velocity at a point. Returns (along-wind, lateral, vertical) in m/s.
    /// advection: velocity the turbulence pattern is carried along at (frozen turbulence, normally the mean wind).
    /// sigma: turbulence intensity (m/s) per component. scale: scale length (m) per component.
    /// </summary>
    public Vector3 Sample(Vector3 point, float time, Vector3 advection, Vector3 sigma, Vector3 scale)
    {
        Vector3 p = point - advection * time;
        return new Vector3(
            SumComponent(0, p, sigma.x, scale.x, true),
            SumComponent(1, p, sigma.y, scale.y, false),
            SumComponent(2, p, sigma.z, scale.z, false));
    }

    float SumComponent(int component, Vector3 p, float sigma, float length, bool longitudinal)
    {
        if (sigma <= 0f || length <= 0f) return 0f;

        float sum = 0f;
        int start = component * modeCount;
        for (int i = 0; i < modeCount; i++)
        {
            int idx = start + i;
            float k = wavenumber[idx];
            float spectrum = longitudinal ? LongitudinalSpectrum(k, length) : TransverseSpectrum(k, length);

            // A cosine of amplitude a carries variance a^2 / 2, so a = sqrt(2 * spectrum * bandwidth).
            float amplitude = sigma * Mathf.Sqrt(2f * spectrum * binWidth[idx]);
            sum += amplitude * Mathf.Cos(k * Vector3.Dot(direction[idx], p) + phase[idx]);
        }
        return sum;
    }

    // One-sided von Karman spectra per unit variance (integrate to 1 over wavenumber).
    static float LongitudinalSpectrum(float k, float length)
    {
        float x = 1.339f * length * k;
        return (2f * length / Mathf.PI) / Mathf.Pow(1f + x * x, 5f / 6f);
    }

    static float TransverseSpectrum(float k, float length)
    {
        float x = 2.678f * length * k;
        float x2 = x * x;
        return (2f * length / Mathf.PI) * (1f + (8f / 3f) * x2) / Mathf.Pow(1f + x2, 11f / 6f);
    }

    static Vector3 RandomUnitVector(System.Random rng)
    {
        float z = 2f * (float)rng.NextDouble() - 1f;
        float angle = (float)(rng.NextDouble() * 2.0 * System.Math.PI);
        float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(r * Mathf.Cos(angle), z, r * Mathf.Sin(angle));
    }
}