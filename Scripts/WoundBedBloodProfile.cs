using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// How a <see cref="WoundBedBlood"/> strip lies in the wound: how wide and how deep its
    /// geometry is. How the blood LOOKS (colour, coverage, welling time, gloss) is the material's
    /// business, so it can be tuned live on the material without touching this.
    /// </summary>
    [CreateAssetMenu(fileName = "WoundBedBloodProfile", menuName = "Surgical VFX/Wound Bed Blood Profile")]
    public class WoundBedBloodProfile : ScriptableObject
    {
        [Header("Shape")]
        [Tooltip("Most the blood's half-width may ever be, metres. With a skin surface to probe, the " +
                 "width is MEASURED from the real gap and this is only a cap; without one, it is the " +
                 "width where the wound stands fully open.")]
        [Min(0f)] public float maxHalfWidth = 0.012f;

        [Tooltip("Fraction of the wound's opening the ribbon spans. The blood is projected THROUGH it " +
                 "onto the wound's floor and walls, so 1 = all of the open wound can bleed.")]
        [Range(0.1f, 1f)] public float gapFill = 1f;

        [Tooltip("Least half-width of a row where the wound stands fully open, metres (scaled by how " +
                 "open it is). Probe rays only MISS through a gap; where the flaps are pulled apart they " +
                 "HIT the flaps' inner faces, so a wide-open row can measure as closed. The shader's " +
                 "depth test still keeps intact skin dry inside this width.")]
        [Min(0f)] public float minOpenHalfWidth = 0.006f;

        [Tooltip("Metres from EITHER end of the line over which that least width fades to nothing. A " +
                 "wound's ends are narrow; forced wide there, the window coloured the raised flap beside " +
                 "the tip, which read as a bent red sheet floating over the knee.")]
        [Min(0f)] public float minWidthEndFade = 0.03f;

        [Tooltip("Metres from the entry over which the blood narrows to nothing, so the strip does " +
                 "not end in a square edge where the entry drop already is.")]
        [Min(0f)] public float endTaper = 0.012f;

        [Header("Depth")]
        [Tooltip("How far below the wound's lips the ribbon lies, metres. Only a hair: it is the window " +
                 "the blood is projected through, and must stay under the lips so it never paints them.")]
        public float depth = 0.0005f;

        [Tooltip("Extra depth at the middle of the ribbon, metres. 0 for a projected ribbon.")]
        [Min(0f)] public float centreSag = 0f;

        [Header("Resolution")]
        [Tooltip("Metres between rows along the line. Smaller = smoother edges, more vertices.")]
        [Min(0.0005f)] public float rowSpacing = 0.002f;

        [Tooltip("Most rows the strip will build. A longer line is covered by spacing the rows wider.")]
        [Range(8, 512)] public int maxRows = 160;

        [Tooltip("Curve steps between two points of the wound line. A few points on a curved body, " +
                 "joined straight, cut a chord UNDER the skin; the curve follows the surface back out. 1 = straight.")]
        [Range(1, 16)] public int smoothing = 6;

        [Header("Fitting To The Wound (needs an IWoundSurface)")]
        [Tooltip("How far either side of the line the probe looks for the gap, metres. The line can " +
                 "ride ONE lip, so this must reach past the far one: at least the full wound width.")]
        [Min(0.002f)] public float probeHalfSpan = 0.03f;

        [Tooltip("Metres between probe rays across a row. Smaller = a closer fit, more rays.")]
        [Min(0.0005f)] public float probeStep = 0.003f;

        [Tooltip("Probe rays start this far above the line, metres, and reach as far again below it.")]
        [Min(0.002f)] public float probeReach = 0.02f;

        [Tooltip("A skin hit this far below the lips, metres, is wound WALL and counts as gap.")]
        [Min(0f)] public float gapDrop = 0.002f;

        [Tooltip("Most the wound's lips may lie above or below the line, metres. The line is ON the " +
                 "skin; a probe that finds lips farther off hit something else, and is refused.")]
        [Min(0.0005f)] public float maxLipOffset = 0.005f;

        [Tooltip("A row whose probe was refused borrows the gap of the nearest measured row within " +
                 "this many metres along the wound. Without one it falls back to the LINE, which rides " +
                 "one lip — blood on that lip, and the middle of the opening left bare.")]
        [Min(0f)] public float borrowReach = 0.03f;

        [Tooltip("Rows re-measured per frame. Unmeasured rows (just cut) go first; the rest refresh " +
                 "in turn as the flaps open. Each row costs one ray per probe sample per skin collider.")]
        [Range(1, 64)] public int probeRowsPerFrame = 4;
    }
}
