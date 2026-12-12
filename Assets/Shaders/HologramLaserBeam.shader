Shader "FossilAR/HologramLaserBeam"
{
    Properties
    {
        [HDR] _Color ("Colore ologramma", Color) = (0.10, 0.85, 1.0, 1.0)
        _Intensity ("Intensita", Range(0, 3)) = 0.62
        _EdgeSoftness ("Morbidezza bordi", Range(0.05, 0.45)) = 0.16
        _ScanDensity ("Densita onde", Range(1, 24)) = 4.5
        _ScanSpeed ("Velocita onde", Range(0, 6)) = 0.95
        _PulseSpeed ("Velocita pulsazione", Range(0, 8)) = 1.8
        _Fade ("Dissolvenza", Range(0, 1)) = 1.0
        [HideInInspector] _CardPlaneV ("Piano targhette", Float) = 0.90
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+8" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _EdgeSoftness;
                float _ScanDensity;
                float _ScanSpeed;
                float _PulseSpeed;
                float _Fade;
                float _CardPlaneV;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 uv : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float u = saturate(input.uv.x);
                float v = saturate(input.uv.y);

                // Keep the feather from growing with the beam's width, in meters.
                float feather = clamp(_EdgeSoftness, 0.05, 0.45) * (0.20 / max(input.uv.z, 0.20));
                float sideMask = smoothstep(0.0, feather, u) * (1.0 - smoothstep(1.0 - feather, 1.0, u));

                // Soften grazing polygon edges so the frustum feels volumetric from every VR angle
                half3 n = normalize(input.normalWS);
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float facing = saturate(abs(dot(n, viewDir)));
                float angleSoft = lerp(0.32, 1.0, smoothstep(0.04, 0.48, facing));

                // Smooth emitter glow at base -> even enveloping mist over all 3 cards -> soft fade above top edge
                float bottomFade = smoothstep(0.0, 0.06, v);
                float topFade = 1.0 - smoothstep(_CardPlaneV, 1.0, v);
                float verticalGlow = lerp(1.30, 0.62, smoothstep(0.0, 0.80, v));

                // Gentle ascending holographic light waves
                float slowWave = 0.86 + 0.14 * sin((v * _ScanDensity - _Time.y * _ScanSpeed) * 6.2831853);
                float fineShimmer = 0.91 + 0.09 * sin((v * (_ScanDensity * 2.5) - _Time.y * (_ScanSpeed * 1.45)) * 6.2831853);
                float pulse = 0.93 + 0.07 * sin(_Time.y * _PulseSpeed);

                float energy = sideMask * angleSoft * bottomFade * topFade * verticalGlow * slowWave * fineShimmer * pulse;
                half alpha = saturate((half)(energy * _Intensity * _Fade) * input.color.a * _Color.a);
                return half4(_Color.rgb * input.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
