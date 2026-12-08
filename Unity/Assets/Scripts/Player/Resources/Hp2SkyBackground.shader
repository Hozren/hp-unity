Shader "HP2/SkyBackground"
{
    Properties
    {
        _Sky ("Sky zone", Cube) = "black" {}
        [HideInInspector] _StormSky ("Illuminated sky zone", Cube) = "black" {}
        [HideInInspector] _Flash ("Lightning brightness", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ HP2_SKY_LIGHTNING
            #include "UnityCG.cginc"
            samplerCUBE _Sky, _StormSky;
            half _Flash;
            float4x4 _SkyRotation;
            struct Varying { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            Varying vert(float4 vertex : POSITION)
            {
                Varying o;
                o.pos = UnityObjectToClipPos(vertex);
                o.dir = mul((float3x3)_SkyRotation, vertex.xyz);
                return o;
            }
            fixed4 frag(Varying i) : SV_Target {
                half4 sky = texCUBE(_Sky, i.dir);
                #ifdef HP2_SKY_LIGHTNING
                sky = lerp(sky, texCUBE(_StormSky, i.dir), _Flash);
                #endif
                return sky;
            }
            ENDCG
        }
    }
}
