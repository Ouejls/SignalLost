Shader "SignalLost/UI/MaintenanceArc"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _GripColor ("Grip", Color) = (0.45, 0.92, 1, 1)
        _Cyan ("Idle", Color) = (0.45, 0.92, 1, 1)
        _Green ("Complete", Color) = (0.4, 1, 0.55, 1)
        _LeftColor ("Input", Color) = (0.4, 1, 0.55, 1)
        _RightColor ("Output", Color) = (1, 0.42, 0.36, 1)
        _Geometry ("Grip radius, outer radius, grip width, outer width", Vector) = (66, 104, 7, 10)
        _Reading ("Reveal, bolt mode, fill, cap ratio", Vector) = (0, 0, 0, 0.76604444)
        _Focus ("Inner reveal, calibration mode, calibration fill", Vector) = (0, 0, 0, 0)
        _InnerLoad ("Inner load enabled, fill", Vector) = (0, 0, 0, 0)
        _LoadColor ("Structural load", Color) = (1, 0.75, 0.3, 1)
        _Alarm ("Alarm enabled, brightness", Vector) = (0, 1, 0, 0)
        _AlarmColor ("Alarm", Color) = (1, 0.42, 0.36, 1)
        _ArcSeparation ("Horizontal half separation", Float) = 0
        _Thrust ("Thrust mode", Vector) = (0, 0, 0, 0)
        _ThrustColor ("Actual thrust tint", Color) = (0.4, 1, 0.55, 1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes { float4 vertex : POSITION; float4 color : COLOR; float2 localPos : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 vertex : SV_POSITION; float4 color : COLOR; float2 localPos : TEXCOORD0; float2 worldPosition : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            float4 _GripColor, _Cyan, _Green, _LeftColor, _RightColor;
            float4 _Geometry, _Reading, _Focus, _ClipRect, _InnerLoad, _LoadColor, _Alarm, _AlarmColor;
            float _ArcSeparation;
            float4 _Thrust, _ThrustColor;

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.worldPosition = input.vertex.xy;
                output.localPos = input.localPos;
                output.color = input.color;
                return output;
            }

            // An analytic annulus intersected with a horizontal slab. Unlike
            // trimming an angular sweep, both cap edges are exactly horizontal.
            float ArcDistance(float2 localPos, float radius, float width, float cap)
            {
                return max(abs(length(localPos) - radius) - width * 0.5, abs(localPos.y) - cap);
            }

            float Coverage(float distance, float pixel)
            {
                return 1 - smoothstep(-pixel, pixel, distance);
            }

            float FillCoverage(float y, float cap, float progress, float pixel)
            {
                float waterline = lerp(-cap, cap, progress);
                float fill = 1 - smoothstep(waterline - pixel, waterline + pixel, y);
                return progress <= 0 ? 0 : progress >= 1 ? 1 : fill;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float2 localPos = input.localPos;
                float pixel = max(length(float2(ddx(localPos.x), ddy(localPos.y))) * 0.8, 0.05);
                // Translate each bracket independently. Keep the center empty
                // even when the separation exceeds the inner arc radius.
                float sideCoverage = step(_ArcSeparation, abs(localPos.x));
                localPos.x -= sign(localPos.x) * _ArcSeparation;
                float gripCap = _Geometry.x * _Reading.w * _Focus.x;
                float gripDistance = ArcDistance(localPos, _Geometry.x, _Geometry.z, gripCap);
                float gripCore = Coverage(gripDistance, pixel) * sideCoverage;
                float gripAlpha = gripCore * _Focus.x;
                float gripFill = FillCoverage(localPos.y, gripCap, _Focus.z, pixel);
                float3 gripTint = lerp(_GripColor.rgb, lerp(_Cyan.rgb, _Green.rgb, gripFill), _Focus.y);
                float loadFill = FillCoverage(localPos.y, gripCap, _InnerLoad.y, pixel);
                gripTint = lerp(gripTint, lerp(_Cyan.rgb, _LoadColor.rgb, loadFill), _InnerLoad.x);
                gripTint = lerp(gripTint, 1, gripCore * 0.04);

                float radius = lerp(_Geometry.x, _Geometry.y, _Reading.x);
                float cap = radius * _Reading.w;
                float outerDistance = ArcDistance(localPos, radius, _Geometry.w, cap);
                float outerCore = Coverage(outerDistance, pixel) * sideCoverage;
                float outerAlpha = outerCore * _Reading.x;
                float fill = FillCoverage(localPos.y, cap, _Reading.z, pixel);
                float3 boltTint = lerp(_Cyan.rgb, _Green.rgb, fill);
                float3 voltageTint = localPos.x < 0 ? _LeftColor.rgb : _RightColor.rgb;
                float3 outerTint = lerp(voltageTint, boltTint, _Reading.y);
                outerTint = lerp(outerTint, lerp(_Cyan.rgb, _ThrustColor.rgb, fill), _Thrust.x);
                outerTint = lerp(outerTint, 1, outerCore * 0.04);
                // Optional terminal-flight alarm. Defaults preserve every L1 mode.
                float3 alarmTint = _AlarmColor.rgb * _Alarm.y;
                gripTint = lerp(gripTint, alarmTint, _Alarm.x);
                outerTint = lerp(outerTint, alarmTint, _Alarm.x);

                // Only a pixel-sized soft edge: coverage is exactly zero beyond
                // it, so no glow tails can join the left and right arc caps.
                float alpha = outerAlpha + gripAlpha * (1 - outerAlpha);
                float3 rgb = (outerTint * outerAlpha + gripTint * gripAlpha * (1 - outerAlpha)) / max(alpha, 0.00001);
                alpha *= input.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(input.worldPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha - 0.001);
                #endif
                return float4(rgb * input.color.rgb, alpha);
            }
            ENDCG
        }
    }
}
