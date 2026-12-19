#ifndef VAMPIRE_TOON_LIGHT_INCLUDED
#define VAMPIRE_TOON_LIGHT_INCLUDED

// Toon trial #205 (docs/areas/art-assets.md). Set by Toon.cs: _ToonShade 0 keeps URP Lit as it was,
// _ToonContrast 1 trades ambient for direct light to preview a relit stage.
float _ToonShade;
float _ToonContrast;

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

half3 ToonLight(InputData inputData, half occlusion)
{
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData.normalizedScreenSpaceUV, occlusion);
    uint meshRenderingLayers = GetMeshRenderingLayer();
    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

    half3 direct = 0;
#ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
#endif
        direct += ToonSun(mainLight, inputData.normalWS);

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
            direct += ToonSun(light, inputData.normalWS);
    }
#endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
#ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
#endif
            direct += ToonLamp(light, inputData.normalWS);
    LIGHT_LOOP_END
#endif

    return inputData.bakedGI * aoFactor.indirectAmbientOcclusion * (1 - 0.4 * _ToonContrast) + direct * (1 + _ToonContrast);
}

// Same signature as UniversalFragmentPBR, so a copied URP pass can be pointed here with one #define.
half4 ToonFragmentPBR(InputData inputData, half3 albedo, half metallic, half3 specular, half smoothness, half occlusion, half3 emission, half alpha)
{
    if (_ToonShade < 0.5) return UniversalFragmentPBR(inputData, albedo, metallic, specular, smoothness, occlusion, emission, alpha);
    return half4(albedo * ToonLight(inputData, occlusion) + emission, alpha);
}

#endif
