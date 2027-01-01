// Don't let trilinear filtering borrow light from across a BSP wall.
sampler3D _HallCuts;
float3 surfaceFieldUV(float3 world, float3 normal, float3 bias)
{
    float3 p = (world-_HallOrigin.xyz)/_HallOrigin.w + normal*.52;
    float3 baseCell = floor(p);
    float3 nearCell = floor(p+.5);
    float3 cuts;
    cuts.x = tex3Dlod(_HallCuts,float4((float3(baseCell.x,nearCell.yz)+.5)*_HallInvSize.xyz,0)).r;
    cuts.y = tex3Dlod(_HallCuts,float4((float3(nearCell.x,baseCell.y,nearCell.z)+.5)*_HallInvSize.xyz,0)).g;
    cuts.z = tex3Dlod(_HallCuts,float4((float3(nearCell.xy,baseCell.z)+.5)*_HallInvSize.xyz,0)).b;
    // Choose the side at the actual receiver. A bump normal can push
    // the offset sample behind the adjacent wall at an inside corner.
    float3 side = step((cuts*255-1)/254,frac(p)-normal*.52+bias);
    // Preserve the calibrated wall/floor falloff along the normal.
    // Only tangential links can cross a neighbouring perpendicular face.
    float3 tangent = 1-smoothstep(.38,.7,abs(normal));
    return (lerp(p,baseCell+side,tangent*step(.001,cuts))+.5)*_HallInvSize.xyz;
}

// Per-emitter visibility for the diffuse grid and the direct lighting pass.
int _FieldShadows, _FlameCount, _WandShadow;
float _FieldSize;
float4 _FieldLights[256];
UNITY_DECLARE_TEX2DARRAY(_FieldDepth);

float3 radialUV(int k,float3 p)
{
    float3 a=abs(p);
    int axis=a.x>=max(a.y,a.z) ? 0 : (a.y>=a.z ? 1 : 2);
    float2 xy=axis==0 ? p.zy : (axis==1 ? p.xz : p.xy);
    float2 uv=.5+.5*xy/max(a[axis],.001);
    #if UNITY_UV_STARTS_AT_TOP
        uv.y=1-uv.y;
    #endif
    return float3(uv,6*k+2*axis+(p[axis]<0 ? 1 : 0));
}

UNITY_DECLARE_TEX2DARRAY(_LampDepth);

// Stable disk on the cube face. Reproject taps outside a face instead
// of extending its last texel across the penumbra.
float3 diskTap(float3 uv, float2 shift)
{
    uv.xy+=shift;
    [branch] if (all(abs(uv.xy-.5)<=.5)) return uv;
    uint slice=(uint)uv.z;
    uint axis=(slice%6u)/2u;
    float2 xy=uv.xy*2-1;
    #if UNITY_UV_STARTS_AT_TOP
        xy.y=-xy.y;
    #endif
    float side=(slice&1) ? -1 : 1;
    float3 p=axis==0 ? float3(side,xy.y,xy.x) : axis==1 ? float3(xy.x,side,xy.y) : float3(xy,side);
    return radialUV(slice/6u,p);
}

float blockerDepth(float3 uv,bool lamp)
{
    if (lamp) return (1-UNITY_SAMPLE_TEX2DARRAY_LOD(_LampDepth,uv,0).r)*32;
    return (1-UNITY_SAMPLE_TEX2DARRAY_LOD(_FieldDepth,uv,0).r)*64;
}

float areaVisibility(int k,float3 p,float texel,float radius,bool lamp,bool fire)
{
    float3 uv=radialUV(k,p);
    float d=length(p);
    float bias=lamp ? .025+2.048*texel*d : .035+1.344*texel*d;
    // Average the projected source radius over nearby blockers. The
    // separation term tends to zero at contact. No extra shadow cameras.
    float width=0;
    float search=max(texel*.65,min(.036,radius*.2));
    [unroll] for(int j=0;j<4;j++)
    {
        float2 dir=float2(j&1,j>>1)*2-1;
        float z=blockerDepth(diskTap(uv,dir*search),lamp);
        width+=min(.072,.5*radius*saturate(1-z/max(d,.01))/max(.15,z));
    }
    // Most lights have an empty cone here. Check the centre too so
    // a thin caster between the four search taps still casts a shadow.
    [branch] if (!lamp && width<=0 && blockerDepth(uv,false)>=d) return 1;
    width=max(.85*texel,width*.25);
    int count=_FieldSize<50 ? 4 : (_FieldSize<80 ? 8 : 16);
    float blocked=0;
    float2 direction=float2(.924,.383);
    [loop] for(int i=0;i<count;i++)
    {
        float2 shift=direction*(width*sqrt((i+.5)/count));
        direction=mul(float2x2(-.73737,-.67549,.67549,-.73737),direction);
        float z=blockerDepth(diskTap(uv,shift),lamp);
        // A bracket inside the flame only covers part of its emitting area.
        float coverage=lerp(lamp && !fire ? .21 : .56,1,smoothstep(lamp ? .88 : .23,lamp ? 1.55 : .75,z));
        blocked+=coverage*(1-smoothstep(-bias,0,z+bias-d));
    }
    return 1-blocked/count;
}

float fieldVisibility(int k,float3 delta)
{
    float radius=k==_WandShadow ? .045 : k>=_FlameCount ? .19 :
        (_FieldLights[k].w>=14 ? .074 : .045);
    return areaVisibility(k,delta,1/_FieldSize,radius,false,true);
}

// Weight overlapping fixtures separately so blocking one doesn't extinguish its neighbours.
float flameVisibility(float3 position)
{
    float sum=0, blocked=0;
    [loop] for(int i=0;i<_FlameCount;i++)
    {
        float4 source=_FieldLights[i];
        float3 delta=position-source.xyz;
        float d2=dot(delta,delta);
        if(d2>=source.w*source.w) continue;
        float f=1-d2/(source.w*source.w);
        float weight=f*f/(1+.047*d2);
        sum+=weight;
        blocked+=weight*(1-fieldVisibility(i,delta));
    }
    return 1-blocked/max(.001,sum);
}
