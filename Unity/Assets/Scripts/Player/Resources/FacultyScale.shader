Shader "Hidden/HP2/FacultyScale"
{
    Properties { _MainTex ("Source atlas", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 weights(float t)
            {
                float s=1-t;
                return float4(-t*s*s,2-5*t*t+3*t*t*t,2-5*s*s+3*s*s*s,-s*t*t)*.5;
            }
            float4 frag(v2f_img i):SV_Target
            {
                float2 size=_MainTex_TexelSize.zw;
                float2 q=i.uv*size-.5;
                float2 phase=frac(q);
                float4 u=weights(phase.x),v=weights(phase.y);
                float4 sum=0;
                float3 lo=1,hi=0,avg=0;
                [unroll] for(int y=0;y<4;y++)
                [unroll] for(int x=0;x<4;x++)
                {
                    float2 pos=clamp(floor(q)+float2(x-1,y-1),0,size-1);
                    float4 c=tex2Dlod(_MainTex,float4((pos+.5)/size,0,0));
                    sum+=u[x]*v[y]*c;
                    avg+=c.rgb/16;
                    if(x>0 && x<3 && y>0 && y<3){lo=min(lo,c.rgb);hi=max(hi,c.rgb);}
                }
                // Limit sharpening to neighbourhood extrema to avoid bright outlines.
                return float4(clamp(sum.rgb+.22*(sum.rgb-avg),lo,hi),saturate(sum.a));
            }
            ENDCG
        }
    }
}
