Shader "DollFight/StageCraft"
{
    Properties
    {
        _MainTex("Base colour",2D)="white" {}
        _Relief("Surface relief",2D)="bump" {}
        _Packed("Occlusion, roughness, metal",2D)="white" {}
        _Finish("Relief, roughness, metallic, emission",Vector)=(.6,.5,0,0)
        _Tile("Repeats per metre",Float)=1
        _Floor("Reactive surface",Float)=0
        _Strike("Impact position and age",Vector)=(0,0,0,9)
    }
    SubShader
    {
        Tags {"Queue"="Geometry" "RenderType"="Opaque"}
        Cull Off
        Pass
        {
            Tags {"LightMode"="ForwardBase"}
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "ArenaLighting.cginc"
            #include "WetSurface.cginc"
            sampler2D _MainTex,_Relief,_Packed;
            float4 _Finish,_Strike,_ContactA,_ContactB,_ContactWeights;
            float _Floor,_Tile,_GroundY,_Room,_Festival,_Signal,_Canopy,_Nave,_Summit;
            float4 _SetOrigin;
            struct App { float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;float4 color:COLOR; };
            struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;float3 n:TEXCOORD2;float4 color:COLOR;SHADOW_COORDS(3)};
            V vert(App v)
            {
                V o;float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                if(_Floor>.5 && _Strike.w>=0 && _Strike.w<1.12 && abs(world.y-_GroundY)<.12)
                {
                    float d=length(world.xz-_Strike.xz);
                    float arrival=_Strike.w-d*.075;
                    float tremor=step(0,arrival)*sin(arrival*28)*exp(-max(0,arrival)*9.0)*saturate(1-d*.48);
                    world.y+=.004*tremor;
                    v.vertex=mul(unity_WorldToObject,float4(world,1));
                }
                if(_Canopy>.5)
                {
                    v.vertex.x+=.013*sin(3.1*_Time.y+world.x*1.85+world.y*3.4);
                    v.vertex.z+=.007*sin(2.4*_Time.y+world.z);
                }
                o.pos=UnityObjectToClipPos(v.vertex);o.world=world;o.uv=v.uv*_Tile;
                o.n=UnityObjectToWorldNormal(v.normal);o.color=v.color;TRANSFER_SHADOW(o);return o;
            }
            float contact(float2 p,float2 at,float w)
            {
                float2 delta=p-at;float d=dot(delta,delta);
                return w*(.63*exp(-d*38)+.20*exp(-d*8.5));
            }
            float4 frag(V i):SV_Target
            {
                float3 N=normalize(i.n),Vw=normalize(_WorldSpaceCameraPos.xyz-i.world);
                if(dot(N,Vw)<0)N=-N;
                float2 uv=i.uv;
                float3 base=tex2D(_MainTex,uv).rgb,orm=tex2D(_Packed,uv).rgb;
                float3 detail=tex2D(_Relief,uv).rgb*2-1;
                float3 p1=ddx(i.world),p2=ddy(i.world);float2 a=ddx(uv),b=ddy(uv);
                float3 t=cross(p2,N)*a.x+cross(N,p1)*b.x;
                float3 bt=cross(p2,N)*a.y+cross(N,p1)*b.y;
                float norm=rsqrt(max(1e-7,max(dot(t,t),dot(bt,bt))));
                N=normalize(N+norm*.78*_Finish.x*(t*detail.x+bt*detail.y));
                float3 color=GammaToLinearSpace(i.color.rgb);
                float3 albedo=base*lerp(color,sqrt(max(color,.001)),.36);
                float rough=clamp(.53*orm.g+.47*_Finish.y,.14,.99),metal=saturate(_Finish.z+.20*orm.b);
                // A buffed lane, loose grains and a pale salt deposit at the straw bales.
                if (_Festival>.5 && _Floor>.5)
                {
                    float r=length(i.world.xz);
                    float grit=WaterNoise(i.world.xz*56);
                    float path=WaterNoise(i.world.xz*float2(2.6,8.1));
                    float scuff=1-smoothstep(.58,1.84,abs(i.world.z)+.13*abs(i.world.x));
                    float salt=smoothstep(.67,.97,grit)*smoothstep(2.38,2.95,r)*(1-smoothstep(3.0,3.17,r));
                    albedo=lerp(albedo,float3(.61,.40,.235),.14*scuff+.035*grit+.08*path);
                    albedo=lerp(albedo,float3(.96,.80,.54),salt*.49);
                }
                float wetMask = _Floor * smoothstep(.68,.95,N.y) * WetCoverage(i.world.xz) * (_Room > .5 ? .31 : 0);
                albedo *= 1 - .35 * wetMask;
                rough = lerp(rough, .11, wetMask);
                float shadow=SHADOW_ATTENUATION(i);
                float3 L=_WorldSpaceLightPos0.xyz;
                float3 key=_LightColor0.rgb;
                float nl=saturate(dot(N,L)),nv=saturate(dot(N,Vw));
                float ao=.50+.50*orm.r;
                float3 lit=albedo*(ArenaAmbient(N.y)+key*(.14+1.42*nl)*lerp(_DuelShadowColor*.65,1,shadow))*ao*(1-.41*metal);
                float3 f0=lerp(float3(.046,.046,.046),albedo*1.55,metal);
                float3 fres=f0+(1-f0)*pow(1-nv,5);
                float spec=SurfaceGGX(N,Vw,L,rough);
                float3 R=reflect(-Vw,N);
                float strip=StripReflection(R,L) * wetMask;
                lit+=fres*(key*spec*(1.45-.7*rough)*shadow+ArenaAmbient(R.y)*.72*metal);
                UNITY_BRANCH if(wetMask>.001)
                {
                    float3 reflection=WetReflection(R,rough,unity_AmbientSky.rgb);
                    lit=lerp(lit,reflection,wetMask*(.11+.49*pow(1-nv,2.2)));
                }
                lit+=f0*strip*key*(.46+.62*metal);
                if(_Room>.5)
                {
                    float3 room=i.world-_SetOrigin.xyz;
                    // The visible shaft under the oculus lands on the central stonework.
                    float pool=1-smoothstep(1.1,5.5,dot(room.xz,room.xz));
                    lit+=albedo*key*pool*saturate(N.y)*.58*ao;
                    // Warm reflected light in the worn metal, with a dull oxidised surface in recesses.
                    float wear=saturate(.22+orm.g*.48+detail.x*.31+detail.y*.24);
                    float facing=.27+.73*saturate(dot(N,normalize(float3(-.52,.74,-.43))));
                    lit*=lerp(1.0,.80,smoothstep(2.0,7.0,length(room.xz)));
                    if(_Finish.z>.50)
                    {
                        float3 bronze=color*float3(.89,.71,.42);
                        float3 cast=lerp(bronze,float3(.105,.142,.119),smoothstep(.53,.92,wear)*.76);
                        lit+=cast*(.048+.21*facing)*(.78+.45*orm.r)*(1-.33*wear)*(.57+.43*shadow);
                    }
                    float bay=(floor(atan2(room.z,room.x)*1.591549)+.5)*.6283185;
                    float2 radial=float2(cos(bay),sin(bay));
                    float2 tangent=float2(radial.y,-radial.x);
                    float2 plan=7.4*radial+.96*sign(dot(room.xz,tangent))*tangent;
                    float3 light=float3(plan.x,2.08,plan.y)-room;
                    float d2=dot(light,light);
                    float falloff=2.35/(.82+d2*1.6);
                    float lambert=saturate(dot(N,light*rsqrt(max(.001,d2))));
                    lit+=albedo*float3(1.27,.63,.245)*falloff*(.18+.82*lambert);
                }
                if(_Finish.w>0)
                {
                    float pulse=_Signal>.5 ? .14+1.35*pow(saturate(sin(_Time.y*3.8+i.world.x)),6) : 1;
                    float edge=lerp(.35,1,smoothstep(0,.86,nv));
                    lit+=color*_Finish.w*pulse*edge;
                }
                if(_Nave>.5)
                {
                    // The central nave stays in shadow. Warm grazing light comes from the side aisles.
                    float3 p=i.world-_SetOrigin.xyz;
                    float2 aisle=float2(abs(p.x)-3.37,p.z-1.47);
                    float2 choir=float2(abs(p.x)-2.51,p.z-12.11);
                    float warm=1.02/(1+dot(aisle,aisle)+pow(abs(p.y-1.35),2))
                              +1.3/(1+dot(choir,choir)+pow(abs(p.y-1.65),2));
                    float stoneLight=.22+.66*saturate(N.y*.42+abs(N.x)*.79+.32);
                    lit=lit*float3(.69,.71,.78)+albedo*float3(1,.48,.21)*warm*stoneLight;
                    lit=lerp(lit,dot(lit,float3(.28,.61,.11)).xxx,.23);
                    float3 bell=p-float3(-3.68,1.74,9.38);
                    lit+=albedo*float3(.89,.48,.19)*.65/(1.0+.64*dot(bell,bell));
                    lit*=lerp(.94,.73,smoothstep(3,23,abs(p.z)));
                    // A soft falloff to the cool choir light, without bright coloured panes.
                    float2 inlet=(p.xy-float2(0,5.74))*float2(.26,.32);
                    lit+=float3(.019,.022,.028)*saturate((p.z-14)*.105)*exp(-dot(inlet,inlet));
                }
                if (_Festival>.5 && _Finish.w==0)
                {
                    float3 offset=float3(clamp(i.world.x,-3.75,3.75),2.62,sign(i.world.z)*3.98)-i.world;
                    lit+=float3(1,.37,.14)*albedo*(1.42/(.75+dot(offset,offset)));
                    if(_Floor>.5)
                    {
                        float r=length(i.world.xz);
                        float packed=WaterNoise(i.world.xz*float2(3.0,5.7));
                        float tread=WaterNoise(i.world.xz*float2(7.4,41.0));
                        float wear=(1-smoothstep(.52,1.60,abs(i.world.z)+.24*abs(i.world.x)));
                        lit=lerp(lit,lit*float3(.79,.83,.91),.56);
                        lit*=.96+wear*(.29*packed+.074*tread-.11);
                        lit*=1-.45*exp(-abs(r-3.03)*9.4);
                    }
                }

                if (_Festival>.5 || _Summit>.5)
                {
                    float dist=length(i.world.xz-_SetOrigin.xz);
                    float rear=smoothstep(2.7,11,dist);
                    float grey=dot(lit,float3(.25,.64,.11));
                    lit=lerp(lit,grey.xxx,rear*(_Festival>.5?.24:.32));
                    lit*=1-rear*(_Festival>.5?.19:.09);
                }
                if(_Floor>.5 && abs(i.world.y-_GroundY)<.14)
                {
                    float dark=contact(i.world.xz,_ContactA.xy,_ContactWeights.x)+contact(i.world.xz,_ContactA.zw,_ContactWeights.y)
                              +contact(i.world.xz,_ContactB.xy,_ContactWeights.z)+contact(i.world.xz,_ContactB.zw,_ContactWeights.w);
                    lit*=1-.78*saturate(dark);
                    if (_Strike.w>=0 && _Strike.w<.8)
                    {
                        float front=length(i.world.xz-_Strike.xz)-_Strike.w*2.6;
                        float band=(1-smoothstep(.02,.14,abs(front)))*(1-smoothstep(.04,.79,_Strike.w));
                        lit+=band*(_Room>.5?float3(.036,.025,.014):float3(.092,.057,.03));
                    }
                }
                return float4(ArenaFog(lit, length(_WorldSpaceCameraPos.xyz-i.world)),1);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
