using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// The geometry behind <see cref="WoundBedBlood"/>, as pure statics: a ribbon of rows laid
    /// along a wound line, each row as wide as the wound is open there and sunk just below the
    /// skin, plus the time each row was first cut (which is what makes blood WELL UP behind the
    /// blade rather than appear all at once).
    ///
    /// <b>⚠ A ROW AHEAD OF THE CUT HAS NO WIDTH.</b> Rows past the front are collapsed onto the
    /// front itself with zero width, so the topology never changes (no index rebuild, no
    /// allocation) and nothing can draw where the skin is still whole.
    ///
    /// <b>⚠ CUT TIMES ARE PER ROW, AND FORGOTTEN WHEN THE FRONT RETREATS.</b> An undo takes the
    /// front back; a row it uncovers again must well up from nothing the next time it is cut, not
    /// show as long-since bled.
    /// </summary>
    public static class WoundBedStrip
    {
        /// <summary>Vertices across each row.</summary>
        public const int Columns = 5;

        /// <summary>Where each column sits across the strip, −1 (one edge) to +1 (the other).</summary>
        public static readonly float[] Across = { -1f, -0.5f, 0f, 0.5f, 1f };

        /// <summary>Cut-time sentinel: this row has not been reached.</summary>
        public const float Unreached = -1f;

        /// <summary>Rows to allocate for a line of <paramref name="total"/> metres.</summary>
        public static int RowsFor(float total, float spacing, int maxRows)
            => Mathf.Clamp(Mathf.CeilToInt(total / Mathf.Max(1e-4f, spacing)) + 2, 2, Mathf.Max(2, maxRows));

        /// <summary>Spacing that fits the whole line into <paramref name="rows"/>, never below <paramref name="minSpacing"/>.</summary>
        public static float RowSpacing(float total, float minSpacing, int rows)
            => rows < 2 ? minSpacing : Mathf.Max(minSpacing, total / (rows - 1));

        /// <summary>
        /// Half-width of the blood at <paramref name="arc"/>: zero at and ahead of the front, the
        /// opening's fraction of <paramref name="maxHalfWidth"/> behind it, narrowed smoothly to
        /// nothing over the first <paramref name="endTaper"/> metres of the line.
        /// </summary>
        public static float HalfWidth(float arc, float front, float opening, float maxHalfWidth, float endTaper)
        {
            if (arc >= front) return 0f;
            float taper = endTaper > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(arc / endTaper)) : 1f;
            return maxHalfWidth * Mathf.Clamp01(opening) * taper;
        }

        /// <summary>
        /// Stamp <paramref name="now"/> on every row the front has just passed, keep the stamp of
        /// rows passed earlier, and forget rows the front no longer reaches.
        /// </summary>
        public static void TrackCutTimes(float[] cutTimes, int rows, float spacing, float front, float now)
        {
            for (int k = 0; k < rows && k < cutTimes.Length; k++)
            {
                if (k * spacing < front) { if (cutTimes[k] < 0f) cutTimes[k] = now; }
                else cutTimes[k] = Unreached;
            }
        }

        /// <summary>
        /// A uniform Catmull-Rom curve through the line, <paramref name="subdivisions"/>
        /// steps per segment, into <paramref name="outPoints"/>/<paramref name="outOutward"/>.
        ///
        /// ⚠ A wound line is a handful of points on a CURVED body: straight segments between them
        /// cut a chord under the skin (≈2 mm at the middle of a 3 cm segment over a knee), which
        /// for blood meant to lie 1 mm under the surface is the difference between in the wound
        /// and under its floor. The curve bulges back out to the surface the points sit on.
        /// </summary>
        public static void Smooth(List<Vector3> points, List<Vector3> outward, int subdivisions,
                                  List<Vector3> outPoints, List<Vector3> outOutward)
        {
            outPoints.Clear();
            outOutward.Clear();
            int n = points.Count;
            if (n < 3 || subdivisions < 2)
            {
                outPoints.AddRange(points);
                outOutward.AddRange(outward);
                return;
            }
            for (int i = 0; i < n - 1; i++)
            {
                Vector3 p0 = points[Mathf.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Mathf.Min(n - 1, i + 2)];
                for (int s = 0; s < subdivisions; s++)
                {
                    float t = s / (float)subdivisions, t2 = t * t, t3 = t2 * t;
                    outPoints.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3));
                    Vector3 nrm = Vector3.Lerp(outward[i], outward[i + 1], t);
                    outOutward.Add(nrm.sqrMagnitude > 1e-10f ? nrm.normalized : outward[i]);
                }
            }
            outPoints.Add(points[n - 1]);
            outOutward.Add(outward[n - 1]);
        }

        /// <summary>
        /// The outward direction of a body's surface at <paramref name="point"/>: from the centroid
        /// of every surface vertex within <paramref name="radius"/> to the point. A body's nearby
        /// surface lies on the INSIDE of a point on it, so this is steady where a single triangle's
        /// normal is not — at a wound's edge that triangle is often the side wall. False with fewer
        /// than <paramref name="minCount"/> vertices in reach.
        /// </summary>
        public static bool OutwardAt(List<Vector3> surface, Vector3 point, float radius, int minCount, out Vector3 outward)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            float r2 = radius * radius;
            for (int i = 0; i < surface.Count; i++)
            {
                if ((surface[i] - point).sqrMagnitude >= r2) continue;
                sum += surface[i];
                count++;
            }
            outward = count > 0 ? point - sum / count : Vector3.zero;
            if (count < minCount || outward.sqrMagnitude < 1e-10f) return false;
            outward.Normalize();
            return true;
        }

        /// <summary>Cumulative arc length at each point; returns the total.</summary>
        public static float Measure(List<Vector3> points, List<float> cumulative)
        {
            cumulative.Clear();
            float run = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) run += Vector3.Distance(points[i - 1], points[i]);
                cumulative.Add(run);
            }
            return run;
        }

        /// <summary>
        /// Position, outward direction and along-line direction at <paramref name="arc"/>.
        /// <paramref name="segment"/> is a search hint carried between calls of increasing arc.
        /// </summary>
        public static void Sample(List<Vector3> points, List<Vector3> outward, List<float> cumulative, float arc,
                                  ref int segment, out Vector3 position, out Vector3 normal, out Vector3 tangent)
        {
            int last = points.Count - 2;
            if (segment < 0 || segment > last) segment = 0;
            while (segment < last && cumulative[segment + 1] < arc) segment++;
            while (segment > 0 && cumulative[segment] > arc) segment--;

            float len = cumulative[segment + 1] - cumulative[segment];
            float t = len > 1e-6f ? Mathf.Clamp01((arc - cumulative[segment]) / len) : 0f;
            position = Vector3.Lerp(points[segment], points[segment + 1], t);
            normal = Vector3.Lerp(outward[segment], outward[segment + 1], t);
            normal = normal.sqrMagnitude > 1e-10f ? normal.normalized : Vector3.up;
            tangent = points[segment + 1] - points[segment];
            tangent = tangent.sqrMagnitude > 1e-12f ? tangent.normalized : Vector3.forward;
        }

        /// <summary>
        /// The frame of the strip at <paramref name="arc"/>: a point on the line, the skin's
        /// outward direction, and the direction ACROSS the wound. Probing and writing both use
        /// this, so a gap measured across a row is laid out across the same row.
        /// </summary>
        public static void Frame(List<Vector3> points, List<Vector3> outward, List<float> cumulative, float arc,
                                 ref int segment, out Vector3 position, out Vector3 normal, out Vector3 along, out Vector3 lateral)
        {
            Sample(points, outward, cumulative, arc, ref segment, out position, out normal, out along);
            lateral = Vector3.Cross(normal, along);
            lateral = lateral.sqrMagnitude > 1e-10f ? lateral.normalized : Vector3.Cross(normal, Vector3.right).normalized;
        }

        /// <summary>Where the skin has parted across one row, relative to the row's frame (metres).</summary>
        public readonly struct GapFit
        {
            /// <summary>Middle of the gap, along the row's across direction from the line.</summary>
            public readonly float Centre;
            /// <summary>Half the gap's width. 0 = the skin is still closed here.</summary>
            public readonly float HalfWidth;
            /// <summary>Height of the gap's lips along the outward direction, from the line.</summary>
            public readonly float Surface;

            public GapFit(float centre, float halfWidth, float surface) { Centre = centre; HalfWidth = halfWidth; Surface = surface; }
        }

        /// <summary>Samples a probe takes across a row.</summary>
        public static int ProbeSamples(float halfSpan, float step) => 2 * Mathf.Max(1, Mathf.RoundToInt(halfSpan / Mathf.Max(1e-4f, step))) + 1;

        /// <summary>Across-offset of sample <paramref name="j"/> of <paramref name="count"/>.</summary>
        public static float ProbeOffset(int j, int count, float step) => (j - (count - 1) * 0.5f) * step;

        /// <summary>
        /// Read the parted skin out of one row of probe heights (outward from the line; NaN = the
        /// ray found no skin). Returns false when nothing was hit at all, or the lips it finds are
        /// more than <paramref name="maxLipOffset"/> from the line - keep whatever was known.
        ///
        /// <b>⚠ THE GAP IS WHERE THE RAYS MISS, NOT WHERE THE LINE IS.</b> A wound line anchored to
        /// the skin sits on ONE lip once the flaps part, so the gap is chosen as the run of misses
        /// nearest the line, wherever that is. Hits more than <paramref name="gapDrop"/> below its
        /// lips are wound wall, and count as gap too. No miss at all = still closed: zero width.
        /// </summary>
        public static bool FitGap(float[] heights, int count, float step, float gapDrop, float maxLipOffset, out GapFit fit)
        {
            fit = default;
            int seed = -1, nearestHit = -1;
            float mid = (count - 1) * 0.5f;
            for (int j = 0; j < count; j++)
            {
                bool miss = float.IsNaN(heights[j]);
                if (miss && (seed < 0 || Mathf.Abs(j - mid) < Mathf.Abs(seed - mid))) seed = j;
                if (!miss && (nearestHit < 0 || Mathf.Abs(j - mid) < Mathf.Abs(nearestHit - mid))) nearestHit = j;
            }
            if (nearestHit < 0) return false;
            if (seed < 0)
            {
                if (Mathf.Abs(heights[nearestHit]) > maxLipOffset) return false;
                fit = new GapFit(0f, 0f, heights[nearestHit]);
                return true;
            }

            int lo = seed, hi = seed;
            while (lo > 0 && float.IsNaN(heights[lo - 1])) lo--;
            while (hi < count - 1 && float.IsNaN(heights[hi + 1])) hi++;

            // The lips: the highest skin within a few samples either side of the misses — NOT the
            // sample right beside them, which is often the wall itself. Wall below them joins the gap.
            // ⚠ EACH SIDE AGAINST ITS OWN LIP, AND NEVER OVER THE CREST. With one reference for both
            // sides, a flap lying lower than the other (opened, tilted outward) sat wholly "below the
            // lips": its OUTER skin joined the gap and the blood was painted on it — a red blob over
            // the flap's edge that read as floating (2026-10-12). A wall RISES toward its lip;
            // skin past the crest falls away, and is not wound.
            const int LipSearch = 3;
            float lipLo = float.NegativeInfinity, lipHi = float.NegativeInfinity;
            for (int m = Mathf.Max(0, lo - LipSearch); m < lo; m++)
                if (!float.IsNaN(heights[m])) lipLo = Mathf.Max(lipLo, heights[m]);
            for (int m = hi + 1; m <= Mathf.Min(count - 1, hi + LipSearch); m++)
                if (!float.IsNaN(heights[m])) lipHi = Mathf.Max(lipHi, heights[m]);
            lo = ExtendWall(heights, lo, -1, count, lipLo, gapDrop);
            hi = ExtendWall(heights, hi, +1, count, lipHi, gapDrop);

            float sum = 0f; int lips = 0;
            if (lo > 0) { sum += heights[lo - 1]; lips++; }
            if (hi < count - 1) { sum += heights[hi + 1]; lips++; }
            float surface = lips > 0 ? sum / lips : heights[nearestHit];

            // ⚠ The line lies ON the skin, so its lips can only be millimetres from it. A lip far
            // above or below is a ray that hit something else (another fold of skin, a wall seen
            // edge-on) — trusting it is what stands a row up in mid-air. Refuse; keep what was known.
            if (Mathf.Abs(surface) > maxLipOffset) { fit = default; return false; }

            float left = ProbeOffset(lo, count, step) - step * 0.5f;
            float right = ProbeOffset(hi, count, step) + step * 0.5f;
            fit = new GapFit((left + right) * 0.5f, (right - left) * 0.5f, surface);
            return true;
        }

        /// <summary>
        /// Walk from the gap's edge <paramref name="edge"/> outward (<paramref name="dir"/>) over
        /// misses and wall: skin more than <paramref name="gapDrop"/> under THIS side's
        /// <paramref name="lip"/> that is still rising toward it. Returns the last index in the gap.
        /// </summary>
        private static int ExtendWall(float[] heights, int edge, int dir, int count, float lip, float gapDrop)
        {
            if (float.IsNegativeInfinity(lip)) return edge;
            const float Rise = 0.0005f; // a wall may be ragged by this much and still be climbing
            float last = float.NegativeInfinity;
            int i = edge;
            while (i + dir >= 0 && i + dir < count)
            {
                float h = heights[i + dir];
                if (!float.IsNaN(h))
                {
                    if (h >= lip - gapDrop || h < last - Rise) break;
                    last = h;
                }
                i += dir;
            }
            return i;
        }

        /// <summary>
        /// Write every vertex of a <paramref name="rows"/>-row strip into the arrays, in the space
        /// <paramref name="worldToLocal"/> maps to. UV0 = (arc metres, across -1..1); UV1 = (seconds
        /// since that row was cut, how open the wound stands there 0..1, the row's half-width in
        /// metres, 0). The shader needs the half-width to carry a point it SEES in the wound back
        /// into strip coordinates.
        ///
        /// A row with a measured gap (<paramref name="fitted"/>) is laid IN it: centred on it, as
        /// wide as <see cref="WoundBedBloodProfile.gapFill"/> of it, and <see cref="WoundBedBloodProfile.depth"/>
        /// below its lips - smoothed with its measured neighbours so one odd probe cannot kink
        /// the strip. A row without one falls back to the line and the wound's opening law.
        /// <paramref name="fits"/>/<paramref name="fitted"/> may be null (no probing at all).
        /// </summary>
        public static void Write(List<Vector3> points, List<Vector3> outward, List<float> cumulative, float total,
                                 float front, IWoundLine line, float[] cutTimes, float now, WoundBedBloodProfile profile,
                                 int rows, float spacing, Matrix4x4 worldToLocal, GapFit[] fits, bool[] fitted,
                                 Vector3[] vertices, Vector3[] normals, Vector4[] tangents, Vector2[] uv0, Vector4[] uv1)
        {
            int segment = 0;
            for (int k = 0; k < rows; k++)
            {
                float arc = Mathf.Min(k * spacing, front);
                Frame(points, outward, cumulative, arc, ref segment, out Vector3 pos, out Vector3 n, out Vector3 along, out Vector3 lateral);

                float opening = arc < front ? Mathf.Clamp01(line.OpeningAt(arc, front, total)) : 0f;
                float age = k < cutTimes.Length && cutTimes[k] >= 0f ? now - cutTimes[k] : 0f;

                float centre = 0f, surface = 0f, half;
                int borrow = spacing > 1e-6f ? Mathf.CeilToInt(profile.borrowReach / spacing) : 0;
                if (arc < front && TryGapFor(fits, fitted, k, rows, borrow, out GapFit fit))
                {
                    float taper = profile.endTaper > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(arc / profile.endTaper)) : 1f;
                    centre = fit.Centre;
                    surface = fit.Surface;
                    // ⚠ A MEASURED ZERO IS NOT A CLOSED WOUND. Rays miss only through a gap; where the
                    // flaps are pulled apart they hit the flaps' inner faces, so the wide-open middle
                    // measured 0 and stayed bare (2026-10-12: mean 1.6 mm against a ~15 mm opening).
                    float least = profile.minOpenHalfWidth * opening;
                    // ⚠ ...BUT A WOUND'S ENDS ARE NARROW. Forced wide at the tip, the window took in
                    // the raised flap beside it: a bent red sheet floating over the knee (2026-10-13).
                    if (profile.minWidthEndFade > 0f)
                        least *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(arc, total - arc) / profile.minWidthEndFade));
                    half = Mathf.Min(Mathf.Max(fit.HalfWidth * profile.gapFill, least), profile.maxHalfWidth) * taper;
                }
                // ⚠ MEASURED WOUNDS DO NOT GUESS. With probing on, a row nobody near it could measure
                // draws NOTHING: the guess is centred on the line, which rides one lip, so it painted
                // brown scraps on the skin beside the cut (2026-10-12). Only without probing at all
                // (fits == null) is the opening law the best there is.
                else half = fits != null ? 0f : HalfWidth(arc, front, opening, profile.maxHalfWidth * profile.gapFill, profile.endTaper);

                Vector3 nLocal = worldToLocal.MultiplyVector(n).normalized;
                Vector3 tLocal = worldToLocal.MultiplyVector(along).normalized;
                for (int c = 0; c < Columns; c++)
                {
                    float a = Across[c];
                    Vector3 world = pos + lateral * (centre + a * half)
                                  + n * (surface - profile.depth - profile.centreSag * (1f - a * a));
                    int i = k * Columns + c;
                    vertices[i] = worldToLocal.MultiplyPoint3x4(world);
                    normals[i] = nLocal;
                    tangents[i] = new Vector4(tLocal.x, tLocal.y, tLocal.z, 1f);
                    uv0[i] = new Vector2(arc, a);
                    uv1[i] = new Vector4(age, opening, half, 0f);
                }
            }
        }

        /// <summary>
        /// The gap to lay row <paramref name="k"/> in: its own (smoothed) if measured, else that of
        /// the nearest measured row within <paramref name="reachRows"/> rows.
        ///
        /// <b>⚠ A REFUSED ROW MUST NOT FALL BACK TO THE LINE.</b> The line rides ONE lip of the open
        /// wound, so a row laid on it puts half its blood on that lip and the skin beyond, and
        /// leaves the middle of the opening bare (seen 2026-10-12, P1_02). The wound's gap barely
        /// changes over a few millimetres, so a neighbour's measurement — kept relative to the
        /// line, like every fit — is a far better guess than the line itself.
        /// </summary>
        public static bool TryGapFor(GapFit[] fits, bool[] fitted, int k, int rows, int reachRows, out GapFit fit)
        {
            if (Smoothed(fits, fitted, k, rows, out fit)) return true;
            if (fitted == null) return false;
            for (int r = 1; r <= reachRows; r++)
            {
                if (k - r >= 0 && Smoothed(fits, fitted, k - r, rows, out fit)) return true;
                if (k + r < rows && Smoothed(fits, fitted, k + r, rows, out fit)) return true;
            }
            fit = default;
            return false;
        }

        /// <summary>A row's gap averaged with its measured neighbours; false if the row itself is not measured.</summary>
        private static bool Smoothed(GapFit[] fits, bool[] fitted, int k, int rows, out GapFit fit)
        {
            fit = default;
            if (fits == null || fitted == null || k >= fitted.Length || !fitted[k]) return false;
            float c = 0f, h = 0f, s = 0f; int n = 0;
            for (int m = Mathf.Max(0, k - 1); m <= Mathf.Min(rows - 1, k + 1) && m < fitted.Length; m++)
            {
                if (!fitted[m]) continue;
                c += fits[m].Centre; h += fits[m].HalfWidth; s += fits[m].Surface; n++;
            }
            fit = new GapFit(c / n, h / n, s / n);
            return true;
        }

        /// <summary>Triangle indices for a <paramref name="rows"/>-row strip (two-sided in the shader).</summary>
        public static int[] Indices(int rows)
        {
            var tris = new int[(rows - 1) * (Columns - 1) * 6];
            int t = 0;
            for (int k = 0; k < rows - 1; k++)
                for (int c = 0; c < Columns - 1; c++)
                {
                    int a = k * Columns + c, b = a + 1, d = a + Columns, e = d + 1;
                    tris[t++] = a; tris[t++] = d; tris[t++] = b;
                    tris[t++] = b; tris[t++] = d; tris[t++] = e;
                }
            return tris;
        }
    }
}
