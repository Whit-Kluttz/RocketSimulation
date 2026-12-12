// Step 8: draws the atmosphere over the camera image (URP, used by AtmosphereRendererFeature).
//   Pass 0 "Composite": for sky pixels, replaces them with the sky-view table plus the sun disk.
//                       For everything else, applies aerial perspective (haze) using the scene depth.
//   Pass 1 "Copy":      plain copy, used to write the result back to the camera color.
// All tables hold values for a sun illuminance of 1, so the sun brightness is applied here.
// Units: kilometers for atmosphere distances, meters for scene distances (converted below).
Shader "Atmosphere/Composite"
{
    Properties
    {
        _SkyViewLut ("Sky-view table", 2D) = "black" {}
        _AerialPerspectiveLut ("Aerial perspective volume", 3D) = "black" {}
        _TransmittanceLut ("Transmittance table", 2D) = "white" {}
    }

    HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // Blit.hlsl provides the vertex shader (Vert), Attributes, Varyings and _BlitTexture.
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D(_SkyViewLut);
        TEXTURE3D(_AerialPerspectiveLut);
        TEXTURE2D(_TransmittanceLut);

        float4 _SkyViewSize;          // xy = width, height
        float4 _TransmittanceSize;    // xy = width, height
        float _AerialSize;
        float _AerialDepthKm;

        float _GroundRadius;
        float _TopRadius;
        float _CameraAltitudeKm;
        float _SunCos;                // cosine of the sun's zenith angle at the camera
        float4 _SunDirection;         // world space, toward the sun
        float4 _AtmosphereAxisX;      // local frame axes in world space (see AtmosphereCameraLuts)
        float4 _AtmosphereAxisZ;

        float _SunIlluminance;
        float _SkyExposure;
        float _ApplyToneCurve;
        float _SunAngularRadius;

        float _DebugView;             // 0 off, 1 sky-view table, 2 aerial light, 3 aerial transmittance
        float _DebugScale;
        float _DebugDepth;

        float TexCoordFromUnitRange(float x, float size)
        {
            return 0.5 / size + x * (1.0 - 1.0 / size);
        }

        // Light that survives from the camera to the sun, using the step 4 table. Zero if the planet blocks the sun.
        float3 SunTransmittanceAtCamera()
        {
            float r = _GroundRadius + _CameraAltitudeKm;
            float mu = _SunCos;

            float disc = r * r * mu * mu - (r - _GroundRadius) * (r + _GroundRadius);
            if (mu < 0.0 && disc >= 0.0) return float3(0.0, 0.0, 0.0);

            float horizonDist = sqrt(_TopRadius * _TopRadius - _GroundRadius * _GroundRadius);
            float rho = sqrt(max(r * r - _GroundRadius * _GroundRadius, 0.0));
            float d = max(0.0, -r * mu + sqrt(max(r * r * mu * mu - r * r + _TopRadius * _TopRadius, 0.0)));
            float dMin = _TopRadius - r;
            float dMax = rho + horizonDist;

            float xMu = saturate((d - dMin) / max(dMax - dMin, 1e-6));
            float xR = saturate(rho / horizonDist);
            float2 uv = float2(TexCoordFromUnitRange(xMu, _TransmittanceSize.x),
                               TexCoordFromUnitRange(xR, _TransmittanceSize.y));
            return SAMPLE_TEXTURE2D_LOD(_TransmittanceLut, sampler_LinearClamp, uv, 0).rgb;
        }

        // Sky color for a direction given in the local frame (+Y up, sun on the +X side).
        // Matches the layout written by the sky-view kernel.
        float3 SampleSkyView(float3 localDir)
        {
            float latitude = asin(clamp(localDir.y, -1.0, 1.0));
            float longitude = atan2(localDir.z, localDir.x);          // -pi to pi
            float u = frac(longitude / (2.0 * PI));                   // 0 to 1, wraps
            float vUnit = 0.5 + 0.5 * sign(latitude) * sqrt(abs(latitude) / (PI * 0.5));
            float2 uv = float2(u, TexCoordFromUnitRange(vUnit, _SkyViewSize.y));
            return SAMPLE_TEXTURE2D_LOD(_SkyViewLut, sampler_LinearRepeat, uv, 0).rgb;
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

            // World-space direction of this pixel's view ray.
            float3 nearPoint = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
            float3 viewDir = normalize(nearPoint - _WorldSpaceCameraPos);

            if (isSky)
            {
                float3 localDir = float3(dot(viewDir, _AtmosphereAxisX.xyz), viewDir.y, dot(viewDir, _AtmosphereAxisZ.xyz));
                float3 sky = SampleSkyView(localDir) * _SunIlluminance;

                // Sun disk: the sun's illuminance spread over its solid angle, dimmed by the air in between.
                float angle = acos(clamp(dot(viewDir, _SunDirection.xyz), -1.0, 1.0));
                float disk = 1.0 - smoothstep(_SunAngularRadius * 0.8, _SunAngularRadius, angle);
                float3 sunRadiance = SunTransmittanceAtCamera() * _SunIlluminance / (PI * _SunAngularRadius * _SunAngularRadius);
                float3 color = sky + min(disk * sunRadiance, 50000.0);

                if (_ApplyToneCurve > 0.5) color = 1.0 - exp(-color * _SkyExposure);
                return float4(color, 1.0);
            }

            float3 worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
            float distanceKm = length(worldPos - _WorldSpaceCameraPos) * 0.001;
            float4 aerialPerspective = SampleAerialPerspective(uv, distanceKm);

            float3 result = sceneColor * aerialPerspective.a + aerialPerspective.rgb * _SunIlluminance;
            return float4(result, 1.0);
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
