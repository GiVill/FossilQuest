Shader "FossilAR/UnanalysedHologram"
{
    Properties
    {
        [HDR] _Color ("Colore luminoso", Color) = (0.08, 0.8, 1, 1)
        _Intensity ("Intensita", Range(0, 3)) = 0.65
        _LineDensity ("Linee per unita locale", Range(2, 100)) = 32
        _LineSpeed ("Velocita linee", Range(0, 3)) = 0.25
        _LineWidth ("Spessore linee", Range(0.02, 0.5)) = 0.12
        _RimPower ("Concentrazione contorno", Range(1, 8)) = 3
        _Glitch ("Interferenza", Range(0, 1)) = 0.12
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Back ZWrite Off ZTest LEqual Offset -1, -1
            Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _LineDensity, _LineSpeed, _LineWidth, _RimPower, _Glitch;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            float Hash(float n) { return frac(sin(n * 127.1) * 43758.5453); }
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float phase = input.positionOS.z * _LineDensity - _Time.y * _LineSpeed;
                float edge = frac(phase);
                float aa = max(fwidth(phase), .012);
                float scanLine = 1 - smoothstep(_LineWidth, _LineWidth + aa, edge);
                float rim = pow(1 - saturate(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS))), _RimPower);
                float flicker = Hash(floor(_Time.y * 9) + floor(input.positionOS.z * 16));
                float interference = lerp(1, step(.22, flicker), _Glitch);
                float band = 1 - smoothstep(.015, .04, abs(frac(input.positionOS.z * 2 - _Time.y * .3) - .5));
                half strength = saturate((scanLine * .65 + rim * .8 + band * _Glitch) * _Intensity * interference);
                return half4(_Color.rgb, strength * _Color.a);
            }
            ENDHLSL
        }
    }
}
