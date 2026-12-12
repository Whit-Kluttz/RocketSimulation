// Draws the planet surface: an analytic ray-sphere hit, shaded with an Earth texture (or a procedural Earth),
// sun lighting dimmed by the transmittance table, and written to depth so the atmosphere pass can see it.
// The planet center is always straight below the camera (camera-relative), so no huge meshes or coordinates are used.
// Used by PlanetRendererFeature. Run before opaque objects so local geometry draws on top of the planet.
Shader "Atmosphere/Planet"
{
    Properties
    {
        _EarthTex ("Earth texture (equirectangular, optional)", 2D) = "gray" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite On ZTest Always Cull Off

        Pass
        {
            Name "Planet"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AtmosphereCommon.hlsl"

            TEXTURE2D(_EarthTex);

            float4 _SunDirection;        // world space, toward the sun
            float _PlanetSunScale;       // sun light intensity, so the planet matches URP-lit objects
            float _PlanetAmbient;
            float4 _LocalGroundColor;    // surface color at blend = 0, so it matches the local ground mesh
            float _PlanetBlend;          // 0 = local ground color, 1 = Earth
            float _UseEarthTex;
            float4 _EarthEast;           // planet-fixed axes of the launch site's local frame (+X east, +Y up, +Z north)
            float4 _EarthUp;
            float4 _EarthNorth;
            float4 _CameraOffsetKm;      // xy = camera horizontal offset from the launch site (east, north), km

            struct PlanetVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 texcoord : TEXCOORD0;
            };

            PlanetVaryings Vert(uint vertexID : SV_VertexID)
            {
                PlanetVaryings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                output.texcoord = GetFullScreenTriangleTexCoord(vertexID);
                return output;
            }

            float Hash31(float3 cell)
            {
                return AtmHash33(cell).x;
            }

            float ValueNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash31(i);
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            float Fbm(float3 p)
            {
                float sum = 0.0;
                float amplitude = 0.5;
                for (int i = 0; i < 5; i++)
                {
                    sum += amplitude * ValueNoise(p);
                    p *= 2.03;
                    amplitude *= 0.5;
                }
                return sum;
            }

            // A stylized stand-in for an Earth texture: ocean, land and polar ice from noise on the sphere.
            float3 ProceduralEarth(float3 e, float latitude)
            {
                float landNoise = Fbm(e * 2.2 + 7.0);
                float shore = smoothstep(0.50, 0.54, landNoise);
                float3 ocean = float3(0.02, 0.09, 0.25);
                float vegetation = Fbm(e * 6.0 + 19.0);
                float3 land = lerp(float3(0.14, 0.28, 0.09), float3(0.45, 0.37, 0.22), smoothstep(0.35, 0.65, vegetation));
                float3 color = lerp(ocean, land, shore);
                float ice = smoothstep(1.15, 1.30, abs(latitude));
                return lerp(color, float3(0.9, 0.93, 0.97), ice);
            }

            void Frag(PlanetVaryings input, out float4 color : SV_Target, out float depth : SV_Depth)
            {
                float2 uv = input.texcoord;
                float3 viewDir = AtmViewDirection(uv);

                float hitKm = AtmPlanetHitKm(viewDir.y);
                if (hitKm < 0.0) discard;

                float R = _GroundRadius;
                float3 hitRelative = float3(viewDir.x * hitKm, (R + _PlanetCameraHeightKm) + viewDir.y * hitKm, viewDir.z * hitKm);
                float3 normal = normalize(hitRelative);

                // Where on the planet this is: first-order shift by how far the camera is from the launch site.
                float3 nShifted = normalize(normal + float3(_CameraOffsetKm.x, 0.0, _CameraOffsetKm.y) / R);
                float3 e = _EarthEast.xyz * nShifted.x + _EarthUp.xyz * nShifted.y + _EarthNorth.xyz * nShifted.z;
                float latitude = asin(clamp(e.z, -1.0, 1.0));
                float longitude = atan2(e.y, e.x);

                float3 earth;
                if (_UseEarthTex > 0.5)
                {
                    float2 texUV = float2(longitude / (2.0 * PI) + 0.5, latitude / PI + 0.5);
                    earth = SAMPLE_TEXTURE2D_LOD(_EarthTex, sampler_LinearRepeat, texUV, 0).rgb;
                }
                else
                {
                    earth = ProceduralEarth(e, latitude);
                }
                float3 albedo = lerp(_LocalGroundColor.rgb, earth, _PlanetBlend);

                float cosSun = dot(normal, _SunDirection.xyz);
                float3 sunLight = cosSun > 0.0 ? AtmTransmittanceToTop(R, cosSun) * cosSun * _PlanetSunScale : float3(0.0, 0.0, 0.0);
                float ambient = _PlanetAmbient * saturate(0.5 + 0.5 * cosSun);
                color = float4(albedo * (sunLight + ambient), 1.0);

                // Depth: the planet is far beyond the camera's far plane, so it is placed just inside it.
                // The composite pass recomputes the same value to recognize planet pixels.
                depth = AtmPlanetDepthValue(viewDir, hitKm);
            }
            ENDHLSL
        }
    }
}
