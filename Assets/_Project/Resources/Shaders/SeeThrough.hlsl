#ifndef VAMPIRE_SEE_THROUGH_INCLUDED
#define VAMPIRE_SEE_THROUGH_INCLUDED

// Set by SeeThrough.cs each frame. Points: xy viewport, z eye depth, w hole radius as a fraction of screen height.
#define SEE_THROUGH_MAX 64
float4 _SeeThroughPoints[SEE_THROUGH_MAX];
float _SeeThroughCount;
// Tile mode: xy = board min xz, zw = board max xz (world), _SeeThroughFloor = board floor height; zero size = off.
float4 _SeeThroughBoard;
float _SeeThroughFloor;

// docs/art/see-through.md 2: only what stands in front of the focus opens, so a wall behind a unit stays whole.
half SeeThroughHole(float4 f, float2 uv, float eye)
{
    if (eye > f.z - 0.5) return 0;
    float2 d = uv - f.xy;
    d.x *= _ScreenParams.x / _ScreenParams.y;
    return 1 - smoothstep(f.w * 0.55, f.w, length(d));
}

// docs/art/see-through.md 2-3: open whatever stands between the camera and a board tile.
half SeeThroughBoardHole(float2 uv, float deviceDepth)
{
    if (_SeeThroughBoard.z <= _SeeThroughBoard.x) return 0;
    float3 p = ComputeWorldSpacePosition(uv, deviceDepth, UNITY_MATRIX_I_VP);
    float3 cam = _WorldSpaceCameraPos;
    if (p.y < _SeeThroughFloor + 0.3 || cam.y <= p.y) return 0;
    float2 g = cam.xz + (p.xz - cam.xz) * ((cam.y - _SeeThroughFloor) / (cam.y - p.y));
    float2 inside = min(g - _SeeThroughBoard.xy, _SeeThroughBoard.zw - g);
    return smoothstep(0, 0.8, min(inside.x, inside.y));
}

half SeeThroughHoleAt(float2 uv, float deviceDepth)
{
    float eye = LinearEyeDepth(deviceDepth, _ZBufferParams);
    half hole = SeeThroughBoardHole(uv, deviceDepth);
    for (int i = 0; i < (int)_SeeThroughCount; i++) hole = max(hole, SeeThroughHole(_SeeThroughPoints[i], uv, eye));
    return hole;
}

// Unit twins (_SEE_THROUGH_OFF) only borrow the toon light; units never open.
void SeeThroughClip(float4 positionCS)
{
#if !defined(_SEE_THROUGH_OFF)
    half hole = SeeThroughHoleAt(GetNormalizedScreenSpaceUV(positionCS), positionCS.z);
    const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    uint2 q = uint2(positionCS.xy) % 4;
    clip((bayer[q.y * 4 + q.x] + 0.5) / 16 - hole);
#endif
}

#if defined(UNIVERSAL_FORWARD_LIT_PASS_INCLUDED)
// Toon trial #205 (docs/areas/art-assets.md). Set by Toon.cs; 0 keeps URP Lit as it was.
float _ToonShade;

// Directional lights: shadow, half-lit, lit by how the face turns to the light.
half3 ToonSun(Light light, half3 normalWS)
{
    half f = saturate(dot(normalWS, light.direction)) * light.shadowAttenuation;
    return light.color * ((smoothstep(0.05, 0.12, f) + smoothstep(0.45, 0.52, f)) * 0.5);
}

// Point and spot lights: the received brightness in thirds, so a light pool reads as hard rings.
half3 ToonLamp(Light light, half3 normalWS)
{
    half3 c = light.color * (saturate(dot(normalWS, light.direction)) * light.distanceAttenuation * light.shadowAttenuation);
    half l = max(c.r, max(c.g, c.b));
    half x = l * 3;
    return l > 1e-4 ? c * ((floor(x) + smoothstep(0.4, 0.6, frac(x))) / 3 / l) : 0;
}

half4 ToonFragment(Varyings input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    SurfaceData surfaceData;
    InitializeStandardLitSurfaceData(input.uv, surfaceData);
    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif
    InitializeBakedGIData(input, inputData);

    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData);
    uint meshRenderingLayers = GetMeshRenderingLayer();
    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    half3 lit = inputData.bakedGI * aoFactor.indirectAmbientOcclusion;
#ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
#endif
        lit += ToonSun(mainLight, inputData.normalWS);

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
#if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
#ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
#endif
            lit += ToonSun(light, inputData.normalWS);
    }
#endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
#ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
#endif
            lit += ToonLamp(light, inputData.normalWS);
    LIGHT_LOOP_END
#endif

    half3 color = MixFog(surfaceData.albedo * lit + surfaceData.emission, inputData.fogCoord);
    return half4(color, OutputAlpha(surfaceData.alpha, IsSurfaceTypeTransparent(_Surface)));
}

void SeeThroughForward(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    SeeThroughClip(input.positionCS);
    if (_ToonShade > 0.5)
    {
        outColor = ToonFragment(input);
#ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
#endif
        return;
    }
    LitPassFragment(input, outColor
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#elif defined(UNIVERSAL_LIT_GBUFFER_PASS_INCLUDED)
GBufferFragOutput SeeThroughGBuffer(Varyings input)
{
    SeeThroughClip(input.positionCS);
    return LitGBufferPassFragment(input);
}
#elif defined(UNIVERSAL_FORWARD_LIT_DEPTH_NORMALS_PASS_INCLUDED)
void SeeThroughDepthNormals(Varyings input, out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    SeeThroughClip(input.positionCS);
    DepthNormalsFragment(input, outNormalWS
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#elif defined(UNIVERSAL_DEPTH_ONLY_PASS_INCLUDED)
half SeeThroughDepthOnly(Varyings input) : SV_TARGET
{
    SeeThroughClip(input.positionCS);
    return DepthOnlyFragment(input);
}
#endif

#endif
