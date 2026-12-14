#ifndef DOLLFIGHT_ARENA_LIGHTING
#define DOLLFIGHT_ARENA_LIGHTING

#include "Lighting.cginc"

float3 _DuelShadowColor;

// The sets use custom ForwardBase passes. Match the fighters' three ambient
// colours without adding another draw for every fixture in the arena.
half3 ArenaAmbient(half up)
{
    half3 horizon = unity_AmbientEquator.rgb;
    half3 light = horizon + saturate(up) * (unity_AmbientSky.rgb - horizon)
                           + saturate(-up) * (unity_AmbientGround.rgb - horizon);
    return .07h + 1.18h * light;
}

// All five presets use exponential squared fog. Hold the first four metres
// clear so hands, feet and their contact shadows stay sharp in the main view.
half3 ArenaFog(half3 color, float distanceToEye)
{
    float depth = max(0, distanceToEye - 4) * unity_FogParams.x;
    return lerp(color, unity_FogColor.rgb, .66 * (1 - exp2(-depth * depth)));
}

#endif
