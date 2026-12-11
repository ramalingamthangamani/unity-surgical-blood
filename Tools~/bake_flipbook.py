"""
Bake a blood image sequence into ONE flipbook atlas for the SurgicalBlood package.

    python bake_flipbook.py <frames folder> <output .png>   [--max 2048] [--margin 0.04] [--keep-top 1.0]

Writes <output>.png (8-bit sRGB, straight alpha) and <output>.json (the layout), which
Unity applies with  Tools > Surgical Blood > Apply Baked Flipbook.

WHY THIS IS NOT A UNITY TOOL
  The delivered frames are EXRs with B44A compression. Unity's importer decodes those as 8-bit
  RGBA with black colour and alpha ~0.03 everywhere -- the sequence never showed blood inside
  Unity at all. OpenCV decodes them correctly, so the bake runs here, once, offline.

WHAT IT DOES
  * Measures the union of every frame's alpha and crops to it (+ a transparent margin, so mips
    and bilinear filtering never pull in a neighbouring cell). The delivered blood fills 0.6 % of
    each 4096x2304 frame.
  * --keep-top F keeps only the top F of that crop. The delivered drip's pool and streams fill the
    top ~50 %; the bottom tenth is one detached splat that lands far below and reads on the skin
    as a stray dot, with nothing between. 0.55 keeps the flow, drops the dot, and spends the atlas
    on pixels that show.
  * Un-premultiplies: the EXR colour is premultiplied by alpha (rgb/a is constant from soft edge
    to solid), and the URP decal blends STRAIGHT alpha -- left premultiplied, every edge darkens.
  * Converts linear -> sRGB for an sRGB-imported PNG; alpha stays linear.
  * Packs frames row by row with frame 0 in the TOP-LEFT cell (BloodFlipbookMath.CellScaleBias),
    choosing the column count that gives each cell the most pixels inside --max, never upscaling.

Needs: numpy, opencv-python (OPENCV_IO_ENABLE_OPENEXR is set by this script).
"""
import argparse, glob, json, math, os, sys

os.environ["OPENCV_IO_ENABLE_OPENEXR"] = "1"
import cv2  # noqa: E402
import numpy as np  # noqa: E402

ALPHA_THRESHOLD = 0.01


def load(path):
    im = cv2.imread(path, cv2.IMREAD_UNCHANGED)
    if im is None or im.ndim != 3 or im.shape[2] != 4:
        sys.exit(f"REFUSED: {path} did not decode as a 4-channel image")
    im = im.astype(np.float32)
    if path.lower().endswith((".png", ".tga", ".jpg")):
        im /= 255.0  # 8-bit frames are already sRGB + straight alpha
        return im, False
    return im, True  # float frames: linear, premultiplied


def layout(count, cw, ch, max_atlas):
    best, best_s = None, -1.0
    for cols in range(1, count + 1):
        rows = math.ceil(count / cols)
        s = min(1.0, max_atlas / (cols * cw), max_atlas / (rows * ch))
        if s > best_s:
            best_s = s
            best = (cols, rows, max(1, int(cw * s)), max(1, int(ch * s)))
    return best


def linear_to_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - 0.055)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("frames")
    ap.add_argument("output")
    ap.add_argument("--max", type=int, default=2048)
    ap.add_argument("--margin", type=float, default=0.04)
    ap.add_argument("--keep-top", type=float, default=1.0)
    a = ap.parse_args()

    files = sorted(f for ext in ("exr", "png", "tga") for f in glob.glob(os.path.join(a.frames, f"*.{ext}")))
    if not files:
        sys.exit(f"REFUSED: no frames in {a.frames}")

    # Pass 1: union bbox of alpha.
    y0 = x0 = 10**9; y1 = x1 = -1; h = w = None
    for f in files:
        im, _ = load(f)
        h, w = im.shape[:2]
        nz = np.argwhere(im[..., 3] > ALPHA_THRESHOLD)
        if len(nz):
            y0, x0 = min(y0, nz[:, 0].min()), min(x0, nz[:, 1].min())
            y1, x1 = max(y1, nz[:, 0].max()), max(x1, nz[:, 1].max())
    if y1 < 0:
        sys.exit("REFUSED: every frame is fully transparent")
    mx = math.ceil((x1 - x0 + 1) * a.margin) + 2
    my = math.ceil((y1 - y0 + 1) * a.margin) + 2
    x0, x1 = max(0, x0 - mx), min(w - 1, x1 + mx)
    y0, y1 = max(0, y0 - my), min(h - 1, y1 + my)
    if a.keep_top < 1.0:
        y1 = y0 + max(1, int((y1 - y0 + 1) * a.keep_top)) - 1
    cw, ch = x1 - x0 + 1, y1 - y0 + 1

    cols, rows, cell_w, cell_h = layout(len(files), cw, ch, a.max)
    atlas = np.zeros((rows * cell_h, cols * cell_w, 4), np.float32)

    # Pass 2: crop, un-premultiply, encode, pack.
    for i, f in enumerate(files):
        im, is_linear = load(f)
        crop = im[y0:y1 + 1, x0:x1 + 1]
        crop = cv2.resize(crop, (cell_w, cell_h), interpolation=cv2.INTER_AREA)  # premultiplied: correct to filter
        alpha = np.clip(crop[..., 3], 0.0, 1.0)
        rgb = crop[..., :3]
        if is_linear:
            rgb = np.where(alpha[..., None] > 1e-4, rgb / np.maximum(alpha[..., None], 1e-4), 0.0)
            rgb = linear_to_srgb(rgb)
        r, c = divmod(i, cols)  # image row 0 = top of the PNG = top of the atlas in Unity
        atlas[r * cell_h:(r + 1) * cell_h, c * cell_w:(c + 1) * cell_w, :3] = rgb
        atlas[r * cell_h:(r + 1) * cell_h, c * cell_w:(c + 1) * cell_w, 3] = alpha

    out = np.clip(atlas * 255.0 + 0.5, 0, 255).astype(np.uint8)  # BGRA order already (cv2 read order)
    os.makedirs(os.path.dirname(os.path.abspath(a.output)), exist_ok=True)
    cv2.imwrite(a.output, out)

    meta = {
        "columns": cols, "rows": rows, "frameCount": len(files),
        "cellWidth": cell_w, "cellHeight": cell_h, "cellAspect": cw / ch,
        "sourceSize": [w, h], "crop": [int(x0), int(y0), int(cw), int(ch)],
        "source": os.path.basename(os.path.normpath(a.frames)),
    }
    with open(os.path.splitext(a.output)[0] + ".json", "w") as fp:
        json.dump(meta, fp, indent=2)
    print(f"BAKED {len(files)} frames -> {a.output} | {cols}x{rows} cells of {cell_w}x{cell_h}, "
          f"atlas {cols * cell_w}x{rows * cell_h} | crop {cw}x{ch} of {w}x{h} at ({x0},{y0}) | aspect {cw / ch:.3f}")


if __name__ == "__main__":
    main()
