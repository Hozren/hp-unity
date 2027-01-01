Shader "Hidden/HP2/BenchFSR"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #include "UnityCG.cginc"
        Texture2D<float4> _MainTex;
        SamplerState sampler_MainTex;
        float4 _MainTex_TexelSize;
        float4 _TargetSize;
        #define A_GPU 1
        #define A_HLSL 1
        #define FSR_EASU_F 1
        #define FSR_RCAS_F 1
        #include "../../Rendering/FSR/ffx_a.hlsl"
        #include "../../Rendering/FSR/ffx_fsr1.hlsl"
        float4 FsrEasuRF(float2 p) { return _MainTex.GatherRed(sampler_MainTex,p); }
        float4 FsrEasuGF(float2 p) { return _MainTex.GatherGreen(sampler_MainTex,p); }
        float4 FsrEasuBF(float2 p) { return _MainTex.GatherBlue(sampler_MainTex,p); }
        float4 FsrRcasLoadF(int2 p) { return _MainTex.Load(int3(clamp(p,0,int2(_TargetSize.xy)-1),0)); }
        void FsrRcasInputF(inout float r,inout float g,inout float b) {}
        float4 upscale(v2f_img i):SV_Target
        {
            uint4 a,b,c,d;
            float2 src=_MainTex_TexelSize.zw;
            FsrEasuCon(a,b,c,d,src.x,src.y,src.x,src.y,_TargetSize.x,_TargetSize.y);
            float3 rgb;
            FsrEasuF(rgb,uint2(i.uv*_TargetSize.xy),a,b,c,d);
            return float4(rgb,1);
        }
        float4 sharpen(v2f_img i):SV_Target
        {
            uint4 con;
            FsrRcasCon(con,1.0);
            float3 rgb;
            FsrRcasF(rgb.r,rgb.g,rgb.b,uint2(i.uv*_TargetSize.xy),con);
            return float4(rgb,1);
        }
        ENDHLSL
        Pass
        {
            HLSLPROGRAM
            #pragma only_renderers d3d11
            #pragma target 5.0
            #pragma vertex vert_img
            #pragma fragment upscale
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            #pragma only_renderers d3d11
            #pragma target 5.0
            #pragma vertex vert_img
            #pragma fragment sharpen
            ENDHLSL
        }
    }
}
