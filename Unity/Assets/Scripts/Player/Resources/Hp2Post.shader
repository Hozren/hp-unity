Shader "Hidden/HP2/Post"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
        _Threshold ("Bloom threshold", Range(0, 1)) = 0.58
        _ThresholdKnee ("Bloom knee", Range(0, 1)) = 0.08
        _BloomIntensity ("Bloom intensity", Range(0, 2)) = 1.0
        _Contrast ("Contrast", Range(0, 2)) = 1.05
        _Saturation ("Saturation", Range(0, 2)) = 1.1
        _Vignette ("Vignette", Range(0, 1)) = 0.12
    }
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _MainTex, _BloomTex;
        float4 _MainTex_TexelSize;
        float4 _BlurDirection;
        float _Hp2TrialProfile;
        float _Threshold, _ThresholdKnee, _BloomIntensity, _Contrast, _Saturation, _Vignette;

        struct Varyings
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings vert(appdata_img input)
        {
            Varyings output;
            output.position = UnityObjectToClipPos(input.vertex);
            output.uv = input.texcoord;
            return output;
        }

        half3 BrightTexel(float2 uv)
        {
            half3 color = tex2D(_MainTex, uv).rgb;
            half luminance = dot(color, half3(0.2126, 0.7152, 0.0722));
            half knee = max(_ThresholdKnee, 1e-4);
            half soft = saturate((luminance - _Threshold + knee) / (2.0 * knee));
            half contribution = max(luminance - _Threshold, soft * soft * knee) / max(luminance, 1e-4);
            return color * contribution;
        }

        half4 fragPrefilter(Varyings input) : SV_Target
        {
            float2 offset = _MainTex_TexelSize.xy * 0.5;
            half3 color = BrightTexel(input.uv + float2(-offset.x, -offset.y))
                        + BrightTexel(input.uv + float2( offset.x, -offset.y))
                        + BrightTexel(input.uv + float2(-offset.x,  offset.y))
                        + BrightTexel(input.uv + float2( offset.x,  offset.y));
            return half4(color * 0.25, 1.0);
        }

        half4 fragBlur(Varyings input) : SV_Target
        {
            float2 offset = _BlurDirection.xy * _MainTex_TexelSize.xy;
            half3 color = tex2D(_MainTex, input.uv).rgb * 0.227027;
            color += (tex2D(_MainTex, input.uv + offset * 1.384615).rgb
                    + tex2D(_MainTex, input.uv - offset * 1.384615).rgb) * 0.316216;
            color += (tex2D(_MainTex, input.uv + offset * 3.230769).rgb
                    + tex2D(_MainTex, input.uv - offset * 3.230769).rgb) * 0.070270;
            return half4(color, 1.0);
        }

        half4 fragComposite(Varyings input) : SV_Target
        {
            half3 color = tex2D(_MainTex, input.uv).rgb + tex2D(_BloomTex, input.uv).rgb * _BloomIntensity;
            if (_Hp2TrialProfile == 1)
            {
                // Compress highlights together to preserve hue and dark detail.
                float peak = max(color.r, max(color.g, color.b));
                float excess = max(0, peak - .62);
                color *= (.62 + .38 * excess / (.38 + excess)) / max(.62, peak);
            }
            // The game is mostly very dark; keep black anchored and lift the lit midtones.
            color = (color - 0.1) * _Contrast + 0.1;
            half luminance = dot(color, half3(0.2126, 0.7152, 0.0722));
            color = lerp(luminance.xxx, color, _Saturation);
            float2 centered = input.uv - 0.5;
            color *= saturate(1.0 - dot(centered, centered) * _Vignette);
            return half4(saturate(color), 1.0);
        }

        half4 fragFxaa(Varyings input) : SV_Target
        {
            float2 texel = _MainTex_TexelSize.xy;
            half3 center = tex2D(_MainTex, input.uv).rgb;
            half3 northWest = tex2D(_MainTex, input.uv + float2(-texel.x, -texel.y)).rgb;
            half3 northEast = tex2D(_MainTex, input.uv + float2( texel.x, -texel.y)).rgb;
            half3 southWest = tex2D(_MainTex, input.uv + float2(-texel.x,  texel.y)).rgb;
            half3 southEast = tex2D(_MainTex, input.uv + float2( texel.x,  texel.y)).rgb;

            half3 lumaWeights = half3(0.299, 0.587, 0.114);
            half lumaCenter = dot(center, lumaWeights);
            half lumaNorthWest = dot(northWest, lumaWeights);
            half lumaNorthEast = dot(northEast, lumaWeights);
            half lumaSouthWest = dot(southWest, lumaWeights);
            half lumaSouthEast = dot(southEast, lumaWeights);
            half lumaMinimum = min(lumaCenter, min(min(lumaNorthWest, lumaNorthEast), min(lumaSouthWest, lumaSouthEast)));
            half lumaMaximum = max(lumaCenter, max(max(lumaNorthWest, lumaNorthEast), max(lumaSouthWest, lumaSouthEast)));
            if (lumaMaximum - lumaMinimum < max(0.0312, lumaMaximum * 0.125))
                return half4(center, 1.0);

            float2 direction;
            direction.x = -((lumaNorthWest + lumaNorthEast) - (lumaSouthWest + lumaSouthEast));
            direction.y = ((lumaNorthWest + lumaSouthWest) - (lumaNorthEast + lumaSouthEast));
            float directionReduce = max((lumaNorthWest + lumaNorthEast + lumaSouthWest + lumaSouthEast) * 0.125, 1.0 / 128.0);
            float reciprocalDirectionMinimum = 1.0 / (min(abs(direction.x), abs(direction.y)) + directionReduce);
            direction = clamp(direction * reciprocalDirectionMinimum, -8.0, 8.0) * texel;

            half3 colorA = 0.5 * (tex2D(_MainTex, input.uv + direction * (1.0 / 3.0 - 0.5)).rgb
                                + tex2D(_MainTex, input.uv + direction * (2.0 / 3.0 - 0.5)).rgb);
            half3 colorB = colorA * 0.5 + 0.25 * (tex2D(_MainTex, input.uv + direction * -0.5).rgb
                                                + tex2D(_MainTex, input.uv + direction * 0.5).rgb);
            half lumaB = dot(colorB, lumaWeights);
            return half4((lumaB < lumaMinimum || lumaB > lumaMaximum) ? colorA : colorB, 1.0);
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragPrefilter
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBlur
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragComposite
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFxaa
            #pragma target 3.0
            ENDCG
        }
    }
    Fallback Off
}
