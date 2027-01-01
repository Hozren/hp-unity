Shader "HP2/UnlitSurface"
{
    Properties {
        [HideInInspector] _HallWindow ("Window", Float) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Cull ("Culling", Float) = 2
        [HideInInspector] _WaterKind ("Water material", Float) = 0
        _MainTex ("Texture", 2D) = "white" {}
        _Cutoff ("Mask threshold", Float) = 0
        [HideInInspector] _LumosAlpha ("Lumos opacity", Float) = 1
    }
    SubShader
    {
        Tags { "HallSurface"="Unlit" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull [_Cull]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma target 3.5
            #pragma fragment frag
            #pragma multi_compile_local _ HP2_WATER
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            #if defined(HP2_WATER)
            #include "CampaignWater.cginc"
            #endif
            half _Cutoff, _LumosAlpha;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };
            Output vert(Input v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.world = mul(unity_ObjectToWorld,v.vertex).xyz;
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                #if defined(HP2_WATER)
                fixed4 color = waterSample(i.uv,i.world);
                #else
                fixed4 color = tex2D(_MainTex, i.uv);
                #endif
                color.a *= _LumosAlpha;
                clip(color.a - _Cutoff);
                return color;
            }
            ENDCG
        }
    }
}
