using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// The rules behind <see cref="BloodRivulets"/>, as pure statics so they can be proved without
    /// cutting anything: which rows of a wound spill, over which lip, how far the trickle has run,
    /// and how wide it is along its length.
    /// </summary>
    public static class BloodRivuletMath
    {
        /// <summary>A stable 0..1 value for (a, b): the same wound bleeds the same way every time.</summary>
        public static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ 0x9E3779B9u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        /// <summary>Whether wound row <paramref name="row"/> releases a trickle, at <paramref name="probability"/> per row.</summary>
        public static bool IsSource(int row, int seed, float probability) => Hash(row, seed) < probability;

        /// <summary>
        /// How far a trickle has run after <paramref name="elapsed"/> seconds: fast as it spills,
        /// slowing as it thins and clots, settling at <paramref name="length"/>. <paramref name="tau"/>
        /// is the time it takes to cover about two thirds of it.
        /// </summary>
        public static float Head(float length, float elapsed, float tau)
        {
            if (elapsed <= 0f || length <= 0f) return 0f;
            if (tau <= 1e-4f) return length;
            return length * (1f - Mathf.Exp(-elapsed / tau));
        }

        /// <summary>
        /// Which lip blood spills over: +1 / −1 along <paramref name="lateral"/> (the direction
        /// across the wound), whichever way the skin falls away. 0 when gravity runs ALONG the
        /// wound rather than across it (|cos| below <paramref name="minAcross"/>): then the blood
        /// runs down inside the cut, not over its edge.
        /// </summary>
        public static int SpillSide(Vector3 downhill, Vector3 lateral, float minAcross)
        {
            if (downhill.sqrMagnitude < 1e-12f || lateral.sqrMagnitude < 1e-12f) return 0;
            float across = Vector3.Dot(downhill.normalized, lateral.normalized);
            if (Mathf.Abs(across) < minAcross) return 0;
            return across > 0f ? 1 : -1;
        }

        /// <summary>
        /// Half-width of a trickle at <paramref name="s"/> metres from the lip: zero past its head;
        /// widest where it leaves the wound, thinning as it runs, never quite even (a liquid edge
        /// is not a ruled line), and swollen into a bead at the head — the drop that leads it.
        /// </summary>
        public static float HalfWidth(float s, float length, float head, float width, float bulb, float bulbLength, float phase)
        {
            if (s > head || head <= 0f) return 0f;
            float taper = Mathf.Lerp(1.25f, 0.75f, Mathf.Clamp01(s / Mathf.Max(length, 1e-4f)));
            float wobble = 1f + 0.16f * Mathf.Sin(s * 700f + phase) + 0.07f * Mathf.Sin(s * 2300f + phase * 2.1f);
            float x = (head - s) / Mathf.Max(bulbLength, 1e-4f);
            float bead = 1f + bulb * Mathf.Exp(-x * x);
            return width * taper * wobble * bead;
        }
    }
}
