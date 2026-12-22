// Full-screen dimming layer with circular holes, for SpotlightOverlay (Assets/Scripts/Spotlight).
// Draws _Color everywhere except inside up to MAX_HOLES circles, which are clear, with a soft
// edge _Feather pixels wide. Hole centres and radii are in screen pixels (origin bottom-left), so
// the circles stay round at any aspect ratio.
// Lives in Resources so Shader.Find can load it in a build.
Shader "WiViz/SpotlightOverlay"
{
    Properties
    {
        [HideInInspector] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Dim colour", Color) = (0, 0, 0, 0.5)
        _Feather ("Edge softness (px)", Float) = 6
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            #define MAX_HOLES 8

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            fixed4 _Color;
            float _Feather;
            float4 _Holes[MAX_HOLES];   // xy: centre (px), z: radius (px)
            float _HoleCount;
            float4 _ScreenSizePx;       // xy: screen size (px)

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // The image covers the whole screen, so its UV maps straight to pixels.
                float2 p = i.uv * _ScreenSizePx.xy;

                float dim = 1;
                for (int k = 0; k < MAX_HOLES; k++)
                {
                    if (k >= (int)_HoleCount) break;
                    float d = distance(p, _Holes[k].xy);
                    float r = _Holes[k].z;
                    // 0 inside the circle, rising to 1 across the feathered edge.
                    dim = min(dim, smoothstep(r - _Feather, r, d));
                }

                return fixed4(_Color.rgb, _Color.a * dim);
            }
            ENDCG
        }
    }
}
