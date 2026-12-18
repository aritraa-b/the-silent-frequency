// THE SILENT FREQUENCY - stylised night sky: blue gradient, moon disc with halo, stars fading toward the horizon.
Shader "TSF/NightSky"
{
    Properties
    {
        _Top ("Zenith", Color) = (0.025, 0.04, 0.085, 1)
        _Horizon ("Horizon", Color) = (0.12, 0.17, 0.27, 1)
        _Ground ("Below horizon", Color) = (0.05, 0.07, 0.1, 1)
        _MoonDir ("Moon direction", Vector) = (0.4, 0.6, -0.7, 0)
        _MoonColor ("Moon", Color) = (1.0, 0.97, 0.9, 1)
        _MoonSize ("Moon radius (rad)", Float) = 0.045
        _HaloColor ("Halo", Color) = (0.32, 0.42, 0.68, 1)
        _HaloSize ("Halo falloff", Float) = 0.22
        _Stars ("Star brightness", Float) = 0.5
        _StarDensity ("Star threshold (higher = fewer)", Float) = 0.986
        _StarSize ("Star size", Float) = 0.24
        _Exposure ("Exposure", Float) = 1.0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Top, _Horizon, _Ground, _MoonDir, _MoonColor, _HaloColor;
            float _MoonSize, _HaloSize, _Stars, _Exposure, _StarDensity, _StarSize;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float hash21 (float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float3 col = h >= 0 ? lerp(_Horizon.rgb, _Top.rgb, smoothstep(0.0, 0.65, h))
                                    : lerp(_Horizon.rgb, _Ground.rgb, smoothstep(0.0, 0.2, -h));

                float3 md = normalize(_MoonDir.xyz);
                float ang = acos(saturate(dot(d, md)));
                float disc = 1.0 - smoothstep(_MoonSize * 0.9, _MoonSize, ang);
                // a few soft "maria" on the disc
                float3 side = normalize(cross(md, float3(0, 1, 0)) + 1e-4);
                float3 up = cross(side, md);
                float2 m = float2(dot(d - md, side), dot(d - md, up)) / max(_MoonSize, 1e-4);
                float maria = smoothstep(0.55, 0.0, length(m - float2(-0.25, 0.2))) * 0.18
                            + smoothstep(0.4, 0.0, length(m - float2(0.3, -0.25))) * 0.14
                            + smoothstep(0.3, 0.0, length(m - float2(0.15, 0.4))) * 0.1;
                float3 moon = _MoonColor.rgb * (1.4 - maria);
                float halo = exp(-ang / _HaloSize) * 0.55 + exp(-ang / (_MoonSize * 1.6)) * 0.5;

                // stars on a spherical grid, hidden near the horizon and in the moon's glow
                float2 sph = float2(atan2(d.x, d.z), asin(clamp(d.y, -1, 1))) * 95.0;
                float2 cell = floor(sph);
                float r = hash21(cell);
                float2 off = float2(hash21(cell + 17.1), hash21(cell + 31.7)) - 0.5;
                float star = step(_StarDensity, r) * smoothstep(_StarSize, 0.0, length(frac(sph) - 0.5 - off * 0.5));
                star *= (0.5 + 0.5 * hash21(cell + 7.7)) * _Stars * smoothstep(0.04, 0.35, h) * (1.0 - saturate(halo * 2.0));

                col += _HaloColor.rgb * halo + star;
                col = lerp(col, moon, disc);
                return float4(col * _Exposure, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
