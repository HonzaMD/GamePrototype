#ifndef BRANCH_INCLUDED
#define BRANCH_INCLUDED

// Větvička s listy: geometrii generuje BranchMeshGenerator.cs, tady je vítr (vertex) a barva (fragment).
// Volá se z HDRP Lit Shader Graphu (Colored Translucent) přes Custom Function Node (File mode).
//
// Data meshe:
//   UV0 = (napříč 0..1, podél 0 kořen .. 1 špička, část: 0 stonek / 1 list, 0)
//   UV1 = (kotva xyz v object space, ohyb 0..1) - kotva = bod stonku, se kterým se vertex hýbe
//   UV2 = (osa listu xyz - u stonku 0, náhodné číslo 0..1)
// Kořen větve je v pivotu objektu.

#include "Assets/Materials/Wind.hlsl"

float b_hash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// ---- vertex: vítr ---------------------------------------------------------
// WindStrength : násobek globálního větru (0 = stojí, upadlá větev)
// StemBend     : jak moc se ohýbá stonek (proti trávě je tužší)
// StemFreq     : frekvence třepetání stonku [Hz]
// LeafFlutter  : úhel kmitání listu kolem řapíku [rad na jednotku síly větru]
// LeafFreq     : frekvence kmitání listů [Hz]
void BranchWind_float(
    float3 PositionOS, float3 NormalOS, float3 TangentOS, float4 UV1, float4 UV2, float Time,
    float WindStrength, float StemBend, float StemFreq, float LeafFlutter, float LeafFreq,
    out float3 Position, out float3 Normal, out float3 Tangent)
{
    Position = PositionOS;
    Normal = NormalOS;
    Tangent = TangentOS;
    if (WindStrength <= 0.0)
        return;

    float3 anchor = UV1.xyz;
    float bendT = UV1.w;
    float3 leafDir = UV2.xyz;
    float rand = UV2.w;

    // 1) list kmitá kolem řapíku: natáčení kolem své osy + mávání
    if (dot(leafDir, leafDir) > 0.25)
    {
        float3 pivotWS = SHADERGRAPH_OBJECT_POSITION + WindObjectToWorldDir(anchor);
        float g = WindGust(pivotWS, Time);
        float amp = _WindDirection.w * WindStrength * LeafFlutter * (0.4 + g);
        float ph = rand * 6.2831853 + dot(pivotWS, _WindDirection.xyz) * 1.7;
        float f = LeafFreq * (0.8 + 0.4 * rand) * 6.2831853;
        float twist = amp * (sin(Time * f + ph) + 0.5 * sin(Time * f * 1.73 + ph * 2.3));
        float flap = amp * 0.5 * sin(Time * f * 1.31 + ph * 1.37);

        float3 flapAxis = cross(leafDir, float3(0.0, 1.0, 0.0));
        flapAxis = dot(flapAxis, flapAxis) > 1e-4 ? normalize(flapAxis) : float3(1.0, 0.0, 0.0);

        Position = anchor + w_rotateAxis(w_rotateAxis(Position - anchor, leafDir, twist), flapAxis, flap);
        Normal = w_rotateAxis(w_rotateAxis(Normal, leafDir, twist), flapAxis, flap);
        Tangent = w_rotateAxis(w_rotateAxis(Tangent, leafDir, twist), flapAxis, flap);
    }

    // 2) celá větev se ohýbá od kořene; vertex se otočí s kotvou (prstenec / list zůstane tuhý)
    float d = length(anchor);
    if (d > 1e-4)
    {
        float3 rootWS = SHADERGRAPH_OBJECT_POSITION;
        float branchRand = w_hash11(dot(rootWS, float3(12.9898, 78.233, 37.719)));
        float3 offsetWS = WindOffsetWS(rootWS, branchRand, Time, WindStrength * StemBend, StemFreq);
        float3 offsetOS = WindWorldToObjectDir(offsetWS);
        float3 a = anchor / d;
        float3 b = normalize(anchor + offsetOS * d * bendT);
        Position = w_rotateFromTo(a, b, Position);
        Normal = w_rotateFromTo(a, b, Normal);
        Tangent = w_rotateFromTo(a, b, Tangent);
    }
}

// ---- fragment: barva ------------------------------------------------------
// PatternOffset    : per-instance variace (ColorVariations), sůl hashe listů
// Color            : hlavní barva listu (_Color -> funguje s ColorVariations)
// Color2           : druhá barva, listy se náhodně míchají mezi Color a Color2
// ColorVariation   : jak moc se listy liší (0 = všechny Color, 1 = celý rozsah k Color2)
// EdgeColor        : barva okraje a žilek
// EdgeWidth        : šířka světlého okraje (podíl poloviční šířky listu)
// VeinCount        : počet bočních žilek na délku listu
// VeinStrength     : výraznost žilek
// StemColor        : barva stonku a řapíků
// TransmissionColor: barva prosvítajícího světla
// Transmission     : síla prosvícení (0..1)
// SmoothnessIn     : smoothness listu
void Branch_float(
    float4 UV0, float4 UV2, float3 PatternOffset,
    float3 Color, float3 Color2, float ColorVariation, float3 EdgeColor, float EdgeWidth,
    float VeinCount, float VeinStrength, float3 StemColor,
    float3 TransmissionColor, float Transmission, float SmoothnessIn,
    out float3 Albedo, out float Smoothness, out float3 TransmissionTint, out float Occlusion)
{
    float t = saturate(UV0.y);
    float rand = b_hash21(float2(UV2.w * 97.13, PatternOffset.x + PatternOffset.y * 1.3));

    if (UV0.z < 0.5)
    {
        // stonek: u kořene tmavší, nic neprosvítá
        float3 c = StemColor * (0.85 + 0.3 * rand) * lerp(0.7, 1.0, smoothstep(0.0, 0.3, t));
        Albedo = saturate(c);
        Smoothness = SmoothnessIn * 0.6;
        TransmissionTint = 0;
        Occlusion = 1;
        return;
    }

    float ax = abs(UV0.x * 2.0 - 1.0);   // 0 uprostřed, 1 na okraji
    float3 c = lerp(Color, Color2, rand * ColorVariation);

    // světlý okraj
    c = lerp(c, EdgeColor, smoothstep(1.0 - EdgeWidth, 1.0, ax) * 0.8);

    // žilky: střední + boční šikmo ke špičce, k okraji slábnou
    float mid = 1.0 - smoothstep(0.0, 0.1, ax);
    float q = frac(t * VeinCount - ax * 0.8);
    float lat = (1.0 - smoothstep(0.0, 0.07, min(q, 1.0 - q))) * (1.0 - smoothstep(0.6, 0.95, ax));
    float vein = max(mid, lat * 0.6) * smoothstep(0.05, 0.2, t);
    c = lerp(c, EdgeColor, vein * VeinStrength);

    // řapík a báze listu do barvy stonku
    float blade = smoothstep(0.05, 0.25, t);
    c = lerp(StemColor * 1.3, c, blade);

    Albedo = saturate(c);
    Smoothness = SmoothnessIn;
    Occlusion = lerp(0.7, 1.0, smoothstep(0.0, 0.3, t));
    // žilky jsou tlustší -> prosvítají méně
    TransmissionTint = TransmissionColor * Transmission * (1.0 - 0.5 * vein * VeinStrength) * blade;
}

#endif // BRANCH_INCLUDED
