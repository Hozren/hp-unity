Shader "HP2/FountainJet"
{
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float4 data:TEXCOORD0; };
            struct Out { float4 pos:SV_POSITION; float4 data:TEXCOORD0; float edge:TEXCOORD1; };
            Out vert(Input v)
            {
                Out o;
                o.data=v.data;
                o.edge=0;
                float time=_Time.y;
                if(v.data.z==3)
                {
                    float seed=v.data.w;
                    float age=frac(time*(.38+frac(seed*.311)*.24)+seed*.618);
                    float3 pos=v.vertex.xyz+float3(.28*sin(seed*2+time),-.55*age*age,-age*.79);
                    float3 eye=UnityObjectToViewPos(pos);
                    eye.xy+=v.data.xy*(.32+.54*age);
                    o.pos=mul(UNITY_MATRIX_P,float4(eye,1));
                    o.edge=age*(1-age)*4*saturate((-eye.z-.4)*.75);
                    return o;
                }
                if(v.data.z==0)
                {
                    float ripple=sin(v.data.x*3+(v.data.y-time)*31+v.data.w);
                    v.vertex.xyz+=v.normal*.008*ripple;
                    o.edge=1-abs(dot(normalize(ObjSpaceViewDir(v.vertex)),v.normal));
                }
                if(v.data.z==1)
                {
                    float seed=v.data.w;
                    float angle=seed*2.399963;
                    float lifetime=.18+.26*frac(seed*.317);
                    float a=frac(time/lifetime+seed*.619)*lifetime;
                    float3 offset=float3(cos(angle),0,sin(angle))*(.34+frac(seed*.713))*a;
                    offset.y=4.905*a*(lifetime-a);
                    float3 eye=UnityObjectToViewPos(v.vertex.xyz+offset);
                    eye.xy+=v.data.xy*float2(.016,.029)*(.6+frac(seed*.117));
                    o.pos=mul(UNITY_MATRIX_P,float4(eye,1));
                    return o;
                }
                o.pos=UnityObjectToClipPos(v.vertex);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float t=_Time.y;
                if(i.data.z>2.5)
                {
                    float puff=saturate(1-dot(i.data.xy,i.data.xy));
                    float grain=sin(i.data.x*6+t+i.data.w)*sin(i.data.y*8+t*.7);
                    return half4(.49,.66,.84,puff*puff*i.edge*(.115+.043*grain));
                }
                if(i.data.z>1.5)
                {
                    float r=length(i.data.xy);
                    float ring=pow(saturate(.5+.5*cos(r*36-t*13)),5);
                    float foam=saturate(1-r*3.8)*(.8+.2*sin(t*20+i.data.x*48));
                    return half4(.55,.87,1,saturate(foam+.33*ring*saturate(1-r)));
                }
                if(i.data.z>.5)
                    return half4(.76,.94,1,saturate(1-dot(i.data.xy,i.data.xy))*.88);
                float phase=i.data.y-t;
                float streak=sin(i.data.x*5+sin(phase*29))+sin(phase*51+i.data.x*2)*.4;
                float shine=saturate(i.edge*.84+.16+streak*.28);
                return half4(lerp(float3(.07,.32,.59),float3(.83,.97,1),shine),.34+.51*shine);
            }
            ENDCG
        }
    }
}
