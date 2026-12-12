using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the atmosphere tables that depend on the camera and the sun, every frame.
/// Step 6: the sky-view table. Step 7: the aerial-perspective volume.
/// Needs an AtmosphereLuts in the scene (it provides the transmittance and multiple-scattering tables).
/// Uses plain compute dispatches, so it does not depend on the render pipeline.
///
/// Conventions (the step 8 drawing pass must use the same ones):
/// - Local frame: +Y is world up, the sun's horizontal direction is +X, and Z = X cross Y.
/// - Sky-view table: u = longitude around up / (2 pi), measured from the sun's side, wrapping.
///   v = 0.5 + 0.5 * sign(l) * sqrt(|l| / (pi / 2)) for latitude l above the horizon, with half-texel remapping.
/// - Aerial-perspective volume: x, y follow the screen (0,0 = bottom left), z is distance along the ray,
///   linear from 0 to aerialDepthKm. RGB = light scattered toward the camera, A = average transmittance.
/// - Both tables hold values for a sun illuminance of 1.
/// </summary>
public partial class AtmosphereCameraLuts : MonoBehaviour
{
    [Header("Inputs")]
    public AtmosphereSettings settings;
    public AtmosphereLuts luts;
    public ComputeShader skyShader;
    public Camera targetCamera;
    [Tooltip("The directional light that acts as the sun.")]
    public Light sun;

    [Header("Sky-view table")]
    [Tooltip("Table size in texels. The paper uses 200 x 100.")]
    public Vector2Int skyViewSize = new Vector2Int(200, 100);
    [Tooltip("Steps along each ray. The paper uses 30.")]
    [Range(8, 128)] public int skyViewSteps = 30;

    [Header("Aerial-perspective volume")]
    [Tooltip("Cells along x, y and depth. The paper uses 32.")]
    [Range(8, 64)] public int aerialSize = 32;
    [Tooltip("Minimum depth range in km. The paper uses 32. The range grows with altitude (to the horizon distance) up to the maximum below.")]
    [Min(1f)] public float aerialDepthKm = 32f;
    [Tooltip("Largest depth range in km the volume stretches to as the camera climbs. Slices get coarser as this grows.")]
    [Min(1f)] public float aerialMaxDepthKm = 400f;
    [Tooltip("Steps inside each depth slice. This is a choice of mine, not a number from the paper.")]
    [Range(1, 8)] public int aerialStepsPerSlice = 2;

    [Header("Output")]
    [ReadOnlyField] public RenderTexture skyViewLut;
    [ReadOnlyField] public RenderTexture aerialPerspectiveLut;
    [Tooltip("Camera altitude clamped to inside the atmosphere. This is what the tables are built with.")]
    [ReadOnlyField] public float cameraAltitudeKm;
    [Tooltip("Real camera altitude. Above the atmosphere height the composite ray-marches the shell instead of using the tables.")]
    [ReadOnlyField] public float trueAltitudeKm;
    [ReadOnlyField] public bool cameraOutside;
    [Tooltip("Depth range the aerial-perspective volume is currently built over.")]
    [ReadOnlyField] public float aerialDepthEffectiveKm;
    [ReadOnlyField] public float sunZenithCos;

    // Read by the renderer feature (step 8).
    [AutoStaticsCleanup] public static AtmosphereCameraLuts Active { get; private set; }
    public bool IsReady => skyViewLut != null && aerialPerspectiveLut != null && luts != null
                           && luts.transmittanceLut != null && settings != null && frameBuilt;
    [HideInInspector] public Vector3 localAxisX = Vector3.right;
    [HideInInspector] public Vector3 localAxisZ = Vector3.forward;
    [HideInInspector] public Vector3 sunDirectionWorld = Vector3.up;
    bool frameBuilt;

    void OnEnable()
    {
        if (!SystemInfo.supportsComputeShaders)
        {
            Debug.LogError("This device does not support compute shaders, so the atmosphere tables can't be built.", this);
            enabled = false;
            return;
        }
        Active = this;
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        frameBuilt = false;
        Release(ref skyViewLut);
        Release(ref aerialPerspectiveLut);
    }

    void LateUpdate()
    {
        if (settings == null || luts == null || skyShader == null || targetCamera == null || sun == null) return;
        if (luts.transmittanceLut == null || luts.multiScatteringLut == null) return;

        // The tables assume the camera is inside the atmosphere, so they are built with a clamped altitude.
        // Above the atmosphere the composite ray-marches the shell with the true altitude instead.
        trueAltitudeKm = Mathf.Max(targetCamera.transform.position.y * 0.001f, 0.001f);
        cameraOutside = trueAltitudeKm >= settings.atmosphereHeightKm;
        float altitudeKm = Mathf.Min(trueAltitudeKm, settings.atmosphereHeightKm - 0.001f);
        cameraAltitudeKm = altitudeKm;

        // Aerial-perspective range grows with altitude: out to the horizon distance, between the minimum and maximum.
        float horizonKm = Mathf.Sqrt(trueAltitudeKm * (2f * settings.groundRadiusKm + trueAltitudeKm));
        aerialDepthEffectiveKm = Mathf.Clamp(horizonKm, aerialDepthKm, Mathf.Max(aerialDepthKm, aerialMaxDepthKm));

        // Local frame: +Y up, the sun's horizontal direction as +X.
        Vector3 toSun = -sun.transform.forward;
        sunZenithCos = Mathf.Clamp(toSun.y, -1f, 1f);
        Vector3 horizontal = new Vector3(toSun.x, 0f, toSun.z);
        Vector3 axisX = horizontal.sqrMagnitude > 1e-8f ? horizontal.normalized : Vector3.right;
        Vector3 axisY = Vector3.up;
        Vector3 axisZ = Vector3.Cross(axisX, axisY);

        Vector4 ToLocal(Vector3 v) => new Vector4(Vector3.Dot(v, axisX), v.y, Vector3.Dot(v, axisZ), 0f);

        EnsureSkyView();
        EnsureAerial();

        ComputeShader cs = skyShader;
        int skyKernel = cs.FindKernel("SkyViewLut");
        int aerialKernel = cs.FindKernel("AerialPerspectiveLut");

        // Tables the shader reads, for both kernels.
        foreach (int kernel in new[] { skyKernel, aerialKernel })
        {
            cs.SetTexture(kernel, "_TransmittanceLut", luts.transmittanceLut);
            cs.SetTexture(kernel, "_MultiScatteringLut", luts.multiScatteringLut);
        }
        cs.SetTexture(skyKernel, "_SkyViewLut", skyViewLut);
        cs.SetTexture(aerialKernel, "_AerialPerspectiveLut", aerialPerspectiveLut);

        cs.SetInt("_SkyViewWidth", skyViewLut.width);
        cs.SetInt("_SkyViewHeight", skyViewLut.height);
        cs.SetInt("_SkyViewSteps", skyViewSteps);
        cs.SetInt("_AerialSize", aerialSize);
        cs.SetInt("_AerialStepsPerSlice", aerialStepsPerSlice);
        cs.SetFloat("_AerialDepthKm", aerialDepthEffectiveKm);
        cs.SetInt("_TransmittanceWidth", luts.transmittanceLut.width);
        cs.SetInt("_TransmittanceHeight", luts.transmittanceLut.height);
        cs.SetInt("_MultiScatteringWidth", luts.multiScatteringLut.width);
        cs.SetInt("_MultiScatteringHeight", luts.multiScatteringLut.height);

        cs.SetFloat("_GroundRadius", settings.groundRadiusKm);
        cs.SetFloat("_TopRadius", settings.TopRadiusKm);
        cs.SetFloat("_GroundAlbedo", settings.groundAlbedo);
        cs.SetVector("_RayleighScattering", settings.rayleighScattering);
        cs.SetFloat("_RayleighScaleHeight", settings.rayleighScaleHeightKm);
        cs.SetFloat("_MieScattering", settings.mieScattering);
        cs.SetFloat("_MieAbsorption", settings.mieAbsorption);
        cs.SetFloat("_MieScaleHeight", settings.mieScaleHeightKm);
        cs.SetFloat("_MieAsymmetry", settings.mieAsymmetry);
        cs.SetVector("_OzoneAbsorption", settings.ozoneAbsorption);
        cs.SetFloat("_OzoneCenter", settings.ozoneCenterKm);
        cs.SetFloat("_OzoneHalfWidth", settings.ozoneHalfWidthKm);

        cs.SetFloat("_CameraAltitudeKm", altitudeKm);
        cs.SetFloat("_SunCos", sunZenithCos);

        Transform cam = targetCamera.transform;
        cs.SetVector("_CameraForward", ToLocal(cam.forward));
        cs.SetVector("_CameraRight", ToLocal(cam.right));
        cs.SetVector("_CameraUp", ToLocal(cam.up));
        cs.SetFloat("_TanHalfFovY", Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
        cs.SetFloat("_Aspect", targetCamera.aspect);

        cs.Dispatch(skyKernel, Mathf.CeilToInt(skyViewLut.width / 8f), Mathf.CeilToInt(skyViewLut.height / 8f), 1);
        cs.Dispatch(aerialKernel, Mathf.CeilToInt(aerialSize / 8f), Mathf.CeilToInt(aerialSize / 8f), 1);

        localAxisX = axisX;
        localAxisZ = axisZ;
        sunDirectionWorld = toSun;
        frameBuilt = true;
    }

    void EnsureSkyView()
    {
        int width = Mathf.Max(8, skyViewSize.x);
        int height = Mathf.Max(8, skyViewSize.y);
        if (skyViewLut != null && skyViewLut.width == width && skyViewLut.height == height) return;

        Release(ref skyViewLut);
        skyViewLut = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat)
        {
            name = "Atmosphere Sky-View LUT",
            enableRandomWrite = true,
            filterMode = FilterMode.Bilinear,
            wrapModeU = TextureWrapMode.Repeat,   // longitude wraps around
            wrapModeV = TextureWrapMode.Clamp
        };
        skyViewLut.Create();
    }

    void EnsureAerial()
    {
        if (aerialPerspectiveLut != null && aerialPerspectiveLut.width == aerialSize && aerialPerspectiveLut.volumeDepth == aerialSize) return;

        Release(ref aerialPerspectiveLut);
        var descriptor = new RenderTextureDescriptor(aerialSize, aerialSize, RenderTextureFormat.ARGBFloat, 0)
        {
            dimension = TextureDimension.Tex3D,
            volumeDepth = aerialSize,
            enableRandomWrite = true
        };
        aerialPerspectiveLut = new RenderTexture(descriptor)
        {
            name = "Atmosphere Aerial Perspective LUT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        aerialPerspectiveLut.Create();
    }

    static void Release(ref RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
        texture = null;
    }

    // Sanity checks: right-click the component header and choose this while playing.
    // Sky-view: no negative, infinite, or not-a-number values. Aerial perspective: the center of the farthest
    // slice should have non-negative light and a transmittance between 0 and 1.
    [ContextMenu("Log sky-view and aerial-perspective stats")]
    void LogStats()
    {
        if (skyViewLut == null || aerialPerspectiveLut == null)
        {
            Debug.LogWarning("The tables have not been built yet. Check that every input is assigned and the scene is playing.", this);
            return;
        }

        AsyncGPUReadback.Request(skyViewLut, 0, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError)
            {
                Debug.LogError("Could not read the sky-view table back from the GPU.");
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
            Debug.Log($"Sky-view table: min {min:G4}, max {max:G4}, invalid values: {invalid}");
        });

        int size = aerialSize;
        AsyncGPUReadback.Request(aerialPerspectiveLut, 0, 0, size, 0, size, size - 1, 1, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError)
            {
                Debug.LogError("Could not read the aerial-perspective volume back from the GPU.");
                return;
            }

            var data = request.GetData<Color>();
            Color center = data[(size / 2) * size + size / 2];
            Debug.Log($"Aerial perspective, farthest slice, center: light ({center.r:G4}, {center.g:G4}, {center.b:G4}), transmittance {center.a:G4}");
        });
    }
}