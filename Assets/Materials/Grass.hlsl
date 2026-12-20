#ifndef GRASS_INCLUDED
#define GRASS_INCLUDED

// Trs trávy: stébla generuje GrassMeshGenerator.cs, tady je vítr (vertex) a barva (fragment).
// Volá se z HDRP Lit Shader Graphu (Colored Translucent) přes Custom Function Node (File mode).
//
// Data meshe:
//   UV0.x = napříč stéblem 0..1, UV0.y = podél stébla 0 (kořen) .. 1 (špička)
//   UV1   = xyz kořen stébla v object space, w = náhodné číslo stébla 0..1

#include "Assets/Materials/Wind.hlsl"

float g_hash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// ---- vertex: vítr ---------------------------------------------------------
// WindStrength : násobek globálního větru (0 = stojí, odtržená tráva)
// FlutterFreq  : frekvence třepetání stébel [Hz]
void GrassWind_float(
    float3 PositionOS, float3 NormalOS, float3 TangentOS, float2 UV0, float4 UV1, float Time,
    float WindStrength, float FlutterFreq,
    out float3 Position, out float3 Normal, out float3 Tangent)
{
    Normal = NormalOS;
    Tangent = TangentOS;
    if (WindStrength <= 0.0)
    {
        Position = PositionOS;
        return;
    }

    float3 rootOS = UV1.xyz;
    float rand = UV1.w;
    float3 rootWS = SHADERGRAPH_OBJECT_POSITION + WindObjectToWorldDir(rootOS);
    float strength = WindStrength * (0.75 + 0.5 * rand);
    float3 offsetWS = WindOffsetWS(rootWS, rand, Time, strength, FlutterFreq);
    float3 offsetOS = WindWorldToObjectDir(offsetWS);
    WindBend(PositionOS, rootOS, offsetOS, UV0.y, Normal, Tangent, Position);
}

// ---- fragment: barva ------------------------------------------------------
// PatternOffset    : per-instance variace (ColorVariations), sůl hashe stébel
// Color            : hlavní barva stébla (_Color -> funguje s ColorVariations)
// Color2           : druhá barva, stébla se náhodně míchají mezi Color a Color2
// ColorVariation   : jak moc se stébla liší (0 = všechna Color, 1 = celý rozsah k Color2)
// TipColor         : barva špiček
// TipStart         : odkud (0..1 podél stébla) začíná přechod do TipColor
// RootDark         : ztmavení u kořene (0 = žádné, 1 = černý kořen)
// MidribStrength   : zesvětlení střední žilky a ztmavení okrajů
// TransmissionColor: barva prosvítajícího světla
// Transmission     : síla prosvícení (0..1)
// SmoothnessIn     : smoothness
void Grass_float(
    float2 UV0, float4 UV1, float3 PatternOffset,
    float3 Color, float3 Color2, float ColorVariation, float3 TipColor, float TipStart,
    float RootDark, float MidribStrength, float3 TransmissionColor, float Transmission,
    float SmoothnessIn,
    out float3 Albedo, out float Smoothness, out float3 TransmissionTint, out float Occlusion)
{
    float t = saturate(UV0.y);
    float mid = 1.0 - abs(UV0.x * 2.0 - 1.0);   // 1 uprostřed, 0 na okraji
    float rand = g_hash21(float2(UV1.w * 97.13, PatternOffset.x + PatternOffset.y * 1.3));

    float3 c = lerp(Color, Color2, rand * ColorVariation);
    float tip = smoothstep(TipStart, 1.0, t) * (0.6 + 0.4 * frac(rand * 7.31));
    c = lerp(c, TipColor, tip);

    // střední žilka světlejší, okraje tmavší
    c *= 1.0 + MidribStrength * (0.6 * smoothstep(0.8, 1.0, mid) - 0.5 * (1.0 - smoothstep(0.0, 0.35, mid)));

    float root = smoothstep(0.0, 0.4, t);
    c *= lerp(1.0 - RootDark, 1.0, root);

    Albedo = saturate(c);
    Smoothness = SmoothnessIn;
    Occlusion = lerp(1.0 - RootDark, 1.0, root);
    // špička je tenčí -> prosvítá víc
    TransmissionTint = TransmissionColor * Transmission * lerp(0.4, 1.0, t) * root;
}

#endif // GRASS_INCLUDED
