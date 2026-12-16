Shader "VRCBS/BeatSaberToonTransparent"
{
    Properties
    {
        [Header(Base)]
        _MainTex ("Main Texture", 2D) = "white" {}
        _Color ("Base Color", Color) = (1, 1, 1, 0.85)
        _Brightness ("Brightness", Range(0.2, 2.0)) = 1.0

        [Header(Toon Shading)]
        _ShadowColor ("Shadow Tint", Color) = (0.75, 0.75, 0.82, 1)
        _ShadowThreshold ("Shadow Threshold", Range(-0.5, 0.8)) = 0.08
        _ShadowSmoothness ("Shadow Smoothness", Range(0.005, 0.5)) = 0.16
        _MinLight ("Minimum Ambient Light", Range(0.1, 0.9)) = 0.40

        [Header(Rim and Emission)]
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimPower ("Rim Power", Range(0.5, 8.0)) = 3.0
        _RimIntensity ("Rim Intensity", Range(0.0, 1.5)) = 0.25
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionStrength ("Emission Strength", Range(0.0, 4.0)) = 1.0

        [Header(AudioLink Beat Saber Music)]
        [Toggle] _AudioLinkEnabled ("Enable AudioLink", Float) = 0
        _AudioLinkStrength ("AudioLink Boost", Range(0.0, 4.0)) = 1.6
        _AudioLinkBand ("AudioLink Band (0=Bass 1=LowMid 2=HighMid 3=Treble)", Range(0, 3)) = 0

        [Header(Rendering)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 0
        [Toggle] _ZWrite ("ZWrite", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }
        LOD 200
        Cull [_Cull]
        ZWrite [_ZWrite]
        Blend SrcAlpha OneMinusSrcAlpha, Zero One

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

            fixed4 _ShadowColor;
            half _ShadowThreshold;
            half _ShadowSmoothness;
            half _MinLight;

            fixed4 _RimColor;
            half _RimPower;
            half _RimIntensity;

            sampler2D _EmissionMap;
            float4 _EmissionMap_ST;
            half4 _EmissionColor;
            half _EmissionStrength;

            half _AudioLinkEnabled;
            half _AudioLinkStrength;
            half _AudioLinkBand;
            half4 _VrcBsAudioBands;
            half _VrcBsAudioGlobalIntensity;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uvEm : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float3 worldNormal : TEXCOORD3;
                half3 vertexAmbient : TEXCOORD4;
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
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.vertexAmbient = max(ShadeSH9(half4(o.worldNormal, 1.0)), half3(_MinLight, _MinLight, _MinLight));
                return o;
            }

            half4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                fixed4 tex = tex2D(_MainTex, i.uv) * _Color;
                half3 N = normalize(i.worldNormal) * (facing >= 0 ? 1.0h : -1.0h);
                half3 V = normalize(_WorldSpaceCameraPos - i.worldPos);

                half3 L = _WorldSpaceLightPos0.xyz;
                half lightLen = length(L);
                L = lightLen > 0.001h ? (L / lightLen) : half3(0.348h, 0.846h, -0.398h);

                half3 dirColor = _LightColor0.rgb;
                half dirLuma = dot(dirColor, half3(0.299h, 0.587h, 0.114h));
                half3 effectiveLight = dirLuma > 0.05h ? dirColor : half3(0.95h, 0.96h, 1.0h);

                half ndotl = dot(N, L);
                half toonRamp = smoothstep(_ShadowThreshold - _ShadowSmoothness, _ShadowThreshold + _ShadowSmoothness, ndotl);
                half3 litColor = max(lerp(_ShadowColor.rgb * i.vertexAmbient, effectiveLight, toonRamp), _ShadowColor.rgb * _MinLight);

                half rim = pow(1.0h - saturate(dot(N, V)), _RimPower) * _RimIntensity;
                half3 emission = 0;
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
                        half audioEnergy = (_AudioLinkBand < 0.5h) ? b0 : ((_AudioLinkBand < 1.5h) ? b1 : ((_AudioLinkBand < 2.5h) ? b2 : b3));
                        half wave = pow(0.5h + 0.5h * sin(i.worldPos.y * 8.5h - _Time.y * 7.0h + _AudioLinkBand * 1.4h), 2.5h);
                        half punch = pow(saturate(audioEnergy), 1.3h) * _AudioLinkStrength * _VrcBsAudioGlobalIntensity;
                        half emBoost = 0.05h + punch * (0.75h + 0.55h * wave);
                        half3 emNorm = _EmissionColor.rgb / max(0.001h, max(_EmissionColor.r, max(_EmissionColor.g, _EmissionColor.b)));
                        half coreHeat = saturate((punch - 0.5h) * 0.5h);
                        half3 flashCol = lerp(emNorm, half3(1, 1, 1), coreHeat * 0.55h);
                        emission = emSample * flashCol * (_EmissionStrength * emBoost);
                    }
                    else
                    {
                        emission = emSample * _EmissionColor.rgb * _EmissionStrength;
                    }
                }

                half3 finalRgb = tex.rgb * litColor * _Brightness + _RimColor.rgb * rim + emission;
                return half4(finalRgb, tex.a);
            }
            ENDCG
        }
    }

    FallBack Off
}
