using UnityEngine;

namespace SurgicalBlood
{
    /// <summary>
    /// The flipbook's arithmetic, as pure statics so it is provable without a scene: which frame
    /// is showing, which atlas cell that frame lives in, and how a bake should lay the cells out.
    ///
    /// <b>⚠ ROW 0 IS THE TOP OF THE ATLAS.</b> Texture V runs bottom-up, so the cell for row r
    /// starts at V = 1 − (r + 1) / rows. The baker writes rows top-down to match; get either side
    /// wrong and the drip plays from the last frame backwards, which still looks like blood.
    /// </summary>
    public static class BloodFlipbookMath
    {
        /// <summary>
        /// FRACTIONAL frame position for an elapsed time — the integer part picks the cell, the
        /// fraction cross-fades it into the next (SG_BloodDecal's Blood Flipbook node). Holds the
        /// last frame once the run is over (blood that has run stays where it ran); returns −1
        /// before playback starts (a negative elapsed time is a start delay still counting down).
        /// </summary>
        public static float FramePosition(float elapsed, float frameRate, int frameCount)
        {
            if (frameCount <= 0 || elapsed < 0f) return -1f;
            return Mathf.Min(elapsed * Mathf.Max(0.0001f, frameRate), frameCount - 1);
        }

        /// <summary>
        /// The atlas rect of one frame as UV scale (xy) and offset (zw). This is the layout
        /// CONTRACT the bake writes and the Blood Flipbook shader node reads (the projector's own
        /// UV scale/bias is ignored by URP's Shader Graph decal pass) — both must agree with it.
        /// </summary>
        public static Vector4 CellScaleBias(int frame, int columns, int rows)
        {
            columns = Mathf.Max(1, columns);
            rows = Mathf.Max(1, rows);
            frame = Mathf.Max(0, frame);
            int col = frame % columns;
            int row = frame / columns;
            float sx = 1f / columns, sy = 1f / rows;
            return new Vector4(sx, sy, col * sx, 1f - (row + 1) * sy);
        }

        /// <summary>The grid a bake should use.</summary>
        public readonly struct Grid
        {
            public readonly int Columns, Rows, CellWidth, CellHeight;
            public Grid(int columns, int rows, int cellWidth, int cellHeight)
            { Columns = columns; Rows = rows; CellWidth = cellWidth; CellHeight = cellHeight; }
            public int Width => Columns * CellWidth;
            public int Height => Rows * CellHeight;
        }

        /// <summary>
        /// The column count that gives each cell the most pixels inside a square
        /// <paramref name="maxAtlas"/>, never upscaling past the source crop.
        /// </summary>
        public static Grid LayoutFor(int frameCount, int cropWidth, int cropHeight, int maxAtlas)
        {
            frameCount = Mathf.Max(1, frameCount);
            cropWidth = Mathf.Max(1, cropWidth);
            cropHeight = Mathf.Max(1, cropHeight);

            Grid best = new Grid(1, frameCount, 1, 1);
            float bestScale = -1f;
            for (int cols = 1; cols <= frameCount; cols++)
            {
                int rows = Mathf.CeilToInt(frameCount / (float)cols);
                float s = Mathf.Min(1f, Mathf.Min(maxAtlas / (float)(cols * cropWidth),
                                                  maxAtlas / (float)(rows * cropHeight)));
                if (s <= bestScale) continue;
                int cw = Mathf.Max(1, Mathf.FloorToInt(cropWidth * s));
                int ch = Mathf.Max(1, Mathf.FloorToInt(cropHeight * s));
                bestScale = s;
                best = new Grid(cols, rows, cw, ch);
            }
            return best;
        }
    }
}
