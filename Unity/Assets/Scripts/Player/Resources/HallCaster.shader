Shader "Hidden/HP2/HallCaster"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One One
            BlendOp Max
            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ HP2_SKIN
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _CasterOrigin, _FaceDir;
            sampler2D _CasterTex;
            float _CasterCutoff;
            struct Out { float4 pos:SV_POSITION; float3 delta:TEXCOORD0; float2 uv:TEXCOORD1; };
            #ifdef HP2_SKIN
            float4x4 _Bones[256];
            struct RigVertex {float4 vertex:POSITION; float2 texcoord:TEXCOORD0; float4 ids:TEXCOORD1; float4 w:TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Out vert(RigVertex v)
            #else
            Out vert(appdata_base v)
            #endif
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Out o;
                #ifdef HP2_SKIN
                float3 p=0;
                [unroll] for(int k=0;k<4;k++)
                    if(v.w[k]>0) p+=mul(_Bones[(uint)v.ids[k]],v.vertex).xyz*v.w[k];
                p-=_CasterOrigin.xyz;
                #else
                float3 p = mul(unity_ObjectToWorld,v.vertex).xyz-_CasterOrigin.xyz;
                #endif
                float z = dot(p,_FaceDir.xyz);
                float2 xy = _FaceDir.x!=0 ? p.zy : (_FaceDir.y!=0 ? p.xz : p.xy);
                o.pos = float4(xy,z*.5,z);
                o.delta = p;
                o.uv = v.texcoord.xy;
                return o;
            }
            float frag(Out i):SV_Target
            {
                float d = length(i.delta);
                clip(d-_CasterOrigin.w);
                if (_CasterCutoff>0) clip(tex2D(_CasterTex,i.uv).a-_CasterCutoff);
                return saturate(1-d*_FaceDir.w);
            }
            ENDCG
        }
    }
}
