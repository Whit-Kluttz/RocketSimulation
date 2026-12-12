using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The planet under the rocket. Holds the settings the "Atmosphere/Planet" shader needs (see PlanetRendererFeature),
/// and fades the local ground mesh out as the rocket climbs while the planet surface takes over.
///
///   t = smoothstep(fadeStartAltitude, fadeEndAltitude, altitude)
///   local ground mesh: alpha = 1 - t (switched to a transparent material while t > 0)
///   planet surface:    color = lerp(local ground color, Earth, t), so the two layers match at the start of the fade
///
/// Needs an AtmosphereCameraLuts in the scene (for the sun and camera). Units: meters unless the name says Km.
/// </summary>
public partial class PlanetRenderer : MonoBehaviour
{
    [AutoStaticsCleanup] public static PlanetRenderer Active { get; private set; }

    [Header("Planet surface")]
    [Tooltip("Optional equirectangular Earth color map (longitude across, latitude up). Empty = stylized procedural Earth.")]
    public Texture2D earthTexture;
    [Tooltip("Where the launch site is on the planet, in degrees (latitude, longitude). World +Z is north, +X is east, the world origin is the launch site.")]
    public Vector2 launchLatLonDegrees = Vector2.zero;
    [Tooltip("The planet surface sits this far below world Y = 0 so it never fights with the ground mesh.")]
    [Min(0.1f)] public float surfaceDropMeters = 2f;
    [Tooltip("Multiplies the sun light's intensity when lighting the planet. 1 matches objects lit by the same light.")]
    [Min(0f)] public float sunScale = 1f;
    [Tooltip("Flat light added so the night side is not pure black.")]
    [Range(0f, 1f)] public float ambient = 0.05f;

    [Header("Local ground fade")]
    [Tooltip("The rocket (or anything) whose altitude drives the fade. Empty = the atmosphere camera.")]
    public Transform altitudeSource;
    [Tooltip("The ground mesh renderers to fade out. They get their own transparent material instances.")]
    public Renderer[] groundRenderers;
    [Tooltip("Altitude in meters where the ground mesh starts to fade.")]
    [Min(0f)] public float fadeStartAltitude = 500f;
    [Tooltip("Altitude in meters where the ground mesh is fully gone and the planet surface is fully Earth.")]
    [Min(1f)] public float fadeEndAltitude = 5000f;
    [Tooltip("Planet color at the start of the fade. Empty (alpha 0) = read it from the first ground renderer's Base Color.")]
    public Color localGroundColor = new Color(0f, 0f, 0f, 0f);

    [Header("Output")]
    [ReadOnlyField] public float blend;

    public float SurfaceDropKm => surfaceDropMeters * 0.001f;

    Material[][] groundMaterials;
    bool[] transparentState;
    Color[][] originalColors;

    void OnEnable()
    {
        Active = this;
        PrepareGround();
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        if (groundMaterials != null)
        {
            for (int i = 0; i < groundMaterials.Length; i++) SetTransparent(i, false, 1f);
        }
    }

    void PrepareGround()
    {
        if (groundRenderers == null) groundRenderers = new Renderer[0];
        groundMaterials = new Material[groundRenderers.Length][];
        transparentState = new bool[groundRenderers.Length];
        originalColors = new Color[groundRenderers.Length][];

        for (int i = 0; i < groundRenderers.Length; i++)
        {
            if (groundRenderers[i] == null) { groundMaterials[i] = new Material[0]; originalColors[i] = new Color[0]; continue; }
            Material[] materials = groundRenderers[i].materials;   // per-renderer instances
            groundMaterials[i] = materials;
            originalColors[i] = new Color[materials.Length];
            for (int m = 0; m < materials.Length; m++)
                originalColors[i][m] = materials[m].HasProperty("_BaseColor") ? materials[m].GetColor("_BaseColor") : Color.white;
        }

        if (localGroundColor.a <= 0f)
        {
            Color c = new Color(0.5f, 0.5f, 0.5f, 1f);
            if (originalColors.Length > 0 && originalColors[0].Length > 0) c = originalColors[0][0];
            localGroundColor = new Color(c.r, c.g, c.b, 1f);
        }
    }

    void LateUpdate()
    {
        AtmosphereCameraLuts luts = AtmosphereCameraLuts.Active;
        float altitude = altitudeSource != null ? altitudeSource.position.y
                       : luts != null && luts.targetCamera != null ? luts.targetCamera.transform.position.y : 0f;

        blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeStartAltitude, Mathf.Max(fadeEndAltitude, fadeStartAltitude + 1f), altitude));

        if (groundMaterials == null) return;
        for (int i = 0; i < groundMaterials.Length; i++)
        {
            bool fading = blend > 0.001f;
            SetTransparent(i, fading, 1f - blend);
            if (groundRenderers[i] != null) groundRenderers[i].enabled = blend < 0.999f;
        }
    }

    // Switches a renderer's materials between opaque and transparent (URP Lit property names) and sets their alpha.
    void SetTransparent(int index, bool transparent, float alpha)
    {
        if (groundMaterials[index] == null) return;
        bool changedMode = transparentState[index] != transparent;
        for (int m = 0; m < groundMaterials[index].Length; m++)
        {
            Material material = groundMaterials[index][m];
            if (material == null) continue;

            if (changedMode)
            {
                if (transparent)
                {
                    material.SetFloat("_Surface", 1f);
                    material.SetFloat("_Blend", 0f);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", "Transparent");
                    material.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    material.SetFloat("_Surface", 0f);
                    material.SetFloat("_SrcBlend", (float)BlendMode.One);
                    material.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    material.SetFloat("_ZWrite", 1f);
                    material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", "Opaque");
                    material.renderQueue = -1;
                }
            }

            if (material.HasProperty("_BaseColor"))
            {
                Color c = originalColors[index][m];
                material.SetColor("_BaseColor", new Color(c.r, c.g, c.b, c.a * Mathf.Clamp01(alpha)));
            }
        }
        transparentState[index] = transparent;
    }

    /// <summary>Sets everything the Atmosphere/Planet shader reads from this component and the atmosphere scene.</summary>
    public void SetMaterialProperties(Material material, AtmosphereCameraLuts luts)
    {
        float latitude = launchLatLonDegrees.x * Mathf.Deg2Rad;
        float longitude = launchLatLonDegrees.y * Mathf.Deg2Rad;
        float sinLat = Mathf.Sin(latitude), cosLat = Mathf.Cos(latitude);
        float sinLon = Mathf.Sin(longitude), cosLon = Mathf.Cos(longitude);

        // Launch site's local frame (east, up, north) written in planet-fixed coordinates (x toward lat 0 / lon 0, z toward the north pole).
        Vector3 up = new Vector3(cosLat * cosLon, cosLat * sinLon, sinLat);
        Vector3 east = new Vector3(-sinLon, cosLon, 0f);
        Vector3 north = new Vector3(-sinLat * cosLon, -sinLat * sinLon, cosLat);
        material.SetVector("_EarthEast", east);
        material.SetVector("_EarthUp", up);
        material.SetVector("_EarthNorth", north);

        Vector3 cameraPosition = luts.targetCamera.transform.position;
        material.SetVector("_CameraOffsetKm", new Vector4(cameraPosition.x * 0.001f, cameraPosition.z * 0.001f, 0f, 0f));

        material.SetVector("_SunDirection", luts.sunDirectionWorld);
        material.SetFloat("_PlanetSunScale", luts.sun.intensity * sunScale);
        material.SetFloat("_PlanetAmbient", ambient);
        material.SetColor("_LocalGroundColor", localGroundColor);
        material.SetFloat("_PlanetBlend", blend);
        material.SetFloat("_UseEarthTex", earthTexture != null ? 1f : 0f);
        if (earthTexture != null) material.SetTexture("_EarthTex", earthTexture);
    }
}
