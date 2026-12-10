// An old security monitor: black and white, scanlines, grain and a dark edge.
// Static = 1 shows pure snow (a camera with no signal).
Shader "FindTheExit/CCTV"
{
    Properties
    {
        _MainTex ("Camera Feed", 2D) = "black" {}
        _Tint ("Tint", Color) = (0.85, 0.95, 0.9, 1)
        _Static ("Static (0 = picture, 1 = snow)", Range(0, 1)) = 0
        _Brightness ("Brightness", Float) = 1.3
        _Seed ("Seed (so no two screens of snow match)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Tint;
            float _Static, _Brightness, _Seed;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 uv = i.uv;

                // Grain that changes 24 times a second, in chunky "pixels".
                float noise = Hash(floor(uv * float2(220, 160)) + floor(t * 24) * 1.37 + _Seed);

                float grey = dot(tex2D(_MainTex, uv).rgb, float3(0.299, 0.587, 0.114));
                // Snow: plus a bright band rolling down now and then.
                float band = smoothstep(0.96, 1.0, frac(uv.y * 1.5 - t * 0.35 + _Seed * 0.31));
                grey = lerp(grey, noise * 0.85 + band * 0.4, _Static);
                grey += (noise - 0.5) * 0.09;

                float scan = 0.82 + 0.18 * sin(uv.y * 900);
                float2 d = uv - 0.5;
                float edge = saturate(1.2 - dot(d, d) * 2.6);
                float flicker = 0.96 + 0.04 * sin(t * 50);

                float3 c = grey * scan * edge * flicker * _Brightness * _Tint.rgb;
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
