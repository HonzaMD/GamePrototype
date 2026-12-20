using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Stuff.Vegetation
{
    // Generuje mesh vetvicky podle BranchSettings. Pivot je v koreni, vetev roste po +y.
    // Stonek = trubka podel lomene pateri (spicka srovnana na osu y), listy po spirale + jeden koncovy.
    // Kazdy list se vejde do kapsle (Radius, Length), jinak se kolem rapiku zmensi.
    // Kreslit oboustranne (Double Sided: Mirror), zadni strany se negeneruji.
    //
    // Data pro Branch.hlsl:
    //   UV0 = (napric 0..1, podel 0 koren .. 1 spicka, cast: 0 stonek / 1 list, 0)
    //   UV1 = (kotva xyz, ohyb 0..1) - kotva = bod stonku, se kterym se vertex hybe ve vetru
    //         (stred prstence / zacatek rapiku), ohyb = podil delky stonku
    //   UV2 = (osa listu xyz - u stonku 0, nahodne cislo 0..1)
    public static class BranchMeshGenerator
    {
        private static readonly float[] Cols = { -1f, -0.5f, 0f, 0.5f, 1f };
        private const float PetioleHalfWidth = 0.002f;

        private class Buffers
        {
            public readonly List<Vector3> Verts = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Vector4> Tangents = new();
            public readonly List<Vector4> Uv0 = new();
            public readonly List<Vector4> Uv1 = new();
            public readonly List<Vector4> Uv2 = new();
            public readonly List<int> Tris = new();
            public readonly List<Vector3> Spine = new();   // body stonku vcetne zlomu
            public readonly List<float> SpineLen = new();  // delka od korene
        }

        private struct Leaf
        {
            public Vector3 Pivot, StemDir, Radial;
            public float Angle, Twist, Length, Arch, Curl, WavePhase, BendT, Rand;
        }

        public static Mesh Generate(BranchSettings s, int seed, out float length)
        {
            var rng = new System.Random(seed);
            var buf = new Buffers();

            // poradi cerpani z rng se nesmi menit - zmenilo by vzhled vsech variant
            length = Range(rng, s.Length);
            int leafCount = Mathf.Max(0, RangeInt(rng, s.LeafCount));
            float baseLeafLen = Range(rng, s.LeafLength);
            float tipLeafLen = baseLeafLen * s.TipLeafScale;
            float stemRand = Next(rng);
            float phase = Next(rng) * 360f;

            // koncovy list mire po ose, stonek konci tak, aby spicka listu byla zhruba na konci kapsle
            float stemLen = Mathf.Max(length * 0.5f, length - tipLeafLen * 0.9f);
            BuildSpine(s, rng, stemLen, buf);
            AddStem(s, buf, stemRand);

            for (int i = 0; i < leafCount; i++)
            {
                float u = leafCount > 1 ? (float)i / (leafCount - 1) : 0f;
                float t = Mathf.Lerp(s.LeafStart, s.LeafEnd, Mathf.Pow(u, s.LeafDensity));
                SpineAt(buf, t * stemLen, out var p, out var dir);
                float az = (phase + i * s.Phyllotaxis + (Next(rng) - 0.5f) * 2f * s.PhyllotaxisJitter) * Mathf.Deg2Rad;
                var leaf = new Leaf
                {
                    Pivot = p,
                    StemDir = dir,
                    Radial = RadialDir(dir, az),
                    Angle = Range(rng, s.LeafAngle) * Mathf.Deg2Rad,
                    Twist = (Next(rng) - 0.5f) * 2f * s.LeafTwist * Mathf.Deg2Rad,
                    Length = baseLeafLen * Mathf.Lerp(1f, s.TipLeafScale, u) * (1f + (Next(rng) - 0.5f) * 2f * s.LeafSizeJitter),
                    Arch = Range(rng, s.Arch) * Mathf.Deg2Rad,
                    Curl = Range(rng, s.TipCurl) * Mathf.Deg2Rad,
                    WavePhase = Next(rng),
                    BendT = t,
                    Rand = Next(rng),
                };
                AddLeaf(s, buf, leaf, length);
            }

            // koncovy list
            {
                SpineAt(buf, stemLen, out var p, out var dir);
                var leaf = new Leaf
                {
                    Pivot = p,
                    StemDir = dir,
                    Radial = RadialDir(dir, Next(rng) * Mathf.PI * 2f),
                    Angle = 0f,
                    Twist = 0f,
                    Length = tipLeafLen,
                    Arch = Range(rng, s.Arch) * Mathf.Deg2Rad,
                    Curl = Range(rng, s.TipCurl) * Mathf.Deg2Rad * 0.5f, // na ose by stoceni vycnivalo z kapsle
                    WavePhase = Next(rng),
                    BendT = 1f,
                    Rand = Next(rng),
                };
                AddLeaf(s, buf, leaf, length);
            }

            var mesh = new Mesh();
            mesh.SetVertices(buf.Verts);
            mesh.SetNormals(buf.Normals);
            mesh.SetTangents(buf.Tangents);
            mesh.SetUVs(0, buf.Uv0);
            mesh.SetUVs(1, buf.Uv1);
            mesh.SetUVs(2, buf.Uv2);
            mesh.SetTriangles(buf.Tris, 0);
            mesh.RecalculateBounds();
            var b = mesh.bounds;
            b.Expand(length * s.WindBoundsMargin * 2f);
            mesh.bounds = b;
            return mesh;
        }

        // Lomena pater: useky s nahodnou delkou, kazdy zlom o KinkAngle nahodnym smerem.
        // Pak se cela otoci, aby spicka byla na ose y, a zmeni se na delku stemLen.
        private static void BuildSpine(BranchSettings s, System.Random rng, float stemLen, Buffers buf)
        {
            int segments = Mathf.Max(1, RangeInt(rng, s.StemSegments));
            var dir = Vector3.up;
            var p = Vector3.zero;
            buf.Spine.Add(p);
            for (int i = 0; i < segments; i++)
            {
                if (i > 0)
                {
                    float az = Next(rng) * Mathf.PI * 2f;
                    var axis = Vector3.Cross(dir, RadialDir(dir, az)).normalized;
                    dir = Quaternion.AngleAxis(Range(rng, s.KinkAngle), axis) * dir;
                }
                p += dir * (0.75f + 0.5f * Next(rng));
                buf.Spine.Add(p);
            }

            var straighten = Quaternion.FromToRotation(p.normalized, Vector3.up);
            float scale = stemLen / p.magnitude;
            float len = 0f;
            for (int i = 0; i < buf.Spine.Count; i++)
            {
                buf.Spine[i] = straighten * buf.Spine[i] * scale;
                if (i > 0)
                    len += (buf.Spine[i] - buf.Spine[i - 1]).magnitude;
                buf.SpineLen.Add(len);
            }
        }

        private static void SpineAt(Buffers buf, float dist, out Vector3 pos, out Vector3 dir)
        {
            int last = buf.Spine.Count - 1;
            for (int i = 1; i <= last; i++)
            {
                if (dist <= buf.SpineLen[i] || i == last)
                {
                    var a = buf.Spine[i - 1];
                    var b = buf.Spine[i];
                    float segLen = buf.SpineLen[i] - buf.SpineLen[i - 1];
                    float k = segLen > 1e-6f ? Mathf.Clamp01((dist - buf.SpineLen[i - 1]) / segLen) : 0f;
                    pos = Vector3.Lerp(a, b, k);
                    dir = (b - a).normalized;
                    return;
                }
            }
            pos = buf.Spine[last];
            dir = Vector3.up;
        }

        // smer kolmy na dir, uhel az kolem nej (0 = smer +x)
        private static Vector3 RadialDir(Vector3 dir, float az)
        {
            var e1 = (Vector3.right - dir * Vector3.Dot(Vector3.right, dir)).normalized;
            var e2 = Vector3.Cross(dir, e1);
            return e1 * Mathf.Cos(az) + e2 * Mathf.Sin(az);
        }

        private static void AddStem(BranchSettings s, Buffers buf, float rand)
        {
            int sides = Mathf.Max(3, s.StemSides);
            int subdiv = Mathf.Max(1, s.StemSubdiv);
            float total = buf.SpineLen[buf.SpineLen.Count - 1];
            int rings = (buf.Spine.Count - 1) * subdiv + 1;
            var uv2 = new Vector4(0f, 0f, 0f, rand);

            for (int r = 0; r < rings; r++)
            {
                // prstence lezi presne na zlomech, mezi nimi rovnomerne
                int seg = Mathf.Min(r / subdiv, buf.Spine.Count - 2);
                float k = (float)(r - seg * subdiv) / subdiv;
                var c = Vector3.Lerp(buf.Spine[seg], buf.Spine[seg + 1], k);
                float t = Mathf.Lerp(buf.SpineLen[seg], buf.SpineLen[seg + 1], k) / total;
                var dir = RingDir(buf, r, subdiv);
                float radius = Mathf.Lerp(s.StemRadius.x, s.StemRadius.y, t);
                var e1 = (Vector3.right - dir * Vector3.Dot(Vector3.right, dir)).normalized;
                var e2 = Vector3.Cross(dir, e1);
                var uv1 = new Vector4(c.x, c.y, c.z, t);

                for (int j = 0; j <= sides; j++)
                {
                    float phi = Mathf.PI * 2f * j / sides;
                    var n = e1 * Mathf.Cos(phi) + e2 * Mathf.Sin(phi);
                    var tan = -e1 * Mathf.Sin(phi) + e2 * Mathf.Cos(phi);
                    buf.Verts.Add(c + n * radius);
                    buf.Normals.Add(n);
                    buf.Tangents.Add(new Vector4(tan.x, tan.y, tan.z, 1f));
                    buf.Uv0.Add(new Vector4((float)j / sides, t, 0f, 0f));
                    buf.Uv1.Add(uv1);
                    buf.Uv2.Add(uv2);
                }
            }

            int vBase = buf.Verts.Count - rings * (sides + 1);
            for (int r = 1; r < rings; r++)
            {
                for (int j = 0; j < sides; j++)
                {
                    int a0 = vBase + (r - 1) * (sides + 1) + j, a1 = a0 + 1;
                    int b0 = a0 + sides + 1, b1 = b0 + 1;
                    // stejna orientace jako u travy: predni strana ven
                    buf.Tris.Add(a0); buf.Tris.Add(a1); buf.Tris.Add(b0);
                    buf.Tris.Add(a1); buf.Tris.Add(b1); buf.Tris.Add(b0);
                }
            }
        }

        // smer prstence: na zlomu prumer obou useku
        private static Vector3 RingDir(Buffers buf, int ring, int subdiv)
        {
            int last = buf.Spine.Count - 1;
            int seg = Mathf.Min(ring / subdiv, last - 1);
            var dir = (buf.Spine[seg + 1] - buf.Spine[seg]).normalized;
            if (ring % subdiv == 0 && ring > 0 && ring / subdiv <= last - 1)
                dir = (dir + (buf.Spine[seg] - buf.Spine[seg - 1]).normalized).normalized;
            return dir;
        }

        // List: rapik + cepel ve tvaru kapky (nejsirsi ve WidestAt), zvlneny okraj, zlabek,
        // prohnuti dolu a stocena spicka. Lic (normala) miri nahoru ke stonku.
        private static void AddLeaf(BranchSettings s, Buffers buf, in Leaf leaf, float length)
        {
            var L = leaf.StemDir * Mathf.Cos(leaf.Angle) + leaf.Radial * Mathf.Sin(leaf.Angle);
            var N = -leaf.Radial * Mathf.Cos(leaf.Angle) + leaf.StemDir * Mathf.Sin(leaf.Angle);
            N = Quaternion.AngleAxis(leaf.Twist * Mathf.Rad2Deg, L) * N;
            var W = Vector3.Cross(L, N); // N = cross(W, L)

            int segs = Mathf.Max(2, s.LeafSegments);
            float pet = s.Petiole;
            float widestExp = Mathf.Log(0.5f) / Mathf.Log(s.WidestAt);
            var uv1 = new Vector4(leaf.Pivot.x, leaf.Pivot.y, leaf.Pivot.z, leaf.BendT);
            var uv2 = new Vector4(L.x, L.y, L.z, leaf.Rand);
            int vBase = buf.Verts.Count;

            var p = leaf.Pivot;
            float prevT = 0f;
            int rows = segs + 2; // koren, konec rapiku, cepel
            for (int r = 0; r < rows; r++)
            {
                float t = r == 0 ? 0f : pet + (1f - pet) * (r - 1) / segs;
                float u = t <= pet ? 0f : (t - pet) / (1f - pet);
                if (r > 0)
                    p += BendDir(L, N, leaf, (prevT + t) * 0.5f, out _) * (leaf.Length * (t - prevT));
                prevT = t;
                BendDir(L, N, leaf, t, out var n);

                float shape = Mathf.Sin(Mathf.PI * Mathf.Pow(u, widestExp));
                float halfW = leaf.Length * s.LeafWidth * 0.5f * shape + PetioleHalfWidth * (1f - u);
                float waveL = 1f + s.EdgeWaveAmp * shape * Mathf.Sin(Mathf.PI * 2f * (u * s.EdgeWaves + leaf.WavePhase));
                float waveR = 1f + s.EdgeWaveAmp * shape * Mathf.Sin(Mathf.PI * 2f * (u * s.EdgeWaves + leaf.WavePhase + 0.25f));

                foreach (float c in Cols)
                {
                    float sw = halfW * (c < 0 ? waveL : waveR);
                    buf.Verts.Add(p + W * (c * sw) + n * (s.Channel * c * c * sw));
                    buf.Normals.Add((n - W * (2f * s.Channel * c)).normalized);
                    var tan = (W + n * (2f * s.Channel * c)).normalized;
                    buf.Tangents.Add(new Vector4(tan.x, tan.y, tan.z, 1f));
                    buf.Uv0.Add(new Vector4((c + 1f) * 0.5f, t, 1f, 0f));
                    buf.Uv1.Add(uv1);
                    buf.Uv2.Add(uv2);
                }
            }

            int cols = Cols.Length;
            for (int r = 1; r < rows; r++)
            {
                for (int k = 1; k < cols; k++)
                {
                    int a0 = vBase + (r - 1) * cols + k - 1, b0 = a0 + 1;
                    int a1 = a0 + cols, b1 = a1 + 1;
                    // natoceni tak, aby predni strana odpovidala normale n (jako u travy)
                    buf.Tris.Add(a0); buf.Tris.Add(b0); buf.Tris.Add(a1);
                    buf.Tris.Add(b0); buf.Tris.Add(b1); buf.Tris.Add(a1);
                }
            }

            FitIntoCapsule(buf, vBase, leaf.Pivot, s.Radius, length);
        }

        // smer listu v miste t: otoceni v rovine L-N dolu (k -N) o prohnuti + stoceni spicky
        private static Vector3 BendDir(Vector3 L, Vector3 N, in Leaf leaf, float t, out Vector3 normal)
        {
            float th = leaf.Arch * t + leaf.Curl * Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f);
            float c = Mathf.Cos(th), sn = Mathf.Sin(th);
            normal = N * c + L * sn;
            return L * c - N * sn;
        }

        // List, ktery by vycnival z kapsle kolideru, se zmensi kolem rapiku.
        private static void FitIntoCapsule(Buffers buf, int vBase, Vector3 pivot, float radius, float length)
        {
            var a = new Vector3(0f, radius, 0f);
            var b = new Vector3(0f, Mathf.Max(radius, length - radius), 0f);
            if (Fits(buf, vBase, pivot, 1f, a, b, radius))
                return;
            float lo = 0.3f, hi = 1f;
            for (int it = 0; it < 12; it++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Fits(buf, vBase, pivot, mid, a, b, radius))
                    lo = mid;
                else
                    hi = mid;
            }
            for (int i = vBase; i < buf.Verts.Count; i++)
                buf.Verts[i] = pivot + (buf.Verts[i] - pivot) * lo;
        }

        private static bool Fits(Buffers buf, int vBase, Vector3 pivot, float k, Vector3 a, Vector3 b, float radius)
        {
            float r2 = radius * radius;
            for (int i = vBase; i < buf.Verts.Count; i++)
            {
                var p = pivot + (buf.Verts[i] - pivot) * k;
                float y = Mathf.Clamp(p.y, a.y, b.y);
                var d = p - new Vector3(0f, y, 0f);
                if (d.sqrMagnitude > r2)
                    return false;
            }
            return true;
        }

        private static float Next(System.Random rng) => (float)rng.NextDouble();

        private static float Range(System.Random rng, Vector2 range) => Mathf.Lerp(range.x, range.y, Next(rng));

        private static int RangeInt(System.Random rng, Vector2Int range) => rng.Next(range.x, range.y + 1);
    }
}
