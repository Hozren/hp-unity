Shader "Hidden/HP2/HallLight"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "HallView.cginc"
            #include "FieldShadows.cginc"
            sampler3D _SkyIndices;
            sampler2D _DepthA, _DepthB, _DepthC, _DepthD;
            float4 _SuitA, _SuitB, _WindowA, _WindowB, _SuitC, _SuitD, _WindowC, _WindowD;
            float4x4 _VpA, _VpB, _VpC, _VpD;
            UNITY_DECLARE_TEX2DARRAY(_SunAtlas);
            float4 _SunX[64], _SunY[64];
            float4 _SunPlanes[64], _SunDir[64];
            int _SunCount;
            int _ShaftSteps, _ShadowQuality;
            sampler2D _Outdoor;
            float4x4 _SkyMatrix;
            float4 _SkyColor,_ToSky,_Outdoor_TexelSize;
            float3 daylight(float3 pos,float3 n)
            {
                if(_SkyColor.w<=0) return 0;
                float3 uvz=mul(_SkyMatrix,float4(pos,1)).xyz;
                float2 uv=uvz.xy*.5+.5;
                // Compare at the actual shadow texel centre on the receiver plane.
                float2 texel = abs(_Outdoor_TexelSize.xy);
                float2 grid = uv / texel - .5;
                float2 f = frac(grid);
                float3 axes = mul((float3x3)_SkyMatrix,n);
                float halfWidth = _SkyColor.w / (1.5 * texel.x);
                float2 slope = axes.xy * (2*halfWidth*halfWidth / max(.25,-axes.z));
                float bias = .018 + .0006*uvz.z;
                float lit=0, gap=0;
                [unroll] for(int k=0;k<4;k++)
                {
                    float2 corner=float2(k&1,k>>1);
                    float2 offset=(corner-f)*texel;
                    float2 w=lerp(1-f,f,corner);
                    float depth=tex2Dlod(_Outdoor,float4(uv+offset,0,0)).z;
                    float distance=uvz.z+dot(slope,offset)-depth;
                    lit+=depth<.001 || distance<=bias ? w.x*w.y : 0;
                    if(depth>.001) gap=max(gap,distance);
                }
                // A distant occluder casts a broader solar penumbra. Snap each
                // comparison to its texel centre, including the outer taps.
                float spread = min(2.5, gap*.012 / max(.001,2*halfWidth*texel.x));
                [branch] if (_ShadowQuality>=2 && spread>.3)
                {
                    float sum=0;
                    int taps=_ShadowQuality==3 ? 12 : 6;
                    float2 dir=float2(.924,.383);
                    [loop] for(int j=0;j<taps;j++)
                    {
                        float2 delta=dir*(spread*sqrt((j+.5)/taps));
                        dir=mul(float2x2(-.73737,-.67549,.67549,-.73737),dir);
                        float2 offset=(floor(f+delta+.5)-f)*texel;
                        float depth=tex2Dlod(_Outdoor,float4(uv+offset,0,0)).z;
                        sum+=depth<.001 || depth+bias>=uvz.z+dot(slope,offset) ? 1 : 0;
                    }
                    lit=lerp(lit,sum/taps,smoothstep(.3,1.4,spread)*.8);
                }
                return _SkyColor.rgb*lit*saturate(dot(n,_ToSky.xyz));
            }

            // Intersect the view segment with the light-space box, then
            // integrate only the part in front of the first opaque surface.
            float transmission(int i, float3 q, bool surface)
            {
                float2 uv = q.xy*.5+.5;
                float2 t = UNITY_SAMPLE_TEX2DARRAY_LOD(_SunAtlas,float3(uv,i),1.2+q.z*3.15).rg;
                float edge = saturate((1-max(abs(q.x),abs(q.y)))*10);
                if(_SunDir[i].w>.5) t.r=.4*(1-smoothstep(.03,.26,dot(q.xy,q.xy)));
                float light=t.r*edge*(1-smoothstep(1-t.g,1.004-t.g,q.z));
                if(surface) return light*(1-smoothstep(.8,1,q.z))*exp2(-.72*q.z);
                float d=q.z*1.75;
                return light*(1-smoothstep(.4,1,d))*exp2(-2.1*d);
            }
            float2 shafts(float3 eye, float3 pos, float3 normal, float jitter)
            {
                float2 result=0;
                float len=length(pos-eye);
                [loop] for(int i=0;i<_SunCount;i++)
                {
                    float3 p=float3(dot(_SunX[i],float4(eye,1)),dot(_SunY[i],float4(eye,1)),dot(_SunPlanes[i],float4(eye,1)));
                    float3 q=float3(dot(_SunX[i],float4(pos,1)),dot(_SunY[i],float4(pos,1)),dot(_SunPlanes[i],float4(pos,1)));
                    float3 delta=q-p;
                    float3 inv=(step(0,delta)*2-1)/max(abs(delta),.000001);
                    float3 t0=(float3(-1,-1,0)-p)*inv, t1=(1-p)*inv;
                    float3 lo=min(t0,t1),hi=max(t0,t1);
                    float begin=max(0,max(lo.x,max(lo.y,lo.z)));
                    float end=min(1,min(hi.x,min(hi.y,hi.z)));
                    if(end<=begin) continue;
                    float distance=(end-begin)*len;
                    if (_ShaftSteps==0)
                    {
                        if(end>=.9999 && q.z>.002)
                            result.y+=transmission(i,q,true)*saturate(-dot(normal,_SunDir[i].xyz));
                        continue;
                    }
                    int steps=clamp((int)ceil(distance*_ShaftSteps*.1),max(2,_ShaftSteps/5),_ShaftSteps);
                    float3 stride=delta*((end-begin)/steps);
                    float3 samplePos=p+delta*begin+stride*jitter;
                    float sum=0;
                    [loop] for(int j=0;j<steps;j++)
                        sum+=transmission(i,samplePos+stride*j,false);
                    result.x+=sum*distance/steps;
                    if(end>=.9999 && q.z>.002)
                        result.y+=transmission(i,q,true)*saturate(-dot(normal,_SunDir[i].xyz));
                }
                return result;
            }

            float visible(sampler2D depthMap,float2 uv,float z)
            {
                float d = tex2Dlod(depthMap,float4(uv,0,0)).z;
                return d<.001 || d+.035+.003*z>=z ? 1 : 0;
            }
            float shadow(sampler2D depthMap,float4x4 vp,float3 pos, bool soft)
            {
                float4 q = mul(vp,float4(pos,1));
                float2 uv = q.xy/max(.001,q.w)*.5+.5;
                float2 edge = min(uv,1-uv);
                float cone = saturate(min(edge.x,edge.y)*9)*step(.065,q.w);
                if (!soft) return cone*visible(depthMap,uv,q.w);
                float z=tex2Dlod(depthMap,float4(uv,0,0)).z;
                float spread=z>.001 ? saturate(1-z/q.w)/max(.25,z) : 0;
                float radius=.00085+min(.004,spread*.015);
                if (_ShadowQuality>=2)
                {
                    float2 dir=float2(.924,.383);
                    float sum=0;
                    int taps=_ShadowQuality==3 ? 12 : 6;
                    [loop] for(int j=0;j<taps;j++)
                    {
                        sum+=visible(depthMap,uv+dir*radius*sqrt((j+.5)/taps),q.w);
                        dir=mul(float2x2(-.73737,-.67549,.67549,-.73737),dir);
                    }
                    return cone*sum/taps;
                }
                float2 d = radius;
                return cone*.25*(visible(depthMap,uv+d,q.w)+visible(depthMap,uv-d,q.w)+
                    visible(depthMap,uv+float2(d.x,-d.y),q.w)+visible(depthMap,uv+float2(-d.x,d.y),q.w));
            }
            float3 direct(sampler2D depthMap, float4x4 vp, float4 key, float3 radiance,
                float3 pos, float3 n, float3 V, float3 tint, float metallic, float gloss, inout float lightMask)
            {
                float3 toLight = key.xyz-pos;
                float nv = saturate(dot(n,V));
                float3 f0 = lerp(float3(.04,.04,.04), tint*.72, metallic);
                float d = max(.001,length(toLight));
                float3 L = toLight/d;
                float ndl = saturate(dot(n,L));
                float3 H = normalize(L+V);
                float nh = saturate(dot(n,H));
                float rough = max(.28,1-gloss);
                float a2 = pow(rough,4);
                float den = nh*nh*(a2-1)+1;
                float D = a2/(UNITY_PI*den*den);
                float k = (rough+1)*(rough+1)*.125;
                float G = .25/(lerp(nv,1,k)*lerp(ndl,1,k));
                float3 F = f0+(1-f0)*pow(1-saturate(dot(H,V)),5);
                float3 brdf = tint*(1-F)*(1-metallic)*.36 + min(1.6,D*G*F);
                float atten = saturate(1-d*d/(key.w*key.w))/(1+(key.w>40?.00065:.085)*d*d);
                float lit = shadow(depthMap,vp,pos+n*.025,true);
                lightMask = max(lightMask,lit);
                // Only shadow the direct contribution. The field already
                // accounts for occlusion of diffuse light.
                return brdf*ndl*radiance*atten*lit*1.8;
            }
            half4 frag(v2f_img input):SV_Target
            {
                float2 uv = input.uv;
                float3 src = tex2D(_MainTex,uv).rgb;
                if (_HallDiagnostic == 5)
                {
                    float2 tile = uv*float2(4,max(1,ceil(_SunCount*.25)));
                    int index = floor(tile.x)+4*floor(tile.y);
                    float2 data = UNITY_SAMPLE_TEX2DARRAY_LOD(_SunAtlas,float3(frac(tile),index),0).rg;
                    return half4(index<_SunCount ? float3(data,0) : 0,1);
                }
                if (_HallDiagnostic == 2) return half4(src,1);
                float4 g = tex2D(_Geometry,uv);
                if (g.z<=0) return half4(_HallDiagnostic > 0 ? float3(0,0,0) : src,1);
                float3 n = normal(g.xy);
                float3 offset = ray(uv)*g.z;
                float3 eye = _Eye._m03_m13_m23;
                float3 pos = eye+offset;
                float3 V = -normalize(offset);
                float3 tint = src / max(.16,max(src.r,max(src.g,src.b)));
                float metallic = step(1,g.w);
                float gloss = g.w - metallic*.65;
                float3 outdoor=daylight(pos,n);
                if (_HallDiagnostic==12) return half4(outdoor,1);
                float3 color = src+outdoor*tint*.45;
                float lightMask = 0;
                float occlusion = 0;
                float3 indirect = 0;
                float2 axis = float2(.96,.28);
                // Gather nearby surfaces in an eye-space spiral, rejecting depth discontinuities.
                [unroll] for (int j=0;j<12;j++)
                {
                    axis = mul(float2x2(-.737,-.676,.676,-.737),axis);
                    float2 tap = saturate(uv+axis*(.022+.023*j)/(max(1,g.z)*_Lens.xy));
                    float depth = tex2Dlod(_Geometry,float4(tap,0,0)).z;
                    float3 sep = ray(tap)*depth-offset;
                    float len = max(.001,length(sep));
                    float weight = saturate(dot(n,sep)/len-.12)*saturate(1-len*1.45)*step(.01,depth);
                    occlusion += weight;
                    if (_Transport==0) indirect += weight*tex2Dlod(_MainTex,float4(tap,0,0)).rgb;
                }
                color *= 1-min(.43,occlusion*.14);
                color += indirect*tint*.06;
                float3 f0 = lerp(float3(.04,.04,.04), tint*.72, metallic);
                float a = _SuitA.w*(1-smoothstep(3,7,distance(pos,_SuitA.xyz)));
                float b = _SuitB.w*(1-smoothstep(3,7,distance(pos,_SuitB.xyz)));
                float c = _SuitC.w*(1-smoothstep(3,7,distance(pos,_SuitC.xyz)));
                float d = _SuitD.w*(1-smoothstep(3,7,distance(pos,_SuitD.xyz)));
                float3 sky = float3(.57,.74,1)*.38;
                if (a>0) color += a*direct(_DepthA,_VpA,_WindowA,sky,pos,n,V,tint,metallic,gloss,lightMask);
                if (b>0) color += b*direct(_DepthB,_VpB,_WindowB,sky,pos,n,V,tint,metallic,gloss,lightMask);
                if (c>0) color += c*direct(_DepthC,_VpC,_WindowC,sky,pos,n,V,tint,metallic,gloss,lightMask);
                if (d>0) color += d*direct(_DepthD,_VpD,_WindowD,sky,pos,n,V,tint,metallic,gloss,lightMask);
                float3 coord = surfaceFieldUV(pos,n,sign(V)*.004);
                float4 field = tex3Dlod(_HallField,float4(coord,0));
                if (_FieldShadows)
                {
                    float3 receiver=pos+n*.035;
                    if (field.a>0) field.a*=flameVisibility(receiver);
                    if (field.b>0)
                    {
                        int skyIndex=_FlameCount+(int)round(tex3Dlod(_SkyIndices,float4(coord,0)).r*255);
                        field.b*=fieldVisibility(skyIndex,receiver-_FieldLights[skyIndex].xyz);
                    }
                }
                float4 encoded = tex3Dlod(_HallDirections,float4(coord,0));
                float3 L = encoded.rgb*2-encoded.a;
                L *= rsqrt(max(.0001,dot(L,L)));
                float ndl = saturate(dot(n,L));
                float spec = pow(saturate(dot(reflect(-L,n),V)),lerp(6,48,saturate(gloss)));
                float strength = saturate(1-a-b-c-d);
                lightMask = max(lightMask,strength*max(field.b,field.a));
                // A broad pane also lights grazing surfaces. Keep the
                // specular lobe separate from the diffuse sky contribution.
                float3 directLight = radiance(field);
                float3 skyWrap = field.b*float3(.57,.74,1)*.32*.14*(1-ndl);
                color += strength*(directLight*ndl*(tint*.43+spec*f0*1.25)+skyWrap*tint);
                float rayLength = min(24,length(offset));
                float3 fog = 0;
                [unroll] for(int f=0;f<5;f++)
                    fog += radiance(tex3Dlod(_HallField,float4(fieldUV(eye-V*(f+.5)*(rayLength/5)),0)));
                color += fog*rayLength*.00038;
                if (_Key.w>.05)
                {
                    color += direct(_Occluders,_LightVP,_Key,_Radiance.rgb,pos,n,V,tint,metallic,gloss,lightMask);
                    // Integrate shadowed single scattering through the local light volume.
                    float distanceToEye = min(32,length(offset));
                    float scatter = 0;
                    float jitter = frac(52.982*frac(dot(input.pos.xy,float2(.06711,.00584))));
                    [loop] for (int s=0;s<12;s++)
                    {
                        float3 samplePos = eye-V*((s+jitter)*distanceToEye/12);
                        float radius = length(samplePos-_Key.xyz);
                        if (radius<_Key.w)
                        {
                            float density = _Key.w>40 ? .22/(1+.001*radius*radius) : 1/(1+radius*radius);
                            scatter += shadow(_Occluders,_LightVP,samplePos,false)*saturate(1-radius/_Key.w)*density;
                        }
                    }
                    color += _Radiance.rgb*scatter*distanceToEye*.005;
                }
                float noise=frac(52.982*frac(dot(input.pos.xy,float2(.06711,.00584))));
                float2 sun=shafts(eye,pos,n,noise);
                float3 beam=float3(.78,.87,1)*(.56*sun.x/(1+1.6*sun.x)+1.35*sun.y*tint);
                if (_HallDiagnostic == 3) return half4(beam,1);
                float4 transport = 0;
                if (_Transport>.5)
                    transport = tex3Dlod(_Bounce,float4(coord,0));
                float3 received = transport.rgb*tint*(1-metallic*.85)*.86;
                if (_HallDiagnostic==4) return half4(color+received,1);
                if (_HallDiagnostic==6 || _HallDiagnostic==10 || _HallDiagnostic==11) return half4(transport.rgb*2,1);
                if (_HallDiagnostic==8) return half4(transport.aaa*4,1);
                if (_HallDiagnostic==7) return half4(color+beam,1);
                if (_HallDiagnostic==9) return half4(color+beam+received,1);
                if (_HallDiagnostic > 0) return half4(lightMask, saturate(occlusion*.3),gloss,1);
                color+=beam+received;
                return half4(color,1);
            }
            ENDCG
        }
        // Tiny world-space motes in the light cone. The lattice follows the
        // camera in whole cells so individual particles don't move with it.
        Pass
        {
            Blend One One
            ColorMask RGB
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex mote
            #pragma fragment glow
            #include "UnityCG.cginc"
            float4x4 _Eye, _LightVP;
            float4 _Lens, _Key, _Radiance, _Viewport, _TileScale;
            sampler2D _FarTiles;
            int _UseHiZ;
            sampler2D _Geometry, _Occluders;
            sampler3D _HallField;
            float4 _HallOrigin, _HallInvSize;
            struct Dust { float4 pos:SV_POSITION; float2 corner:TEXCOORD0; float4 sampleUV:TEXCOORD1; float3 light:TEXCOORD2; };
            Dust mote(uint id:SV_VertexID)
            {
                uint index = id/6, tri = id%6;
                float3 eye = _Eye._m03_m13_m23;
                float3 cell = floor(eye*1.5) + float3(index%16,(index/16)%16,index/256)-8;
                float3 seed = frac(sin(mul(float3x3(31,47,17,13,37,73,41,7,19),cell))*4375.4);
                float3 p = (cell+seed)/1.5 + .11*sin(_Time.y*float3(.41,.65,.3)+seed*20);
                float3 local = mul(p-eye,(float3x3)_Eye);
                float2 ndc = local.xy/(max(local.z,.1)*_Lens.xy)-_Lens.zw;
                float4 q = mul(_LightVP,float4(p,1));
                float2 st = q.xy/max(.01,q.w)*.5+.5;
                float blocker = tex2Dlod(_Occluders,float4(st,0,0)).z;
                float power = saturate(1-distance(p,_Key.xyz)/max(.01,_Key.w));
                power *= saturate(4-length(local))*smoothstep(.3,1,local.z);
                if (q.w<=0 || any(st<0) || any(st>1) || (blocker>0 && blocker<q.w)) power=0;
                // All six vertices use the same depth test at the sprite centre,
                // matching glow's constant depth lookup. Borderline hits stay live.
                if(_UseHiZ!=0)
                {
                    float2 cellUV=(floor((ndc*.5+.5)*_TileScale.xy)+.5)*_TileScale.zw;
                    float farZ=tex2Dlod(_FarTiles,float4(cellUV,0,0)).r;
                    if(local.z>farZ+.01 || local.z<=.3 || length(local)>=4)
                    {
                        Dust hidden=(Dust)0;
                        hidden.pos=float4(2,2,2,1);
                        return hidden;
                    }
                }
                Dust o;
                o.corner = float2(tri==1||tri==2||tri==4?1:-1,tri==2||tri==4||tri==5?1:-1);
                float3 coord = ((p-_HallOrigin.xyz)/_HallOrigin.w+.5)*_HallInvSize.xyz;
                float4 field = tex3Dlod(_HallField,float4(coord,0));
                o.light = _Radiance.rgb*power+(float3(.57,.74,1)*field.b*.32+float3(1,.72,.41)*field.a*.47)
                    *saturate(4-length(local))*smoothstep(.3,1,local.z);
                o.sampleUV = float4(ndc*.5+.5, local.z, 1);
                float2 xy = ndc + o.corner*_Viewport.xy*(2+seed.y*2);
                #if UNITY_UV_STARTS_AT_TOP
                xy.y = -xy.y;
                #endif
                o.pos = float4(xy,.5,1);
                return o;
            }
            half4 glow(Dust i):SV_Target
            {
                float z = tex2D(_Geometry,i.sampleUV.xy).z;
                float a = saturate(1-dot(i.corner,i.corner));
                return half4(i.light*(z>i.sampleUV.z ? a*a*i.sampleUV.w*.45 : 0),0);
            }
            ENDCG
        }
        // Glossy reflections sample the completed light pass.
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment glossy
            #include "HallView.cginc"
            int _ReflectionSteps, _UseHiZ;
            float4 _TileScale;
            sampler2D _FarTiles;
            float3 reflection(float3 offset, float3 r, float gloss)
            {
                // Fallback outside the frame follows the reflected ray through
                // the world field, without recapturing the room from the eye.
                float3 p = offset+_Eye._m03_m13_m23;
                float4 farLight = tex3Dlod(_HallField,float4(fieldUV(p+r*3),0));
                float3 env = radiance(farLight)+float3(.12,.15,.2)*farLight.g+float3(.4,.26,.14)*farLight.r;
                if (_Transport>.5)
                    env+=tex3Dlod(_Bounce,float4(fieldUV(p+r*3),0)).rgb;
                float stepSize = .12;
                [loop] for (int i=0;i<_ReflectionSteps;i++)
                {
                    float3 samplePos = offset + r*stepSize;
                    float2 uv = project(samplePos);
                    if (any(uv<=0) || any(uv>=1)) break;
                    if(_UseHiZ!=0)
                    {
                        float2 cellUV=(floor(uv*_TileScale.xy)+.5)*_TileScale.zw;
                        float farZ=tex2Dlod(_FarTiles,float4(cellUV,0,0)).r;
                        if(dot(samplePos,ray(.5))-farZ>.08+stepSize*.16)
                        {
                            stepSize*=1.37;
                            continue;
                        }
                    }
                    float depth = tex2Dlod(_Geometry,float4(uv,0,0)).z;
                    float delta = dot(samplePos,ray(.5))-depth;
                    if (depth>0 && delta>0 && delta<.07+stepSize*.16)
                    {
                        float2 edge = min(uv,1-uv);
                        return lerp(env,tex2Dlod(_MainTex,float4(uv,0,0)).rgb,
                            saturate(min(edge.x,edge.y)*9)*.75);
                    }
                    stepSize *= 1.37;
                }
                return env;
            }

            half4 glossy(v2f_img input):SV_Target
            {
                float3 src=tex2D(_MainTex,input.uv).rgb;
                float4 g=tex2D(_Geometry,input.uv);
                float metallic=step(1,g.w);
                float gloss=g.w-metallic*.65;
                float3 spec=0;
                if(g.z>0 && gloss>.25)
                {
                    float3 n=normal(g.xy);
                    float3 offset=ray(input.uv)*g.z;
                    float3 V=-normalize(offset);
                    float3 tint=src/max(.16,max(src.r,max(src.g,src.b)));
                    float3 f0=lerp(float3(.04,.04,.04),tint*.72,metallic);
                    float3 reflected=reflection(offset+n*.04,reflect(-V,n),gloss);
                    spec=reflected*(f0+(1-f0)*pow(1-saturate(dot(n,V)),5))*gloss*.6*saturate(5*max(src.r,max(src.g,src.b)));
                }
                if(_HallDiagnostic==9) return half4(spec*3,1);
                return half4(src+spec,1);
            }
            ENDCG
        }
    }
}
