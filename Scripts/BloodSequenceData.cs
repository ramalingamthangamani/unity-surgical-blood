using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// One blood flipbook: the baked ATLAS a decal plays, how it is laid out and how fast it runs.
    ///
    /// <b>⚠ THE ATLAS IS THE WHOLE ASSET.</b> The sequence was delivered as 74 separate
    /// 4096 × 2304 B44A EXRs in which the blood fills a strip 350 px wide (0.6 % of the frame) —
    /// which Unity cannot even decode (it reads them as black at alpha ≈ 0.03). Baked by
    /// <c>Tools~/bake_flipbook.py</c> and applied with <c>Tools ▸ Surgical Blood ▸ Apply Baked
    /// Flipbook</c>, it is ONE small texture, laid out per <see cref="BloodFlipbookMath.CellScaleBias"/>;
    /// SG_BloodDecal's Blood Flipbook node picks and cross-fades the cells. Every field under the
    /// Baked header is written by that step.
    ///
    /// <b>⚠ THE FLOW RUNS DOWN THE ATLAS (+V is upstream).</b> The blood wells out of the image's
    /// TOP edge and runs toward its bottom, so a projector places its top edge ON the wound and
    /// points its local +Y uphill (<see cref="ModularBloodDecal"/> does both).
    /// </summary>
    [CreateAssetMenu(fileName = "BloodSequenceData", menuName = "Surgical VFX/Blood Sequence Data")]
    public class BloodSequenceData : ScriptableObject
    {
        [Header("Baked Flipbook (written by Tools ▸ Surgical Blood ▸ Apply Baked Flipbook)")]
        [Tooltip("All frames packed into one grid, frame 0 in the TOP-LEFT cell, row by row.")]
        public Texture2D atlas;

        [Tooltip("Cells per atlas row.")]
        [Min(1)] public int columns = 1;

        [Tooltip("Cell rows in the atlas.")]
        [Min(1)] public int rows = 1;

        [Tooltip("Frames actually packed (the last row may be part-filled).")]
        [Min(0)] public int frameCount;

        [Tooltip("Width ÷ height of ONE cell — the shape of the blood strip, so a drop is never " +
                 "stretched. The decal's width is its height × this.")]
        [Min(0.01f)] public float cellAspect = 1f;

        [Header("Playback")]
        [Tooltip("Frames per second. Slow on purpose: 10 fps plays the 74-frame ooze over 7.4 s, " +
                 "so the blood WELLS out of the cut instead of spurting.")]
        [Min(0.1f)] public float frameRate = 10f;

        [Tooltip("Decal box: X is unused (width = length × Cell Aspect × Width Scale), Y = length down the skin, " +
                 "Z = projection depth, all in metres.")]
        public Vector3 defaultDecalSize = new Vector3(0.0275f, 0.09f, 0.02f);

        [Tooltip("Widens the drop beyond the strip's true shape (1 = as painted). The streams and " +
                 "pool get broader; the run down the skin keeps its length.")]
        [Range(0.5f, 3f)] public float widthScale = 1.6f;

        [Tooltip("How far the decal box reaches OUT of the skin, metres; the rest of its depth goes " +
                 "INTO the limb. Keep small: anything inside this reach (a glove, an instrument) is " +
                 "painted too.")]
        [Min(0f)] public float clearance = 0.01f;

        /// <summary>Whether this asset can be played at all.</summary>
        public bool IsBaked => atlas != null && frameCount > 0 && columns * rows >= frameCount;

        /// <summary>Decal size (w, h, depth) for a length scale: the strip's shape × <see cref="widthScale"/>.</summary>
        public Vector3 DecalSize(float scale = 1f)
        {
            float h = defaultDecalSize.y * scale;
            return new Vector3(h * cellAspect * widthScale, h, defaultDecalSize.z);
        }

        /// <summary>
        /// The projector pivot for a box of <paramref name="size"/>: the transform sits on the
        /// TOP edge (the wound), and the box runs <see cref="clearance"/> out of the skin and the
        /// rest of its depth INTO it.
        ///
        /// ⚠ A shallow box centred on the skin clips a long run to a dot: a limb curves away from
        /// the decal's flat plane within a centimetre or two, and everything past that falls
        /// outside the box. Depth into the limb is what lets 12 cm of blood follow the curve; the
        /// projector's angle fade keeps it off surfaces facing away (the far side of the limb).
        /// </summary>
        public Vector3 DecalPivot(Vector3 size)
        {
            float back = Mathf.Min(clearance, size.z * 0.5f);
            return new Vector3(0f, -size.y * 0.5f, size.z * 0.5f - back);
        }
    }
}
