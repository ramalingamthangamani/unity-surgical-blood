using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// How a <see cref="BloodTrail"/> draws its drops: size, the jitter that keeps several drops
    /// from reading as identical stamps, and the budget. Where drops go is the caller's business.
    /// With one drop (the incision's single origin) leave the jitter at 0 so the authored look is
    /// exactly what plays.
    /// </summary>
    [CreateAssetMenu(fileName = "BloodTrailProfile", menuName = "Surgical VFX/Blood Trail Profile")]
    public class BloodTrailProfile : ScriptableObject
    {
        [Header("Placement")]
        [Tooltip("How far the drop's origin is lifted off the surface, metres (inside the decal box).")]
        [Min(0f)] public float surfaceLift = 0.002f;

        [Header("Size")]
        [Tooltip("Multiplier on the flipbook's decal length.")]
        [Min(0.05f)] public float sizeScale = 1f;

        [Tooltip("± random fraction applied to each drop's size.")]
        [Range(0f, 0.5f)] public float sizeJitter = 0.2f;

        [Tooltip("± random twist away from straight downhill, degrees.")]
        [Range(0f, 45f)] public float angleJitter = 10f;

        [Header("Timing")]
        [Tooltip("Each drop waits a random 0..this many seconds before it starts to well up.")]
        [Min(0f)] public float maxStartDelay = 1.5f;

        [Tooltip("± random fraction applied to each drop's playback rate.")]
        [Range(0f, 0.5f)] public float rateJitter = 0.15f;

        [Header("Budget")]
        [Tooltip("Most drops this trail will show at once. Past it, new drops are refused LOUDLY.")]
        [Min(1)] public int maxDrops = 16;
    }
}
