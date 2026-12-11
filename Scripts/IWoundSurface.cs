using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// The skin around a wound, as something a ray can hit. <see cref="WoundBedBlood"/> probes it
    /// across the cut to find where the skin has actually parted — the real gap, its middle and
    /// its lips — and <see cref="BloodRivulets"/> walks it downhill to trace where spilled blood runs.
    ///
    /// Optional for the wound bed (without one, the blood is laid on the line); required for
    /// rivulets (blood cannot run over a surface nothing can find).
    /// </summary>
    public interface IWoundSurface
    {
        /// <summary>
        /// Cast <paramref name="ray"/> at the skin (only the skin — not the bone, tendon or wound
        /// floor beneath it). True with the nearest hit's <paramref name="distance"/> and surface
        /// <paramref name="normal"/>, else false.
        /// </summary>
        bool Probe(Ray ray, float maxDistance, out float distance, out Vector3 normal);
    }
}
