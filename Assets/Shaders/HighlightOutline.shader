// Fullscreen část HighlightOutlinePass: pixel mimo masku, který má v okruhu _HighlightThickness
// pixelů bod masky, dostane _HighlightColor (HDR, před post-processem -> bloom).
// Okraj je vyhlazený podle vzdálenosti k nejbližšímu pixelu masky. Vnitřek objektu zůstává beze změny.
Shader "Hidden/Highlight/Outline"
{
    HLSLINCLUDE

    #pragma vertex Vert

    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch

    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"

    TEXTURE2D_X(_HighlightMask);
    float4 _HighlightColor;
    float _HighlightThickness;

    #define MAX_RADIUS 8

    float LoadMask(int2 pixel)
    {
        pixel = clamp(pixel, int2(0, 0), int2(_ScreenSize.xy) - 1);
        return LOAD_TEXTURE2D_X(_HighlightMask, pixel).r;
    }

    float4 FullScreenPass(Varyings varyings) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varyings);
        int2 pixel = int2(varyings.positionCS.xy);

        if (LoadMask(pixel) > 0.5)
            discard;

        int radius = min((int)ceil(_HighlightThickness), MAX_RADIUS);
        float minDist2 = 1e6;
        for (int y = -radius; y <= radius; y++)
        {
            for (int x = -radius; x <= radius; x++)
            {
                float d2 = x * x + y * y;
                if (d2 < minDist2 && LoadMask(pixel + int2(x, y)) > 0.5)
                    minDist2 = d2;
            }
        }

        float alpha = saturate(_HighlightThickness + 0.5 - sqrt(minDist2));
        if (alpha <= 0)
            discard;
        return float4(_HighlightColor.rgb, alpha);
    }

    ENDHLSL

    SubShader
    {
        Tags{ "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "Outline"

            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off

            HLSLPROGRAM
                #pragma fragment FullScreenPass
            ENDHLSL
        }
    }
    Fallback Off
}
