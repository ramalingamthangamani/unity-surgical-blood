using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// How blood spills out of a wound and runs over the skin (<see cref="BloodRivulets"/>): how
    /// often, how soon, how far, how wide, and how the path is traced. How it LOOKS is the
    /// material's business.
    /// </summary>
    [CreateAssetMenu(fileName = "BloodRivuletProfile", menuName = "Surgical VFX/Blood Rivulet Profile")]
    public class BloodRivuletProfile : ScriptableObject
    {
        [Header("Where")]
        [Tooltip("Average metres of wound between two trickles.")]
        [Min(0.002f)] public float spacing = 0.006f;

        [Tooltip("Gravity must cross the wound at least this much (cos of the angle) for blood to spill " +
                 "over a lip; below it, blood runs down inside the cut instead.")]
        [Range(0f, 1f)] public float minAcross = 0.2f;

        [Tooltip("Where gravity runs ALONG the cut, the share of sources that still seep over a lip " +
                 "and run down beside the wound (the rest stay inside it).")]
        [Range(0f, 1f)] public float alongSpill = 0.85f;

        [Tooltip("Share of the trickles that spill over the OTHER lip — the one gravity does not fall " +
                 "away from. 0 = every trickle on the downhill side; a full wound spills over both.")]
        [Range(0f, 1f)] public float otherLipShare = 0.4f;

        [Tooltip("The main stream out of the wound's LOWER end: its length and width as multiples of " +
                 "the longest and widest trickle. 0 = no end stream.")]
        [Min(0f)] public float endStream = 1.4f;

        [Tooltip("Skin flatter than this (sin of its tilt) holds blood in a small pool at the lip instead " +
                 "of letting it run.")]
        [Range(0f, 1f)] public float minSlope = 0.2f;

        [Tooltip("Stable seed: the same wound bleeds the same way every run.")]
        public int seed = 7;

        [Header("When")]
        [Tooltip("Seconds after the blade passes before blood first spills over (the cut fills first).")]
        [Min(0f)] public float onsetMin = 0.5f;
        [Min(0f)] public float onsetMax = 2.5f;

        [Tooltip("Seconds to cover about two thirds of a trickle's run; it slows and stops after.")]
        [Min(0.05f)] public float flowSeconds = 6f;

        [Header("How Far And How Wide")]
        [Min(0.002f)] public float lengthMin = 0.03f;
        [Min(0.002f)] public float lengthMax = 0.1f;

        [Tooltip("A trickle whose traced run over the skin is shorter than this is not drawn: the " +
                 "skin levelled out or met a wall at once. A stub that short drew as a red shard, " +
                 "its leading drop a triangle, not a flow. Its blood stays inside the cut.")]
        [Min(0f)] public float minLength = 0.015f;

        [Tooltip("Metres a pool spreads from the lip where the skin is too flat to run.")]
        [Min(0f)] public float poolLength = 0.01f;

        [Min(0.0002f)] public float halfWidthMin = 0.0015f;
        [Min(0.0002f)] public float halfWidthMax = 0.003f;

        [Tooltip("How much the leading drop swells past the trickle's width (0.55 = 55 % wider).")]
        [Range(0f, 2f)] public float headBulb = 0.55f;

        [Tooltip("Metres of trickle the leading drop's swell spans.")]
        [Min(0.0005f)] public float bulbLength = 0.003f;

        [Header("Tracing Over The Skin")]
        [Tooltip("Metres per step of the traced path.")]
        [Min(0.0005f)] public float step = 0.002f;

        [Tooltip("Most points on one trickle.")]
        [Range(4, 128)] public int maxPoints = 60;

        [Tooltip("Degrees a trickle wanders either side of straight downhill.")]
        [Range(0f, 60f)] public float meanderDegrees = 18f;

        [Tooltip("Metres outside the wound's lip a trickle first touches the skin.")]
        [Min(0f)] public float lipStep = 0.0015f;

        [Tooltip("Half-gap assumed, metres, at a row whose wound has not been measured.")]
        [Min(0f)] public float fallbackHalfGap = 0.003f;

        [Tooltip("Probe rays start this far above the skin and reach as far below it.")]
        [Min(0.002f)] public float probeReach = 0.01f;

        [Tooltip("Metres the ribbon floats above the skin; the shader projects it back ONTO the skin.")]
        [Min(0f)] public float lift = 0.001f;

        [Header("Budget")]
        [Tooltip("Most trickles at once. Past it, new ones are refused LOUDLY.")]
        [Range(1, 128)] public int maxRivulets = 56;

        [Header("Painting Into The Skin (with an IBloodCanvas)")]
        [Tooltip("Coverage each stamp adds where a trickle is painted into the skin. Stamps overlap " +
                 "along a trickle, so its middle saturates and its edge stays thin and wet.")]
        [Range(0.05f, 1f)] public float paintStrength = 0.55f;
    }
}
