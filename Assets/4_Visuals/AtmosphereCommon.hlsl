// Shared by Atmosphere/Composite and Atmosphere/Planet. Include after URP's Core.hlsl.
// Units: kilometers for atmosphere distances.
#ifndef ATMOSPHERE_COMMON_INCLUDED
#define ATMOSPHERE_COMMON_INCLUDED

TEXTURE2D(_TransmittanceLut);
float4 _TransmittanceSize;      // xy = width, height
float _GroundRadius;
float _TopRadius;
float _PlanetCameraHeightKm;    // camera height above the planet surface sphere (km). Planet center is straight below the camera.

float AtmTexCoordFromUnitRange(float x, float size)
{
    return 0.5 / size + x * (1.0 - 1.0 / size);
}

// Transmittance from radius r (km), direction with zenith cosine mu, out to the top of the atmosphere. Only valid for rays that do not hit the ground.
float3 AtmTransmittanceToTop(float r, float mu)
{
    r = clamp(r, _GroundRadius, _TopRadius);
    mu = clamp(mu, -1.0, 1.0);

    float horizonDist = sqrt(_TopRadius * _TopRadius - _GroundRadius * _GroundRadius);
    float rho = sqrt(max(r * r - _GroundRadius * _GroundRadius, 0.0));
    float d = max(0.0, -r * mu + sqrt(max(r * r * mu * mu - r * r + _TopRadius * _TopRadius, 0.0)));
    float dMin = _TopRadius - r;
    float dMax = rho + horizonDist;

    float xMu = saturate((d - dMin) / max(dMax - dMin, 1e-6));
    float xR = saturate(rho / horizonDist);
    float2 uv = float2(AtmTexCoordFromUnitRange(xMu, _TransmittanceSize.x),
                       AtmTexCoordFromUnitRange(xR, _TransmittanceSize.y));
    return SAMPLE_TEXTURE2D_LOD(_TransmittanceLut, sampler_LinearClamp, uv, 0).rgb;
}

// Transmittance toward the sun, or zero if the planet blocks it.
float3 AtmSunTransmittance(float r, float mu)
{
    float disc = r * r * mu * mu - (r - _GroundRadius) * (r + _GroundRadius);
    if (mu < 0.0 && disc >= 0.0) return float3(0.0, 0.0, 0.0);
    return AtmTransmittanceToTop(r, mu);
}

// Distance (km) from the camera to the planet surface along a view ray whose vertical component is dirY, or -1 for a miss.
// The camera sits at (0, R + h, 0) relative to the planet center. Written to avoid subtracting two huge numbers.
float AtmPlanetHitKm(float dirY)
{
    float R = _GroundRadius;
    float h = max(_PlanetCameraHeightKm, 1e-5);
    float b = (R + h) * dirY;
    float c = h * (2.0 * R + h);
    float disc = b * b - c;
    if (disc < 0.0 || b >= 0.0) return -1.0;
    return -b - sqrt(disc);
}

// World-space view direction for a screen position, built from the projection and the view rotation only.
// Subtracting the camera position from a world position would lose almost all precision at high altitude
// (float32 resolves only ~3 cm at 300 km), which shows up as rows of identical directions.
float3 AtmViewDirection(float2 uv)
{
    float4 clip = ComputeClipSpacePosition(uv, UNITY_NEAR_CLIP_VALUE);
    float4 viewPosition = mul(UNITY_MATRIX_I_P, clip);
    float3 viewDirection = normalize(viewPosition.xyz / viewPosition.w);
    return normalize(mul((float3x3)UNITY_MATRIX_I_V, viewDirection));
}

// Integer hash (PCG3D) of a lattice cell, three independent values in [0, 1]. Used for stars and planet noise,
// where cheap fract-based hashes showed visible line patterns.
float3 AtmHash33(float3 cell)
{
    uint3 v = uint3(int3(cell));
    v = v * 1664525u + 1013904223u;
    v.x += v.y * v.z;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    return float3(v) * (1.0 / 4294967295.0);
}

// The depth value the planet pass writes for a view ray that hits the planet at planetKm. The planet is far beyond the
// camera's far plane, so it is placed just inside it. Both shaders use this, so the composite can compare exact values.
float AtmPlanetDepthValue(float3 viewDir, float planetKm)
{
    float distanceM = min(planetKm * 1000.0, _ProjectionParams.z * 0.98);
    float3 positionWS = _WorldSpaceCameraPos + viewDir * distanceM;
    float4 clip = mul(UNITY_MATRIX_VP, float4(positionWS, 1.0));
    return clip.z / clip.w;
}

#endif
