Shader "HP2/ActorShadow"
{
    Properties
    {
        _MainTex ("Shadow", 2D) = "white" {}
        _Alpha ("Alpha", Range(0,1)) = 0.65
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        Lighting Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varying { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            sampler2D _MainTex;
            float _Alpha;
            Varying vert(Input v)
            {
                Varying o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(Varying v) : SV_Target
            {
                // Soft black ground blob; alpha comes from the procedural texture.
                return fixed4(0, 0, 0, tex2D(_MainTex, v.uv).a * _Alpha);
            }
            ENDCG
        }
    }
}
