Shader "SignalLost/ArkExhaust"
{
    Properties { _BaseColor("Hydrogen emission",Color)=(0.18,0.38,0.7,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            Varyings vert(Attributes v) { Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.uv=v.uv; return o; }
            half4 frag(Varyings i):SV_Target
            {
                float fade=pow(saturate(1-i.uv.y),1.8);
                float core=.5+.5*pow(abs(cos(i.uv.x*6.283185)),3);
                float cells=.80+.20*cos(i.uv.y*65);
                return half4(_BaseColor.rgb*lerp(2.5,.6,i.uv.y),fade*core*cells*.38);
            }
            ENDHLSL
        }
    }
}
