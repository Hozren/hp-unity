Shader "Hidden/HP2/HallGeometry"
{
    Properties
    {
        _MainTex ("Surface", 2D) = "white" {}
        _Cull ("Cull", Float) = 2
        _Masked ("Masked", Float) = 0
        _Cutoff ("Threshold", Float) = 0
        _HallGloss ("Finish", Float) = .1
        _WaterKind ("Water material", Float) = 0
        _ZWrite ("Solid", Float) = 1
        _ActorOpacity ("Opacity", Float) = 1
        _LumosAlpha ("Visible", Float) = 1
    }
    SubShader
    {
        Tags { "HallSurface"="Solid" }
        Pass
        {
            // Match the original material explicitly during replacement rendering.
            Cull Off
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Masked, _Cutoff, _HallGloss, _ZWrite, _ActorOpacity, _LumosAlpha, _Cull;
            float _WaterKind;
            float4 _HpWater, _HpWaterOptics;
            struct Out { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; float3 normal:TEXCOORD2; };
            Out vert(appdata_base v)
            {
                Out o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.uv = v.texcoord.xy;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }
            float4 frag(Out i, float facing:VFACE):SV_Target
            {
                if ((_Cull>1.5 && facing<0) || (_Cull>.5 && _Cull<1.5 && facing>0)) discard;
                float4 texel = tex2D(_MainTex,i.uv);
                clip(_ZWrite * _ActorOpacity * _LumosAlpha - .45);
                clip(texel.a - max(_Cutoff,.5*_Masked));
                float3 dx = ddx(i.world), dy = ddy(i.world);
                float3 n = dot(i.normal,i.normal) > .01 ? normalize(i.normal) : normalize(cross(dx,dy));
                if (dot(n, _WorldSpaceCameraPos.xyz-i.world)<0) n=-n;
                // Surface gradient bump mapping without a tangent stream.
                float h = dot(texel.rgb,float3(.25,.6,.15)) * (_HallGloss > .15 ? .024 : .002);
                float3 u = cross(dy,n), v = cross(n,dx);
                float det = dot(dx,u);
                float3 slope = (ddx(h)*u + ddy(h)*v) * sign(det)/max(abs(det),1e-8);
                n = normalize(n - slope / max(1, length(slope)*2.5));
                float gloss=_HallGloss;
                if(_WaterKind>0 && _HpWaterOptics.y>0 && abs(n.y)>.75)
                {
                    n.xz+=sin(i.world.xz*float2(4.7,5.8)+_Time.y*float2(1.3,-1.7))*.065*_HpWater.x;
                    gloss=.86;
                }
                // Octahedral encoding leaves room for eye depth and material finish.
                n /= max(.0001, dot(abs(n),float3(1,1,1)));
                float2 oct = n.z >= 0 ? n.xy : (1-abs(n.yx))*float2(n.x>=0?1:-1,n.y>=0?1:-1);
                return float4(oct,-mul(UNITY_MATRIX_V,float4(i.world,1)).z,gloss);
            }
            ENDCG
        }
    }
    // Opaque unlit masonry still hides anything behind it. Zero marks
    // the pixel as outside the deferred pass while writing hardware depth.
    SubShader
    {
        Tags { "HallSurface"="Unlit" }
        Pass
        {
            Cull [_Cull]
            ZWrite On
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _ZWrite, _Cutoff, _LumosAlpha;
            float4 frag(v2f_img i) : SV_Target
            {
                clip(_ZWrite * _LumosAlpha - .45);
                clip(tex2D(_MainTex,i.uv).a * _LumosAlpha - _Cutoff);
                return 0;
            }
            ENDCG
        }
    }
}

