Shader "DollFight/Fighter Rim"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0,1)) = 0.18
        _Metallic ("Metallic", Range(0,1)) = 0
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "white" {}
        _GlossMapScale ("Smoothness scale", Range(0,1)) = 1
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _EmissionMap ("Authored emission", 2D) = "white" {}
        _EmissionColor ("Authored emission colour", Color) = (0,0,0,0)
        _RampCenter ("Cel transition", Range(0,1)) = .53
        _RampSoftness ("Cel feather", Range(.01,.5)) = .14
        _ShadowWeight ("Cast shadow weight", Range(0,1)) = .55
        _SssStrength ("Warm terminator", Range(0,.4)) = .13
        _FaceNormalBlend ("Face smoothing", Range(0,1)) = 0
        _FaceForward ("Face forward", Vector) = (0,0,1,0)
        [NoScaleOffset] _RegionMap ("Face / hair / iris / glint or stocking", 2D) = "black" {}
        [HideInInspector] _HasRegions ("Use UV region data", Float) = 0
        _EyeGlint ("Iris reflections", Range(0,2)) = 0
        _StockingTint ("Stocking dye (A smooths albedo)", Color) = (1,1,1,0)
        _InkWidth ("Outline pixels at 1080p", Range(0,2)) = 1.1
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _RimColor ("Rim colour", Color) = (.88,.95,1,1)
        _RimPower ("Rim falloff", Range(0.5,8)) = 3.6
        _RimStrength ("Rim strength", Range(0,3)) = 0.9
        _RimCrisp ("Cel rim sharpness", Range(0,1)) = 0
        _HairSpec ("Anisotropic hair sheen", Range(0,1)) = 0
        _CavityStrength ("Curvature cavity AO", Range(0,1)) = 0
        _AuraPulse ("Power aura pulse", Range(0,1.5)) = 0
        _AuraColor ("Power aura colour", Color) = (1,0.8,0.4,1)
        _HitFlash ("Hit flash", Range(0,1.4)) = 0
        _HitColor ("Hit colour", Color) = (1,1,1,1)
        _HitPoint ("World contact position", Vector) = (0,0,0,0)
        [HideInInspector] _ScanProbeAtlas ("Scan light probes", 2D) = "black" {}
        [HideInInspector] _ScanProbeV ("Fighter probe row", Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull [_Cull]
        LOD 250
        CGPROGRAM
        #pragma surface surf AnimeCel fullforwardshadows addshadow exclude_path:deferred
        #pragma target 3.0
        #pragma multi_compile_local _ _NORMALMAP
        #pragma multi_compile_local _ _EMISSION
        #pragma multi_compile_local _ _METALLICGLOSSMAP
        #pragma multi_compile_local _ DOLLFIGHT_SCAN_PROBE
        #include "UnityPBSLighting.cginc"
        sampler2D _MainTex, _BumpMap, _EmissionMap, _MetallicGlossMap, _RegionMap;
        half _HasRegions, _EyeGlint;
        half _Glossiness, _Metallic, _GlossMapScale, _BumpScale, _RimPower, _RimStrength, _HitFlash;
        half _RimCrisp, _HairSpec, _CavityStrength, _AuraPulse;
        fixed4 _Color, _RimColor, _EmissionColor, _HitColor, _AuraColor, _StockingTint;
        float4 _HitPoint, _DuelRimDir, _FaceForward;
        half3 _DuelShadowColor;
        half _RampCenter, _RampSoftness, _ShadowWeight, _SssStrength, _FaceNormalBlend, _Cutoff;
        #if defined(DOLLFIGHT_SCAN_PROBE)
        sampler2D_float _ScanProbeAtlas;
        float _ScanProbeV;
        half4 ScanIrradiance(float3 worldNormal)
        {
            float4 n = float4(normalize(worldNormal), 1);
            float4 r = tex2Dlod(_ScanProbeAtlas, float4(.125, _ScanProbeV, 0, 0));
            float4 g = tex2Dlod(_ScanProbeAtlas, float4(.375, _ScanProbeV, 0, 0));
            float4 b = tex2Dlod(_ScanProbeAtlas, float4(.625, _ScanProbeV, 0, 0));
            half weight = tex2Dlod(_ScanProbeAtlas, float4(.875, _ScanProbeV, 0, 0)).a;
            return half4(max(0, float3(dot(r, n), dot(g, n), dot(b, n))), weight);
        }
        #endif

        struct SurfaceOutputFighter
        {
            half3 Albedo;
            half3 Normal;
            half3 Emission;
            half Metallic;
            half Smoothness;
            half Occlusion;
            half Alpha;
            half2 faceHair;
            half stocking;
        };

        inline void LightingAnimeCel_GI(SurfaceOutputFighter s, UnityGIInput data, inout UnityGI gi)
        {
            gi = UnityGlobalIllumination(data, s.Occlusion, s.Normal);
            #if defined(DOLLFIGHT_SCAN_PROBE)
            half4 probe = ScanIrradiance(s.Normal);
            gi.indirect.diffuse = lerp(gi.indirect.diffuse, probe.rgb * s.Occlusion, probe.a);
            #endif
        }
        inline half4 LightingAnimeCel(SurfaceOutputFighter s, half3 viewDir, UnityGI gi)
        {
            half3 N = normalize(s.Normal);
            half3 L = gi.light.dir;
            half halfLambert = dot(N,L)*.5+.5;
            // Unity folds both shadow and distance attenuation into gi.light.color.
            half source = max(max(_LightColor0.r,_LightColor0.g),_LightColor0.b);
            half shadow = saturate(max(max(gi.light.color.r,gi.light.color.g),gi.light.color.b)/max(source,.0001));
            half att = lerp(1.0,shadow,lerp(_ShadowWeight,.30,s.faceHair.x));
            half bandInput = halfLambert*att;
            half feather = lerp(_RampSoftness,.24,s.faceHair.x);
            feather = lerp(feather, .38, s.stocking);
            half litBand = smoothstep(_RampCenter-feather,_RampCenter+feather,bandInput);
            // Retain a continuous gradient across the lit side of the fabric.
            litBand *= lerp(1, .78 + .22 * saturate(dot(N,L)), s.stocking);
            half3 diffuseColor = lerp(s.Albedo*_DuelShadowColor,s.Albedo,litBand);
            half distanceToBand = (bandInput-_RampCenter)/.11;
            half sssMask = exp(-distanceToBand*distanceToBand)*_SssStrength;
            half3 warm = s.Albedo*half3(1,.42,.34)*sssMask;
            half3 H = normalize(viewDir+L+half3(0,0,.00001));
            half ndh = saturate(dot(N,H));
            half spec = pow(ndh,lerp(24,112,s.Smoothness));
            half3 glint = spec*lerp(half3(.024,.024,.024),s.Albedo,s.Metallic)*(.3+s.Smoothness);
            if (s.stocking > .001)
            {
                // Soft reflected light across the weave, with a narrower satin highlight.
                half sheen = (.012 * pow(ndh, 12) + .008 * pow(ndh, 48)) * (1 + 7 * s.Albedo.g);
                glint = lerp(glint, sheen * smoothstep(0, .55, dot(N,L)), s.stocking);
            }
            half hairSpec = _HairSpec * s.faceHair.y;
            if (hairSpec > .001)
            {
                // Dual-band shifted anisotropic angel-ring sheen along vertical hair flow.
                half3 flowAxis = normalize(cross(N, cross(half3(0,1,0), N)) + half3(0,1e-4,0));
                half tDotH1 = dot(flowAxis, normalize(H + N * .14));
                half tDotH2 = dot(flowAxis, normalize(H - N * .08));
                half sinTH1 = sqrt(max(0, 1 - tDotH1 * tDotH1));
                half sinTH2 = sqrt(max(0, 1 - tDotH2 * tDotH2));
                half halo1 = smoothstep(.72, .99, pow(sinTH1, 42));
                half halo2 = smoothstep(.65, .98, pow(sinTH2, 24)) * .45;
                glint += (s.Albedo * .65 + half3(.38,.40,.45)) * ((halo1 + halo2) * hairSpec * litBand * .46);
            }
            #ifdef UNITY_PASS_FORWARDADD
            return half4(((diffuseColor+warm)*saturate(dot(N,L))*.24+glint)*gi.light.color,0);
            #else
            half3 direct = (diffuseColor*(.26+.56*litBand)+warm)*_LightColor0.rgb*att;
            return half4(direct+glint*gi.light.color+s.Albedo*gi.indirect.diffuse*.58,s.Alpha);
            #endif
        }

        struct Input { float2 uv_MainTex; float3 viewDir; float3 worldPos; float3 worldNormal; INTERNAL_DATA };
        void surf(Input IN, inout SurfaceOutputFighter o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            clip(c.a-_Cutoff);
            // A separate VRM material can represent an entire region. The two FBX
            // characters instead use one atlas each, sampled with the same UVs as albedo.
            half4 region = half4(step(.001,_FaceNormalBlend), step(.001,_HairSpec), step(.001,_EyeGlint), 0);
            o.stocking = 0;
            if (_HasRegions > .5)
            {
                region = tex2D(_RegionMap, IN.uv_MainTex);
                // Catchlights are bounded by iris coverage even after mip filtering.
                o.stocking = smoothstep(.18, .82, region.a - region.b);
                region.a = min(region.a, region.b);
            }
            else if (_StockingTint.a > .001)
            {
                // On Darkness the two leg islands occupy the lower outer strips.
                // The insteps share the centre with the much lighter hands and neck.
                half legs = step(.263, abs(IN.uv_MainTex.x - .5));
                half insteps = 1 - smoothstep(.2, .35, c.g);
                o.stocking = step(IN.uv_MainTex.y, .51) * max(legs, insteps);
                region.r *= 1 - o.stocking;
            }
            // Limit baked sparkles (especially on the VRM without mipmaps), then
            // blend towards each fabric's own colour. Coverage stays untouched.
            half3 dye = _StockingTint.rgb;
            half3 weave = lerp(min(c.rgb, dye * 2), dye, _StockingTint.a);
            c.rgb = lerp(c.rgb, weave, o.stocking);
            half lum = dot(c.rgb, half3(.2126, .7152, .0722));
            o.faceHair = region.rg;
            o.Albedo = c.rgb;
            o.Occlusion = 1;
            #ifdef _NORMALMAP
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale * (1 - .85 * o.stocking));
            #else
            // Writing o.Normal in every variant keeps IN.viewDir in tangent space
            // and prevents normal-less materials from evaluating rim against (0,0,0).
            o.Normal = half3(0, 0, 1);
            #endif
            #ifdef _EMISSION
            half3 authoredEmission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
            #else
            half3 authoredEmission = 0;
            #endif
            half3 target = normalize(_FaceForward.xyz+half3(0,.48,0));
            half3 targetTS = half3(dot(target,WorldNormalVector(IN,half3(1,0,0))),
                dot(target,WorldNormalVector(IN,half3(0,1,0))),dot(target,WorldNormalVector(IN,half3(0,0,1))));
            o.Normal = normalize(lerp(o.Normal,targetTS,_FaceNormalBlend * region.r));
            half3 viewDir = normalize(IN.viewDir + half3(0, 0, 1e-5));
            half fresnel = saturate(1 - saturate(dot(viewDir, o.Normal)));
            half3 normalWS = normalize(WorldNormalVector(IN, o.Normal));
            if (_CavityStrength > .001)
            {
                float curvature = length(ddx(normalWS)) + length(ddy(normalWS));
                half hemiAO = saturate(normalWS.y * .28 + .78);
                half foldAO = 1.0 - saturate(curvature * 1.15) * .45;
                o.Occlusion = lerp(1.0, hemiAO * foldAO, lerp(_CavityStrength,.05,region.r));
            }
            half backMask = saturate(dot(normalWS, _DuelRimDir.xyz) * .65 + .35);
            half3 rimLight = _RimColor.rgb * backMask * saturate(normalWS.y * .5 + .5);
            #if defined(DOLLFIGHT_SCAN_PROBE)
            half4 edgeProbe = ScanIrradiance(normalWS);
            rimLight = lerp(rimLight, edgeProbe.rgb, edgeProbe.a);
            #endif
            half softRim = pow(fresnel, _RimPower);
            half crispRim = smoothstep(.56, .79, fresnel) * (.35 + .65 * backMask);
            half rim = lerp(softRim, max(softRim * .45, crispRim), _RimCrisp);
            rim = lerp(rim, .42 * softRim, o.stocking);
            half auraRim = _AuraPulse * smoothstep(.42, .84, fresnel) * (1 - .55 * region.r);
            // Small iris catchlights survive the hat shadow without making the sclera glow.
            half3 toEye = normalize(_WorldSpaceCameraPos.xyz - IN.worldPos);
            half3 softbox = normalize(toEye + half3(-.22,.34,.05));
            half reflection = pow(saturate(dot(softbox,normalWS)), 68);
            half3 eyeLight = _EyeGlint * (region.b * (c.rgb * .28 + reflection * .34) +
                half3(.94,.985,1) * region.a * (1.75 + .65 * reflection));
            float3 offset = IN.worldPos - _HitPoint.xyz;
            half contact = saturate(1.0 - dot(offset, offset) / (.46 * .46));
            half hit = _HitFlash * contact * contact;
            half hotCore = _HitFlash * pow(contact, 5.0) * .85;
            o.Emission = authoredEmission + eyeLight + rimLight * (rim * _RimStrength * .68)
                + _AuraColor.rgb * (auraRim * .88)
                + _HitColor.rgb * (hit * (1.25 + .55 * lum))
                + half3(1, .98, .94) * hotCore;
            o.Albedo = lerp(o.Albedo, _HitColor.rgb, hit * .28);
            #ifdef _METALLICGLOSSMAP
            fixed4 mg = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Metallic = mg.r;
            o.Smoothness = mg.a * _GlossMapScale;
            #else
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            #endif
            o.Alpha = c.a;
        }
        ENDCG

        // Back-face shell in screen space. Draw after the opaque surface so interior
        // faces fail the depth test. Never write the expanded silhouette into depth.
        Pass
        {
            Name "FIGHTER_OUTLINE"
            Tags { "LightMode"="Always" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Offset 1, 1
            CGPROGRAM
            #pragma vertex InkVertex
            #pragma fragment InkFragment
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST;
            half _InkWidth, _Cutoff;
            struct InkVaryings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            InkVaryings InkVertex(appdata_base v)
            {
                InkVaryings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                float2 dir = n.xy * rsqrt(max(.04, dot(n.xy,n.xy)));
                float pixels = _InkWidth * clamp(_ScreenParams.y / 1080.0, .55, 1.8);
                o.pos.xy += dir * float2(1, _ProjectionParams.x) * (2 * pixels * o.pos.w) / _ScreenParams.xy;
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }
            half4 InkFragment(InkVaryings i) : SV_Target
            {
                half4 tex = tex2D(_MainTex,i.uv);
                clip(tex.a - _Cutoff);
                return half4(half3(.012,.009,.028) + tex.rgb * .072,1);
            }
            ENDCG
        }
    }
    Fallback "Standard"
}
