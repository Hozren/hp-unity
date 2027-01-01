Shader "Hidden/HP2/HallSun"
{
    Properties
    {
        [HideInInspector] _NeutralGlass ("Clear glass", Float) = 0
        _MainTex ("Surface", 2D) = "white" {}
        _HallWindow ("Window", Float) = 0
        _Masked ("Masked", Float) = 0
        _Cutoff ("Threshold", Float) = 0
        _ZWrite ("Solid", Float) = 1
        _ActorOpacity ("Opacity", Float) = 1
        _LumosAlpha ("Visible", Float) = 1
    }
    SubShader
    {
        Tags { "HallSurface"="Solid" }
        Pass
        {
            // R = transmitted light at the pane. G = nearest blocker in the
            // room, stored as reversed distance. Max resolves both in one pass.
            Cull Off ZWrite Off ZTest Always
            Blend One One
            BlendOp Max
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _NeutralGlass, _HallWindow, _Masked, _Cutoff, _ZWrite, _ActorOpacity, _LumosAlpha;
            float4 _SunPlane;
            struct Out { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float depth:TEXCOORD1; };
            Out vert(appdata_base v)
            {
                Out o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.depth = dot(_SunPlane,mul(unity_ObjectToWorld,v.vertex));
                return o;
            }
            float4 frag(Out i):SV_Target
            {
                clip(_ZWrite*_ActorOpacity*_LumosAlpha-.45);
                float4 t = tex2D(_MainTex,i.uv);
                clip(t.a-max(_Cutoff,.5*_Masked));
                float glass = smoothstep(.015,.095,t.b-t.r)*smoothstep(.18,.56,t.b);
                if (_NeutralGlass>.5)
                {
                    float chroma=max(t.r,max(t.g,t.b))-min(t.r,min(t.g,t.b));
                    glass=max(glass,(1-smoothstep(.07,.18,chroma))*smoothstep(.27,.6,t.b));
                }
                return float4(abs(i.depth)<.0143 ? _HallWindow*glass : 0,
                              i.depth>.0143 ? saturate(1-i.depth) : 0,0,0);
            }
            ENDCG
        }
    }
    SubShader
    {
        Tags { "HallSurface"="Unlit" }
        // Self-lit panes have bright glass and dark tracery. Unlit decals
        // and sky surfaces must not become opaque blockers.
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One One
            BlendOp Max
            ColorMask R
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _HallWindow, _LumosAlpha;
            float4 _SunPlane;
            struct Out { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float depth:TEXCOORD1; };
            Out vert(appdata_base v)
            {
                Out o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                o.depth=dot(_SunPlane,mul(unity_ObjectToWorld,v.vertex));
                return o;
            }
            float4 frag(Out i):SV_Target
            {
                clip(_HallWindow*_LumosAlpha-.45);
                clip(.0143-abs(i.depth));
                float3 t=tex2D(_MainTex,i.uv).rgb;
                return float4(smoothstep(.32,.76,min(t.g,t.b)),0,0,0);
            }
            ENDCG
        }
    }
}
