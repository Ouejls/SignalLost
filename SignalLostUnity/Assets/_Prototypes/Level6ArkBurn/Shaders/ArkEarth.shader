Shader "SignalLost/ArkEarth"
{
    Properties { _Damage("Surface anomaly",Range(0,1))=.4 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct V { float4 positionCS:SV_POSITION; float3 normalOS:TEXCOORD0; float3 normalWS:TEXCOORD1; float3 positionWS:TEXCOORD2; };
            CBUFFER_START(UnityPerMaterial)
                float _Damage;
            CBUFFER_END
            float hash(float3 p) { p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z); }
            float noise(float3 p)
            {
                float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),
                    lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+1),f.x),f.y),f.z);
            }
            float fbm(float3 p) { return noise(p)*.57+noise(p*2.03)*.28+noise(p*4.11)*.15; }
            float continent(float2 uv,float2 centre,float2 size)
            {
                float2 d=uv-centre;d.x=min(abs(d.x),1-abs(d.x));d/=size;return 1-dot(d,d);
            }
            V vert(A v)
            {
                V o;o.positionCS=TransformObjectToHClip(v.positionOS.xyz);o.normalOS=v.normalOS;
                o.normalWS=TransformObjectToWorldNormal(v.normalOS);o.positionWS=TransformObjectToWorld(v.positionOS.xyz);return o;
            }
            half4 frag(V i):SV_Target
            {
                float3 n=normalize(i.normalOS);float3 nw=normalize(i.normalWS);
                float2 uv=float2(atan2(n.z,n.x)/6.283185+.5,asin(n.y)/3.141593+.5);
                float2 w=uv+(float2(fbm(n*11),fbm(n*11+19))-.5)*.043;
                float land=max(max(continent(w,float2(.22,.72),float2(.075,.13)),continent(w,float2(.30,.39),float2(.045,.17))),
                    max(max(continent(w,float2(.55,.53),float2(.055,.15)),continent(w,float2(.67,.75),float2(.17,.085))),
                    max(continent(w,float2(.82,.31),float2(.055,.055)),continent(w,float2(.72,.58),float2(.045,.07)))));
                float terrain=smoothstep(-.04,.05,land);
                float relief=fbm(n*47);
                float3 ocean=lerp(float3(.013,.052,.11),float3(.025,.16,.24),saturate(land+1));
                float3 ground=lerp(float3(.075,.14,.08),float3(.37,.29,.15),smoothstep(.42,.70,relief+abs(uv.y-.5)*.20));
                float3 albedo=lerp(ocean,ground,terrain);
                float ice=smoothstep(.88,.96,abs(n.y)+noise(n*25)*.025);albedo=lerp(albedo,float3(.74,.82,.83),ice);
                float cloud=smoothstep(.56,.71,fbm(n*14+float3(2,n.y*2,0)));
                albedo=lerp(albedo,float3(.82,.85,.86),cloud*.8);
                float day=saturate(dot(nw,normalize(float3(-.4,.35,-.65))));
                float3 col=albedo*(.075+day*.95);
                float scar=1-smoothstep(.001,.006,abs(dot(n,normalize(float3(.45,.81,.22)))-.26+(fbm(n*30)-.5)*.045));
                scar*=smoothstep(-.8,-.4,n.z)*smoothstep(.7,.3,n.x);
                col+=scar*_Damage*float3(.88,.12,.018);
                float rim=pow(1-saturate(dot(nw,normalize(_WorldSpaceCameraPos-i.positionWS))),3.4);
                col+=rim*float3(.035,.18,.33)*(.2+day*.8);
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
