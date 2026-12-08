Shader "HP2/Particle"
{
    Properties { _MainTex ("Particle", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        Cull Off Lighting Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 position : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varying { float4 position : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex;
            Varying vert(Input v)
            {
                Varying o;
                o.position = UnityObjectToClipPos(v.position);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(Varying v) : SV_Target { return tex2D(_MainTex, v.uv) * v.color; }
            ENDCG
        }
    }
}
