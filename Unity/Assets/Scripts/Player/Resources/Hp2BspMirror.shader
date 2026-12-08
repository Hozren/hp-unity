Shader "HP2/BspMirror"
{
    Properties { _MainTex ("Reflected scene", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Output { float4 position : SV_POSITION; float4 screen : TEXCOORD0; };
            Output vert(float4 vertex : POSITION)
            {
                Output o;
                o.position = UnityObjectToClipPos(vertex);
                o.screen = ComputeScreenPos(o.position);
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                return tex2Dproj(_MainTex, UNITY_PROJ_COORD(i.screen));
            }
            ENDCG
        }
    }
}
