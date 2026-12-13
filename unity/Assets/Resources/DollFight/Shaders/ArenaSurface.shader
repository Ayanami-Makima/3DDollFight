Shader "DollFight/ArenaSurface"
{
    Properties { _StoneMap ("Masonry",2D)="white" {} _GrainMap ("Worn surface",2D)="gray" {} _Crag ("Cliff rock",2D)="gray" {} _CragNormal ("Rock relief",2D)="bump" {} _StoneNormal ("Paving relief",2D)="bump" {} _Theme ("Set",Float)=0 }
    SubShader
    {
        Tags {"Queue"="Geometry" "RenderType"="Opaque"}
        Cull Off ZWrite On
        Pass
        {
            Tags {"LightMode"="ForwardBase"}
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "Lighting.cginc"
            #include "WetSurface.cginc"
            sampler2D _StoneMap,_GrainMap,_Crag,_CragNormal,_StoneNormal; float _Theme; float4 _SideGlow; float3 _DuelShadowColor;
            struct App {float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 type:TEXCOORD1;};
            struct Vin {float4 pos:SV_POSITION; float3 p:TEXCOORD0; float3 norm:TEXCOORD1; float4 tint:COLOR; float type:TEXCOORD2; float3 view:TEXCOORD3; SHADOW_COORDS(4)};
            Vin vert(App v)
            {
                Vin o;
                float3 p=v.vertex.xyz;
                if(v.type.x>3.5 && v.type.x<4.5)
                {
                    float w=v.type.y,phase=_Time.y*2.4+p.x*2.1+p.z*.75;
                    p.z+=w*(.075*sin(phase)+.032*sin(phase*2.17));
                    p.x+=w*.057*sin(phase*.83);
                    p.y+=w*.025*cos(phase*1.7);
                }
                if(_Theme>.5 && _Theme<1.5 && v.type.x>4.5 && v.type.x<5.5 && p.z<7)
                {
                    float gust=sin(_Time.y*6.9+p.x*7)+.44*sin(_Time.y*13.4+p.z*4);
                    p.x+=.009*gust; p.y+=.008*gust;
                }
                o.pos=UnityObjectToClipPos(float4(p,1));o.p=p;o.norm=v.normal;o.type=v.type.x;o.tint=v.color;
                o.view=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz-p;
                TRANSFER_SHADOW(o);
                return o;
            }
            float4 frag(Vin i) : SV_Target
            {
                float3 n=normalize(i.norm+.00001), view=normalize(i.view);
                float style=i.type;
                if(dot(n,view)<0)n=-n;
                float2 uv=abs(n.y)>.62 ? i.p.xz : abs(n.x)>.68 ? i.p.zy : i.p.xy;
                float stone=(style<.5 || (style>6.5 && style<8.5))?1:0;
                float cliff=style>7.5 && style<8.5?1:0;
                float deck=style>5.5 && style<6.5?1:0;
                float metal=(style>.5 && style<2.5)?1:0;
                float floorMat=(style>5.5 && style<8.5)?1:0;
                // Triplanar face orientation provides the tangent frame without per-vertex tangents.
                float3 tangent=abs(n.y)>.62?float3(1,0,0):abs(n.x)>.68?float3(0,0,1):float3(1,0,0);
                float3 bitangent=abs(n.y)>.62?float3(0,0,1):float3(0,1,0);
                float marble=(style>6.5 && style<7.5)?1:0;
                float2 st=uv*(cliff>.5?.60:marble>.5?.31:.69);
                float3 grainRGB=tex2D(_GrainMap,uv*.56).rgb;
                float grain=dot(grainRGB,float3(.30,.49,.21));
                float3 rock=tex2D(_Crag,st).rgb;
                float3 paving=tex2D(_StoneMap,st).rgb;
                float3 relief=cliff>.5 ? tex2D(_CragNormal,st).rgb : tex2D(_StoneNormal,st).rgb;
                n=normalize(n+(tangent*(2*relief.r-1)+bitangent*(2*relief.g-1))*(marble>.5?.25:cliff>.5?.39:stone>.5?.60:deck>.5?.23:.085));
                float3 tint=GammaToLinearSpace(i.tint.rgb);
                float3 K = _LightColor0.rgb;
                float3 rim=_Theme<.5?float3(.12,.31,.46):_Theme<1.5?float3(.19,.15,.27):float3(.27,.43,.52);
                float3 key=normalize(mul((float3x3)unity_WorldToObject, _WorldSpaceLightPos0.xyz));
                float ndl=saturate(dot(n,key));
                float shadow=SHADOW_ATTENUATION(i);
                float3 baseColor=tint*(.36+2.35*grain);
                if(stone>.5) baseColor=tint*(cliff>.5?(.19+rock*3.95):(.19+paving*3.1));
                if(cliff>.5) baseColor=lerp(baseColor,dot(baseColor,float3(.26,.59,.15))*float3(.82,.97,1.05),.59);
                if(marble>.5)
                {
                    // Broad limestone flags. Mortar lines and metal fillets sit flush with the surface.
                    float2 p=i.p.xz;
                    float micro=WaterNoise(p*34);
                    float tone=dot(paving,float3(.28,.60,.12));
                    baseColor=tint*float3(.85,.89,.93)*(.39+tone*1.33+grain*.38+.12*micro);
                    float r=length(p);
                    float fillet=min(abs(r-1.67),abs(r-2.04));
                    float aa=clamp(fwidth(r),.001,.025);
                    float inlayMask=1-smoothstep(.009-aa,.009+aa,fillet);
                    baseColor=lerp(baseColor,float3(.16,.092,.043)*(.46+1.2*grain),inlayMask*.68);
                    float2 anchor=float2(abs(p.x),p.y);
                    float plinth=length(anchor-float2(3.32,2.86))-1.01;
                    float stand=length(anchor-float2(3.37,1.47))-.24;
                    float pier=length(float2(anchor.x-4.68,clamp(round((anchor.y-4.3)/4.1),0,5)*4.1+4.3-anchor.y))-.80;
                    float gap=max(0,min(min(plinth,stand),pier));
                    baseColor*=1-.58*exp(-gap*5.3);
                }
                if(deck>.5) baseColor=tint*(.14+1.88*grainRGB);
                if(metal>.5) baseColor*=.65+.55*smoothstep(.12,.42,grain);
                if(style>2.5 && style<3.5) baseColor*=.74+.36*grain;
                if(style>3.5 && style<4.5) baseColor*=(.69+.26*sin(i.p.y*31+i.p.x*4))*(.82+.40*grain);
                float wetMask = floorMat * smoothstep(.68,.94,n.y) * WetCoverage(i.p.xz) * (_Theme < .5 ? 1 : _Theme < 1.5 ? .19 : .14);
                if(deck>.5 && n.y>.68)
                {
                    // A pair of brush-painted quay lines. The dry paint is broken by the grain,
                    // plate seams and traffic. Rain and team lights reflect over the eroded pigment.
                    float2 lane=i.p.xz;
                    float mottling=WaterNoise(lane*11.5);
                    float rubbed=WaterNoise(lane*float2(7.1,2.9));
                    float offset=abs(lane.x)-2.53+.018*(mottling-.5);
                    float aa=clamp(fwidth(offset),.0009,.016);
                    float stripe=1-smoothstep(.031-aa,.031+aa,abs(offset));
                    float wear=smoothstep(.32,.69,.52*mottling+.49*rubbed+.16*grain);
                    float paint=stripe*wear*smoothstep(-2.8,-2.6,lane.y)*(1-smoothstep(1.5,1.6,lane.y));
                    baseColor=lerp(baseColor,float3(.285,.179,.052)*(.48+1.57*grain),paint*.73);
                    // One drop per irregular cell. Only puddles disturb the reflected lights.
                    float2 cell=uv*2.45;
                    float seed=WaterHash(floor(cell));
                    float phase=frac(_Time.y*.9+seed*13.5);
                    float2 delta=frac(cell)-.28-.44*float2(seed,frac(seed*45));
                    float radius=length(delta);
                    float arc=radius-.255*phase;
                    float wave=sin(arc*143)*exp(-abs(arc)*26)*wetMask*(1-phase);
                    n=normalize(n+float3(delta.x,0,delta.y)*wave*1.6);
                }
                if(_Theme>1.5 && style>7.5 && n.y>.5)
                {
                    float2 ring=i.p.xz*float2(1,1.24);
                    float r=length(ring);
                    float angle=atan2(ring.y,ring.x)*2.546479;
                    // Segmented granite slabs with chipped outer seams and a wind-worn centre.
                    float chip=WaterNoise(i.p.xz*32);
                    float joint=abs(frac(angle+.5)-.5)*r*.3927;
                    float edge=1-smoothstep(.002,.011+chip*.008,joint);
                    float run=abs(r-1.93+.012*(chip-.5));
                    float seam=1-smoothstep(.002,.012,run);
                    float rimWear=smoothstep(1.63,2.17,r);
                    baseColor*=1-.50*max(seam,edge*smoothstep(1.64,1.82,r));
                    baseColor*=1+(.68-grain*2)*.16*rimWear;
                    float lichen=smoothstep(.38,.73,WaterNoise(i.p.xz*7.5)*.68+.32*chip);
                    baseColor=lerp(baseColor,baseColor*float3(.63,.81,.56),rimWear*lichen*.73);
                    baseColor=lerp(baseColor,tint*float3(.89,.92,.96),.19*(1-rimWear));
                }
                baseColor *= 1 - .35 * wetMask;
                float rough = lerp(.54 - .20 * metal, .10, wetMask);
                float3 color=baseColor*(rim*(.28+.30*saturate(n.y))+.13+K*(.14+1.24*ndl)*lerp(_DuelShadowColor*.65,1,shadow));
                if(_Theme>.5 && _Theme<1.5)
                {
                    float2 lamp=float2(abs(i.p.x)-3.37,i.p.z-1.47);
                    float dist=smoothstep(.55,8.0,length(i.p.xz));
                    color*=lerp(float3(.91,.93,.98),float3(.56,.62,.70),dist);
                    color+=baseColor*float3(.94,.44,.18)/(1+dot(lamp,lamp)*1.38);
                    if(style>6.5 && style<7.5 && n.y>.66)
                    {
                        // Broad, soft-edged pools under the clerestory, away from the fighters.
                        float2 ray=float2(abs(i.p.x)-2.63+.39*i.p.z,i.p.z-.25);
                        float pool=exp(-dot(ray,ray*float2(1.95,.32)));
                        color+=(baseColor+.017)*float3(.28,.29,.31)*pool;
                    }
                }
                if(_Theme>1.5 && style>3.5 && style<4.5)
                    color+=tint*(.17+.13*saturate(n.y));
                color+=(.04+.25*metal+.11*wetMask)*SurfaceGGX(n,view,key,rough)*K*shadow;
                if(style>4.5 && style<5.5)
                {
                    float f=_Theme>.5 && _Theme<1.5?.86+.1*sin(_Time.y*7+i.p.x*4)+.04*sin(_Time.y*13+i.p.z):1;
                    color=(tint*(1.30*f)+float3(.04,.032,.025))*(_Theme>.5?.61:1);
                    if(_Theme<.5) color*=.84+.29*(i.p.x>0?_SideGlow.x:_SideGlow.y);
                }
                float3 reflected=reflect(-view,n);
                float3 skyReflection=lerp(float3(.20,.23,.39),float3(.46,.65,.81),saturate(.3+.7*reflected.y));
                float beacon=pow(saturate(dot(reflected,normalize(float3(.38,.12,.92)))),18);
                skyReflection+=float3(.52,.27,.09)*beacon;
                if(floorMat>.5)
                {
                    float fresnel=pow(1-saturate(dot(n,view)),2.2);
                    color=lerp(color,skyReflection,wetMask*(.10+.64*fresnel));
                    color+=K*StripReflection(reflected,key)*wetMask*.40;
                    if (_Theme < .5)
                    {
                        // The quay set is rotated 180 degrees relative to the two team lights.
                        float3 red = float3(3.8,.42,2.6) - i.p;
                        float3 blue = float3(-3.8,.42,2.6) - i.p;
                        color += wetMask * (.18+.50*fresnel) *
                            (float3(1,.027,.072)*StripReflection(reflected,red)*(.4+_SideGlow.x) +
                             float3(0,.58,1)*StripReflection(reflected,blue)*(.4+_SideGlow.y));
                    }
                }
                float haze=saturate((length(i.view)-6)/23)*.15;
                return float4(lerp(color,unity_FogColor.rgb,haze),1);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
