using System.Collections.Generic;
using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// An open wound as a LINE: where it runs on the body, how far along it has been cut, and how
    /// far open any point of it stands. <see cref="WoundBedBlood"/> lays its blood along this and
    /// knows nothing else about the wound — the host's adapter answers it from whatever actually
    /// opens the tissue (a scalpel rail, a flap rig, a mesh cut).
    /// </summary>
    public interface IWoundLine
    {
        /// <summary>
        /// Fill <paramref name="points"/> with the line in CUT ORDER, in world space, and
        /// <paramref name="outward"/> with the skin's outward direction at each point (same count).
        /// Both lists are cleared first. Returns false when the line cannot be read this frame.
        /// </summary>
        bool GetLine(List<Vector3> points, List<Vector3> outward);

        /// <summary>How far along the line the cut has gone, 0 (uncut) to 1 (the whole line).</summary>
        float CutFraction { get; }

        /// <summary>
        /// How open the wound stands <paramref name="arc"/> metres from the entry, as a fraction
        /// (0..1) of its final opening, when <paramref name="front"/> metres of a
        /// <paramref name="total"/>-metre line have been cut.
        /// </summary>
        float OpeningAt(float arc, float front, float total);
    }
}
