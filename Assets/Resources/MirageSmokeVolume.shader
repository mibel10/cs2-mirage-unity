Shader "Mirage/SmokeVolume" {
    Properties {
        _CenterRadius ("Smoke center and radius", Vector) = (0,0,0,1)
        _Hole ("Hole center and radius", Vector) = (0,0,0,0)
        _HoleDir ("Tunnel direction and length", Vector) = (0,0,0,0)
        _SmokeVertical ("Vertical wall limits", Vector) = (3.2,3.2,0,0)
        _SmokeOpacity ("Lifetime opacity", Range(0,1)) = 1
        _Samples ("Ray samples", Range(7,18)) = 18
    }
    SubShader {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Front
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _CenterRadius, _Hole, _HoleDir;
            float _Samples, _SmokeOpacity;
            float2 _SmokeVertical;
            float _SmokeLimits[16];

            struct interpolator {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };
            interpolator vert(appdata_base v) {
                interpolator o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }
            fixed4 frag(interpolator i) : SV_Target {
                float3 eye = _WorldSpaceCameraPos;
                float3 ray = normalize(i.world - eye);
                float3 off = eye - _CenterRadius.xyz;
                float b = dot(off, ray);
                float d = b*b - dot(off, off) + _CenterRadius.w*_CenterRadius.w;
                clip(d - 0.00001);
                float r = sqrt(d);
                float nearT = max(0, -b-r);
                float farT = -b+r;
                float rawDepth = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen));
                float viewDepth = LinearEyeDepth(rawDepth);
                float viewZ = -mul((float3x3)UNITY_MATRIX_V, ray).z;
                farT = min(farT, viewDepth / max(0.0001, viewZ));
                clip(farT - nearT - 0.00001);

                int SAMPLES = clamp((int)_Samples, 7, 18);
                float stepSize = (farT - nearT) / SAMPLES;
                float density = 0;
                float light = 0;
                [loop] for (int n=0; n<SAMPLES; n++) {
                    float3 p = eye + ray * (nearT + (n + 0.5)*stepSize);
                    float3 delta = p - _CenterRadius.xyz;
                    float3 rel = delta / _CenterRadius.w;
                    float f = frac(atan2(delta.z, delta.x) / 6.28318530718 + 1) * 16;
                    int sector = ((int)floor(f)) % 16;
                    float l0 = _SmokeLimits[sector], l1 = _SmokeLimits[(sector + 1) % 16];
                    float limit = lerp(min(l0, l1), lerp(l0, l1, frac(f)), .60);
                    if (delta.y <= -_SmokeVertical.x || delta.y >= _SmokeVertical.y ||
                        dot(delta.xz, delta.xz) >= limit*limit)
                        continue;
                    float3 hole = p - _Hole.xyz;
                    float along = dot(hole, _HoleDir.xyz);
                    if (_HoleDir.w > 0 && along >= 0 && along <= _HoleDir.w)
                        hole -= along * _HoleDir.xyz;
                    float voidMask = (_Hole.w > 0 && (_HoleDir.w <= 0 || (along >= 0 && along <= _HoleDir.w)))
                        ? smoothstep(_Hole.w, _Hole.w*1.18, length(hole)) : 1;
                    float edge = saturate((1-length(rel))*5);
                    float eddy = sin(p.x*4.2 + p.y*3.7 + _Time.y*.95) * cos(p.z*5.3 - p.y*2.4 - _Time.y*.58);
                    float sampleWeight = edge * voidMask * stepSize;
                    density += sampleWeight * (4.5 + eddy*.45);
                    light += sampleWeight * (0.53 + rel.y*.12 + eddy*.08);
                }
                float tint = saturate(light / max(0.001, density / 4.5));
                return fixed4(tint*0.86, tint*0.92, tint, 1-exp(-density*_SmokeOpacity));
            }
            ENDCG
        }
    }
}
