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
                return o;
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                fixed4 tex = tex2D(_MainTex, i.uv) * _Color;
                if (_AlphaCutout > 0.5)
                {
                    clip(tex.a - _Cutoff);
                }

                // Tangent-space normal mapping (safe even with default flat bump)
                half3 tNormal = UnpackScaleNormal(tex2D(_BumpMap, i.uv), _BumpScale);
                float3 wN = normalize(i.worldNormal) * (facing >= 0 ? 1.0 : -1.0);
                float3 wT = normalize(i.worldTangent);
                float3 wB = normalize(i.worldBitangent);
                float3 N = normalize(wT * tNormal.x + wB * tNormal.y + wN * tNormal.z);

                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);

                // Combine Beat Saber directional light with a gentle front-top studio fallback
                // so furry avatars stay clearly readable even in dark Beat Saber environments.
                float3 L = _WorldSpaceLightPos0.xyz;
                float lightLen = length(L);
                float3 studioDir = normalize(float3(0.35, 0.85, -0.4));
                L = lightLen > 0.001 ? (L / lightLen) : studioDir;

                half3 dirColor = _LightColor0.rgb;
                half dirLuma = dot(dirColor, half3(0.299, 0.587, 0.114));
                half3 effectiveLight = dirLuma > 0.05 ? dirColor : half3(0.95, 0.96, 1.0);

                half ndotl = dot(N, L);
                half toonRamp = smoothstep(_ShadowThreshold - _ShadowSmoothness, _ShadowThreshold + _ShadowSmoothness, ndotl);

                half3 ambient = max(ShadeSH9(half4(N, 1.0)), half3(_MinLight, _MinLight, _MinLight));
                half3 litColor = lerp(_ShadowColor.rgb * ambient, effectiveLight, toonRamp);
                litColor = max(litColor, _ShadowColor.rgb * _MinLight);

                // Soft fur Fresnel rim light
                half ndotv = saturate(dot(N, V));
                half rim = pow(1.0 - ndotv, _RimPower) * _RimIntensity * (0.35 + 0.65 * toonRamp);

                // Lightweight Blinn-Phong specular
                float3 H = normalize(L + V);
                half specPow = lerp(8.0, 96.0, _Glossiness);
                half spec = pow(saturate(dot(N, H)), specPow) * _SpecularIntensity * toonRamp;

                // Emission
                half3 emTex = tex2D(_EmissionMap, i.uvEm).rgb;
                half3 emission = emTex * _EmissionColor.rgb * _EmissionStrength;

                half3 finalRgb = tex.rgb * litColor * _Brightness + _RimColor.rgb * rim * tex.rgb + effectiveLight * spec + emission;

                // Beat Saber uses framebuffer alpha as bloom mask on opaque objects.
                half emLuma = saturate(dot(emission, half3(0.299, 0.587, 0.114)));
                half bloomA = saturate(_BloomAlpha + emLuma * _EmissionBloom);

                return fixed4(finalRgb, bloomA);
            }
            ENDCG
        }
    }

    FallBack "Mobile/Diffuse"
}
