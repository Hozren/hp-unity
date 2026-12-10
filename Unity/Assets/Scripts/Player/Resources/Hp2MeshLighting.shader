Shader "HP2/MeshLighting"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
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
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ HP2_BRUSH_SEAM
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Masked, _SurfaceUnlit, _UnlitIntensity, _ActorOpacity;
            float4 _ZoneAmbient, _Specular, _Hp2WandLight, _Hp2WandColor, _Hp2WandSubject;
            float4 _SourcePosition[3], _SourceColor[3], _SourceDirection[3];

            struct MeshInput
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 textureUv : TEXCOORD0;
                #if defined(HP2_BRUSH_SEAM)
                float2 seamUv : TEXCOORD2;
                float4 seamBounds : TEXCOORD3;
                #endif
            };

            struct MeshOutput
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 light : COLOR0;
                #if defined(HP2_BRUSH_SEAM)
                float2 seamUv : TEXCOORD1;
                float4 seamBounds : TEXCOORD2;
                float3 world : TEXCOORD3;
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
                float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
                #if defined(HP2_BRUSH_SEAM)
                o.seamUv = v.seamUv;
                o.seamBounds = v.seamBounds;
                o.world = p;
                #endif
                float3 n = UnityObjectToWorldNormal(v.normal);
                float3 view = _WorldSpaceCameraPos - p;
                view *= rsqrt(max(dot(view,view), 1e-8));
                float3 lighting = _ZoneAmbient.rgb;
                float scale = _ZoneAmbient.w;
                float cutoff = 1 - _Specular.y / 170;
                cutoff *= cutoff;
                float specular = (abs(scale - .7) < .00001 ? 6 : 2) * _Specular.x / max((1-cutoff)*(1-cutoff), 1e-8);
                [unroll] for (int i = 0; i < 3; i++)
                {
                    if (_SourceColor[i].w <= 0) continue;
                    float3 ray = _SourcePosition[i].xyz - p;
                    float dist = length(ray);
                    float3 dir = ray / max(.00001, dist);
                    if (_SourceDirection[i].w == 1) dir = _SourceDirection[i].xyz;
                    if (_SourceDirection[i].w == 2) dir = n;
                    float cosine = dot(n, dir);
                    if (abs(scale - .7) < .00001) cosine = (cosine+1)*(cosine+1) - 1.5;
                    float amount = max(2 * scale * cosine, 0);
                    float reflected = max(dot(reflect(-dir, n), view), 0);
                    amount += specular * max(reflected * reflected - cutoff, 0);
                    float falloff = saturate((_SourcePosition[i].w - dist) * _SourceColor[i].w);
                    lighting = max(lighting + _SourceColor[i].rgb * falloff * amount, 0);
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
                    float3 dir = ray / max(.00001, dist);
                    float cosine = dot(n, dir);
                    if (abs(scale - .7) < .00001) cosine = (cosine+1)*(cosine+1) - 1.5;
                    float amount = max(2 * scale * cosine, 0);
                    float reflected = max(dot(reflect(-dir, n), view), 0);
                    amount += specular * max(reflected * reflected - cutoff, 0);
                    float attenuation = saturate((_Hp2WandLight.w - dist) * _Hp2WandColor.w);
                    float meshWeight = weightedMesh ? _Hp2WandSubject.w - 1 : 1;
                    lighting += meshWeight * amount * attenuation * _Hp2WandColor.rgb;
                }
                o.light = saturate(lighting);
                return o;
            }

            fixed4 frag(MeshOutput i) : SV_Target
            {
                fixed4 texel = tex2D(_MainTex, i.uv);
                if (_Masked > .5) clip(texel.a - .5);
                float3 dynamicColor = texel.rgb * lerp(i.light, _UnlitIntensity, _SurfaceUnlit);
                #if defined(HP2_BRUSH_SEAM)
                if (_BrushSeamWeight > 0)
                {
                    float2 lightUv = clamp(i.seamUv, i.seamBounds.xy, i.seamBounds.zw);
                    float attenuation = _Hp2WandSubject.w >= 0 && _SurfaceUnlit <= 0
                        ? saturate((_Hp2WandLight.w - distance(i.world, _Hp2WandLight.xyz)) * _Hp2WandColor.w) : 0;
                    float3 bakedColor = texel.rgb * (2 * tex2D(_BspLight, lightUv).rgb + attenuation * _Hp2WandColor.rgb);
                    dynamicColor = lerp(dynamicColor, bakedColor, _BrushSeamWeight);
                }
                #endif
                return fixed4(dynamicColor, texel.a * _ActorOpacity);
            }
            ENDCG
        }
    }
}
