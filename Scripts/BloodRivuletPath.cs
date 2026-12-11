using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// The three steps of one trickle of blood, as statics shared by <see cref="BloodRivulets"/>
    /// and its editor preview — so what the author previews is what the trainee gets:
    /// <list type="number">
    /// <item><see cref="Plan"/> — where it leaves the wound: over which lip, or out of the tip, or
    /// not at all (blood that runs inside the cut).</item>
    /// <item><see cref="Trace"/> — the path it takes: straight downhill over the skin, every step
    /// landed on the skin by a ray.</item>
    /// <item><see cref="WriteRibbon"/> — the ribbon drawn along that path up to its head.</item>
    /// </list>
    /// </summary>
    public static class BloodRivuletPath
    {
        /// <summary>Vertices across a trickle: −1, 0, +1.</summary>
        public const int Columns = 3;

        /// <summary>
        /// Decide how wound row <paramref name="row"/> spills. False = its blood stays inside the
        /// cut. <paramref name="lip"/> is where the trickle leaves the wound, <paramref name="start"/>
        /// the first skin point outside it; <paramref name="side"/> the lip (±1 across, 0 for the tip);
        /// <paramref name="pool"/> true where the skin is too flat to run on.
        /// </summary>
        public static bool Plan(int row, bool end, Vector3 pos, Vector3 n, Vector3 along, Vector3 lat,
                                bool fitted, WoundBedStrip.GapFit gap, Vector3 gravity, BloodRivuletProfile p,
                                out Vector3 lip, out Vector3 start, out int side, out bool pool)
        {
            Vector3 g = gravity.sqrMagnitude > 1e-8f ? gravity.normalized : Vector3.down;
            Vector3 downhill = Vector3.ProjectOnPlane(g, n);
            pool = !end && downhill.magnitude < p.minSlope;
            side = 0;

            float centre = fitted ? gap.Centre : 0f;
            float half = fitted ? gap.HalfWidth : p.fallbackHalfGap;
            float surface = fitted ? gap.Surface : 0f;

            if (end)
            {
                // Out of the wound's tip, straight downhill.
                Vector3 outDir = downhill.sqrMagnitude > 1e-10f ? downhill.normalized : along;
                lip = pos + lat * centre + n * surface;
                start = lip + outDir * p.lipStep;
                return true;
            }

            side = pool
                ? (BloodRivuletMath.Hash(row, p.seed + 5) < 0.5f ? -1 : 1)
                : BloodRivuletMath.SpillSide(downhill, lat, p.minAcross);
            if (side == 0)
            {
                // Gravity runs along the cut: most of this blood stays inside it, some seeps over a lip.
                lip = start = pos;
                if (BloodRivuletMath.Hash(row, p.seed + 6) >= p.alongSpill) return false;
                float across = Vector3.Dot(downhill, lat);
                side = Mathf.Abs(across) > 1e-4f ? (across > 0f ? 1 : -1)
                                                 : (BloodRivuletMath.Hash(row, p.seed + 7) < 0.5f ? -1 : 1);
            }
            // ⚠ A FULL WOUND SPILLS OVER BOTH LIPS. Choosing only the lip gravity falls away from
            // put every trickle on one side of the knee and left the other dry (2026-10-12). On a
            // rounded limb the skin beyond the OTHER lip falls away too, so the trace (which follows
            // the real skin downhill) still runs; where it would only climb back in, it ends at the wall.
            if (!pool && BloodRivuletMath.Hash(row, p.seed + 8) < p.otherLipShare) side = -side;
            lip = pos + lat * (centre + side * half) + n * surface;
            start = lip + lat * (side * p.lipStep);
            return true;
        }

        /// <summary>
        /// Walk the skin from <paramref name="start"/>: straight downhill (or outward, for a pool),
        /// leaving a lip AWAY from the wound for its first few steps, wandering a little, each step
        /// landed on the skin by a ray. Stops at <paramref name="maxLength"/>, <paramref name="maxPoints"/>,
        /// off the skin, at a wall, or where the skin levels out. Fills <paramref name="points"/> /
        /// <paramref name="normals"/> (world) from the lip on, and returns the path's length — or a
        /// negative number when the start does not land on skin at all.
        /// </summary>
        public static float Trace(IWoundSurface skin, Vector3 lip, Vector3 start, Vector3 n, Vector3 lat, int side,
                                  bool pool, bool end, Vector3 gravity, float maxLength, float phase, int maxPoints,
                                  BloodRivuletProfile p, List<Vector3> points, List<Vector3> normals)
        {
            points.Clear();
            normals.Clear();
            Vector3 g = gravity.sqrMagnitude > 1e-8f ? gravity.normalized : Vector3.down;
            float reach = p.probeReach;
            if (!skin.Probe(new Ray(start + n * reach, -n), reach * 2f, out float d, out Vector3 hn)) return -1f;
            if (Vector3.Dot(hn, n) < 0f) hn = -hn;
            Vector3 cur = start + n * (reach - d);
            Vector3 curN = (n + hn).normalized;

            points.Add(lip); normals.Add(n);
            points.Add(cur); normals.Add(curN);
            float total = Vector3.Distance(lip, cur);

            for (int i = 0; points.Count < maxPoints && total < maxLength; i++)
            {
                Vector3 dir = pool ? Vector3.ProjectOnPlane(lat * side, curN) : Vector3.ProjectOnPlane(g, curN);
                if (!pool && dir.magnitude < p.minSlope * 0.5f) break; // the skin has levelled out: it stops here
                if (dir.sqrMagnitude < 1e-10f) break;
                // Leaving over a lip, it first runs AWAY from the wound before gravity has it all.
                if (!pool && !end && i < 3) dir = dir.normalized + Vector3.ProjectOnPlane(lat * side, curN).normalized * (0.6f - 0.2f * i);
                if (dir.sqrMagnitude < 1e-10f) break;
                dir.Normalize();
                float wander = p.meanderDegrees * (Mathf.PerlinNoise(phase * 3.1f, i * 0.37f) * 2f - 1f);
                dir = Quaternion.AngleAxis(wander, curN) * dir;

                Vector3 next = cur + dir * p.step;
                if (!skin.Probe(new Ray(next + curN * reach, -curN), reach * 2f, out d, out hn)) break; // off the skin
                if (Vector3.Dot(hn, curN) < 0f) hn = -hn;
                if (Vector3.Dot(hn, curN) < 0.5f) break; // a wall or an edge: blood does not climb it
                Vector3 hit = next + curN * (reach - d);
                total += Vector3.Distance(cur, hit);
                cur = hit;
                curN = (curN + hn).normalized;
                points.Add(cur); normals.Add(curN);
            }
            return total;
        }

        /// <summary>Cumulative length at each point of a path.</summary>
        public static void Measure(List<Vector3> points, List<float> cumulative)
        {
            cumulative.Clear();
            for (int i = 0; i < points.Count; i++)
                cumulative.Add(i == 0 ? 0f : cumulative[i - 1] + Vector3.Distance(points[i - 1], points[i]));
        }

        /// <summary>
        /// Write one trickle's ribbon — <paramref name="pointsPerRibbon"/> rows of <see cref="Columns"/>
        /// vertices from <paramref name="baseVertex"/> — along a WORLD path, drawn up to
        /// <paramref name="head"/> metres, every row past it collapsed onto the head. UV0 = (metres
        /// from the lip, across); UV1 = (half-width, metres to the head, age, phase).
        /// </summary>
        public static void WriteRibbon(List<Vector3> points, List<Vector3> normals, List<float> cumulative,
                                       float length, float head, float age, float halfWidth, float phase,
                                       BloodRivuletProfile p, Matrix4x4 toLocal, int baseVertex, int pointsPerRibbon,
                                       Vector3[] vertices, Vector3[] outNormals, Vector4[] tangents, Vector2[] uv0, Vector4[] uv1)
        {
            int count = points.Count;
            int hs = 1;
            while (hs < count - 1 && cumulative[hs] < head) hs++;
            float segLen = cumulative[hs] - cumulative[hs - 1];
            float ht = segLen > 1e-6f ? Mathf.Clamp01((head - cumulative[hs - 1]) / segLen) : 1f;
            Vector3 headP = Vector3.Lerp(points[hs - 1], points[hs], ht);
            Vector3 headN = Vector3.Lerp(normals[hs - 1], normals[hs], ht).normalized;

            for (int j = 0; j < pointsPerRibbon; j++)
            {
                bool before = j < count && cumulative[j] < head;
                Vector3 world = before ? points[j] : headP;
                Vector3 wn = before ? normals[j] : headN;
                float s = before ? cumulative[j] : head;

                // Flow direction from the neighbouring points actually drawn (path, then head).
                int jd = Mathf.Min(j, hs);
                Vector3 a = jd - 1 >= 0 ? (jd - 1 < hs ? points[jd - 1] : headP) : points[0];
                Vector3 b = jd + 1 < hs ? points[jd + 1] : headP;
                Vector3 flow = Vector3.ProjectOnPlane(b - a, wn);
                if (flow.sqrMagnitude < 1e-12f) flow = Vector3.ProjectOnPlane(headP - points[0], wn);
                flow = flow.sqrMagnitude > 1e-12f ? flow.normalized : Vector3.Cross(wn, Vector3.right).normalized;
                Vector3 across = Vector3.Cross(wn, flow).normalized;

                // Zero AT the head: the ribbon closes over the leading drop, whose swell sits just behind it.
                float hw = s < head ? BloodRivuletMath.HalfWidth(s, length, head, halfWidth, p.headBulb, p.bulbLength, phase) : 0f;

                Vector3 centre = world + wn * p.lift;
                Vector3 nLocal = toLocal.MultiplyVector(wn).normalized;
                Vector3 tLocal = toLocal.MultiplyVector(flow).normalized;
                for (int c = 0; c < Columns; c++)
                {
                    float x = c - 1;
                    int v = baseVertex + j * Columns + c;
                    vertices[v] = toLocal.MultiplyPoint3x4(centre + across * (x * hw));
                    outNormals[v] = nLocal;
                    tangents[v] = new Vector4(tLocal.x, tLocal.y, tLocal.z, 1f);
                    uv0[v] = new Vector2(s, x);
                    uv1[v] = new Vector4(Mathf.Max(hw, 1e-5f), head - s, age, phase);
                }
            }
        }

        /// <summary>Triangle indices for <paramref name="ribbons"/> ribbons of <paramref name="pointsPerRibbon"/> rows.</summary>
        public static int[] Indices(int ribbons, int pointsPerRibbon)
        {
            var tris = new int[ribbons * (pointsPerRibbon - 1) * (Columns - 1) * 6];
            int t = 0;
            for (int r = 0; r < ribbons; r++)
                for (int j = 0; j < pointsPerRibbon - 1; j++)
                    for (int c = 0; c < Columns - 1; c++)
                    {
                        int a = (r * pointsPerRibbon + j) * Columns + c, b = a + 1, d = a + Columns, e = d + 1;
                        tris[t++] = a; tris[t++] = d; tris[t++] = b;
                        tris[t++] = b; tris[t++] = d; tris[t++] = e;
                    }
            return tris;
        }
    }
}
