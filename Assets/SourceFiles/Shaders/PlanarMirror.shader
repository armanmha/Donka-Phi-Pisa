// The glass of a PlanarMirror: shows the mirror camera's picture, lined up with the screen.
// (The mirror camera renders a left-right flipped view, so x is flipped back here.)
Shader "DonkaPhiPisa/PlanarMirror"
{
    Properties
    {
        _MainTex ("Reflection (set by PlanarMirror)", 2D) = "black" {}
        _Tint ("Tint", Color) = (0.9, 0.92, 0.95, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Mirror"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 screenPos : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                uv.x = 1.0 - uv.x;
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _Tint;
            }
            ENDHLSL
        }
    }
}
