// A sky that is exactly the scene's fog colour (RenderSettings.fogColor), so far-away trees and mountains
// fade into the fog instead of standing out as dark outlines against a different-coloured sky.
// Use it as the scene's skybox (Window > Rendering > Lighting > Environment > Skybox Material).
// It follows the fog colour automatically, even if the fog colour is changed while playing.
Shader "DonkaPhiPisa/FogSkybox"
{
    Properties
    {
        _Tint ("Tint (multiplies the fog colour; white = exactly the fog)", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(unity_FogColor.rgb * _Tint.rgb, 1);
            }
            ENDHLSL
        }
    }
}
