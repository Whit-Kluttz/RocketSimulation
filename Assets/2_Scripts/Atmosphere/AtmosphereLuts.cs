using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the atmosphere lookup tables that depend only on the atmosphere settings (not on the camera).
/// Step 4: the transmittance table. Later steps add the multiple-scattering table here.
/// Rebuilds automatically when the settings change. Put one in the scene.
/// Uses plain compute dispatches, so it does not depend on the render pipeline.
/// </summary>
public class AtmosphereLuts : MonoBehaviour
{
    [Header("Inputs")]
    public AtmosphereSettings settings;
    public ComputeShader transmittanceShader;

    [Header("Transmittance table")]
    [Tooltip("Table size in texels. The paper uses 256 x 64.")]
    public Vector2Int transmittanceSize = new Vector2Int(256, 64);
    [Tooltip("Steps used to add up the air along each ray. The paper uses 40.")]
    [Range(8, 128)] public int transmittanceSteps = 40;

    [Header("Output")]
    [ReadOnlyField] public RenderTexture transmittanceLut;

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
        ReleaseTransmittance();
    }

    void Update()
    {
        if (settings != null && TransmittanceHash() != lastHash) Rebuild();
    }

    void Rebuild()
    {
        if (settings == null || transmittanceShader == null) return;

        BuildTransmittance();
        lastHash = TransmittanceHash();
    }

    void BuildTransmittance()
    {
        int width = Mathf.Max(8, transmittanceSize.x);
        int height = Mathf.Max(8, transmittanceSize.y);

        if (transmittanceLut == null || transmittanceLut.width != width || transmittanceLut.height != height)
        {
            ReleaseTransmittance();
            transmittanceLut = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat)
            {
                name = "Atmosphere Transmittance LUT",
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            transmittanceLut.Create();
        }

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

    void ReleaseTransmittance()
    {
        if (transmittanceLut == null) return;
        transmittanceLut.Release();
        Destroy(transmittanceLut);
        transmittanceLut = null;
    }

    // Only the settings that change the transmittance table are included.
    int TransmittanceHash()
    {
        var h = new System.HashCode();
        h.Add(settings.groundRadiusKm);
        h.Add(settings.atmosphereHeightKm);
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
}