// Blood lying ON the tissue a cut exposes, drawn by that tissue's own renderer as a second
// material over its first - so the blood is the surface itself, at its exact depth, and cannot
// float, bend away from it or leave a seam between two guesses.
//
// WHY NOT A WINDOW. WoundBedBlood looks THROUGH a ribbon laid over the opening and has to guess,
// from depth alone, which of the surfaces it sees is wound and which is skin. Every guess drew
// something wrong somewhere: floating sheets over a raised flap, bare gaps between rows, bent
// bands at the tips (2026-10-12/13). Drawn by the tissue under the cut, there is nothing to
// guess: only what the skin lets the eye see of it is ever seen.
//
// WHAT IT SHOWS (all from TissueBlood's per-frame line, nearest point of the cut to each pixel):
//   - WELLING: a freshly cut stretch wets first, a little, within _FillSeconds of the blade.
//   - FLOW: from the cut's UPPER end, blood RUNS DOWN the opening - a front that advances
//     downhill at _FlowSpeed, never ahead of the blade, covering the tissue behind it, its edge
//     uneven, its body streaked along the flow and those streaks drifting DOWNSTREAM (the blood
//     itself moves; nothing shimmers in place). It gathers thicker toward the lower end.
//
// Single Pass Instanced: every stereo macro is kept.
Shader "SurgicalBlood/TissueBloodOverlay"
{
    Properties
    {
        [Header(Colour)]
        _DeepColor ("Thick Blood", Color) = (0.30, 0.008, 0.012, 1)
        _ThinColor ("Thin Blood", Color) = (0.62, 0.04, 0.04, 1)
        _MaxAlpha ("Opacity", Range(0, 1)) = 0.96

        [Header(Welling Where The Blade Has Passed)]
        _FillSeconds ("Seconds To Wet A Freshly Cut Stretch", Range(0.1, 20)) = 2.5
        _WellCover ("Cover From Welling Alone", Range(0, 1)) = 0.55

        [Header(Flow Down The Cut)]
        _FlowSpeed ("Front Speed (metres per second)", Range(0.005, 0.3)) = 0.04
        _FlowDelay ("Seconds After The Upper End Is Cut", Range(0, 10)) = 0.5
        _FrontSoft ("Front Softness (metres)", Range(0.001, 0.03)) = 0.006
        _FrontLobes ("Front Unevenness (metres)", Range(0, 0.03)) = 0.008
        _Streaks ("Streaks Along The Flow", Range(0, 1)) = 0.35
        _StreakAcross ("Streak Spacing Across (metres)", Range(0.0005, 0.01)) = 0.0025
        _StreakAlong ("Streak Length Along (metres)", Range(0.003, 0.08)) = 0.025
        _StreakDrift ("Streak Drift Downstream (x front speed)", Range(0, 1)) = 0.35
        _Pooling ("Thicker Toward The Lower End", Range(0, 1)) = 0.5

        [Header(Where)]
        _Reach ("Reach From The Cut (metres)", Range(0.002, 0.08)) = 0.03
        _ReachSoft ("Reach Edge Softness (metres)", Range(0.001, 0.02)) = 0.006

        [Header(Wet Look)]
        _Bump ("Surface Relief (mm)", Range(0, 2)) = 0.6
        _Gloss ("Gloss", Range(8, 1024)) = 400
        _Specular ("Specular", Range(0, 3)) = 1.1
        _LampSpecular ("Overhead Lamp Specular", Range(0, 3)) = 0.7
        _Rim ("Wet Rim", Range(0, 1)) = 0.25
        _MinLight ("Least Light (keeps it red in shade)", Range(0, 1)) = 0.4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"  = "UniversalPipeline"
            "Queue"           = "Transparent"
            "RenderType"      = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "TissueBlood"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define MAX_LINE 48

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ThinColor;
                half  _MaxAlpha;
                float _FillSeconds;
                half  _WellCover;
                float _FlowSpeed;
                float _FlowDelay;
                float _FrontSoft;
                float _FrontLobes;
                half  _Streaks;
                float _StreakAcross;
                float _StreakAlong;
                float _StreakDrift;
                half  _Pooling;
                float _Reach;
                float _ReachSoft;
                float _Bump;
                half  _Gloss;
                half  _Specular;
                half  _LampSpecular;
                half  _Rim;
                half  _MinLight;
            CBUFFER_END

            // Set per renderer, per frame, by TissueBlood (a MaterialPropertyBlock).
            // Points run from the cut's UPPER end to its lower end.
            float4 _BloodLine[MAX_LINE];    // world xyz, metres from the upper end
            float4 _BloodLineAge[MAX_LINE]; // x = seconds since the blade passed (< 0 = not cut)
            float4 _BloodState;             // (points, line length, seconds since the upper end was cut, 0)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                half   fogFactor   : TEXCOORD2;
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
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            half4 frag (Varyings IN, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                int count = (int)_BloodState.x;
                clip(count - 1.5);
                float3 P = IN.positionWS;

                // ── Where on the cut this pixel lies: its nearest point on the line ──────
                float bestD2 = 1e9, s = 0.0, age = -1.0;
                float3 side = 0;
                [loop] for (int i = 0; i < MAX_LINE - 1; i++)
                {
                    if (i + 1 >= count) break;
                    float3 a = _BloodLine[i].xyz, b = _BloodLine[i + 1].xyz;
                    float3 ab = b - a;
                    float t = saturate(dot(P - a, ab) / max(dot(ab, ab), 1e-10));
                    float3 q = a + ab * t;
                    float d2 = dot(P - q, P - q);
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        s = lerp(_BloodLine[i].w, _BloodLine[i + 1].w, t);
                        float ageA = _BloodLineAge[i].x, ageB = _BloodLineAge[i + 1].x;
                        age = (ageA < 0.0 || ageB < 0.0) ? min(ageA, ageB) : lerp(ageA, ageB, t);
                        side = P - q;
                    }
                }
                clip(age); // the blade has not been here: no blood
                float r = sqrt(bestD2);
                float reach = 1.0 - smoothstep(_Reach - _ReachSoft, _Reach, r);
                clip(reach - 0.002);

                // ── Welling: wherever the blade has passed ──────────────────────────────
                float well = saturate(age / _FillSeconds);
                well = well * (2.0 - well);

                // ── Flow: a front running DOWN the cut from its upper end ───────────────
                float flowAge = _BloodState.z - _FlowDelay;
                float head = max(flowAge, 0.0) * _FlowSpeed;
                // Across-coordinate for the unevenness and streaks: distance from the line, signed
                // by which side of it the pixel lies (stable per side, no seam down the middle).
                float across = r * (dot(side, cross(float3(0, 1, 0), _BloodLine[min(count - 1, 1)].xyz - _BloodLine[0].xyz)) >= 0.0 ? 1.0 : -1.0);
                float lobe = (ValueNoise(float2(across / 0.004, 3.7)) - 0.5) * _FrontLobes;
                float flow = flowAge > 0.0 ? 1.0 - smoothstep(head - _FrontSoft, head, s + lobe) : 0.0;

                // Streaks along the flow, drifting downstream: the blood itself moving.
                float drift = max(flowAge, 0.0) * _FlowSpeed * _StreakDrift;
                float streak = ValueNoise(float2(across / _StreakAcross, (s - drift) / _StreakAlong));
                float lower = saturate(s / max(_BloodState.y, 1e-4));
                float frontBead = smoothstep(_FrontSoft * 2.0, 0.0, abs(s + lobe - head)) * flow;

                float cover = max(well * _WellCover, flow) * reach;
                float thick = saturate(flow * lerp(0.55, 1.0, lower * _Pooling) * (1.0 - _Streaks + _Streaks * streak)
                                       + frontBead * 0.35 + well * 0.2);
                float alpha = cover * _MaxAlpha;
                clip(alpha - 0.004);

                // ── Shading: a wet film whose relief follows its own thickness ──────────
                float3 V = GetWorldSpaceNormalizeViewDir(P);
                float3 N = normalize(IN.normalWS);
                if (!front) N = -N;
                float h = thick * _Bump * 0.001;
                float3 dpdx = ddx(P), dpdy = ddy(P);
                float3 r1 = cross(dpdy, N), r2 = cross(N, dpdx);
                float det = dot(dpdx, r1);
                if (abs(det) > 1e-14)
                    N = normalize(abs(det) * N - sign(det) * (ddx(h) * r1 + ddy(h) * r2));
                if (dot(N, V) < 0.0) N = -N;

                half3 albedo = lerp(_ThinColor.rgb, _DeepColor.rgb, thick);
                Light light = GetMainLight();
                half ndl = saturate(dot(N, light.direction));
                half3 lit = max(SampleSH(N) + light.color * (0.3 + 0.7 * ndl), _MinLight.xxx);
                half3 colour = albedo * lit;

                half wet = lerp(0.5, 1.0, thick);
                float3 H = normalize(light.direction + V);
                float3 H2 = normalize(float3(0, 1, 0) + V); // the theatre lamp overhead
                colour += light.color * pow(saturate(dot(N, H)), _Gloss) * _Specular * wet;
                colour += pow(saturate(dot(N, H2)), _Gloss) * _LampSpecular * wet;
                half fresnel = pow(1.0 - saturate(dot(N, V)), 5.0) * _Rim * wet;
                colour += albedo * 1.5 * fresnel + 0.04 * fresnel;

                colour = MixFog(colour, IN.fogFactor);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
