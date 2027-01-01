// Water variants only. Keep the original material, light maps and UVs on dry surfaces.
float _WaterKind;
float4 _WaterRect;
float4 _HpJetOrigin;
float4 _HpWater, _HpWaterStyle;
float4 _HpWaterOptics, _HpWaterFoot, _HpWaterSpell;
sampler2D _HpWaterScene, _HpWaterDepth;
float _HpWaterCapture, _HpWaterDepthReady;

float ringWave(float3 p,float4 origin,float t)
{
    float age=t-origin.w;
    float d=length(p.xz-origin.xz);
    float front=d-age*2.6;
    return sin(front*22)*saturate(1-abs(front)*2.8)*saturate(1-age)*
        saturate(1-abs(origin.y-p.y)*2.5);
}

float rainWave(float2 p,float t)
{
    float2 cell=floor(p);
    float3 h=frac(cell.xyx*float3(.1031,.11369,.13787));
    h+=dot(h,h.yzx+19.19);
    float2 seed=frac((h.xx+h.yz)*h.zy);
    float age=frac(t*1.45+seed.x);
    float d=length(frac(p)-.3-.4*seed);
    float x=d-.29*age;
    return saturate(1-abs(x)*23)*(1-age);
}

float2 waterScreen(float3 p)
{
    float4 screen=ComputeScreenPos(UnityWorldToClipPos(p));
    return screen.xy/max(.001,screen.w);
}

half3 waterOptics(half3 baseColor,float3 p,float3 view,float3 n,float2 slope,float edge)
{
    float2 center=waterScreen(p);
    float z=-mul(UNITY_MATRIX_V,float4(p,1)).z;
    float thickness=1;
    if(_HpWaterDepthReady>0)
    {
        float behind=tex2D(_HpWaterDepth,center).z;
        thickness=behind>0 ? saturate((behind-z)*1.7) : 1;
    }
    if(_HpWaterOptics.x>0)
    {
        float2 coord=saturate(center+slope*(.006*thickness));
        float depth=tex2D(_HpWaterDepth,coord).z;
        if(_HpWaterDepthReady>0 && depth>0 && depth<z) coord=center;
        half3 under=tex2D(_HpWaterScene,coord).rgb;
        baseColor=lerp(baseColor,under*lerp(1,float3(.59,.86,.94),thickness),.32-.17*thickness);
    }
    if(_HpWaterDepthReady>0 && _HpWaterOptics.y>0)
    {
        float3 r=reflect(-view,n);
        float stepLength=.25;
        [loop] for(int j=0;j<7;j++)
        {
            float3 hit=p+r*stepLength;
            float2 at=waterScreen(hit);
            float border=min(min(at.x,at.y),min(1-at.x,1-at.y));
            if(border<=0) break;
            float depth=tex2Dlod(_HpWaterDepth,float4(at,0,0)).z;
            float delta=-mul(UNITY_MATRIX_V,float4(hit,1)).z-depth;
            if(depth>0 && delta>=0 && delta<stepLength*.38+.12)
            {
                half3 light=tex2Dlod(_HpWaterScene,float4(at,0,0)).rgb;
                baseColor=lerp(baseColor,light,(.14+.42*edge)*saturate(border*16));
                break;
            }
            stepLength*=1.72;
        }
    }
    return baseColor;
}

half4 waterSample(float2 uv, float3 p)
{
    float3 n = cross(ddy(p),ddx(p));
    n *= rsqrt(max(1e-20,dot(n,n)));
    float horizontal = smoothstep(.35,.85,abs(n.y));
    float cascade = (_WaterKind == 2 || _WaterKind == 3 || _WaterKind == 8 || (_WaterKind==5 && horizontal<.4)) ? 1 : 0;
    float stream = cascade * (1-horizontal);
    float t = _Time.y;
    float2 q = lerp(float2(p.x+p.z,p.y),p.xz,horizontal);
    float2 adv = float2(0,lerp(1.15,3.8,stream)*cascade*_HpWater.y*t);
    if(_WaterKind==8) adv=float2(t*.55*_HpWater.y,0);
    float2 pos = q + adv;
    float4 phase = pos.x*float4(3.2,1.8,-6.3,8.5) + pos.y*float4(1.7,-4.2,3.3,6.4);
    float4 waves = sin(phase + t*float4(1.55,-2.4,2.8,-3.2));
    float2 slope = (waves.xy+.48*waves.zw)*_HpWater.x;
    float rings=0;
    if(horizontal>.9 && _HpWaterStyle.w>0)
        rings=ringWave(p,_HpWaterFoot,t)+ringWave(p,_HpWaterSpell,t);
    if(_WaterKind==7 && horizontal>.85 && _HpWaterStyle.z>0)
        rings+=.63*rainWave(p.xz*1.62,t)+.34*rainWave(p.xz*1.19+.29,t*.93);
    slope+=rings*float2(.75,-.65);
    // Texture advection in world space follows the fall even on rotated brush faces.
    float2 sampleUV = uv + slope*.012;
    float flow = _HpWater.y*cascade;
    float2 flowUV = pos * lerp(float2(.23,.23),float2(.38,.15),stream);
    sampleUV = lerp(sampleUV,flowUV+slope*.018,flow);
    half4 c = tex2D(_MainTex,sampleUV);
    if (flow>0)
    {
        half3 detail = tex2D(_MainTex,flowUV*1.63 + float2(.1,-t*.19) + slope*.035).rgb;
        c.rgb = lerp(c.rgb,detail,.36);
    }
    float3 view = normalize(_WorldSpaceCameraPos-p);
    float3 normal = normalize(n + float3(slope.x,.2*slope.y,slope.y)*.11*horizontal);
    float edge = pow(1-saturate(abs(dot(view,normal))),4);
    float crest = smoothstep(.7,1.38,slope.x*.65+slope.y*.7);
    float3 glint = (.13*edge+.085*crest)*float3(.66,.88,1);
    if (_HpWaterStyle.x>0)
    {
        float scale = _WaterKind==4 ? .29 : (_WaterKind==5 ? .62 : (_WaterKind==8 ? .52 : .83));
        c.rgb *= scale;
        c.rgb = lerp(c.rgb,dot(c.rgb,float3(.21,.72,.07)).xxx,.15);
    }
    c.rgb += glint*_HpWater.z;
    c.rgb += max(0,rings)*float3(.18,.32,.41);
    if(_HpWaterOptics.z>0 && horizontal>.8 && _WaterKind!=6)
    {
        float2 lines=sin(q*6.4+waves.zw+waves.yx);
        float caustic=saturate(1-abs(lines.x+lines.y)*4);
        c.rgb+=caustic*caustic*float3(.025,.057,.065);
    }
    if(_HpWaterCapture>0 && horizontal>.65)
        c.rgb=waterOptics(c.rgb,p,view,normal,slope,edge);
    if(stream>.6 && _HpWater.y>0 && (_WaterKind==2 || _WaterKind==3))
    {
        // Long strands fall faster at the centre, with fine broken tips.
        float fine = sin(pos.x*53+waves.y*.48+sin(pos.y*4.2)*.32);
        float strand = sin(pos.x*17+waves.z*.32+pos.y*.38);
        float sparkle = smoothstep(.82,1.38,fine*.73+strand*.43+waves.w*.3);
        c.rgb = c.rgb*float3(.78,.93,.85)+float3(.23,.39,.44)*(.12+sparkle*.68+strand*.065);
    }
    if(_WaterKind==3 && _HpJetOrigin.w>.5)
    {
        float r=length(p.xz-_HpJetOrigin.xz);
        float around=saturate(1-r*.55)*saturate(1-abs(p.y-_HpJetOrigin.y)*.58);
        float ripples=pow(saturate(.5+.5*cos(r*24-t*9+waves.y*.28)),6);
        c.rgb+=float3(.42,.75,.83)*around*(ripples*.42+saturate(1-r*1.8)*(.6+.23*waves.x));
    }
    if (_WaterKind==2 && _HpWater.w>0)
    {
        // The two lips of the forest cascade share the same ledge.
        float lip = saturate(1-abs(p.z+35.85)*.85-abs(p.y+42.1)*.9);
        float froth = smoothstep(.26,1.2,lip+.23*waves.x+.19*waves.w);
        c.rgb += float3(.37,.54,.63)*froth*lip;
        if(stream>.6)
        {
            float x=p.x/.0254;
            float margin=max(min(x+5280,-5168-x),min(x+5016,-4864-x));
            c.rgb*=smoothstep(-2,11,margin+waves.w*2.5);
        }
    }
    if (_WaterKind==6 && _HpWaterStyle.y>0)
    {
        float2 local=mul(unity_WorldToObject,float4(p,1)).xz;
        float rim=length((local-_WaterRect.xy)/max(.01,_WaterRect.zw));
        float noise=sin(p.x*13+p.z*7)+.5*sin(p.z*24-p.x*3);
        float film=1-smoothstep(.62,1.02,rim+.045*noise);
        // Shallow water transmits the tiles. The highlight follows the slope
        // of the film, so it remains legible even on the unlit bathroom floor.
        float sheen=saturate(.46+.34*slope.x-.21*slope.y);
        float highlight=pow(saturate(sheen),4)*.43+.31*sheen;
        c.rgb=lerp(c.rgb,float3(.28,.37,.43),.38)
             +_HpWater.z*float3(.77,.9,1)*highlight;
        c.a = (.47+.31*edge)*film;
    }
    return c;
}
