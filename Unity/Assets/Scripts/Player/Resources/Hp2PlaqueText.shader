Shader "HP2/Plaque Text"
{
    Properties { _MainTex ("Font atlas", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        // The original ScriptedTexture lives on one side of the BSP wall. Keep
        // the text single-sided as well, so its back cannot show through a
        // one-sided wall from the adjacent lower hall.
        Cull Back
        ZWrite Off
        ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct Output
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            Output vert(Input input)
            {
                Output output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            fixed4 frag(Output input) : SV_Target
            {
                fixed4 glyph = tex2D(_MainTex, input.uv);
                glyph.rgb *= input.color.rgb;
                glyph.a *= input.color.a;
                clip(glyph.a - 0.01);
                return glyph;
            }
            ENDCG
        }
    }
}
