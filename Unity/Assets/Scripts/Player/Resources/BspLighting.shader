Shader "HP2/Baked BSP"
{
    Properties
    {
        [HideInInspector] _NeutralGlass ("Clear glass", Float) = 0
        [HideInInspector] _HallGloss ("Hall finish", Float) = .2
        [HideInInspector] _HallWindow ("Window", Float) = 0
        [HideInInspector] _ActorOpacity ("Hall opacity", Float) = 1
        [HideInInspector] _Masked ("Hall mask", Float) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Cull ("Culling", Float) = 2
        [HideInInspector] _WaterKind ("Water material", Float) = 0
        _MainTex ("Surface", 2D) = "white" {}
        _BspLight ("Surface lighting", 2D) = "white" {}
        [HideInInspector] _BspDirectLight ("Packed direct surface lighting", 2D) = "white" {}
        _Cutoff ("Mask threshold", Float) = 0
        [HideInInspector] _LumosAlpha ("Lumos opacity", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "HallSurface"="Solid" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull [_Cull]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ HP2_WATER HP2_WET_STONE
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "TrialLighting.cginc"
            struct Vert
            {
                float4 pos : POSITION;
                float2 uv : TEXCOORD0;
                float2 light : TEXCOORD1;
                float4 grid : TEXCOORD2;
                float4 stepU : TEXCOORD3;
                float4 stepV : TEXCOORD4;
                float4 frontAmbient : TEXCOORD5;
                float3 backAmbient : TEXCOORD6;
            };
            struct Frag
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 light : TEXCOORD1;
                float3 world : TEXCOORD2;
                float4 grid : TEXCOORD3;
                float4 stepU : TEXCOORD4;
                float4 stepV : TEXCOORD5;
                float4 frontAmbient : TEXCOORD6;
                float3 backAmbient : TEXCOORD7;
            };
            sampler2D _MainTex, _BspLight, _BspDirectLight;
            #if defined(HP2_WATER)
            #include "CampaignWater.cginc"
            #elif defined(HP2_WET_STONE)
            float4 _HpWaterOptics;
            #endif
            half _Cutoff, _LumosAlpha;
            float4 _Hp2WandLight, _Hp2WandColor;
            float4 _BspLight_TexelSize;
            float _Hp2WandBspBrightness;
            Frag vert(Vert v) {
                Frag o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = v.uv;
                o.light = v.light;
                o.world = mul(unity_ObjectToWorld, v.pos).xyz;
                o.grid = v.grid;
                o.stepU = float4(mul((float3x3)unity_ObjectToWorld, v.stepU.xyz), v.stepU.w);
                o.stepV = float4(mul((float3x3)unity_ObjectToWorld, v.stepV.xyz), v.stepV.w);
                o.frontAmbient = v.frontAmbient;
                o.backAmbient = v.backAmbient;
                return o;
            }
            float4 illuminatedTexel(float distanceSq, float radiusSq, float2 atlasUv)
            {
                float3 previous = floor(tex2Dlod(_BspDirectLight, float4(atlasUv, 0.0, 0.0)).rgb * 255.0 + 0.5);
                if (distanceSq >= radiusSq) return float4(previous, 0.0);

                // The distance table stores entry i at sqrt((i + 1) / 4096).
                float curveIndex = round(distanceSq * (4093.0 / radiusSq));
                float d = sqrt((curveIndex + 1.0) / 4096.0);
                float radial = saturate((1.0 - d) * (1.0 - d) * (1.0 + 2.0 * d) / (1.0 - 5.0 / 256.0));
                float sampleCode = round(127.0 * radial);
                float3 increment = floor(_Hp2WandColor.rgb * _Hp2WandBspBrightness * 65536.0) / 65536.0;
                float3 merged = min(previous + floor(sampleCode * increment), 127.0);
                return float4(merged, any(merged > previous) ? 1.0 : 0.0);
            }

            float3 directLighting(Frag i)
            {
                float2 coordinate = clamp(i.grid.xy, 0.0, i.grid.zw);
                float2 start = float2(i.stepU.w, i.stepV.w);
                float2 texel = _BspLight_TexelSize.xy;
                float2 uv = i.stepU.w > 0.0 ? start + coordinate * texel : i.light;
                float3 lighting = 4.0 * tex2Dlod(_BspDirectLight, float4(uv, 0.0, 0.0)).rgb;
                if (i.stepU.w > 0.0 && _Hp2WandLight.w > 0.0)
                {
                    float2 lower = floor(coordinate);
                    float2 upper = min(lower + 1.0, i.grid.zw);
                    // Match the eight fractional subtexel bits of DX11 linear filtering.
                    float2 f = round((coordinate - lower) * 256.0) / 256.0;
                    float3 delta = i.world - _Hp2WandLight.xyz;
                    delta += (lower.x - i.grid.x) * i.stepU.xyz + (lower.y - i.grid.y) * i.stepV.xyz;
                    float3 stepX = (upper.x - lower.x) * i.stepU.xyz;
                    float3 stepY = (upper.y - lower.y) * i.stepV.xyz;
                    float3 deltaB = delta + stepX;
                    float3 deltaC = delta + stepY;
                    float3 deltaD = deltaB + stepY;
                    float4 distanceSq = float4(dot(delta, delta), dot(deltaB, deltaB),
                                               dot(deltaC, deltaC), dot(deltaD, deltaD));
                    float radiusSq = _Hp2WandLight.w * _Hp2WandLight.w;
                    if (any(distanceSq < radiusSq))
                    {
                        float4 a = illuminatedTexel(distanceSq.x, radiusSq, start + lower * texel);
                        float4 b = illuminatedTexel(distanceSq.y, radiusSq, start + float2(upper.x, lower.y) * texel);
                        float4 c = illuminatedTexel(distanceSq.z, radiusSq, start + float2(lower.x, upper.y) * texel);
                        float4 d = illuminatedTexel(distanceSq.w, radiusSq, start + upper * texel);
                        if (a.w + b.w + c.w + d.w > 0.0)
                        {
                            lighting = lerp(lerp(a.rgb, b.rgb, f.x), lerp(c.rgb, d.rgb, f.x), f.y) * (4.0 / 255.0);
                        }
                    }
                }
                return lighting;
            }
            half4 frag(Frag i, fixed facing : VFACE) : SV_Target {
                #if defined(HP2_WATER)
                half4 c = waterSample(i.uv,i.world);
                #else
                half4 c = tex2D(_MainTex, i.uv);
                #endif
                half3 albedo = c.rgb;
                #if defined(HP2_WET_STONE)
                if(_HpWaterOptics.w>0)
                {
                    // Restrict wet paving to the three open fountain courts.
                    float d=min(distance(i.world,float3(40,-13,-49.17)),
                        min(distance(i.world,float3(-65.84,-6.5,19.51)),distance(i.world,float3(-77.2,-6.5,19.51))));
                    float3 up=normalize(cross(ddy(i.world),ddx(i.world)));
                    float graze=1-saturate(abs(dot(up,normalize(_WorldSpaceCameraPos-i.world))));
                    float wet=(1-smoothstep(4,10,d))*smoothstep(.7,.98,abs(up.y));
                    float patchiness=saturate(dot(c.rgb,float3(.3,.5,.2))*2.6);
                    albedo=lerp(albedo,albedo*.74+float3(.10,.14,.21)*graze*graze*patchiness,wet);
                    c.rgb=albedo;
                }
                #endif
                c.a *= _LumosAlpha;
                clip(c.a - _Cutoff);
                if (_Hp2TrialProfile == 1)
                {
                    float3 normal = cross(ddy(i.world),ddx(i.world));
                    c.rgb = physicalHall(albedo,i.world,normal,_Hp2WandLight,_Hp2WandColor.rgb);
                    c.rgb = sceneLamps(c.rgb,albedo,i.world,normal,false);
                    return c;
                }
                if (i.frontAmbient.w > 0.5)
                {
                    float3 ambient = facing > 0 ? i.frontAmbient.rgb : i.backAmbient;
                    c.rgb *= directLighting(i) + ambient;
                }
                else
                {
                    c.rgb *= 2.0 * tex2Dlod(_BspLight, float4(i.light, 0.0, 0.0)).rgb;
                }
                if (_Hp2TrialProfile > 0)
                    c.rgb = trialLight(albedo, c.rgb, i.world, cross(ddy(i.world), ddx(i.world)), 0);
                c.rgb = sceneLamps(c.rgb,albedo,i.world,cross(ddy(i.world),ddx(i.world)),false);
                return c;
            }
            ENDCG
        }
    }
}
