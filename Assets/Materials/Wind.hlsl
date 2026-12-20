#ifndef WIND_INCLUDED
#define WIND_INCLUDED

// Společný vítr pro vegetaci (tráva, větvičky). Globální parametry nastavuje GlobalWind.cs.
// Všechno je funkcí času z Time nodu Shader Graphu, takže HDRP umí spočítat
// pozici v minulém snímku (motion vectors) - nepoužívat tu _Time přímo.
//
// _WindDirection : xyz = směr větru ve world space (vodorovný, normalizovaný), w = síla
//                  (vychýlení špičky v poměru k délce, ~0.1 vánek, ~0.5 silný vítr)
// _WindGust      : x = rychlost postupu poryvů [m/s], y = velikost poryvu [m],
//                  z = podíl síly, který dělají poryvy (0 = stálý vítr, 1 = jen poryvy),
//                  w = síla třepetání (poměr k síle větru)
float4 _WindDirection;
float4 _WindGust;

float w_hash11(float p)
{
    p = frac(p * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return frac(p);
}

// hladký 1D šum 0..1
float w_noise1(float x)
{
    float i = floor(x);
    float f = frac(x);
    float u = f * f * (3.0 - 2.0 * f);
    return lerp(w_hash11(i), w_hash11(i + 1.0), u);
}

// otočí v rotací, která převádí jednotkový a na jednotkový b
float3 w_rotateFromTo(float3 a, float3 b, float3 v)
{
    float c = dot(a, b);
    float3 k = cross(a, b);
    return v * c + cross(k, v) + k * (dot(k, v) / max(1.0 + c, 1e-4));
}

// Poryv v bodě posWS: 0..1, vlny šumu putující po směru větru.
float WindGust(float3 posWS, float time)
{
    float3 dir = _WindDirection.xyz;
    float gustSize = max(_WindGust.y, 0.01);
    float along = dot(posWS, dir);
    float side = dot(posWS, float3(-dir.z, 0.0, dir.x));
    return w_noise1((along - time * _WindGust.x) / gustSize + w_noise1(side / gustSize) * 3.0);
}

// Vychýlení větrem ve world space pro bod RootWS (kořen stébla / pivot listu).
// Rand 0..1 rozfázuje třepetání mezi stébly, FlutterFreq je frekvence třepetání [Hz].
float3 WindOffsetWS(float3 rootWS, float rand, float time, float strength, float flutterFreq)
{
    float3 dir = _WindDirection.xyz;
    float s = _WindDirection.w * strength;
    float along = dot(rootWS, dir);
    float g = WindGust(rootWS, time);
    float lean = s * (1.0 - _WindGust.z + _WindGust.z * 2.0 * g);

    // třepetání: rychlé, každé stéblo ve vlastní fázi, silnější v poryvu
    float ph = rand * 6.2831853 + along * 1.7;
    float f = flutterFreq * (0.8 + 0.4 * rand) * 6.2831853;
    float fl = _WindGust.w * s * (0.5 + g);
    float flA = sin(time * f + ph) * fl;
    float flB = sin(time * f * 1.37 + ph * 2.1) * fl * 0.5;

    float3 perp = float3(-dir.z, 0.0, dir.x);
    return dir * (lean + flA * 0.6) + perp * flB;
}

// otočí v kolem jednotkové osy axis o úhel angle [rad]
float3 w_rotateAxis(float3 v, float3 axis, float angle)
{
    float s, c;
    sincos(angle, s, c);
    return v * c + cross(axis, v) * s + axis * (dot(axis, v) * (1.0 - c));
}

// Ohne bod kolem kořene: vychýlení roste s kvadrátem vzdálenosti od kořene,
// vzdálenost od kořene se zachová (stéblo se neprodlužuje). Normála a tečna se otočí s ním.
// OffsetOS = vychýlení na jednotku délky v object space.
void WindBend(float3 positionOS, float3 rootOS, float3 offsetOS, float bendT,
              inout float3 normalOS, inout float3 tangentOS, out float3 outPositionOS)
{
    float3 rel = positionOS - rootOS;
    float d = length(rel);
    if (d < 1e-5)
    {
        outPositionOS = positionOS;
        return;
    }
    float3 a = rel / d;
    float3 b = normalize(rel + offsetOS * d * bendT);
    outPositionOS = rootOS + b * d;
    normalOS = w_rotateFromTo(a, b, normalOS);
    tangentOS = w_rotateFromTo(a, b, tangentOS);
}

float3 WindWorldToObjectDir(float3 v)
{
    return mul((float3x3)UNITY_MATRIX_I_M, v);
}

float3 WindObjectToWorldDir(float3 v)
{
    return mul((float3x3)UNITY_MATRIX_M, v);
}

#endif // WIND_INCLUDED
