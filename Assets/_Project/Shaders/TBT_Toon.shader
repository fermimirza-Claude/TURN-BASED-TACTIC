// TBT/Toon — shader cel-shading ringan untuk URP (Android, Tahap 17b).
//
// Model pencahayaan (per piksel, hanya main light + ambient SH — murah untuk GPU mobile):
//   t      = saturate(N·L) * shadowAttenuation          // 0 = gelap penuh, 1 = terang penuh
//   band   = Σ smoothstep(i/steps - w, i/steps + w, t) / (steps-1),  i = 1..steps-1
//            → kuantisasi t menjadi 2 atau 3 tingkat (0, [0.5], 1) dengan tepi selebar w (anti-aliasing kecil).
//   light  = max(lerp(_ShadowTint, mainLight.color, band) + SH(N) * _AmbientStrength, max(_MinLight, _TBT_MinLightGlobal))
//   rim    = (1 - saturate(N·V))^_RimPower * _RimStrength * lerp(0.6, 1, band) * (1 + _TBT_RimBoost)
//            // rim sedikit redup di sisi gelap; _TBT_RimBoost dinaikkan MapBuilder di peta gelap (senja/malam)
//   warna  = albedo * light + rim * _RimColor, lalu fog (MixFog).
//
// Albedo = _BaseMap * _BaseColor (* vertex color jika _VERTEX_COLOR menyala; matikan untuk primitive tanpa vertex color).
// Atlas palet 256x256 (Tahap 17a) bekerja lewat tiling/offset _BaseMap_ST; MaterialPropertyBlock juga didukung.
// SRP Batcher: semua properti material ada di CBUFFER UnityPerMaterial yang sama di semua pass.
// Tahap 20:
//  - _TBT_MinLightGlobal / _TBT_RimBoost = properti GLOBAL (Shader.SetGlobalFloat dari MapBuilder per waktu/biome),
//    di luar CBUFFER → tidak memecah SRP Batcher. Default 0 = perilaku lama.
//  - _ALPHATEST_ON (shader_feature): alpha clip untuk decal lantai (retakan, rumput, lendir). Varian ini hanya ikut build
//    bila ada material ASET yang menyalakannya (M_MapDecal dibuat Stage20VisualPassSetup).
// Tahap 17d v3 (kualitas rilis): _SURFACE_MAP (shader_feature, material model palet saja) membaca atlas kedua
//  PAL_Surface dengan UV yang SAMA dengan _BaseMap (satu sel per bagian, tetap 1 material / 1 draw call per mesh):
//    R = metallic, G = smoothness, B = emission mask.
//    diffuse  *= 1 - 0.45 * metallic                         // logam memantulkan, bukan menyebar
//    spec      = step-lembut(pow(N·H, lerp(8, 96, smooth))) * smooth * _SpecStrength * lightColor * shadow
//                warna spec = lerp(putih, albedo, metallic)  // highlight logam berwarna, plastik/kaca putih
//    reflect   = SH(reflect(-V, N)) * metallic * smooth * 0.6 // pantulan lingkungan murah (tanpa cubemap)
//    emission  = albedo * mask * _EmissionStrength           // > 1 → tertangkap Bloom (threshold 1.0)
//  Material lain (lantai, prop) tidak menyalakan keyword → tidak ada biaya tambahan.
Shader "TBT/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map (Palet)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [IntRange] _Steps ("Cel Steps (2/3)", Range(2, 3)) = 3
        _StepSoftness ("Step Softness", Range(0.001, 0.2)) = 0.02
        _ShadowTint ("Shadow Tint", Color) = (0.45, 0.48, 0.62, 1)
        _AmbientStrength ("Ambient Strength", Range(0, 1)) = 0.35
        _MinLight ("Min Light (keterbacaan malam)", Range(0, 1)) = 0.32
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.35
        [Toggle(_SURFACE_MAP)] _UseSurfaceMap ("Use Surface Map (R metal, G smooth, B emisi)", Float) = 0
        [NoScaleOffset] _SurfaceMap ("Surface Map", 2D) = "black" {}
        _SpecStrength ("Specular Strength", Range(0, 2)) = 0.9
        _EmissionStrength ("Emission Strength (HDR)", Range(0, 6)) = 2.6
        [Toggle(_VERTEX_COLOR)] _UseVertexColor ("Use Vertex Color", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip (decal)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_SurfaceMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Steps;
            half _StepSoftness;
            half4 _ShadowTint;
            half _AmbientStrength;
            half _MinLight;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            half _UseVertexColor;
            half _AlphaClip;
            half _Cutoff;
            half _UseSurfaceMap;
            half _SpecStrength;
            half _EmissionStrength;
        CBUFFER_END

        // Global (bukan per material): diatur MapBuilder sesuai waktu & biome.
        half _TBT_MinLightGlobal;
        half _TBT_RimBoost;
        ENDHLSL

        // ------------------------------------------------------------------
        // Pass utama
        // ------------------------------------------------------------------
        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _VERTEX_COLOR
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SURFACE_MAP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 color : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            // Kuantisasi 0..1 menjadi 2 atau 3 tingkat dengan tepi lembut selebar _StepSoftness.
            half CelBand(half t)
            {
                half steps = clamp(round(_Steps), 2.0h, 3.0h);
                half band = smoothstep(1.0h / steps - _StepSoftness, 1.0h / steps + _StepSoftness, t);
                // Tingkat ke-2 hanya ada bila steps = 3 (batas di 2/3).
                band += (steps > 2.5h) ? smoothstep(2.0h / steps - _StepSoftness, 2.0h / steps + _StepSoftness, t) : 0.0h;
                return band / (steps - 1.0h);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                #if defined(_VERTEX_COLOR)
                    albedo *= input.color;
                #endif
                #if defined(_ALPHATEST_ON)
                    clip(albedo.a - _Cutoff);
                #endif

                half3 normalWS = normalize(input.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half nDotL = saturate(dot(normalWS, mainLight.direction));
                half t = nDotL * mainLight.shadowAttenuation;
                half band = CelBand(t);

                half3 lighting = lerp(_ShadowTint.rgb * mainLight.color, mainLight.color, band);
                lighting += SampleSH(normalWS) * _AmbientStrength;
                // Lantai bawah: di peta malam unit tetap terbaca di layar HP (siluet tidak jadi hitam pekat).
                lighting = max(lighting, max(_MinLight, _TBT_MinLightGlobal).xxx);

                half3 viewWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                half rim = pow(1.0h - saturate(dot(normalWS, viewWS)), _RimPower) * _RimStrength * lerp(0.6h, 1.0h, band)
                         * (1.0h + _TBT_RimBoost);

                half3 color;
                #if defined(_SURFACE_MAP)
                    // Sampler palet (Point, clamp) dipakai ulang: kedua atlas punya tata letak sel yang sama.
                    half3 surface = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_BaseMap, input.uv).rgb;
                    half metallic = surface.r;
                    half smoothness = surface.g;

                    half3 halfDir = normalize(mainLight.direction + viewWS);
                    half nDotH = saturate(dot(normalWS, halfDir));
                    half specPower = lerp(8.0h, 96.0h, smoothness);
                    // Highlight juga dikuantisasi (tepi tegas ala toon) dan hanya di sisi terang/bukan bayangan.
                    half specRaw = pow(nDotH, specPower) * band;
                    half spec = smoothstep(0.45h - _StepSoftness, 0.45h + _StepSoftness, specRaw) * smoothness * _SpecStrength;
                    half3 specColor = lerp(half3(1.0h, 1.0h, 1.0h), albedo.rgb, metallic) * mainLight.color;

                    half3 reflectDir = reflect(-viewWS, normalWS);
                    half3 envReflect = SampleSH(reflectDir) * metallic * smoothness * 0.6h * albedo.rgb;

                    color = albedo.rgb * lighting * (1.0h - 0.45h * metallic) + spec * specColor + envReflect
                          + rim * _RimColor.rgb + albedo.rgb * surface.b * _EmissionStrength;
                #else
                    color = albedo.rgb * lighting + rim * _RimColor.rgb;
                #endif
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Bayangan (dipakai cahaya matahari)
        // ------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Diisi URP saat merender shadow map (arah / posisi cahaya yang sedang dirender).
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                // Geser posisi sepanjang normal & arah cahaya (depth/normal bias dari URP asset) untuk mencegah shadow acne.
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // Depth (depth prepass / depth texture)
        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }

    // Tanpa URP shader ini tidak didukung → Unity memakai fallback agar tidak pink.
    FallBack "Diffuse"
}
