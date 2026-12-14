Shader "DollFight/HUD Lettering"
{
    Properties { _MainTex ("Font atlas", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 _Top, _Bottom;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
            };
            Varyings vert(appdata_full input)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord;
                o.color = input.color;
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                // Six clipped strips in the IMGUI version, including the top/bottom extensions.
                half t = saturate(floor(input.uv.z * 6.0) * .2);
                half4 color = lerp(input.color, lerp(_Top, _Bottom, t), input.uv.w);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color.rgb = GammaToLinearSpace(color.rgb);
                #endif
                color.a *= tex2D(_MainTex, input.uv.xy).a;
                return color;
            }
            ENDCG
        }
    }
}
