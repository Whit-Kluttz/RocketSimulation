using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Step 8: draws the atmosphere over the camera image. Add it to your Universal Renderer asset
/// (Renderer asset > Add Renderer Feature > Atmosphere Renderer Feature) and assign the
/// "Atmosphere/Composite" shader (it also finds the shader by name if the field is left empty).
///
/// Needs an AtmosphereCameraLuts in the scene (which in turn needs AtmosphereLuts). Does nothing without one.
/// Two render-graph passes, the same shape as Unity's blur example:
///   1. camera color -> temporary texture, running the shader's Composite pass
///   2. temporary texture -> camera color, running the shader's Copy pass
/// Runs after the skybox. Sky pixels (no geometry) are replaced by the atmosphere sky; every other
/// pixel gets distance haze from the aerial-perspective volume.
/// </summary>
public class AtmosphereRendererFeature : ScriptableRendererFeature
{
    public enum DebugView
    {
        Off = 0,
        SkyViewTable = 1,
        AerialPerspectiveLight = 2,
        AerialPerspectiveTransmittance = 3
    }

    [Serializable]
    public class Settings
    {
        [Tooltip("Sun brightness multiplier. The tables are stored for a sun of 1, so this scales the whole sky. Start here if the sky looks too dark or washed out.")]
        [Min(0f)] public float sunIlluminance = 10f;

        [Tooltip("Exposure used by the tone curve below.")]
        [Min(0f)] public float exposure = 1f;

        [Tooltip("Squeezes the very bright sky into 0 to 1 with 1 - exp(-x). Applies to sky pixels only, so scene objects are not tone mapped by it.")]
        public bool applyToneCurve = true;

        [Tooltip("Sun's apparent radius in radians. Earth = 0.004675.")]
        public float sunAngularRadius = 0.004675f;

        [Header("Space")]
        [Tooltip("Exposure multiplier when the sunlit planet fills the view from space (1 = no change). Applied smoothly.")]
        [Range(0.01f, 1f)] public float planetExposure = 0.35f;
        [Tooltip("Altitude in km where the exposure adaptation starts to apply.")]
        [Min(0f)] public float exposureAdaptStartKm = 20f;
        [Tooltip("Altitude in km where the exposure adaptation is fully applied.")]
        [Min(1f)] public float exposureAdaptEndKm = 120f;
        [Tooltip("How quickly exposure follows its target (per second).")]
        [Min(0.01f)] public float exposureAdaptSpeed = 1.5f;

        [Header("Stars")]
        [Tooltip("Star brightness added to the sky.")]
        [Min(0f)] public float starIntensity = 1f;
        [Tooltip("Sky brightness (luminance) at which the stars have faded out completely. Stars alpha = 1 - saturate(skyBrightness / threshold).")]
        [Min(0.0001f)] public float starThreshold = 0.02f;

        [Header("Debug")]
        [Tooltip("Shows a lookup table directly on screen. Use this to check the tables without any scene lighting involved.")]
        public DebugView debugView = DebugView.Off;
        [Tooltip("Brightness multiplier for the debug views of the sky-view table and the aerial-perspective light.")]
        [Min(0f)] public float debugScale = 10f;
        [Tooltip("Which depth slice of the aerial-perspective volume to show (0 = near, 1 = far).")]
        [Range(0f, 1f)] public float debugDepth = 0.9f;
    }

    [SerializeField] Shader shader;
    [SerializeField] Settings settings = new Settings();

    Material material;
    AtmospherePass pass;

    public override void Create()
    {
        if (shader == null) shader = Shader.Find("Atmosphere/Composite");
        if (shader == null)
        {
            Debug.LogWarning("Atmosphere Renderer Feature: could not find the shader 'Atmosphere/Composite'. Assign it on the feature.");
            return;
        }

        CoreUtils.Destroy(material);
        material = CoreUtils.CreateEngineMaterial(shader);
        pass = new AtmospherePass(material, settings)
        {
            renderPassEvent = RenderPassEvent.AfterRenderingSkybox
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null) return;
        if (renderingData.cameraData.cameraType != CameraType.Game) return;

        AtmosphereCameraLuts luts = AtmosphereCameraLuts.Active;
        if (luts == null || !luts.IsReady) return;

        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    class AtmospherePass : ScriptableRenderPass
    {
        class PassData
        {
            public TextureHandle source;
            public Material material;
            public int passIndex;
        }

        const string TempTextureName = "_AtmosphereTemp";

        readonly Material material;
        readonly Settings settings;
        bool warnedAboutDepth;
        float exposureScale = 1f;

        public AtmospherePass(Material material, Settings settings)
        {
            this.material = material;
            this.settings = settings;
            // Asks URP to produce a copy of the scene depth, which the shader reads to place the haze.
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

            // Same guard as Unity's blur example: do not blit from the back buffer.
            if (resourceData.isActiveTargetBackBuffer) return;

            AtmosphereCameraLuts luts = AtmosphereCameraLuts.Active;
            if (luts == null || !luts.IsReady || material == null) return;

            if (!resourceData.cameraDepthTexture.IsValid())
            {
                if (!warnedAboutDepth)
                {
                    Debug.LogWarning("Atmosphere Renderer Feature: no scene depth texture is available, so distance haze is skipped. Sky and debug views still work.");
                    warnedAboutDepth = true;
                }
            }

            UpdateMaterial(luts);

            TextureHandle source = resourceData.activeColorTexture;
            if (!source.IsValid()) return;

            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            TextureHandle temp = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, TempTextureName, false);

            AddBlit(renderGraph, "Atmosphere Composite", source, temp, 0, resourceData);
            AddBlit(renderGraph, "Atmosphere Copy Back", temp, source, 1, resourceData);
        }

        void AddBlit(RenderGraph renderGraph, string passName, TextureHandle source, TextureHandle destination,
                     int shaderPass, UniversalResourceData resourceData)
        {
            using (var builder = renderGraph.AddRasterRenderPass<PassData>(passName, out PassData data))
            {
                data.source = source;
                data.material = material;
                data.passIndex = shaderPass;

                builder.UseTexture(source, AccessFlags.Read);
                if (shaderPass == 0 && resourceData.cameraDepthTexture.IsValid())
                    builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, d.passIndex);
                });
            }
        }

        void UpdateMaterial(AtmosphereCameraLuts luts)
        {
            AtmosphereSettings atmosphere = luts.settings;
            float dropKm = PlanetRenderer.Active != null ? PlanetRenderer.Active.SurfaceDropKm : 0.002f;
            SetSharedProperties(material, luts, dropKm);

            material.SetTexture("_SkyViewLut", luts.skyViewLut);
            material.SetTexture("_AerialPerspectiveLut", luts.aerialPerspectiveLut);
            material.SetTexture("_MultiScatteringLut", luts.luts.multiScatteringLut);

            material.SetVector("_SkyViewSize", new Vector4(luts.skyViewLut.width, luts.skyViewLut.height, 0f, 0f));
            material.SetVector("_MultiScatteringSize", new Vector4(luts.luts.multiScatteringLut.width, luts.luts.multiScatteringLut.height, 0f, 0f));
            material.SetFloat("_AerialSize", luts.aerialSize);
            material.SetFloat("_AerialDepthKm", luts.aerialDepthEffectiveKm);

            material.SetVector("_RayleighScattering", atmosphere.rayleighScattering);
            material.SetFloat("_RayleighScaleHeight", atmosphere.rayleighScaleHeightKm);
            material.SetFloat("_MieScattering", atmosphere.mieScattering);
            material.SetFloat("_MieAbsorption", atmosphere.mieAbsorption);
            material.SetFloat("_MieScaleHeight", atmosphere.mieScaleHeightKm);
            material.SetFloat("_MieAsymmetry", atmosphere.mieAsymmetry);
            material.SetVector("_OzoneAbsorption", atmosphere.ozoneAbsorption);
            material.SetFloat("_OzoneCenter", atmosphere.ozoneCenterKm);
            material.SetFloat("_OzoneHalfWidth", atmosphere.ozoneHalfWidthKm);

            material.SetFloat("_CameraAltitudeKm", luts.cameraAltitudeKm);
            material.SetFloat("_TrueAltitudeKm", luts.trueAltitudeKm);
            material.SetFloat("_CameraOutside", luts.cameraOutside ? 1f : 0f);
            material.SetFloat("_SunCos", luts.sunZenithCos);
            material.SetVector("_SunDirection", luts.sunDirectionWorld);
            material.SetVector("_AtmosphereAxisX", luts.localAxisX);
            material.SetVector("_AtmosphereAxisZ", luts.localAxisZ);

            material.SetFloat("_SunIlluminance", settings.sunIlluminance);
            material.SetFloat("_SkyExposure", settings.exposure);
            material.SetFloat("_ApplyToneCurve", settings.applyToneCurve ? 1f : 0f);
            material.SetFloat("_SunAngularRadius", settings.sunAngularRadius);
            material.SetFloat("_StarIntensity", settings.starIntensity);
            material.SetFloat("_StarThreshold", settings.starThreshold);

            UpdateExposureScale(luts, atmosphere);
            material.SetFloat("_ExposureScale", exposureScale);

            material.SetFloat("_DebugView", (float)settings.debugView);
            material.SetFloat("_DebugScale", settings.debugScale);
            material.SetFloat("_DebugDepth", settings.debugDepth);
        }

        // Exposure drops as the sunlit planet fills the view from space, and eases toward its target.
        void UpdateExposureScale(AtmosphereCameraLuts luts, AtmosphereSettings atmosphere)
        {
            Camera camera = luts.targetCamera;
            float radius = atmosphere.groundRadiusKm;
            float planetAngularRadius = Mathf.Asin(Mathf.Clamp01(radius / (radius + luts.trueAltitudeKm)));
            float angleToNadir = Mathf.Acos(Mathf.Clamp(-camera.transform.forward.y, -1f, 1f));
            float verticalFov = camera.fieldOfView * Mathf.Deg2Rad;

            // About how much of the view the planet covers: 0 when it is out of frame, 1 when it fills it.
            float coverage = Mathf.Clamp01(0.5f + (planetAngularRadius - angleToNadir) / verticalFov);
            float lit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.1f, 0.3f, luts.sunZenithCos));
            float space = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(settings.exposureAdaptStartKm, Mathf.Max(settings.exposureAdaptEndKm, settings.exposureAdaptStartKm + 1f), luts.trueAltitudeKm));

            float target = Mathf.Lerp(1f, settings.planetExposure, coverage * lit * space);
            float follow = 1f - Mathf.Exp(-settings.exposureAdaptSpeed * Time.unscaledDeltaTime);
            exposureScale = Mathf.Lerp(exposureScale, target, follow);
        }
    }

    /// <summary>Properties both the planet shader and the composite shader read (transmittance table, radii, planet height).</summary>
    public static void SetSharedProperties(Material material, AtmosphereCameraLuts luts, float surfaceDropKm)
    {
        AtmosphereSettings atmosphere = luts.settings;
        material.SetTexture("_TransmittanceLut", luts.luts.transmittanceLut);
        material.SetVector("_TransmittanceSize", new Vector4(luts.luts.transmittanceLut.width, luts.luts.transmittanceLut.height, 0f, 0f));
        material.SetFloat("_GroundRadius", atmosphere.groundRadiusKm);
        material.SetFloat("_TopRadius", atmosphere.TopRadiusKm);
        material.SetFloat("_PlanetCameraHeightKm", luts.trueAltitudeKm + surfaceDropKm);
    }
}