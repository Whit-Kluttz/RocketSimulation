// Step 8: draws the atmosphere over the camera image (URP, used by AtmosphereRendererFeature).
//   Pass 0 "Composite":
//     - Sky pixels (no geometry, no planet): the sky only, plus the sun disk and stars. No ground color.
//     - Planet pixels (drawn by Atmosphere/Planet): surface dimmed by the air in between, plus the light scattered along the ray.
//     - Other geometry: aerial perspective (haze) from the scene depth.
//     Camera inside the atmosphere: the sky-view and aerial-perspective tables. Camera outside: a per-pixel ray march
//     through the atmosphere shell (limb glow, curved horizon).
//   Pass 1 "Copy": plain copy, used to write the result back to the camera color.
// All tables hold values for a sun illuminance of 1, so the sun brightness is applied here.
// Units: kilometers for atmosphere distances, meters for scene distances (converted below).
Shader "Atmosphere/Composite"
{
    Properties
    {
        _SkyViewLut ("Sky-view table", 2D) = "black" {}
        _AerialPerspectiveLut ("Aerial perspective volume", 3D) = "black" {}
    }

    HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // Blit.hlsl provides the vertex shader (Vert), Attributes, Varyings and _BlitTexture.
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "AtmosphereCommon.hlsl"

        TEXTURE2D(_SkyViewLut);
        TEXTURE3D(_AerialPerspectiveLut);
        TEXTURE2D(_MultiScatteringLut);

        float4 _SkyViewSize;          // xy = width, height
        float4 _MultiScatteringSize;  // xy = width, height
        float _AerialSize;
        float _AerialDepthKm;

        float4 _RayleighScattering;   // xyz used
        float _RayleighScaleHeight;
        float _MieScattering;
        float _MieAbsorption;
        float _MieScaleHeight;
        float _MieAsymmetry;
        float4 _OzoneAbsorption;      // xyz used
        float _OzoneCenter;
        float _OzoneHalfWidth;

        float _CameraAltitudeKm;      // clamped to inside the atmosphere (the tables were built with this)
        float _TrueAltitudeKm;        // real camera altitude, may be above the atmosphere
        float _CameraOutside;         // 1 when the camera is above the atmosphere
        float _SunCos;                // cosine of the sun's zenith angle at the camera
        float4 _SunDirection;         // world space, toward the sun
        float4 _AtmosphereAxisX;      // local frame axes in world space (see AtmosphereCameraLuts)
        float4 _AtmosphereAxisZ;

        float _SunIlluminance;
        float _SkyExposure;
        float _ExposureScale;         // 1 near the ground, lower when the lit planet fills the view
        float _ApplyToneCurve;
        float _SunAngularRadius;
        float _StarIntensity;
        float _StarThreshold;

        float _DebugView;             // 0 off, 1 sky-view table, 2 aerial light, 3 aerial transmittance
        float _DebugScale;
        float _DebugDepth;

        // Sky-view table value for a direction given in the local frame (+Y up, sun on the +X side).
        // Matches the layout written by the sky-view kernel. RGB = light, A = mean transmittance to the end of the ray.
        float4 SampleSkyView(float3 localDir)
        {
            float latitude = asin(clamp(localDir.y, -1.0, 1.0));
            float longitude = atan2(localDir.z, localDir.x);          // -pi to pi
            float u = frac(longitude / (2.0 * PI));                   // 0 to 1, wraps
            float vUnit = 0.5 + 0.5 * sign(latitude) * sqrt(abs(latitude) / (PI * 0.5));
            float2 uv = float2(u, AtmTexCoordFromUnitRange(vUnit, _SkyViewSize.y));
            return SAMPLE_TEXTURE2D_LOD(_SkyViewLut, sampler_LinearRepeat, uv, 0);
        }

        // Haze toward a point at a distance (km) along the ray through screen position uv.
        // RGB = light scattered toward the camera (for sun illuminance 1), A = average transmittance.
        float4 SampleAerialPerspective(float2 uv, float distanceKm)
        {
            float sliceCount = _AerialSize;
            float slices = distanceKm / _AerialDepthKm * sliceCount;   // distance measured in slices
            float w = saturate((slices - 0.5) / sliceCount);           // slice i holds the value at the end of slice i
            float4 value = SAMPLE_TEXTURE3D_LOD(_AerialPerspectiveLut, sampler_LinearClamp, float3(uv, w), 0);

            // Closer than the first slice: fade in from "no haze" at the camera.
            float fadeIn = saturate(slices);
            return lerp(float4(0.0, 0.0, 0.0, 1.0), value, fadeIn);
        }

        float3 SampleMultiScattering(float sunCos, float altitudeKm)
        {
            float u = saturate(0.5 + 0.5 * sunCos);
            float v = saturate(altitudeKm / (_TopRadius - _GroundRadius));
            float2 uv = float2(AtmTexCoordFromUnitRange(u, _MultiScatteringSize.x), AtmTexCoordFromUnitRange(v, _MultiScatteringSize.y));
            return SAMPLE_TEXTURE2D_LOD(_MultiScatteringLut, sampler_LinearClamp, uv, 0).rgb;
        }

        float AtmRayleighPhase(float cosTheta)
        {
            return 3.0 * (1.0 + cosTheta * cosTheta) / (16.0 * PI);
        }

        // Cornette-Shanks phase function for Mie scattering (same as the sky-view kernel).
        float AtmMiePhase(float cosTheta, float g)
        {
            float g2 = g * g;
            float denom = (2.0 + g2) * pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
            return 3.0 / (8.0 * PI) * (1.0 - g2) * (1.0 + cosTheta * cosTheta) / denom;
        }

        // Per-pixel ray march for a camera outside the atmosphere (or any camera). Same scattering model as the
        // sky-view kernel, but the ray starts where it enters the atmosphere shell and stops at the shell exit or the ground.
        // Local frame: planet center at the origin, camera straight above it, sun in the XY plane on the +X side.
        void MarchAtmosphere(float3 dir, out float3 luminance, out float3 transmittance)
        {
            luminance = float3(0.0, 0.0, 0.0);
            transmittance = float3(1.0, 1.0, 1.0);

            float r0 = _GroundRadius + _TrueAltitudeKm;
            float3 origin = float3(0.0, r0, 0.0);
            float3 sunDir = float3(sqrt(max(0.0, 1.0 - _SunCos * _SunCos)), _SunCos, 0.0);

            float b = r0 * dir.y;
            float topDisc = b * b - (r0 - _TopRadius) * (r0 + _TopRadius);
            if (topDisc < 0.0) return;                       // the ray misses the atmosphere

            float root = sqrt(topDisc);
            float tEnter = max(-b - root, 0.0);
            float tExit = -b + root;
            if (tExit <= 0.0) return;                        // the atmosphere is behind the camera

            float groundDisc = b * b - (r0 - _GroundRadius) * (r0 + _GroundRadius);
            bool hitsGround = groundDisc >= 0.0 && b < 0.0;
            if (hitsGround) tExit = min(tExit, -b - sqrt(groundDisc));
            if (tExit <= tEnter) return;

            // The air is densest near the ground, and a uniform step size misses that thin layer in a way that
            // changes from row to row (visible as bands). So the steps are packed toward the dense part of the ray:
            // the end of the ray if it hits the ground, otherwise its middle (where it passes lowest).
            const int stepCount = 64;
            float range = tExit - tEnter;
            float cosTheta = dot(dir, sunDir);
            float rayleighPhase = AtmRayleighPhase(cosTheta);
            float miePhase = AtmMiePhase(cosTheta, _MieAsymmetry);
            float previousFraction = 0.0;

            for (int i = 0; i < stepCount; i++)
            {
                float u = (i + 1.0) / stepCount;
                float fraction;
                if (hitsGround)
                {
                    fraction = 1.0 - (1.0 - u) * (1.0 - u);
                }
                else
                {
                    float v = 2.0 * u - 1.0;
                    fraction = 0.5 + 0.5 * v * abs(v);
                }
                float stepLength = (fraction - previousFraction) * range;
                float3 p = origin + dir * (tEnter + (previousFraction + 0.5 * (fraction - previousFraction)) * range);
                previousFraction = fraction;
                float r = length(p);
                float altitude = max(r - _GroundRadius, 0.0);

                float rayleighDensity = exp(-altitude / _RayleighScaleHeight);
                float mieDensity = exp(-altitude / _MieScaleHeight);
                float ozoneDensity = max(0.0, 1.0 - abs(altitude - _OzoneCenter) / _OzoneHalfWidth);

                float3 rayleighScattering = _RayleighScattering.xyz * rayleighDensity;
                float mieScattering = _MieScattering * mieDensity;
                float3 extinction = rayleighScattering + mieScattering + _MieAbsorption * mieDensity + _OzoneAbsorption.xyz * ozoneDensity;

                float sunCos = dot(p, sunDir) / r;
                float3 sunLight = AtmSunTransmittance(r, sunCos);

                float3 singleScattering = rayleighScattering * rayleighPhase + mieScattering * miePhase;
                float3 multipleScattering = (rayleighScattering + mieScattering) * SampleMultiScattering(sunCos, altitude);
                float3 source = sunLight * singleScattering + multipleScattering;

                float3 stepTransmittance = exp(-extinction * stepLength);
                float3 integral = (source - source * stepTransmittance) / max(extinction, 1e-8);

                luminance += transmittance * integral;
                transmittance *= stepTransmittance;
            }
        }

        // Sparse round point stars on a fixed celestial sphere (world-space direction).
        // Each lattice cell may hold one star; its direction is the cell's random point projected onto the sphere,
        // and the star is a small disk measured as an angle, so it stays round.
        float3 StarField(float3 dir)
        {
            const float cellsPerRadian = 150.0;
            float3 cell = floor(dir * cellsPerRadian);
            float3 h0 = AtmHash33(cell);
            float3 h1 = AtmHash33(cell + 4096.0);
            float present = step(0.8, h0.x);
            float3 starDir = normalize(cell + h1);
            float angle = sqrt(max(2.0 * (1.0 - dot(dir, starDir)), 0.0));        // small-angle distance in radians
            float radius = lerp(0.0012, 0.0028, h0.y);
            float s = saturate(1.0 - angle / radius);
            float brightness = lerp(0.3, 1.0, h0.z);
            float3 tint = lerp(float3(1.0, 0.85, 0.7), float3(0.7, 0.8, 1.0), AtmHash33(cell + 8192.0).x);
            return tint * (s * s * brightness * present);
        }

        float4 CompositeFragment(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord;

            // Debug views show the tables directly, so you can check them without any scene lighting involved.
            if (_DebugView > 0.5)
            {
                if (_DebugView < 1.5)
                    return float4(SAMPLE_TEXTURE2D_LOD(_SkyViewLut, sampler_LinearClamp, uv, 0).rgb * _DebugScale, 1.0);

                float4 aerial = SAMPLE_TEXTURE3D_LOD(_AerialPerspectiveLut, sampler_LinearClamp, float3(uv, _DebugDepth), 0);
                if (_DebugView < 2.5)
                    return float4(aerial.rgb * _DebugScale, 1.0);
                return float4(aerial.a, aerial.a, aerial.a, 1.0);
            }

            float3 sceneColor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv).rgb;
            float rawDepth = SampleSceneDepth(uv);

            #if UNITY_REVERSED_Z
                bool isSky = rawDepth < 1e-6;
            #else
                bool isSky = rawDepth > 1.0 - 1e-6;
            #endif

            // World-space direction of this pixel's view ray, and the same direction in the sun-aligned local frame.
            float3 viewDir = AtmViewDirection(uv);
            float3 localDir = float3(dot(viewDir, _AtmosphereAxisX.xyz), viewDir.y, dot(viewDir, _AtmosphereAxisZ.xyz));
            bool outside = _CameraOutside > 0.5;

            if (isSky)
            {
                float3 sky;
                float3 sunTransmittance;
                if (outside)
                {
                    float3 marchLight;
                    MarchAtmosphere(localDir, marchLight, sunTransmittance);
                    sky = marchLight * _SunIlluminance;
                }
                else
                {
                    sky = SampleSkyView(localDir).rgb * _SunIlluminance;
                    sunTransmittance = AtmSunTransmittance(_GroundRadius + _CameraAltitudeKm, _SunCos);
                }

                // Sun disk: the sun's illuminance spread over its solid angle, dimmed by the air in between.
                float angle = acos(clamp(dot(viewDir, _SunDirection.xyz), -1.0, 1.0));
                float disk = 1.0 - smoothstep(_SunAngularRadius * 0.8, _SunAngularRadius, angle);
                float3 sunRadiance = sunTransmittance * _SunIlluminance / (PI * _SunAngularRadius * _SunAngularRadius);
                float3 color = sky + min(disk * sunRadiance, 50000.0);

                if (_ApplyToneCurve > 0.5) color = 1.0 - exp(-color * _SkyExposure * _ExposureScale);

                // Stars fade out as the sky gets bright.
                float skyBrightness = dot(sky, float3(0.2126, 0.7152, 0.0722));
                float starAlpha = 1.0 - saturate(skyBrightness / max(_StarThreshold, 1e-6));
                color += StarField(viewDir) * starAlpha * _StarIntensity;
                return float4(color, 1.0);
            }

            float3 worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
            float meshDistanceM = length(worldPos - _WorldSpaceCameraPos);

            // The planet pass writes depth just inside the far plane, so a pixel whose depth is not nearer than that is the planet.
            // Compared as depth values (with a small tolerance for the depth texture's precision), not as distances.
            float planetKm = AtmPlanetHitKm(viewDir.y);
            float planetDepth = AtmPlanetDepthValue(viewDir, max(planetKm, 0.0));
            #if UNITY_REVERSED_Z
                bool notNearer = rawDepth <= planetDepth + 5e-5;
            #else
                bool notNearer = rawDepth >= planetDepth - 5e-5;
            #endif
            bool isPlanet = planetKm > 0.0 && notNearer;

            if (isPlanet)
            {
                float3 light;
                float3 transmittance;
                if (outside)
                {
                    MarchAtmosphere(localDir, light, transmittance);
                }
                else
                {
                    float4 table = SampleSkyView(localDir);
                    light = table.rgb;
                    transmittance = table.aaa;
                }
                return float4((sceneColor * transmittance + light * _SunIlluminance) * _ExposureScale, 1.0);
            }

            // Ordinary scene geometry. The haze tables are built for a camera inside the atmosphere, so skip them outside.
            if (outside) return float4(sceneColor * _ExposureScale, 1.0);

            float4 aerialPerspective = SampleAerialPerspective(uv, meshDistanceM * 0.001);
            float3 result = sceneColor * aerialPerspective.a + aerialPerspective.rgb * _SunIlluminance;
            return float4(result * _ExposureScale, 1.0);
        }

        float4 CopyFragment(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            return SAMPLE_TEXTURE2D(_BlitTexture, sampler_PointClamp, input.texcoord);
        }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off

        Pass
        {
            Name "Composite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeFragment
            ENDHLSL
        }

        Pass
        {
            Name "Copy"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CopyFragment
            ENDHLSL
        }
    }
}
