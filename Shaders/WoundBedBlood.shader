// Blood lying in an open wound — PROJECTED onto the tissue the eye sees inside it.
//
// The ribbon WoundBedBlood builds spans the wound's OPENING, just under its lips. It is a window,
// not the surface: each fragment reads the scene depth behind it, rebuilds the world point the
// eye actually sees there (the wound floor, a wall), and carries that point back into strip
// coordinates (arc along the wound, across it) with the ribbon's own frame. The pattern is
// anchored to THAT point, so in a headset both eyes put the blood on the tissue, not on the
// window. ⚠ A pattern drawn on the ribbon itself floats at lip height however it is coloured:
// stereo shows the depth (2026-10-09). Needs the camera depth texture (the Decal feature asks).
//
// What makes it read as BLOOD, not paint (rebuilt 2026-10-12 from headset views):
//   • A POOL, NOT A STRIPE - blood collects at the bottom. A pool LEVEL (depth below the lips)
//                 rises as the row wells (UV1.x = seconds since the blade passed); every seen
//                 surface deeper than the level is under blood, so the pool's outline follows
//                 the real wound floor, with a soft meniscus where it meets the walls.
//   • DEPTH COLOUR - Beer-Lambert: how far the tissue lies below the pool's surface sets opacity
//                 and colour: bright, see-through red at the edge, near-black-red where deep.
//   • A LIQUID SURFACE - the pool shades with its OWN flat, slowly rippling surface, so it takes
//                 sharp highlights from the main light and an overhead theatre lamp. Walls just
//                 above the level are wet with it, thinning upward. Nothing shimmers: the only
//                 motion is the pool rising as the wound fills.
// The old centre-biased noise drew a dark stripe down the middle with pale edges: paint.
// ⚠ STEREO. Single Pass Instanced / Multiview: keep every UNITY_* instancing and stereo macro,
// or the blood draws in one eye only (project guide §7). The depth texture is a per-eye array.
// ⚠ BLOOD ONLY BELOW THE LIPS (_MinBelow). Painting intact skin at lip height is the floating
// sheet seen in the headset on 2026-10-12; what runs over the skin is BloodRivulets' job.
// ⚠ Transparent, ZWrite Off, ZTest LEqual: a lip in front of the window still hides it.
Shader "SurgicalBlood/WoundBedBlood"
{
    Properties
    {
        [Header(Colour)]
        _DeepColor ("Deep Colour (thick)", Color) = (0.30, 0.008, 0.012, 1)
        _ThinColor ("Thin Colour (edges)", Color) = (0.66, 0.05, 0.045, 1)
        _MaxAlpha ("Max Opacity", Range(0, 1)) = 1

        [Header(Welling)]
        _FillSeconds ("Seconds To Well Up", Range(0.1, 30)) = 4
        _OpeningGate ("Opening Needed", Range(0.001, 1)) = 0.08

        [Header(Pool)]
        _PoolTop ("Pool Level When Welled (metres below the lips)", Range(0.0005, 0.02)) = 0.0028
        _LevelWobble ("Level Variation Along The Wound (metres)", Range(0, 0.004)) = 0.0008
        _Absorb ("Depth For Full Colour (metres)", Range(0.0001, 0.005)) = 0.0009
        _Meniscus ("Meniscus Width (metres)", Range(0.0001, 0.003)) = 0.0004

        [Header(Coat)]
        _Coat ("Blood Coat On Every Inside Surface", Range(0, 1)) = 0.8
        _CoatMinBelow ("Coat: Shallowest Surface (metres below the lips)", Range(0, 0.005)) = 0.0008
        _CoatAcross ("Coat: Reach Across The Gap (x half-width)", Range(0.3, 1)) = 0.8
        _CoatFacing ("Coat: Least Facing Out Of The Wound (cos)", Range(-1, 1)) = 0.1

        [Header(Wall Film)]
        _FilmOpacity ("Film Opacity", Range(0, 1)) = 0.5
        _FilmHeight ("Film Height Above The Pool (metres)", Range(0.0002, 0.01)) = 0.0025
        _CellSize ("Level Variation Scale (metres)", Range(0.001, 0.02)) = 0.004

        [Header(Projection)]
        _MaxDepth ("Deepest Surface Painted (metres below the lips)", Range(0.002, 0.08)) = 0.03
        _MinBelow ("Shallowest Surface Painted (metres below the lips)", Range(0, 0.01)) = 0.002
        _BelowFade ("Fade In Below That (metres)", Range(0.0002, 0.01)) = 0.0015
        _AcrossReach ("Reach Onto The Walls (x half-width)", Range(1, 2)) = 1.15

        [Header(Wet Look)]
        _Ripple ("Pool Surface Ripple", Range(0, 1)) = 0.12
        _Gloss ("Gloss (exponent)", Range(8, 1024)) = 400
        _Specular ("Main Light Specular", Range(0, 3)) = 1.1
        _LampSpecular ("Overhead Lamp Specular", Range(0, 3)) = 0.7
        _Rim ("Fresnel Sheen", Range(0, 1)) = 0.25
        _MinLight ("Least Light (keeps it red in shade)", Range(0, 1)) = 0.4

        [Header(Debug)]
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest (LEqual in use; Always only to find it)", Float) = 4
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
            Name "WoundBedBlood"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite Off
            ZTest [_ZTest]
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
                float _FillSeconds;
                half  _OpeningGate;
                float _PoolTop;
                float _LevelWobble;
                float _Absorb;
                float _Meniscus;
                half  _Coat;
                float _CoatMinBelow;
                float _CoatAcross;
                float _CoatFacing;
                half  _FilmOpacity;
                float _FilmHeight;
                float _CellSize;
                float _MaxDepth;
                float _MinBelow;
                float _BelowFade;
                float _AcrossReach;
                half  _Ripple;
                half  _Gloss;
                half  _Specular;
                half  _LampSpecular;
                half  _Rim;
                half  _MinLight;
                float _ZTest;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv0        : TEXCOORD0; // (arc metres, across -1..1)
                float4 uv1        : TEXCOORD1; // (seconds since cut, opening 0..1, half-width metres, 0)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 tangentWS   : TEXCOORD2;
                float4 strip       : TEXCOORD3; // arc, across, age, opening
                half   fogFactor   : TEXCOORD4;
                float  halfWidth   : TEXCOORD5;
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
                OUT.strip       = float4(IN.uv0, IN.uv1.xy);
                OUT.halfWidth   = IN.uv1.z;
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

            half4 frag (Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // ── The surface the eye sees through this window ─────────────────────────
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float raw = SampleSceneDepth(screenUV);
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
                #endif
                float3 seen = ComputeWorldSpacePosition(screenUV, raw, UNITY_MATRIX_I_VP);

                float3 n = normalize(IN.normalWS);                             // out of the skin
                float3 t = normalize(IN.tangentWS - n * dot(IN.tangentWS, n)); // along the wound
                float3 b = cross(n, t);                                        // across it (C#: Cross(n, along))
                float3 d = seen - IN.positionWS;
                float below = -dot(d, n);
                clip(_MaxDepth - below); // no depth (far plane), or deeper than any wound floor

                float halfWidth = max(IN.halfWidth, 1e-4);
                float arc = IN.strip.x + dot(d, t);
                float across = IN.strip.y + dot(d, b) / halfWidth;
                float age = IN.strip.z, opening = IN.strip.w;

                // Welling: none at the blade, full once the row has bled for _FillSeconds.
                float fill = saturate(age / _FillSeconds);
                fill = fill * (2.0 - fill); // a fresh wound bleeds hardest
                fill *= smoothstep(0.0, _OpeningGate, opening);
                clip(fill - 0.001);

                // ⚠ ONLY INSIDE THE TRENCH: never on intact skin at lip height (the floating
                // sheet, 2026-10-12), and never past the measured gap's walls.
                float lateral = 1.0 - smoothstep(0.85, _AcrossReach, abs(across));
                float mask = lateral * smoothstep(_MinBelow, _MinBelow + _BelowFade, below);
                // The coat reaches shallower surfaces than the pool — a wound's ends are shallow —
                // and pays for it by keeping to the MIDDLE of the measured gap, where there is no
                // intact skin to land on.
                float coatMask = (1.0 - smoothstep(_CoatAcross - 0.15, _CoatAcross, abs(across)))
                               * smoothstep(_CoatMinBelow, _CoatMinBelow + 0.0008, below);

                // ⚠ BLOOD LIES ON WHAT FACES UP OUT OF THE WOUND, never on an overhang. A raised
                // flap's turned face took the coat and read as a bent sheet floating over the knee
                // (2026-10-13). Facing is the tissue's own, from the depth it was seen at.
                float3 nSeen = cross(ddy(seen), ddx(seen));
                nSeen = dot(nSeen, nSeen) > 1e-14 ? normalize(nSeen) : n;
                if (dot(nSeen, GetWorldSpaceNormalizeViewDir(seen)) < 0.0) nSeen = -nSeen;
                float facing = smoothstep(_CoatFacing - 0.15, _CoatFacing + 0.15, dot(nSeen, n));

                clip(max(mask, coatMask) - 0.004);

                // ── The pool: everything deeper than its level is under blood ────────────
                // ⚠ STILL, NOT JITTERING: the only motion in the wound is the pool RISING as it fills.
                // A level and a surface that shimmered in place read as "random objects with minute
                // movement" in the headset (2026-10-12), not as liquid.
                float wob = (ValueNoise(float2(arc / (_CellSize * 3.0), 0.5)) - 0.5) * _LevelWobble;
                float level = lerp(_MaxDepth, _PoolTop, fill) + wob;
                float poolThick = below - level;
                float pool = smoothstep(0.0, _Meniscus, poolThick);
                float absorb = 1.0 - exp(-max(poolThick, 0.0) / _Absorb); // Beer-Lambert

                // ── The film: the walls just above the pool are wet with it, thinning upward ──
                // ⚠ SMOOTH, NEVER THRESHOLDED NOISE: noise patches on a wall seen side-on drew as
                // red shards inside the wound (2026-10-12).
                float above = level - below;
                float film = _FilmOpacity * fill * (1.0 - smoothstep(0.0, _FilmHeight, above)) * (1.0 - pool);
                // ⚠ A FRESH INCISION IS BLOODY ALL OVER ITS INSIDE, not only where it is deep. Where
                // the wound is shallower than the pool level (its ends) the pool never reached and
                // the tissue showed bare and grey (2026-10-12). Every inside surface takes a coat.
                float coat = _Coat * fill * (1.0 - pool) * coatMask * facing;

                float alpha = max(max(pool * lerp(0.4, 1.0, absorb), film) * mask, coat) * _MaxAlpha;
                film = max(film, coat);
                clip(alpha - 0.004);

                // ── Normals: the pool's own liquid surface; the film follows the tissue ──
                float3 V = GetWorldSpaceNormalizeViewDir(seen);
                float3 ns = cross(ddy(seen), ddx(seen));
                ns = dot(ns, ns) > 1e-14 ? normalize(ns) : n;
                if (dot(ns, V) < 0.0) ns = -ns;
                float3 filmN = normalize(lerp(n, ns, 0.8));

                float2 rp = float2(arc, across * halfWidth) / (_CellSize * 1.5);
                const float re = 0.05;
                float r0 = ValueNoise(rp), rA = ValueNoise(rp + float2(re, 0)), rB = ValueNoise(rp + float2(0, re));
                float3 poolN = normalize(n - (t * (rA - r0) + b * (rB - r0)) / re * _Ripple);
                float3 N = normalize(lerp(filmN, poolN, pool));

                float thick = saturate(max(pool * absorb, film * 0.5));
                half3 albedo = lerp(_ThinColor.rgb, _DeepColor.rgb, thick);

                // ⚠ Kept RED in shade: the theatre's ambient is grey-green; a light floor keeps the
                // hue, the rim reflects the blood's own colour, only the specular is white.
                Light light = GetMainLight();
                half ndl = saturate(dot(N, light.direction));
                half3 lit = max(SampleSH(N) + light.color * (0.3 + 0.7 * ndl), _MinLight.xxx);
                half3 colour = albedo * lit;

                half wet = lerp(0.45, 1.0, pool); // a pool mirrors; a film is duller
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

    Fallback Off
}
