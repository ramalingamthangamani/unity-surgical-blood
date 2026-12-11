// Blood running over the skin from a wound, on the ribbons BloodRivulets traces downhill.
//
// Like the wound bed, the ribbon is a WINDOW, not the surface: it floats a millimetre above
// the skin, and each fragment reads the scene depth, rebuilds the skin point the eye sees and
// draws the trickle there — so in a headset both eyes put it ON the skin. Surfaces more than
// _SurfaceTolerance from the ribbon are not painted (something else seen past its edge).
//
//   • SHAPE     — a rounded trickle: thickest down its middle, thinning to a ragged liquid edge
//                 (noise along its length), led by a swollen, darker drop (UV1.y = metres to the head).
//   • WET LOOK  — the seen skin's own normal tilted across the trickle as a bead's would be, so
//                 the highlight runs down its crown; tight specular, blood-coloured rim.
//   • AGE       — blood darkens and dulls as it sits (UV1.z = seconds since it spilled).
//
// UV0 = (metres from the lip, across −1..1); UV1 = (half-width m, metres to head, age s, phase).
// ⚠ STEREO: keep every UNITY_* instancing / stereo macro (project guide §7).
// ⚠ Needs the camera depth texture (the screen-space Decal feature asks for it).
Shader "SurgicalBlood/BloodRivulet"
{
    Properties
    {
        [Header(Colour)]
        _DeepColor ("Deep Colour (thick)", Color) = (0.40, 0.012, 0.018, 1)
        _ThinColor ("Thin Colour (edges)", Color) = (0.62, 0.035, 0.035, 1)
        _MaxAlpha ("Max Opacity", Range(0, 1)) = 0.97
        _AgeDarken ("Darkening When Old", Range(0, 1)) = 0.35
        _AgeSeconds ("Seconds To Darken", Range(1, 300)) = 45

        [Header(Shape)]
        _EdgeRagged ("Ragged Edge", Range(0, 0.6)) = 0.22
        _RaggedScale ("Ragged Edge Size (metres)", Range(0.0005, 0.02)) = 0.003
        _HeadDark ("Leading Drop Darkness", Range(0, 1)) = 0.6
        _HeadLength ("Leading Drop Size (metres)", Range(0.0005, 0.01)) = 0.0035

        [Header(Projection)]
        _SurfaceTolerance ("Surface Tolerance (metres)", Range(0.001, 0.02)) = 0.006
        _FacingMin ("Least Agreement With The Skin (cos)", Range(0, 1)) = 0.55

        [Header(Wet Look)]
        _Round ("Roundness", Range(0, 3)) = 1.2
        _Gloss ("Gloss (exponent)", Range(8, 512)) = 260
        _Specular ("Specular Strength", Range(0, 3)) = 0.9
        _LampSpecular ("Overhead Lamp Specular", Range(0, 3)) = 0.6
        _Rim ("Fresnel Sheen", Range(0, 1)) = 0.3
        _MinLight ("Least Light (keeps it red in shade)", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"  = "UniversalPipeline"
            "Queue"           = "Transparent+1"
            "RenderType"      = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "BloodRivulet"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ThinColor;
                half  _MaxAlpha;
                half  _AgeDarken;
                float _AgeSeconds;
                half  _EdgeRagged;
                float _RaggedScale;
                half  _HeadDark;
                float _HeadLength;
                float _SurfaceTolerance;
                half  _FacingMin;
                half  _Round;
                half  _Gloss;
                half  _Specular;
                half  _LampSpecular;
                half  _Rim;
                half  _MinLight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv0        : TEXCOORD0;
                float4 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 tangentWS   : TEXCOORD2;
                float2 uv0         : TEXCOORD3;
                float4 uv1         : TEXCOORD4;
                half   fogFactor   : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = pos.positionCS;
                OUT.positionWS  = pos.positionWS;
                OUT.normalWS    = TransformObjectToWorldNormal(IN.normalOS);
                OUT.tangentWS   = TransformObjectToWorldDir(IN.tangentOS.xyz);
                OUT.uv0         = IN.uv0;
                OUT.uv1         = IN.uv1;
                OUT.fogFactor   = ComputeFogFactor(pos.positionCS.z);
                return OUT;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            half4 frag (Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // ── The skin the eye sees through this window ────────────────────────────
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float raw = SampleSceneDepth(screenUV);
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
                #endif
                float3 seen = ComputeWorldSpacePosition(screenUV, raw, UNITY_MATRIX_I_VP);

                float3 n = normalize(IN.normalWS);
                float3 t = normalize(IN.tangentWS - n * dot(IN.tangentWS, n));
                float3 b = cross(n, t); // matches C#: Cross(normal, flow)
                float3 d = seen - IN.positionWS;
                clip(_SurfaceTolerance - abs(dot(d, n)));

                float halfWidth = max(IN.uv1.x, 1e-5);
                float s = IN.uv0.x + dot(d, t);
                float across = IN.uv0.y + dot(d, b) / halfWidth;
                float toHead = IN.uv1.y - dot(d, t);
                float age = IN.uv1.z, phase = IN.uv1.w;

                // ── Shape: rounded, ragged-edged, led by a drop ──────────────────────────
                float ragged = (ValueNoise(float2(s / _RaggedScale, phase * 7.0)) - 0.5) * 2.0 * _EdgeRagged;
                float edge = abs(across) + ragged * 0.5;
                // Viscous: surface tension holds a crisp, rounded edge, not a soft smear.
                float alpha = 1.0 - smoothstep(0.84, 1.0, edge);
                clip(alpha - 0.004);

                float profile = saturate(1.0 - across * across);
                float headness = exp(-pow(max(toHead, 0.0) / _HeadLength, 2.0));
                float thick = saturate(profile * (0.65 + 0.35 * headness) + headness * _HeadDark * 0.5);
                half3 albedo = lerp(_ThinColor.rgb, _DeepColor.rgb, thick);
                albedo *= 1.0 - _AgeDarken * saturate(age / _AgeSeconds);

                // ── Wet look: the seen skin's normal, rounded across the trickle ─────────
                float3 V = GetWorldSpaceNormalizeViewDir(seen);
                float3 ns = cross(ddy(seen), ddx(seen));
                ns = dot(ns, ns) > 1e-14 ? normalize(ns) : n;
                if (dot(ns, V) < 0.0) ns = -ns;
                // ⚠ ONLY ON SKIN THAT FACES THE WAY THE TRICKLE'S SKIN DOES. At a lip the window
                // also sees the wound wall and the flap's cut edge within tolerance, and painted
                // them: red fins and shards standing off the knee in the headset (2026-10-12).
                // A wall, an edge seen side-on, or a depth silhouette all disagree with n.
                alpha *= smoothstep(_FacingMin, _FacingMin + 0.2, dot(ns, n));
                clip(alpha - 0.004);
                ns = normalize(lerp(n, ns, 0.75));
                float3 N = normalize(ns + b * clamp(across, -1.0, 1.0) * _Round);

                Light light = GetMainLight();
                float3 H = normalize(light.direction + V);
                half ndl = saturate(dot(N, light.direction));
                // Kept RED in shade (see WoundBedBlood.shader): floor on the light, rim in the blood's hue.
                half3 ambient = SampleSH(N);
                half3 lit = max(ambient + light.color * (0.35 + 0.65 * ndl), _MinLight.xxx);
                half3 colour = albedo * lit;
                half gloss = _Gloss * (1.0 - 0.5 * saturate(age / _AgeSeconds)); // drying dulls it
                half spec = pow(saturate(dot(N, H)), gloss) * _Specular * profile;
                float3 H2 = normalize(float3(0, 1, 0) + V); // the theatre lamp overhead, as the wound bed
                spec += pow(saturate(dot(N, H2)), gloss) * _LampSpecular * profile;
                half fresnel = pow(1.0 - saturate(dot(N, V)), 4.0) * _Rim;
                colour += light.color * spec + albedo * 2.0 * fresnel;

                half a = alpha * lerp(0.6, 1.0, thick) * _MaxAlpha;
                colour = MixFog(colour, IN.fogFactor);
                return half4(colour, a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
