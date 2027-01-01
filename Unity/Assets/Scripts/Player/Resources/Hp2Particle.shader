Shader "HP2/Particle"
{
    Properties
    {
        _MainTex ("Particle", 2D) = "white" {}
        [HideInInspector] _SrcBlend ("Source blend", Int) = 5
        [HideInInspector] _DstBlend ("Destination blend", Int) = 1
        [HideInInspector] _PremultiplyRgb ("Premultiply RGB", Float) = 0
        [HideInInspector] _DepthWrite ("Depth write", Int) = 0
        [HideInInspector] _Cutout ("Texture alpha threshold", Float) = 0
        [HideInInspector] _PedestalFlame ("Pedestal flame", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend [_SrcBlend] [_DstBlend]
        Cull Off Lighting Off ZWrite [_DepthWrite]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 position : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varying { float4 position : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex;
            fixed _Cutout;
            fixed _PremultiplyRgb;
            float _PedestalFlame, _Hp2TrialProfile;
            Varying vert(Input v)
            {
                Varying o;
                o.position = UnityObjectToClipPos(v.position);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(Varying v) : SV_Target
            {
                fixed4 pixel = tex2D(_MainTex, v.uv);
                if (_Cutout > 0)
                {
                    clip(pixel.a - _Cutout);
                    return fixed4(pixel.rgb * v.color.rgb, 1);
                }
                fixed4 source = pixel * v.color;
                if (_PedestalFlame > .5 && _Hp2TrialProfile == 1)
                {
                    float heat = smoothstep(.03,.48,source.r*source.a);
                    source.rgb = source.r * lerp(float3(.83,.31,.055),float3(1,.79,.33),heat);
                }
                source.rgb *= lerp(1, source.a, _PremultiplyRgb);
                return source;
            }
            ENDCG
        }
    }
}
