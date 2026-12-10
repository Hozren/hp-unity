Shader "HP2/Wand Glyph"
{
    Properties { _MainTex ("Glyph", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Blend One OneMinusSrcColor
        Cull Off
        ZWrite Off
        ZTest LEqual
        ColorMask RGB

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Vertex
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Draw
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;

            Draw vert(Vertex input)
            {
                Draw output;
                // The native tile has a single world depth. Work in the camera plane
                // to retain sprite dimensions under perspective and keep depth testing.
                float3 center = UnityObjectToViewPos(float3(0, 0, 0));
                center.xy += input.position.xy;
                output.position = mul(UNITY_MATRIX_P, float4(center, 1));
                output.uv = input.uv;
                return output;
            }

            fixed4 frag(Draw input) : SV_Target
            {
                return tex2D(_MainTex, input.uv);
            }
            ENDCG
        }
    }
}
