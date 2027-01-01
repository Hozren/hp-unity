// Same world-space sky, bounce and aerial perspective for BSP and actors.
// Source colours are in the campaign's gamma space.
float _Hp2TrialProfile;
float4 _HallAmbient;
sampler3D _HallField;
float4 _HallOrigin, _HallInvSize;
float _HallWindow;
float4 _MapLamps[16];
int _MapLampCount, _CulledLamps;
int _LampShadows;
float _LampTexel;
#include "FieldShadows.cginc"
float lampVisibility(int k, float3 p)
{
    bool flame = _MapLamps[k].w<0;
    if (flame) p.y -= .48;
    float radius=flame ? .18 : .16*_MapLamps[k].w;
    return areaVisibility(k,p,_LampTexel,radius,true,flame);
}

float3 sceneLamps(float3 color, float3 albedo, float3 world, float3 normal, bool mesh)
{
    float3 n = normal * rsqrt(max(dot(normal,normal),1e-10));
    if (dot(n,_WorldSpaceCameraPos-world)<0) n=-n;
    [loop] for (int k=0; k<_MapLampCount; ++k)
    {
        if((_CulledLamps & (1<<k))!=0) continue;
        float4 lamp = _MapLamps[k];
        float3 v = lamp.xyz-world;
        float d2 = dot(v,v);
        bool fire = lamp.w<0;
        bool large = _Hp2TrialProfile==1 && lamp.w>=-1.5;
        float range = large ? (fire ? 12.75 : 15.75*max(1,lamp.w)) :
            (fire ? (lamp.w < -1.5 ? 8 : 6) : 8*lamp.w);
        if (d2>=range*range) continue;
        float f = 1-d2/(range*range);
        float diffuse = saturate(dot(n,v)*rsqrt(max(.001,d2)));
        float3 tint = fire ? float3(.89,.52,.19) : float3(1.28,.88,.42);
        if (lamp.w < -1.5) tint *= 1.3;
        float flicker = sin(13*_Time.y+lamp.x);
        // Keep the brightest phase of the column fire within the stone highlight range.
        float pulse = fire ? (large ? .935+.015*flicker : .97+.03*flicker) : 1;
        float falloff = fire ? .24 : .135;
        if (large)
        {
            // Let the light reach the floor while keeping the source readable.
            float size = fire ? 1 : max(1,lamp.w);
            // The opaque base intercepts downward flux independently of
            // the shadow setting. Keep the same peak output at the glass.
            if (!fire) pulse *= 1-.265*smoothstep(.1,.8,v.y*rsqrt(max(.001,d2)));
            falloff = (fire ? .105 : .078)/(size*size);
            tint *= 1.5*lerp(float3(1,1,1),float3(1.22,1.33,1.38),smoothstep(.28,2.5,d2/(size*size)));
        }
        if (_Hp2TrialProfile==1 && k<_LampShadows) pulse *= lampVisibility(k,-v+n*.035);
        float3 direct = albedo*tint*pulse*(.42+.8*diffuse)*f*f/(1+falloff*d2);
        if (large && fire)
        {
            // Preserve stone detail where bright orange would clip the red channel.
            float3 excess = max(0,color+direct-.45);
            float3 compressed = .55*(1-exp(-excess/.55));
            direct -= min(direct,excess-compressed);
        }
        color += direct;
        if (mesh && !fire && d2<.55*lamp.w*lamp.w)
        {
            float glass = smoothstep(.56,.81,albedo.g)*smoothstep(-.09,.035,albedo.g-albedo.b);
            float height = abs(v.y)/lamp.w;
            glass *= 1-smoothstep(.23,.36,height);
            float core = saturate(1-height*3)*smoothstep(.65,.97,albedo.g);
            color = lerp(color,lerp(float3(1.1,.79,.36),float3(1.5,1.25,.77),core),glass);
        }
    }
    return color;
}

float3 physicalHall(float3 albedo, float3 world, float3 normal, float4 wand, float3 wandColor)
{
    float3 n = normal * rsqrt(max(dot(normal,normal),1e-10));
    if (dot(n,_WorldSpaceCameraPos-world)<0) n=-n;
    float3 coord = surfaceFieldUV(world,n,sign(_WorldSpaceCameraPos-world)*.0025);
    float2 field = tex3D(_HallField,coord).rg;
    float3 energy = field.r*float3(3,2.16,1.23);
    if (_FieldShadows && field.r>0) energy *= lerp(.24,1,flameVisibility(world+n*.035));
    float3 skyLight = field.g*float3(.57,.74,1)*(_HallAmbient.w>0 ? _HallAmbient.w : 1);
    // Hemisphere fill for outdoor routes and interiors without a window.
    float exposure=saturate(.5+.5*n.y);
    float3 fill=_HallAmbient.rgb*(.66+.46*exposure+.22*saturate(dot(n,float3(.51,.79,-.34))));
    if (wand.w>0)
    {
        float3 delta = wand.xyz-world;
        float d = length(delta);
        float lit = _FieldShadows && _WandShadow>=0 ? fieldVisibility(_WandShadow,-delta+n*.035) : 1;
        energy += lit * wandColor * (1.2+1.5*saturate(dot(n,delta)/max(.01,d))) *
                  pow(saturate(1-d/wand.w),2);
    }
    float3 response = 1.24*(1-exp2(-1.9*(energy+skyLight)));
    // A low visibility floor keeps silhouettes readable in a sealed room.
    // Plain panes are cool, stained glass is saturated. The warm masonry
    // shares the same texture and must receive the wall's normal shading.
    float high = max(albedo.r,max(albedo.g,albedo.b));
    float low = min(albedo.r,min(albedo.g,albedo.b));
    float glass = max(smoothstep(.015,.095,albedo.b-albedo.r),
                      smoothstep(.51,.76,(high-low)/max(high,.01)));
    return albedo * max(float3(.045,.052,.075)+response+fill*(1-saturate(response)), _HallWindow*glass*float3(.94,1,1.12));
}

float3 trialLight(float3 base, float3 lit, float3 world, float3 normal, float actor)
{
    bool night = _Hp2TrialProfile > 2.5;
    bool stairs = _Hp2TrialProfile == 2;
    float3 eye = _WorldSpaceCameraPos.xyz - world;
    float range = max(length(eye), 0.001);
    float3 view = eye / range;
    float3 n = normal * rsqrt(max(dot(normal, normal), 1e-10));
    if (dot(n, view) < 0) n = -n;
    float3 sky = night ? float3(.23,.38,.64) :
        (stairs ? float3(.57,.67,.82) : float3(.46,.53,.68));
    float3 bounce = night ? float3(.13,.16,.27) : float3(.52,.33,.20);
    float3 key = night ? float3(-.58,.75,.32) : float3(.51,.79,-.34);
    float facing = saturate(dot(n, key) * .65 + .35);
    float3 fill = lerp(bounce, sky, .5 + .5*n.y);
    float3 ratio = saturate(lit / max(base, .04));
    float light = dot(ratio, float3(.25,.6,.15));
    // Retain the authored pools of light and protect bright spell highlights.
    float visibility = lerp(.42, 1, saturate(light * 3));
    float3 diffuse = fill * (.24 + .22*facing) * visibility;
    float rim = pow(saturate(1 - dot(n, view)), 3) * facing;
    float3 added = base * (diffuse + .26*sqrt(light)*(1-light))
                 + sky * rim * actor * .14 * visibility;
    float3 color = lit + added * (1 - saturate(lit));
    float3 mist = night ? float3(.14,.22,.36) : (stairs ?
        float3(.49,.46,.43) : float3(.34,.29,.26));
    float depth = max(range - 3, 0);
    float haze = 1 - exp2(-depth * (night ? .022 : .012));
    return lerp(color, mist, min(haze, .52));
}
