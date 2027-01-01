#include "UnityCG.cginc"
sampler2D _MainTex, _Geometry, _Occluders;
sampler3D _HallField, _HallDirections;
float4 _HallOrigin, _HallInvSize;
float3 fieldUV(float3 p) { return ((p-_HallOrigin.xyz)/_HallOrigin.w+.5)*_HallInvSize.xyz; }
float3 radiance(float4 light)
{
    return float3(.57,.74,1)*light.b*.32 + float3(1,.72,.41)*light.a*.47;
}
float4 _Lens, _Key, _Radiance, _MainTex_TexelSize;
float4x4 _Eye, _LightVP;
float _HallDiagnostic;
sampler3D _Bounce;
float _Transport;
float3 ray(float2 uv)
{
    return mul((float3x3)_Eye, float3((uv*2-1+_Lens.zw)*_Lens.xy,1));
}
float2 project(float3 offset)
{
    float3 local = mul(offset,(float3x3)_Eye);
    return .5 + .5*(local.xy / (max(.001,local.z)*_Lens.xy)-_Lens.zw);
}
float3 normal(float2 e)
{
    float3 n = float3(e,1-abs(e.x)-abs(e.y));
    n.xy -= clamp(-n.z,0,1)*float2(e.x>=0?1:-1,e.y>=0?1:-1);
    return normalize(n);
}
