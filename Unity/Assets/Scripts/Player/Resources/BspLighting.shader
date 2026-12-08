Shader "HP2/Baked BSP"
{
    Properties
    {
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Cull ("Culling", Float) = 2
        _MainTex ("Surface", 2D) = "white" {}
        _BspLight ("Surface lighting", 2D) = "white" {}
        _Cutoff ("Mask threshold", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull [_Cull]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Vert { float4 pos : POSITION; float2 uv : TEXCOORD0; float2 light : TEXCOORD1; };
            struct Frag { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 light : TEXCOORD1; float3 world : TEXCOORD2; };
            sampler2D _MainTex, _BspLight;
            half _Cutoff;
            float4 _Hp2WandLight, _Hp2WandColor;
            Frag vert(Vert v) {
                Frag o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = v.uv;
                o.light = v.light;
                o.world = mul(unity_ObjectToWorld, v.pos).xyz;
                return o;
            }
            half4 frag(Frag i) : SV_Target {
                half4 c = tex2D(_MainTex, i.uv);
                clip(c.a - _Cutoff);
                float distanceToWand = distance(i.world, _Hp2WandLight.xyz);
                float attenuation = saturate((_Hp2WandLight.w - distanceToWand) * _Hp2WandColor.w);
                c.rgb *= 2 * tex2D(_BspLight, i.light).rgb + attenuation * _Hp2WandColor.rgb;
                return c;
            }
            ENDCG
        }
    }
}
