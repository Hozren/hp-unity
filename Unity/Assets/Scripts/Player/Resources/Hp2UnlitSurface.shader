Shader "HP2/UnlitSurface"
{
    Properties {
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Cull ("Culling", Float) = 2
        _MainTex ("Texture", 2D) = "white" {}
        _Cutoff ("Mask threshold", Float) = 0
        [HideInInspector] _LumosAlpha ("Lumos opacity", Float) = 1
    }
    SubShader
    {
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull [_Cull]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Cutoff, _LumosAlpha;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(Input v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, i.uv);
                color.a *= _LumosAlpha;
                clip(color.a - _Cutoff);
                return color;
            }
            ENDCG
        }
    }
}
