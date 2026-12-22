Shader "DoAN/Map Water Overlay"
{
    Properties
    {
        _MainTex ("Water atlas", 2D) = "white" {}
        _Water ("Colour and strength", Vector) = (0.47, 0.78, 1, 0.5)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Water;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half2 lightingUV : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.lightingUV = ComputeScreenPos(output.positionCS / output.positionCS.w).xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 water = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                water.a *= _Water.a;
            #ifdef UNITY_COLORSPACE_GAMMA
                water.rgb *= _Water.rgb;
            #else
                // The original blends the finished colours; the same look over a middling bed in linear light.
                const float middle = 0.4;
                float3 over = pow(max(water.rgb, 0.0001), 1.0 / 2.2) * _Water.rgb;
                float under = pow(1.0 - water.a, 2.2), covered = max(1.0 - under, 0.0001);
                water.rgb = max((pow((1.0 - water.a) * middle + water.a * over, 2.2) - under * pow(middle, 2.2)) / covered, 0.0);
                water.a = covered;
            #endif
                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(water.rgb, water.a, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);
                return CombinedShapeLightShared(surfaceData, inputData);
            }
            ENDHLSL
        }
    }
}
