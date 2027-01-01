Shader "HP2/FacultyRoom"
{
    Properties { _StudioTint ("Finish", Vector) = (1,1,1,1) }
    SubShader
    {
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _StudioTint;
            struct V {float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1;};
            V vert(appdata_base v)
            {
                V o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);
                return o;
            }
            float4 frag(V i):SV_Target
            {
                float3 p=i.world;
                float3 col=_StudioTint.rgb;
                float2 uv=abs(i.normal.y)>.6?p.xz:p.xy;
                float lamp=.5+.5*cos((p.x-.86)*3.653);
                float ambient=.7+.32*saturate(i.normal.y)+.16*saturate(i.normal.z);
                if(col.b>col.r)
                {
                    float wash=pow(lamp,2)*exp(-.44*(p.y-4.4)*(p.y-4.4));
                    col=col*(.72+.7*wash)+float3(.075,.049,.01)*wash;
                }
                else if(col.r>.55)
                    col*=.8+.35*lamp;
                else
                {
                    float wave=sin(uv.y*134+1.4*sin(uv.x*3.9)+sin(uv.x*1.8+uv.y*28));
                    col*=1+.067*wave+.07*sin(uv.y*33+sin(uv.x*2));
                    col+=.024*lamp*float3(1,.66,.38);
                }
                return float4(col*ambient,1);
            }
            ENDCG
        }
    }
}
