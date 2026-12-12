using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Draws the planet surface (shader "Atmosphere/Planet", settings from PlanetRenderer) before opaque objects,
/// writing color and depth. The atmosphere composite pass later sees that depth and hazes the planet.
/// Add it to your Universal Renderer asset (Add Renderer Feature > Planet Renderer Feature).
/// Does nothing without a PlanetRenderer and a ready AtmosphereCameraLuts in the scene.
/// </summary>
public class PlanetRendererFeature : ScriptableRendererFeature
{
    [SerializeField] Shader shader;

    Material material;
    PlanetPass pass;

    public override void Create()
    {
        if (shader == null) shader = Shader.Find("Atmosphere/Planet");
        if (shader == null)
        {
            Debug.LogWarning("Planet Renderer Feature: could not find the shader 'Atmosphere/Planet'. Assign it on the feature.");
            return;
        }

        CoreUtils.Destroy(material);
        material = CoreUtils.CreateEngineMaterial(shader);
        pass = new PlanetPass(material) { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null) return;
        if (renderingData.cameraData.cameraType != CameraType.Game) return;
        if (PlanetRenderer.Active == null) return;

        AtmosphereCameraLuts luts = AtmosphereCameraLuts.Active;
        if (luts == null || !luts.IsReady || luts.sun == null || luts.targetCamera == null) return;

        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    class PlanetPass : ScriptableRenderPass
    {
        class PassData
        {
            public Material material;
        }

        readonly Material material;

        public PlanetPass(Material material) { this.material = material; }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();

            PlanetRenderer planet = PlanetRenderer.Active;
            AtmosphereCameraLuts luts = AtmosphereCameraLuts.Active;
            if (planet == null || luts == null || !luts.IsReady || material == null) return;
            if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid()) return;

            AtmosphereRendererFeature.SetSharedProperties(material, luts, planet.SurfaceDropKm);
            planet.SetMaterialProperties(material, luts);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Planet Surface", out PassData data))
            {
                data.material = material;
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Write);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                {
                    context.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1);
                });
            }
        }
    }
}
