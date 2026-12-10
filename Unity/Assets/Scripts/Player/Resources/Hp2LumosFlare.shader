Shader "HP2/Lumos Flare"
{
    Properties { _MainTex ("Flare", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcColor
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Signal { float4 position : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Draw { float4 position : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex;

            Draw vert(Signal input)
            {
                Draw output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            fixed4 frag(Draw input) : SV_Target
            {
                fixed4 source = tex2D(_MainTex, input.uv) * input.color;
                source.rgb *= source.a;
                return source;
            }
            ENDCG
        }
    }
}
