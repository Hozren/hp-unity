Shader "HP2/SkyZone"
{
    Properties
    {
        _Sky ("Sky zone", Cube) = "black" {}
        [HideInInspector] _StormSky ("Illuminated sky zone", Cube) = "black" {}
        [HideInInspector] _Flash ("Lightning brightness", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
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
            struct Varying { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            Varying vert(float4 vertex : POSITION)
            {
                Varying o;
                o.position = UnityObjectToClipPos(vertex);
                float3 world = mul(unity_ObjectToWorld, vertex).xyz;
                o.direction = mul((float3x3)_SkyRotation, world - _WorldSpaceCameraPos.xyz);
                return o;
            }
            fixed4 frag(Varying i) : SV_Target {
                half4 sky = texCUBE(_Sky, i.direction);
                #ifdef HP2_SKY_LIGHTNING
                sky = lerp(sky, texCUBE(_StormSky, i.direction), _Flash);
                #endif
                return sky;
            }
            ENDCG
        }
    }
}
