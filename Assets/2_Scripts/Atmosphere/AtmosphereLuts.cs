using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the atmosphere lookup tables that depend only on the atmosphere settings (not on the camera).
/// Step 4: the transmittance table. Step 5: the multiple-scattering table.
/// Rebuilds automatically when the settings change. Put one in the scene.
/// Uses plain compute dispatches, so it does not depend on the render pipeline.
/// </summary>
public class AtmosphereLuts : MonoBehaviour
{
    [Header("Inputs")]
    public AtmosphereSettings settings;
    public ComputeShader transmittanceShader;
    public ComputeShader multiScatteringShader;

    [Header("Transmittance table")]
    [Tooltip("Table size in texels. The paper uses 256 x 64.")]
    public Vector2Int transmittanceSize = new Vector2Int(256, 64);
    [Tooltip("Steps used to add up the air along each ray. The paper uses 40.")]
    [Range(8, 128)] public int transmittanceSteps = 40;

    [Header("Multiple-scattering table")]
    [Tooltip("Table size in texels. The paper uses 32 x 32.")]
    public Vector2Int multiScatteringSize = new Vector2Int(32, 32);
    [Tooltip("Steps along each of the 64 rays. The paper uses 20.")]
    [Range(4, 64)] public int multiScatteringSteps = 20;

    [Header("Output")]
    [ReadOnlyField] public RenderTexture transmittanceLut;
    [ReadOnlyField] public RenderTexture multiScatteringLut;

    int lastHash;

    void OnEnable()
    {
        if (!SystemInfo.supportsComputeShaders)
        {
            Debug.LogError("This device does not support compute shaders, so the atmosphere tables can't be built.", this);
            enabled = false;
            return;
        }
        Rebuild();
    }

    void OnDisable()
    {
        ReleaseTexture(ref transmittanceLut);
        ReleaseTexture(ref multiScatteringLut);
    }

    void Update()
    {
        if (settings != null && SettingsHash() != lastHash) Rebuild();
    }

    void Rebuild()
    {
        if (settings == null || transmittanceShader == null) return;

        BuildTransmittance();
        if (multiScatteringShader != null) BuildMultiScattering();
        lastHash = SettingsHash();
    }

    void BuildTransmittance()
    {
        int width = Mathf.Max(8, transmittanceSize.x);
        int height = Mathf.Max(8, transmittanceSize.y);
        EnsureTexture(ref transmittanceLut, width, height, "Atmosphere Transmittance LUT");

        ComputeShader cs = transmittanceShader;
        int kernel = cs.FindKernel("TransmittanceLut");

        cs.SetTexture(kernel, "_TransmittanceLut", transmittanceLut);
        cs.SetInt("_LutWidth", width);
        cs.SetInt("_LutHeight", height);
        cs.SetInt("_SampleCount", transmittanceSteps);

        cs.SetFloat("_GroundRadius", settings.groundRadiusKm);
        cs.SetFloat("_TopRadius", settings.TopRadiusKm);
        cs.SetVector("_RayleighScattering", settings.rayleighScattering);
        cs.SetFloat("_RayleighScaleHeight", settings.rayleighScaleHeightKm);
        cs.SetFloat("_MieExtinction", settings.mieScattering + settings.mieAbsorption);
        cs.SetFloat("_MieScaleHeight", settings.mieScaleHeightKm);
        cs.SetVector("_OzoneAbsorption", settings.ozoneAbsorption);
        cs.SetFloat("_OzoneCenter", settings.ozoneCenterKm);
        cs.SetFloat("_OzoneHalfWidth", settings.ozoneHalfWidthKm);

        cs.Dispatch(kernel, Mathf.CeilToInt(width / 8f), Mathf.CeilToInt(height / 8f), 1);
    }

    void BuildMultiScattering()
    {
        int width = Mathf.Max(8, multiScatteringSize.x);
        int height = Mathf.Max(8, multiScatteringSize.y);
        EnsureTexture(ref multiScatteringLut, width, height, "Atmosphere Multiple Scattering LUT");

        ComputeShader cs = multiScatteringShader;
        int kernel = cs.FindKernel("MultiScatteringLut");

        cs.SetTexture(kernel, "_MultiScatteringLut", multiScatteringLut);
        cs.SetTexture(kernel, "_TransmittanceLut", transmittanceLut);
        cs.SetInt("_LutWidth", width);
        cs.SetInt("_LutHeight", height);
        cs.SetInt("_StepCount", multiScatteringSteps);
        cs.SetInt("_TransmittanceWidth", transmittanceLut.width);
        cs.SetInt("_TransmittanceHeight", transmittanceLut.height);

        cs.SetFloat("_GroundRadius", settings.groundRadiusKm);
        cs.SetFloat("_TopRadius", settings.TopRadiusKm);
        cs.SetFloat("_GroundAlbedo", settings.groundAlbedo);
        cs.SetVector("_RayleighScattering", settings.rayleighScattering);
        cs.SetFloat("_RayleighScaleHeight", settings.rayleighScaleHeightKm);
        cs.SetFloat("_MieScattering", settings.mieScattering);
        cs.SetFloat("_MieAbsorption", settings.mieAbsorption);
        cs.SetFloat("_MieScaleHeight", settings.mieScaleHeightKm);
        cs.SetVector("_OzoneAbsorption", settings.ozoneAbsorption);
        cs.SetFloat("_OzoneCenter", settings.ozoneCenterKm);
        cs.SetFloat("_OzoneHalfWidth", settings.ozoneHalfWidthKm);

        cs.Dispatch(kernel, Mathf.CeilToInt(width / 8f), Mathf.CeilToInt(height / 8f), 1);
    }

    static void EnsureTexture(ref RenderTexture texture, int width, int height, string textureName)
    {
        if (texture != null && texture.width == width && texture.height == height) return;

        ReleaseTexture(ref texture);
        texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat)
        {
            name = textureName,
            enableRandomWrite = true,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.Create();
    }

    static void ReleaseTexture(ref RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
        texture = null;
    }

    // Only the settings that change the tables are included. The haze's forward-scattering strength
    // is not used by either table, so it is left out.
    int SettingsHash()
    {
        var h = new System.HashCode();
        h.Add(settings.groundRadiusKm);
        h.Add(settings.atmosphereHeightKm);
        h.Add(settings.groundAlbedo);
        h.Add(settings.rayleighScattering);
        h.Add(settings.rayleighScaleHeightKm);
        h.Add(settings.mieScattering);
        h.Add(settings.mieAbsorption);
        h.Add(settings.mieScaleHeightKm);
        h.Add(settings.ozoneAbsorption);
        h.Add(settings.ozoneCenterKm);
        h.Add(settings.ozoneHalfWidthKm);
        h.Add(transmittanceSize);
        h.Add(transmittanceSteps);
        h.Add(multiScatteringSize);
        h.Add(multiScatteringSteps);
        return h.ToHashCode();
    }

    // Sanity check: right-click the component header and choose this. The very first texel is the
    // ground, looking straight up. With the Earth defaults it should be about (0.94, 0.87, 0.76).
    [ContextMenu("Log ground-zenith transmittance")]
    void LogGroundZenithTransmittance()
    {
        if (transmittanceLut == null)
        {
            Debug.LogWarning("The transmittance table has not been built yet.", this);
            return;
        }

        AsyncGPUReadback.Request(transmittanceLut, 0, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError)
            {
                Debug.LogError("Could not read the transmittance table back from the GPU.");
                return;
            }
            var data = request.GetData<Color>();
            Debug.Log($"Transmittance, ground looking straight up: ({data[0].r:F3}, {data[0].g:F3}, {data[0].b:F3})");
        });
    }

    // Sanity check for the multiple-scattering table. Texel (0, 0) is the ground with the sun straight
    // below the planet, so it must be exactly zero. The ground texel on the right edge has the sun overhead,
    // so it must be positive. No value may be negative, infinite, or not-a-number.
    [ContextMenu("Log multiple-scattering table stats")]
    void LogMultiScatteringStats()
    {
        if (multiScatteringLut == null)
        {
            Debug.LogWarning("The multiple-scattering table has not been built yet. Assign its compute shader first.", this);
            return;
        }

        int width = multiScatteringLut.width;
        int height = multiScatteringLut.height;

        AsyncGPUReadback.Request(multiScatteringLut, 0, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError)
            {
                Debug.LogError("Could not read the multiple-scattering table back from the GPU.");
                return;
            }

            var data = request.GetData<Color>();
            float min = float.MaxValue;
            float max = float.MinValue;
            bool invalid = false;
            for (int i = 0; i < data.Length; i++)
            {
                Color c = data[i];
                for (int k = 0; k < 3; k++)
                {
                    float v = c[k];
                    if (float.IsNaN(v) || float.IsInfinity(v)) invalid = true;
                    min = Mathf.Min(min, v);
                    max = Mathf.Max(max, v);
                }
            }

            Color sunBelow = data[0];
            Color sunOverhead = data[width - 1];
            Color topSunOverhead = data[(height - 1) * width + (width - 1)];
            Debug.Log(
                $"Multiple scattering table: min {min:G4}, max {max:G4}, invalid values: {invalid}\n" +
                $"Ground, sun straight below: ({sunBelow.r:G4}, {sunBelow.g:G4}, {sunBelow.b:G4})\n" +
                $"Ground, sun overhead: ({sunOverhead.r:G4}, {sunOverhead.g:G4}, {sunOverhead.b:G4})\n" +
                $"Top of atmosphere, sun overhead: ({topSunOverhead.r:G4}, {topSunOverhead.g:G4}, {topSunOverhead.b:G4})");
        });
    }
}