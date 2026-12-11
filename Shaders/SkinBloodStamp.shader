// One soft round blood stamp, painted into a body's blood texture by BloodStampBatch (GL quads
// under GL.LoadOrtho; vertex colour alpha = the stamp's strength, uv = -1..1 across the quad).
//
// Composited "over" what is there, premultiplied: rgb = blood colour x coverage, a = coverage.
// Repeated stamps along a trickle saturate its middle and leave its edge soft — which a body's
// material reads as thick blood in the middle thinning to a wet edge.
// Texture space only: no stereo, no lighting, never drawn by a camera.
Shader "Hidden/SurgicalBlood/SkinBloodStamp"
{
    Properties
    {
        _Color ("Blood Colour", Color) = (0.45, 0.03, 0.03, 1)
        _Softness ("Edge Softness (fraction of the radius)", Range(0.02, 1)) = 0.45
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Softness;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed strength : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.strength = v.color.a;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float r = length(i.uv);
                float a = i.strength * (1.0 - smoothstep(1.0 - _Softness, 1.0, r));
                return fixed4(_Color.rgb * a, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
