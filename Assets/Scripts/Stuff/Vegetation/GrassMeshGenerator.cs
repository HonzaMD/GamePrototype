using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Generuje mesh trsu travy podle GrassSettings. Pivot je uprostred spodni hrany (y = 0 je podlaha).
    // Kazde steblo je pas podel pateri, sirka podle WidthProfile (0 na spicce = spicka).
    // Kreslit oboustranne (Double Sided: Mirror), zadni strany se negeneruji.
    //
    // Utrzena varianta (cutOff) ze stejneho seedu ma stejna stebla (vyska, sirka, barva) - jen
    // koreny sestehuje do kruhu CutOffRadius a pater ohne mirne u korene a u spicky.
    // Jeji tvar bere nahodu z vlastniho generatoru, aby se rostouci varianty nezmenily.
    //
    // Data pro Grass.hlsl:
    //   UV0 = (napric 0..1, podel 0 koren .. 1 spicka)
    //   UV1 = (koren stebla xyz, nahodne cislo stebla 0..1)
    public static class GrassMeshGenerator
    {
        private const float RootSink = 0.01f; // koren mirne pod podlahou, at naklonene steblo nevisi ve vzduchu

        private class Buffers
        {
            public readonly List<Vector3> Verts = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Vector4> Tangents = new();
            public readonly List<Vector2> Uv0 = new();
            public readonly List<Vector4> Uv1 = new();
            public readonly List<int> Tris = new();
            public readonly List<Vector3> Spine = new();
            public readonly List<Vector3> SpineDirs = new();
        }

        public static Mesh Generate(GrassSettings s, int seed, bool cutOff = false)
        {
            var rng = new System.Random(seed);
            var rngCut = new System.Random(seed ^ 0x2C1B3C6D);
            var buf = new Buffers();

            int segments = Mathf.Max(1, cutOff ? s.CutOffSegments : s.Segments);
            float halfX = s.Footprint.x * 0.5f;
            float halfZ = s.Footprint.y * 0.5f;
            float cellX = s.Footprint.x / s.CountX;
            float cellZ = s.Footprint.y / s.CountZ;
            float maxHeight = 0f;

            for (int ix = 0; ix < s.CountX; ix++)
            {
                for (int iz = 0; iz < s.CountZ; iz++)
                {
                    // poradi cerpani z rng se nesmi menit - zmenilo by vzhled vsech variant
                    if (Next(rng) < s.Gaps)
                        continue;

                    var root = new Vector3(
                        -halfX + (ix + 0.5f + (Next(rng) - 0.5f) * s.Jitter) * cellX,
                        -RootSink,
                        -halfZ + (iz + 0.5f + (Next(rng) - 0.5f) * s.Jitter) * cellZ);

                    float height = Range(rng, s.Height);
                    float width = Range(rng, s.Width);
                    float lean = Range(rng, s.Lean) * Mathf.Deg2Rad;
                    float curvature = Range(rng, s.Curvature) * Mathf.Deg2Rad;
                    float rand = Next(rng);
                    float az = Next(rng) * Mathf.PI * 2f;
                    float faceRnd = Next(rng);
                    maxHeight = Mathf.Max(maxHeight, height);

                    buf.Spine.Clear();
                    buf.SpineDirs.Clear();
                    if (cutOff)
                        CutOffSpine(s, rngCut, root, halfX, halfZ, height, segments, buf);
                    else
                        GrowingSpine(s, root, halfX, halfZ, height, lean, curvature, az, segments, buf);

                    // osa sirky: nahodne natoceni kolem svisle osy, FacingCamera ji stahuje k -x (plocha k -z, ke kamere)
                    float faceAngle = Mathf.Lerp((faceRnd - 0.5f) * Mathf.PI, 0f, s.FacingCamera);
                    var widthAxis = new Vector3(-Mathf.Cos(faceAngle), 0f, Mathf.Sin(faceAngle));
                    AddRibbon(s, buf, width, rand, widthAxis);
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(buf.Verts);
            mesh.SetNormals(buf.Normals);
            mesh.SetTangents(buf.Tangents);
            mesh.SetUVs(0, buf.Uv0);
            mesh.SetUVs(1, buf.Uv1);
            mesh.SetTriangles(buf.Tris, 0);
            mesh.RecalculateBounds();

            if (!cutOff) // utrzena trava stoji, rezervu na vitr nepotrebuje
            {
                var b = mesh.bounds;
                float margin = maxHeight * s.WindBoundsMargin * 2f;
                b.Expand(new Vector3(margin, 0f, margin));
                mesh.bounds = b;
            }
            return mesh;
        }

        // Rostouci steblo: naklon u korene + prohnuti, ktere roste ke spicce.
        private static void GrowingSpine(GrassSettings s, Vector3 root, float halfX, float halfZ, float height,
            float lean, float curvature, float az, int segments, Buffers buf)
        {
            // smer naklonu: nahodny, u okraje trsu vic ven od stredu
            var randomDir = new Vector2(Mathf.Cos(az), Mathf.Sin(az));
            var outward = new Vector2(halfX > 0 ? root.x / halfX : 0, halfZ > 0 ? root.z / halfZ : 0);
            float outLen = Mathf.Min(outward.magnitude, 1f);
            var leanDir2 = outLen > 1e-3f
                ? Vector2.Lerp(randomDir, outward.normalized, s.LeanOutwards * outLen)
                : randomDir;
            if (leanDir2.sqrMagnitude < 1e-6f)
                leanDir2 = randomDir;
            leanDir2.Normalize();
            var leanDir = new Vector3(leanDir2.x, 0f, leanDir2.y);

            float segLen = height / segments;
            var p = root;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                // pozice se integruje pres stredy segmentu
                if (i > 0)
                    p += SpineDir(leanDir, lean + curvature * (t - 0.5f / segments)) * segLen;
                buf.Spine.Add(p);
                buf.SpineDirs.Add(SpineDir(leanDir, lean + curvature * t));
            }
        }

        // Utrzene steblo: koren v kruhu svazku, ohyb u korene (d1) a u spicky (d2), stred skoro rovny.
        // Co by vybocilo z CutOffRadius * CutOffRadiusTolerance, se do stran zmensi (tvar zustane).
        private static void CutOffSpine(GrassSettings s, System.Random rngCut, Vector3 root, float halfX, float halfZ,
            float height, int segments, Buffers buf)
        {
            // obdelnik trsu -> kruh svazku (zachova rozlozeni stebel)
            float u = halfX > 0 ? Mathf.Clamp(root.x / halfX, -1f, 1f) : 0f;
            float v = halfZ > 0 ? Mathf.Clamp(root.z / halfZ, -1f, 1f) : 0f;
            var disc = new Vector2(u * Mathf.Sqrt(1f - v * v * 0.5f), v * Mathf.Sqrt(1f - u * u * 0.5f));
            float rootR = s.CutOffRadius * s.CutOffRootSpread;
            var rootC = new Vector3(disc.x * rootR, 0f, disc.y * rootR);

            // z rngCut vzdy stejny pocet cisel na steblo
            float rootBend = Range(rngCut, s.CutOffRootBend) * Mathf.Deg2Rad;
            float tipBend = Range(rngCut, s.CutOffTipBend) * Mathf.Deg2Rad;
            var d1 = BendDir(rngCut, disc, s.CutOffBendInwards) * Mathf.Tan(rootBend);
            var d2 = BendDir(rngCut, disc, s.CutOffBendInwards) * Mathf.Tan(tipBend);

            float segLen = height / segments;
            var p = rootC;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                if (i > 0)
                    p += CutOffDir(d1, d2, t - 0.5f / segments) * segLen;
                buf.Spine.Add(p);
            }

            // zmenseni vychyleni do stran, aby se steblo veslo do svazku
            float limit = s.CutOffRadius * s.CutOffRadiusTolerance;
            if (MaxRadius(buf.Spine, rootC, 1f) > limit)
            {
                float lo = 0f, hi = 1f;
                for (int it = 0; it < 12; it++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (MaxRadius(buf.Spine, rootC, mid) > limit)
                        hi = mid;
                    else
                        lo = mid;
                }
                for (int i = 0; i < buf.Spine.Count; i++)
                    buf.Spine[i] = ScaleSideways(buf.Spine[i], rootC, lo);
            }

            // smery pateri z diferenci (po zmenseni uz neodpovidaji CutOffDir)
            for (int i = 0; i <= segments; i++)
            {
                var a = buf.Spine[Mathf.Max(0, i - 1)];
                var b = buf.Spine[Mathf.Min(segments, i + 1)];
                buf.SpineDirs.Add((b - a).normalized);
            }
        }

        private static Vector3 CutOffDir(Vector3 d1, Vector3 d2, float t)
        {
            float w1 = Mathf.Clamp01(1f - t / 0.4f);
            w1 *= w1;
            float w2 = Mathf.SmoothStep(0f, 1f, (t - 0.4f) / 0.6f);
            return (Vector3.up + d1 * w1 + d2 * w2).normalized;
        }

        // nahodny vodorovny smer ohybu, u okraje svazku stazeny ke stredu
        private static Vector3 BendDir(System.Random rngCut, Vector2 disc, float inwards)
        {
            float az = Next(rngCut) * Mathf.PI * 2f;
            var dir = new Vector2(Mathf.Cos(az), Mathf.Sin(az));
            float r = Mathf.Min(disc.magnitude, 1f);
            if (r > 1e-3f)
                dir = Vector2.Lerp(dir, -disc / disc.magnitude, inwards * r);
            if (dir.sqrMagnitude < 1e-6f)
                dir = new Vector2(Mathf.Cos(az), Mathf.Sin(az));
            dir.Normalize();
            return new Vector3(dir.x, 0f, dir.y);
        }

        private static Vector3 ScaleSideways(Vector3 p, Vector3 root, float k)
            => new(root.x + (p.x - root.x) * k, p.y, root.z + (p.z - root.z) * k);

        private static float MaxRadius(List<Vector3> spine, Vector3 root, float k)
        {
            float max = 0f;
            foreach (var p in spine)
            {
                var q = ScaleSideways(p, root, k);
                max = Mathf.Max(max, new Vector2(q.x, q.z).magnitude);
            }
            return max;
        }

        private static void AddRibbon(GrassSettings s, Buffers buf, float width, float rand, Vector3 widthAxis)
        {
            int baseIndex = buf.Verts.Count;
            int segments = buf.Spine.Count - 1;
            var root = buf.Spine[0];
            var r = new Vector4(root.x, root.y, root.z, rand);
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                var p = buf.Spine[i];
                var dir = buf.SpineDirs[i];

                var bAxis = (widthAxis - dir * Vector3.Dot(widthAxis, dir)).normalized;
                var n = Vector3.Cross(bAxis, dir).normalized;
                float w = width * Mathf.Max(0f, s.WidthProfile.Evaluate(t)) * 0.5f;

                buf.Verts.Add(p - bAxis * w);
                buf.Verts.Add(p + bAxis * w);
                buf.Normals.Add((n - bAxis * s.Roundness).normalized);
                buf.Normals.Add((n + bAxis * s.Roundness).normalized);
                var tan = new Vector4(bAxis.x, bAxis.y, bAxis.z, 1f);
                buf.Tangents.Add(tan);
                buf.Tangents.Add(tan);
                buf.Uv0.Add(new Vector2(0f, t));
                buf.Uv0.Add(new Vector2(1f, t));
                buf.Uv1.Add(r);
                buf.Uv1.Add(r);

                if (i > 0)
                {
                    int l0 = baseIndex + (i - 1) * 2, r0 = l0 + 1, l1 = l0 + 2, r1 = l0 + 3;
                    // natoceni tak, aby predni strana odpovidala normale n
                    buf.Tris.Add(l0); buf.Tris.Add(r0); buf.Tris.Add(l1);
                    buf.Tris.Add(r0); buf.Tris.Add(r1); buf.Tris.Add(l1);
                }
            }
        }

        // smer od svisle osy naklonen o uhel angle smerem leanDir
        private static Vector3 SpineDir(Vector3 leanDir, float angle)
            => Vector3.up * Mathf.Cos(angle) + leanDir * Mathf.Sin(angle);

        private static float Next(System.Random rng) => (float)rng.NextDouble();

        private static float Range(System.Random rng, Vector2 range) => Mathf.Lerp(range.x, range.y, Next(rng));
    }
}
