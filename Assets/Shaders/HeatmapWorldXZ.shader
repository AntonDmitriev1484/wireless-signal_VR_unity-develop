// Draws the signal-strength heatmap built by HeatmapUpdater.
// HeatmapUpdater puts one receiver per texel of _HeatmapTex (a regular X/Z grid) and sets
// _HeatmapBounds = (minX, minZ, maxX, maxZ), the world positions of the first and last grid
// points. Each fragment looks up its own world X/Z in that grid, so the result does not depend
// on the mesh's UVs or orientation.
Shader "Custom/HeatmapWorldXZ"
{
    Properties
    {
        _HeatmapTex("Heatmap", 2D) = "black" {}
        _HeatmapBounds("Bounds (minX, minZ, maxX, maxZ)", Vector) = (0, 0, 1, 1)
        _Opacity("Opacity", Range(0, 1)) = 1
    }

    SubShader
    {
        // Drawn with the opaque geometry and writing depth, so the floor and furniture under it -
        // many of which use transparent materials and are drawn later - cannot paint over it.
        // _Opacity below 1 still blends, but only with opaque objects drawn before it.
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+1" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Heatmap"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_HeatmapTex);
            SAMPLER(sampler_HeatmapTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _HeatmapTex_ST;
                float4 _HeatmapTex_TexelSize;
                float4 _HeatmapBounds;
                float _Opacity;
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

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 0..1 from the first grid point to the last (clamped, so the padding around
                // the grid takes the colour of the nearest edge).
                float2 extent = max(_HeatmapBounds.zw - _HeatmapBounds.xy, 1e-5);
                float2 t = saturate((input.positionWS.xz - _HeatmapBounds.xy) / extent);

                // Grid point i is the centre of texel i, not its edge.
                float2 size = _HeatmapTex_TexelSize.zw;
                float2 uv = (t * (size - 1.0) + 0.5) / size;

                half4 color = SAMPLE_TEXTURE2D(_HeatmapTex, sampler_HeatmapTex, uv);
                color.a *= _Opacity;
                return color;
            }
            ENDHLSL
        }
    }
}
