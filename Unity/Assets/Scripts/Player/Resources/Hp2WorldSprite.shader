Shader "HP2/WorldSprite"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One OneMinusSrcColor
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };

            Output vert(Input input)
            {
                Output output;
                float4 origin = mul(UNITY_MATRIX_MV, float4(0, 0, 0, 1));
                float2 size = float2(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21));
                origin.xy += input.vertex.xy * size;
                output.vertex = mul(UNITY_MATRIX_P, origin);
                output.uv = input.uv;
                return output;
            }

            fixed4 frag(Output input) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, input.uv);
                return fixed4(color.rgb * color.a, color.a);
            }
            ENDCG
        }
    }
}
