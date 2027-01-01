Shader "HP2/MeshLighting"
{
    Properties
    {
        [HideInInspector] _HallGloss ("Hall finish", Float) = .1
        [HideInInspector] _LumosAlpha ("Hall opacity", Float) = 1
        [HideInInspector] _Cutoff ("Hall mask", Float) = 0
        [HideInInspector] _WaterKind ("Water material", Float) = 0
        [HideInInspector] _WaterRect ("Water bounds", Vector) = (0,0,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _StudioTint ("Fabric tint", Vector) = (1,1,1,1)
        _StudioLens ("Clear lens", Float) = 0
        _StudioCloth ("Fold shading", Float) = 0
        _LeatherShine ("Polish", Float) = 0
        _Masked ("Masked", Float) = 0
        _ActorOpacity ("Actor opacity", Range(0,1)) = 1
        _SurfaceUnlit ("Unlit surface", Float) = 0
        _UnlitIntensity ("Unlit intensity", Float) = 1
        _ZoneAmbient ("Ambient", Vector) = (1,1,1,0)
        _SrcBlend ("Source blend", Float) = 1
        _DstBlend ("Destination blend", Float) = 0
        _ZWrite ("Depth write", Float) = 1
        _Cull ("Cull", Float) = 2
        [HideInInspector] _BspLight ("Closed brush lighting", 2D) = "white" {}
        [HideInInspector] _BrushSeamWeight ("Closed brush weight", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "HallSurface"="Solid" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ HP2_WATER
            #pragma multi_compile_local _ HP2_BRUSH_SEAM
            #include "UnityCG.cginc"
            #include "TrialLighting.cginc"

            sampler2D _MainTex;
            #if defined(HP2_WATER)
            #include "CampaignWater.cginc"
            #endif
            float4 _StudioTint;
            float _StudioLens, _StudioCloth, _LeatherShine;
            float _Masked, _SurfaceUnlit, _UnlitIntensity, _ActorOpacity;
            float4 _ZoneAmbient, _Specular, _Hp2WandLight, _Hp2WandColor, _Hp2WandSubject;
            float4 _SourcePosition[3], _SourceColor[3], _SourceDirection[3];

            struct MeshInput
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 textureUv : TEXCOORD0;
                float cloth : TEXCOORD1;
                #if defined(HP2_BRUSH_SEAM)
                float2 seamUv : TEXCOORD2;
                float4 seamBounds : TEXCOORD3;
                #endif
            };

            struct MeshOutput
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float cloth : TEXCOORD5;
                #if defined(HP2_BRUSH_SEAM)
                float2 seamUv : TEXCOORD3;
                float4 seamBounds : TEXCOORD4;
                #endif
            };

            #if defined(HP2_BRUSH_SEAM)
            sampler2D _BspLight;
            float _BrushSeamWeight;
            #endif

            MeshOutput vert(MeshInput v)
            {
                MeshOutput o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.textureUv;
                o.cloth = v.cloth;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                #if defined(HP2_BRUSH_SEAM)
                o.seamUv = v.seamUv;
                o.seamBounds = v.seamBounds;
                #endif
                return o;
            }

            fixed4 frag(MeshOutput i) : SV_Target
            {
                #if defined(HP2_WATER)
                fixed4 texel = waterSample(i.uv,i.world) * _StudioTint;
                #else
                fixed4 texel = tex2D(_MainTex, i.uv) * _StudioTint;
                #endif
                texel.rgb *= 1 + _StudioCloth * i.cloth;
                #if defined(HP2_WATER)
                if (_WaterKind==6 && _HpWaterStyle.y>0)
                {
                    // The opaque floor has already received scene lighting.
                    // Only the reflected layer is being blended over it.
                    return fixed4(texel.rgb,texel.a*_ActorOpacity);
                }
                #endif
                if (_Masked > .5) clip(texel.a - .5);
                // Transparent lenses are deliberately excluded from the solid depth pass.
                if (_StudioLens > .5)
                {
                    float3 N = normalize(i.normal);
                    float3 V = normalize(_WorldSpaceCameraPos.xyz-i.world);
                    float edge = pow(1-saturate(abs(dot(N,V))),5);
                    float3 R = reflect(-V,N);
                    float3 sky = lerp(float3(.18,.12,.09),float3(.68,.8,1),saturate(.5+.5*R.y));
                    float3 reflected = sceneLamps(sky*.48,sky,i.world,N,true);
                    if (_Hp2TrialProfile == 1)
                        reflected += physicalHall(sky,i.world,N,_Hp2WandLight,_Hp2WandColor.rgb)*.45;
                    return fixed4(reflected, saturate(_ActorOpacity*(1+edge*4)));
                }
                if (_Hp2TrialProfile == 1 && _SurfaceUnlit <= 0)
                    return fixed4(sceneLamps(physicalHall(texel.rgb,i.world,i.normal,_Hp2WandLight,_Hp2WandColor.rgb),
                                  texel.rgb,i.world,i.normal,true),
                                  texel.a * _ActorOpacity);
                // Evaluate the local lights, specular and player wand light per pixel rather than per vertex.
                float3 lighting = _ZoneAmbient.rgb;
                float scale = _ZoneAmbient.w;
                float3 p = i.world;
                float3 n = i.normal;
                float normalLengthSquared = dot(n, n);
                n = normalLengthSquared > 1e-8 ? n * rsqrt(normalLengthSquared) : float3(0, 0, 0);
                float3 view = _WorldSpaceCameraPos - p;
                view *= rsqrt(max(dot(view, view), 1e-8));
                float cutoff = 1 - _Specular.y / 170;
                cutoff *= cutoff;
                float specular = (abs(scale - .7) < .00001 ? 6 : 2) * _Specular.x / max((1 - cutoff) * (1 - cutoff), 1e-8);
                [unroll] for (int sourceIndex = 0; sourceIndex < 3; sourceIndex++)
                {
                    if (_SourceColor[sourceIndex].w <= 0) continue;
                    float3 ray = _SourcePosition[sourceIndex].xyz - p;
                    float dist = length(ray);
                    float3 direction = ray / max(.00001, dist);
                    if (_SourceDirection[sourceIndex].w == 1) direction = _SourceDirection[sourceIndex].xyz;
                    if (_SourceDirection[sourceIndex].w == 2) direction = n;
                    float cosine = dot(n, direction);
                    if (abs(scale - .7) < .00001) cosine = (cosine + 1) * (cosine + 1) - 1.5;
                    float amount = max(2 * scale * cosine, 0);
                    float reflected = max(dot(reflect(-direction, n), view), 0);
                    amount += specular * max(reflected * reflected - cutoff, 0);
                    float falloff = saturate((_SourcePosition[sourceIndex].w - dist) * _SourceColor[sourceIndex].w);
                    lighting = max(lighting + _SourceColor[sourceIndex].rgb * falloff * amount, 0);
                }
                float3 actorOrigin = _Hp2WandSubject.w > 0 ? _Hp2WandSubject.xyz : unity_ObjectToWorld._m03_m13_m23;
                float3 actorOffset = actorOrigin - _Hp2WandLight.xyz;
                // Registered skeletal meshes already passed the actor light collector.
                bool weightedMesh = _Hp2WandSubject.w > 1;
                if (_Hp2WandLight.w > 0 && _Hp2WandSubject.w >= 0 && _SurfaceUnlit <= 0 &&
                    (weightedMesh || dot(actorOffset, actorOffset) <= _Hp2WandLight.w * _Hp2WandLight.w * (1.0 - 5.0 / 256.0)))
                {
                    float3 ray = _Hp2WandLight.xyz - p;
                    float dist = length(ray);
                    float3 direction = ray / max(.00001, dist);
                    float cosine = dot(n, direction);
                    if (abs(scale - .7) < .00001) cosine = (cosine + 1) * (cosine + 1) - 1.5;
                    float amount = max(2 * scale * cosine, 0);
                    float reflected = max(dot(reflect(-direction, n), view), 0);
                    amount += specular * max(reflected * reflected - cutoff, 0);
                    float attenuation = saturate((_Hp2WandLight.w - dist) * _Hp2WandColor.w);
                    float meshWeight = weightedMesh ? _Hp2WandSubject.w - 1 : 1;
                    lighting += meshWeight * amount * attenuation * _Hp2WandColor.rgb;
                }
                float3 dynamicColor = texel.rgb * lerp(saturate(lighting), _UnlitIntensity, _SurfaceUnlit);
                if (_LeatherShine > 0)
                {
                    float3 reflectedView = reflect(-view,n);
                    float highlight = pow(saturate(dot(reflectedView,float3(.42,.87,.25))),14);
                    float rim = pow(1-saturate(abs(dot(n,view))),4);
                    dynamicColor += saturate(lighting)*_LeatherShine*(highlight+.28*rim);
                }
                #if defined(HP2_BRUSH_SEAM)
                if (_BrushSeamWeight > 0)
                {
                    float2 lightUv = clamp(i.seamUv, i.seamBounds.xy, i.seamBounds.zw);
                    float attenuation = _Hp2WandSubject.w >= 0 && _SurfaceUnlit <= 0
                        ? saturate((_Hp2WandLight.w - distance(p, _Hp2WandLight.xyz)) * _Hp2WandColor.w) : 0;
                    float3 bakedColor = texel.rgb * (2 * tex2D(_BspLight, lightUv).rgb + attenuation * _Hp2WandColor.rgb);
                    dynamicColor = lerp(dynamicColor, bakedColor, _BrushSeamWeight);
                }
                #endif
                if (_Hp2TrialProfile > 0 && _SurfaceUnlit <= 0)
                    dynamicColor = trialLight(texel.rgb, dynamicColor, p, n, 1);
                return fixed4(sceneLamps(dynamicColor,texel.rgb,i.world,i.normal,true), texel.a * _ActorOpacity);
            }
            ENDCG
        }
    }
}
