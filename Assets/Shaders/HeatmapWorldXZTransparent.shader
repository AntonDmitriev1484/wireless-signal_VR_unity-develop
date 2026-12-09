// Transparent variant of Custom/HeatmapWorldXZ (used by M_Heatmap_Transparent, Main6).
// Same world-X/Z lookup into _HeatmapTex, but:
//   - the base is fully see-through: texels with no receiver are clear, and everything outside
//     the receiver grid (the padding around it) is clear instead of taking the edge colour;
//   - each uploaded colour keeps its own alpha, so points can be opaque or faint. The texture
//     holds premultiplied colour (HeatmapUpdater premultiplies when the material has
//     _PremultipliedTex), so filtering between a coloured cell and a clear one fades out
//     cleanly instead of darkening towards black;
//   - sorted correctly against M_building (transparent, queue 3000, no depth writes):
//       * drawn just before it (Transparent-1 = 2999), so M_building surfaces in FRONT of the
//         heatmap are drawn later and blend over it;
//       * a second, depth-only pass writes depth wherever the heatmap is opaque (alpha >=
//         _DepthCutoff), so M_building surfaces BEHIND an opaque spot - the floor - fail the depth
//         test and do not show through it. Where the heatmap is clear (or faint) no depth is
//         written and the floor shows through.
Shader "Custom/HeatmapWorldXZTransparent"
{
    Properties
    {
        _HeatmapTex("Heatmap", 2D) = "black" {}
        _HeatmapBounds("Bounds (minX, minZ, maxX, maxZ)", Vector) = (0, 0, 1, 1)
        _Opacity("Opacity", Range(0, 1)) = 1
        [HideInInspector] _PremultipliedTex("Texture is premultiplied", Float) = 1
        _DepthCutoff("Alpha at which the heatmap hides what is behind it", Range(0, 1)) = 0.99
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-1" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_HeatmapTex);
        SAMPLER(sampler_HeatmapTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _HeatmapTex_ST;
            float4 _HeatmapTex_TexelSize;
            float4 _HeatmapBounds;
            float _Opacity;
            float _PremultipliedTex;
            float _DepthCutoff;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            return output;
        }

        // Premultiplied heatmap colour at a world position; clear outside the receiver grid.
        half4 SampleHeatmap(float3 positionWS)
        {
            float2 size = _HeatmapTex_TexelSize.zw;
            float2 extent = max(_HeatmapBounds.zw - _HeatmapBounds.xy, 1e-5);

            // Position in grid units: grid point i sits at i (0 .. size-1).
            float2 grid = (positionWS.xz - _HeatmapBounds.xy) / extent * (size - 1.0);

            // Outside the grid (beyond half a cell past the first/last point): see-through.
            if (any(grid < -0.5) || any(grid > size - 0.5))
                return half4(0, 0, 0, 0);

            // Grid point i is the centre of texel i.
            float2 uv = (grid + 0.5) / size;
            return SAMPLE_TEXTURE2D(_HeatmapTex, sampler_HeatmapTex, uv) * _Opacity;
        }
        ENDHLSL

        // Colour: blended over whatever is already drawn, without writing depth.
        Pass
        {
            Name "HeatmapTransparent"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha      // premultiplied
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return SampleHeatmap(input.positionWS);
            }
            ENDHLSL
        }

        // Depth only, where the heatmap is opaque: hides the M_building surfaces behind it.
        Pass
        {
            Name "HeatmapOpaqueDepth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma multi_compile_instancing

            half4 fragDepth(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(SampleHeatmap(input.positionWS).a - _DepthCutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
