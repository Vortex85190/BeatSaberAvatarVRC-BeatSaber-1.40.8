Shader "VRCBS/BeatSaberToon"
{
    Properties
    {
        [Header(Base)]
        _MainTex ("Main Texture", 2D) = "white" {}
        _Color ("Base Color", Color) = (1, 1, 1, 1)
        _Brightness ("Brightness", Range(0.2, 2.0)) = 1.0

        [Header(Normal)]
        [NoScaleOffset] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0.0, 2.0)) = 1.0

        [Header(Toon Shading)]
        _ShadowColor ("Shadow Tint", Color) = (0.72, 0.72, 0.80, 1)
        _ShadowThreshold ("Shadow Threshold", Range(-0.5, 0.8)) = 0.08
        _ShadowSmoothness ("Shadow Smoothness", Range(0.005, 0.5)) = 0.14
        _MinLight ("Minimum Ambient Light", Range(0.05, 0.85)) = 0.35

        [Header(Fur Rim and Specular)]
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimPower ("Rim Power", Range(0.5, 8.0)) = 3.2
        _RimIntensity ("Rim Intensity", Range(0.0, 1.5)) = 0.22
        _SpecularIntensity ("Specular Intensity", Range(0.0, 1.0)) = 0.08
        _Glossiness ("Smoothness", Range(0.05, 1.0)) = 0.35

        [Header(Emission)]
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionStrength ("Emission Strength", Range(0.0, 4.0)) = 1.0

        [Header(AudioLink Beat Saber Music)]
        [Toggle] _AudioLinkEnabled ("Enable AudioLink", Float) = 0
        _AudioLinkStrength ("AudioLink Boost", Range(0.0, 4.0)) = 1.6
        _AudioLinkBand ("AudioLink Band (0=Bass 1=LowMid 2=HighMid 3=Treble)", Range(0, 3)) = 0

        [Header(Beat Saber Bloom and Cutout)]
        _BloomAlpha ("Base Bloom Alpha", Range(0.0, 1.0)) = 0.0
        _EmissionBloom ("Emission Bloom", Range(0.0, 1.0)) = 0.25
        [Toggle] _AlphaCutout ("Enable Alpha Cutout", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "IgnoreProjector" = "True"
        }
        LOD 200
        Cull [_Cull]
        ZWrite On

        Pass
        {
            Name "FORWARDBASE"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            half _Brightness;

            sampler2D _BumpMap;
            half _BumpScale;

            fixed4 _ShadowColor;
            half _ShadowThreshold;
            half _ShadowSmoothness;
            half _MinLight;

            fixed4 _RimColor;
            half _RimPower;
            half _RimIntensity;
            half _SpecularIntensity;
            half _Glossiness;

            sampler2D _EmissionMap;
            float4 _EmissionMap_ST;
            half4 _EmissionColor;
            half _EmissionStrength;

            half _AudioLinkEnabled;
            half _AudioLinkStrength;
            half _AudioLinkBand;
            half4 _VrcBsAudioBands;
            half _VrcBsAudioGlobalIntensity;

            half _BloomAlpha;
            half _EmissionBloom;
            half _AlphaCutout;
            half _Cutoff;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                float2 uvEm : TEXCOORD5;
                half3 vertexAmbient : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.uvEm = TRANSFORM_TEX(v.uv, _EmissionMap);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;

                float3 wNormal = UnityObjectToWorldNormal(v.normal);
                float3 wTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                float3 wBitangent = cross(wNormal, wTangent) * tangentSign;

                o.worldNormal = wNormal;
                o.worldTangent = wTangent;
                o.worldBitangent = wBitangent;
                // Evaluate ambient spherical harmonics per-vertex instead of per-pixel for VR FPS!
                o.vertexAmbient = max(ShadeSH9(half4(wNormal, 1.0)), half3(_MinLight, _MinLight, _MinLight));
                return o;
            }

            half4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                fixed4 tex = tex2D(_MainTex, i.uv) * _Color;
                if (_AlphaCutout > 0.5)
                {
                    clip(tex.a - _Cutoff);
                }

                // Skip bump texture lookup & TBN math when _BumpScale is 0
                half3 wN = normalize(i.worldNormal) * (facing >= 0 ? 1.0h : -1.0h);
                half3 N = wN;
                UNITY_BRANCH
                if (_BumpScale > 0.001h)
                {
                    half3 tNormal = UnpackScaleNormal(tex2D(_BumpMap, i.uv), _BumpScale);
                    half3 wT = normalize(i.worldTangent);
                    half3 wB = normalize(i.worldBitangent);
                    N = normalize(wT * tNormal.x + wB * tNormal.y + wN * tNormal.z);
                }

                half3 V = normalize(_WorldSpaceCameraPos - i.worldPos);

                // Combine Beat Saber directional light with compile-time constant studio fallback
                half3 L = _WorldSpaceLightPos0.xyz;
                half lightLen = length(L);
                L = lightLen > 0.001h ? (L / lightLen) : half3(0.348h, 0.846h, -0.398h);

                half3 dirColor = _LightColor0.rgb;
                half dirLuma = dot(dirColor, half3(0.299h, 0.587h, 0.114h));
                half3 effectiveLight = dirLuma > 0.05h ? dirColor : half3(0.95h, 0.96h, 1.0h);

                half ndotl = dot(N, L);
                half toonRamp = smoothstep(_ShadowThreshold - _ShadowSmoothness, _ShadowThreshold + _ShadowSmoothness, ndotl);

                half3 litColor = lerp(_ShadowColor.rgb * i.vertexAmbient, effectiveLight, toonRamp);
                litColor = max(litColor, _ShadowColor.rgb * _MinLight);

                // Soft fur Fresnel rim light
                half ndotv = saturate(dot(N, V));
                half rim = pow(1.0h - ndotv, _RimPower) * _RimIntensity * (0.35h + 0.65h * toonRamp);

                // Lightweight Blinn-Phong specular
                half3 H = normalize(L + V);
                half specPow = lerp(8.0h, 96.0h, _Glossiness);
                half spec = pow(saturate(dot(N, H)), specPow) * _SpecularIntensity * toonRamp;

                // Branch-skip emission texture lookup on non-emissive materials (+ VRChat-style AudioLink neon light wave!)
                half3 emission = 0;
                half audioEnergy = 0;
                half3 audioRimBoost = 0;
                UNITY_BRANCH
                if (_EmissionStrength > 0.001h && dot(_EmissionColor.rgb, half3(1, 1, 1)) > 0.001h)
                {
                    half3 emSample = tex2D(_EmissionMap, i.uvEm).rgb;
                    if (_AudioLinkEnabled > 0.5h && _VrcBsAudioGlobalIntensity > 0.001h)
                    {
                        half b0 = _VrcBsAudioBands.x;
                        half b1 = _VrcBsAudioBands.y;
                        half b2 = _VrcBsAudioBands.z;
                        half b3 = _VrcBsAudioBands.w;
                        audioEnergy = (_AudioLinkBand < 0.5h) ? b0 : ((_AudioLinkBand < 1.5h) ? b1 : ((_AudioLinkBand < 2.5h) ? b2 : b3));

                        // True VRChat dark-to-blinding-neon contrast + traveling light wave along avatar body!
                        half wave = pow(0.5h + 0.5h * sin(i.worldPos.y * 8.5h - _Time.y * 7.0h + _AudioLinkBand * 1.4h), 2.5h);
                        half punch = pow(saturate(audioEnergy), 1.3h) * _AudioLinkStrength * _VrcBsAudioGlobalIntensity;
                        half emBoost = 0.04h + punch * (0.75h + 0.55h * wave);
                        half3 emNorm = _EmissionColor.rgb / max(0.001h, max(_EmissionColor.r, max(_EmissionColor.g, _EmissionColor.b)));
                        half coreHeat = saturate((punch - 0.5h) * 0.5h);
                        half3 flashCol = lerp(emNorm, half3(1, 1, 1), coreHeat * 0.55h);
                        emission = emSample * flashCol * (_EmissionStrength * emBoost);
                        // Colored neon light spill on Fresnel rim edges!
                        audioRimBoost = emNorm * pow(1.0h - ndotv, max(1.5h, _RimPower * 0.8h)) * saturate(punch * 0.85h);
                    }
                    else
                    {
                        emission = emSample * _EmissionColor.rgb * _EmissionStrength;
                    }
                }

                half3 finalRgb = tex.rgb * litColor * _Brightness + _RimColor.rgb * rim * tex.rgb + audioRimBoost + effectiveLight * spec + emission;

                // Beat Saber uses framebuffer alpha as bloom mask on opaque objects (HDR half4 preserves full neon glow!).
                half emLuma = saturate(dot(emission, half3(0.299h, 0.587h, 0.114h)));
                half bloomMask = (_AudioLinkEnabled > 0.5h && _VrcBsAudioGlobalIntensity > 0.001h)
                    ? saturate(audioEnergy * 1.15h * _VrcBsAudioGlobalIntensity)
                    : _EmissionBloom;
                half bloomA = saturate(_BloomAlpha + emLuma * bloomMask);

                return half4(finalRgb, bloomA);
            }
            ENDCG
        }
    }

    FallBack Off
}
