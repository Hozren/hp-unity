"""Repaint Snape's Tex0 face + hair from a reference still (new-film likeness).

Keeps the original mesh, head bones, face UVs and every costume pixel. Only the
face skin and the old straight-hair strips of Tex0 are replaced; Tex1 (robe,
hands, shoes) is never opened. The hanging locs are added procedurally by
Assets/Scripts/Models/SnapeHair.cs and sample the repainted hair island.

Usage:
  python hp2_campaign/tools/snape_reskin.py \
      --reference hp2_campaign/Verification/SnapeReskin/reference.png
Run once; writes Skins.skProfSnapeTex0.png in place (or --out for a prototype).
The UV dump in Verification/SnapeReskin/snape-uv.tsv comes from
Assets/Editor/SnapeHairProbe.cs (Unity batch mode, method SnapeHairProbe.Dump).
"""
import argparse
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ATLAS = os.path.join(ROOT, "Verification", "SnapeReskin", "original-Skins.skProfSnapeTex0.png")
ATLAS_OUT = os.path.join(ROOT, "Unity", "Assets", "StreamingAssets", "TexturesHD", "HPModels", "Skins.skProfSnapeTex0.png")
REF = os.path.join(ROOT, "Verification", "SnapeReskin", "reference.png")
UV = os.path.join(ROOT, "Verification", "SnapeReskin", "snape-uv.tsv")


def s2l(x):
    return np.where(x <= 0.04045, x / 12.92, ((x + 0.055) / 1.055) ** 2.4)


def l2s(x):
    return np.where(x <= 0.0031308, x * 12.92,
                    1.055 * np.power(np.clip(x, 0, None), 1 / 2.4) - 0.055)


def gblur(arr, sigma):
    h, w = arr.shape
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.rfftfreq(w)[None, :]
    g = np.exp(-2 * (np.pi ** 2) * (sigma ** 2) * (fx ** 2 + fy ** 2))
    return np.fft.irfft2(np.fft.rfft2(arr) * g, s=arr.shape).astype(np.float32)


def dilate(mask, r):
    im = Image.fromarray((mask * 255).astype(np.uint8))
    im = im.filter(ImageFilter.MaxFilter(2 * r + 1))
    return np.array(im) > 127


def bilinear(img, X, Y):
    hh, ww = img.shape[:2]
    X = np.clip(X, 0, ww - 1.001)
    Y = np.clip(Y, 0, hh - 1.001)
    x0 = np.floor(X).astype(np.int32)
    y0 = np.floor(Y).astype(np.int32)
    fx = (X - x0)[..., None]
    fy = (Y - y0)[..., None]
    a = img[y0, x0]
    b = img[y0, x0 + 1]
    c = img[y0 + 1, x0]
    e = img[y0 + 1, x0 + 1]
    return a * (1 - fx) * (1 - fy) + b * fx * (1 - fy) + c * (1 - fx) * fy + e * fx * fy


def warp_face(ref):
    """Map the reference still into the rotated face-island space (534x554)."""
    H, W = 554, 534
    ys = np.arange(H, dtype=np.float32)
    xs = np.arange(W, dtype=np.float32)
    # island-row -> reference-row: forehead, eyes, nose, mouth, chin
    ky = np.array([0, 60, 170, 285, 343, 432, 554], np.float32)
    kry = np.array([150, 190, 359, 446, 540, 622, 700], np.float32)
    # horizontal scale and centre from the island to the still
    sxy = np.array([0, 170, 285, 343, 432, 554], np.float32)
    sxv = np.array([0.90, 0.847, 0.90, 1.0, 0.88, 0.88], np.float32)
    xcy = np.array([0, 170, 285, 343, 432, 554], np.float32)
    xcv = np.array([713, 713.5, 711, 716, 716, 716], np.float32)
    ry = np.interp(ys, ky, kry)
    sx = np.interp(ys, sxy, sxv)
    xc = np.interp(ys, xcy, xcv)
    X = np.zeros((H, W), np.float32)
    Y = np.zeros((H, W), np.float32)
    for j in range(H):
        X[j] = xc[j] + (xs - 232.0) * sx[j]
        Y[j] = ry[j]
    return bilinear(ref, X, Y)


def normalize_face(warp, target=(104, 70, 54)):
    """Strip the still's warm, uneven light and tint the skin to an even albedo."""
    lin = s2l(warp / 255.0)
    low = np.stack([gblur(lin[:, :, c], 42) for c in range(3)], axis=2)
    refl = lin / (low + 0.004)
    tlin = s2l(np.array(target, np.float32) / 255.0)
    lum = (refl * [0.2126, 0.7152, 0.0722]).sum(2, keepdims=True)
    refl2 = lum * 0.65 + refl * 0.35
    out = l2s(tlin[None, None, :] * np.clip(refl2, 0, 3.0) ** 0.92)
    return np.clip(out * 255, 0, 255)


def face_island_mask(original_face_crop):
    """Connected non-black island containing the face in the rotated crop."""
    arr = np.array(original_face_crop)
    nonblack = (arr.max(axis=2) > 8).astype(np.uint8) * 255
    # Flood the background from a corner and treat everything else as the island.
    # This fills black eye-pupil holes inside the face (they used to survive the
    # old texture as small black rectangles over the new eyes).
    im = Image.fromarray(nonblack, "L").copy()
    ImageDraw.floodfill(im, (0, 0), 128)
    outside = np.array(im) == 128
    return ~outside


def old_hair_in_face(arr, island):
    """Old straight hair strips baked around the face island (not skin/collar)."""
    r = arr[:, :, 0].astype(np.float32)
    g = arr[:, :, 1].astype(np.float32)
    b = arr[:, :, 2].astype(np.float32)
    yy, xx = np.mgrid[0:arr.shape[0], 0:arr.shape[1]].astype(np.float32)
    skin = (r > b * 1.12) & (r > 70)
    # Protect the actual facial features (eyes, brows, mouth) and the collar;
    # every other non-skin pixel of the face island is old hair, including the
    # strips that the old oval test wrongly left inside the face.
    eyes_brows = (((xx >= 105) & (xx <= 205)) | ((xx >= 255) & (xx <= 355))) & \
                 (yy >= 120) & (yy <= 215)
    mouth = (xx >= 165) & (xx <= 310) & (yy >= 310) & (yy <= 385)
    # the robe/collar under the chin is the costume: leave those pixels untouched
    collar = (yy > 512) & (xx > 90) & (xx < 450)
    return island & ~skin & ~eyes_brows & ~mouth & ~collar


def loc_pattern(size=1024, seed=7):
    """Procedural shoulder-loc albedo: dark irregular locs, soft warm sheen."""
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    rgb = np.zeros((size, size, 3), np.float32)
    rgb[:] = (5, 5, 7)
    # irregular loc widths
    cols = []
    cx = -20.0
    while cx < size + 40:
        w = float(rng.uniform(19, 34))
        cols.append((cx, w))
        cx += w + float(rng.uniform(0.5, 4.0))
    # smooth glint field: sparse, not a regular dotted grid
    glint = gblur(rng.random((size, size)).astype(np.float32), 3.0)
    glint = np.clip((glint - glint.mean()) / (glint.std() + 1e-6), 0, 3.0) * 0.5
    for ci, (c0, w) in enumerate(cols):
        a1 = rng.uniform(5.0, 12.0)
        f1 = rng.uniform(0.005, 0.011)
        p1 = rng.uniform(0, 6.28)
        a2 = rng.uniform(1.0, 3.0)
        f2 = rng.uniform(0.02, 0.04)
        p2 = rng.uniform(0, 6.28)
        drift = rng.uniform(-0.06, 0.06)
        center = (c0 + w * 0.5 + a1 * np.sin(yy * f1 + p1) +
                  a2 * np.sin(yy * f2 + p2) + drift * (yy - size * 0.5))
        half = w * 0.5
        d = (xx - center) / half
        body = np.clip(1.0 - np.abs(d) ** 2.0, 0, 1) ** 0.75
        # soft warm ridge slightly off centre, with a slow gloss change down the loc
        ridge = np.exp(-((xx - center + half * 0.18) / (half * 0.40)) ** 2)
        gloss = 0.55 + 0.22 * np.sin(yy * rng.uniform(0.02, 0.035) + rng.uniform(0, 6.28))
        # gentle segment creases (those bumps are what makes a loc a loc)
        period = rng.uniform(58, 96)
        phase = rng.uniform(0, 100)
        seg = 0.5 + 0.5 * np.cos((yy + phase) * (2 * np.pi / period))
        crease = 0.84 + 0.16 * seg
        width_mod = 0.88 + 0.16 * seg
        body = np.clip(1.0 - (np.abs(d) / width_mod) ** 2.0, 0, 1) ** 0.75
        # warm dark-brown palettes sampled from the still's locs: the old Tex0
        # was blue-black, and the game's cool ambient turned it navy; a warm
        # albedo keeps the hair brown in shadow too.
        base = np.array([13.0, 10.0, 8.0]) + np.array([14.0, 10.0, 8.0]) * body[..., None]
        ridge_col = np.array([48.0, 34.0, 26.0]) * (ridge * gloss * body)[..., None]
        glint_col = np.array([90.0, 70.0, 54.0]) * (ridge * body * glint * rng.uniform(0.06, 0.22))[..., None]
        strand = (base + ridge_col + glint_col) * crease[..., None] * rng.uniform(0.82, 1.12)
        select = np.abs(xx - center) < w * 0.58
        rgb[select] = strand[select]
        # deep gap between locs on the right edge
        gap = (xx - center > w * 0.47) & (xx - center < w * 0.58)
        rgb[gap] *= 0.45
    noise = rng.normal(0, 2.0, (size, size, 1))
    rgb = np.clip(rgb + noise, 0, 255)
    return rgb


def soft_mask(poly, size=(534, 554), blur=9):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(poly, fill=255)
    m = m.filter(ImageFilter.GaussianBlur(blur))
    return np.array(m).astype(np.float32)[..., None] / 255.0


def straighten_eyes(face):
    """Re-centre the irises in both eye openings, keeping the lids in place.

    The reference still has Snape glancing to one side. Inside the eye opening
    (bright sclera + the visible iris ellipse) a piecewise horizontal remap
    translates the iris to the middle of the opening, compressing one side of
    the sclera and stretching the other. Skin and lids outside the opening are
    untouched.
    """
    # (roi x0, x1, y0, y1), opening left/right, iris centre x, iris rx/ry,
    # iris centre y, target centre x
    eyes = [
        ((98, 188, 158, 210), 105.0, 178.0, 151.5, 20.0, 14.0, 180.0, 140.5),
        ((278, 362, 145, 198), 286.0, 352.0, 335.0, 17.0, 14.0, 168.0, 319.0),
    ]
    for (x0, x1, y0, y1), xL, xR, xI, rx, ry, yC, xT in eyes:
        yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
        patch = face[y0:y1, x0:x1]
        r = patch[:, :, 0]
        sclera = r > 100.0
        iris = ((xx - xI) / rx) ** 2 + ((yy - yC) / ry) ** 2 <= 1.0
        mask = gblur((sclera | iris).astype(np.float32), 2.0)
        mask = np.clip(mask, 0.0, 1.0)[..., None]
        srcx = xx.copy()
        # left sclera: opening left .. target iris left edge
        left = (xx >= xL) & (xx < xT - rx)
        srcx[left] = xL + (xx[left] - xL) * ((xI - rx) - xL) / ((xT - rx) - xL)
        # iris disc: pure translation
        mid = (xx >= xT - rx) & (xx <= xT + rx)
        srcx[mid] = xx[mid] + (xI - xT)
        # right sclera: target iris right edge .. opening right
        right = (xx > xT + rx) & (xx <= xR)
        srcx[right] = (xI + rx) + (xx[right] - (xT + rx)) * (xR - (xI + rx)) / (xR - (xT + rx))
        srcx = np.clip(srcx, x0, x1 - 1)
        warped = bilinear(face, srcx, yy)
        blended = patch * (1.0 - mask) + warped * mask
        # Where the iris ellipse moves, the piecewise remap only applies inside
        # the opening; outside the remap is identity, so the blend is safe.
        face[y0:y1, x0:x1] = blended
    return face


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--atlas", default=ATLAS)
    ap.add_argument("--reference", default=REF)
    ap.add_argument("--uv", default=UV)
    ap.add_argument("--out", default=ATLAS_OUT)
    args = ap.parse_args()

    atlas_im = Image.open(args.atlas).convert("RGBA")
    atlas = np.array(atlas_im).astype(np.float32)
    rgb = atlas[:, :, :3].copy()
    alpha = atlas[:, :, 3].copy()

    # --- face island: rotate 180 for upright editing ---
    face0 = Image.fromarray(atlas[:, :, :3].astype(np.uint8)).crop((490, 470, 1024, 1024)).rotate(180)
    face_orig = np.array(face0).astype(np.float32)
    island = face_island_mask(face0)
    old_hair = old_hair_in_face(face_orig, island)
    r, g, b = face_orig[:, :, 0], face_orig[:, :, 1], face_orig[:, :, 2]
    skin = island & (r > b * 1.12) & (r > 70) & ~old_hair

    # old skin recoloured to the new actor's tone
    old_med = np.median(face_orig[120:400, 140:340].reshape(-1, 3), axis=0)
    recol = face_orig * ((np.array([104, 70, 54], np.float32)) / old_med)[None, None, :]

    # new face from the still
    ref = np.array(Image.open(args.reference).convert("RGB")).astype(np.float32)
    warp = warp_face(ref)
    new_face = normalize_face(warp)

    # new loc texture
    locs = loc_pattern()
    # ONE hair palette for everything: cap, side strips and the 3D loc tubes.
    # This is the midpoint between the former warm cap and the dark locs.
    # Low-contrast mid-tone: one average warm brown for cap, side strips and
    # loc tubes alike, with the strand pattern only as subtle variation.
    hair_rgb = np.clip(locs * 0.38 + np.array([38.0, 25.0, 16.0]), 0, 255)

    # keep collar/costume pixels exactly as they were; only skin and hair change
    face = face_orig.copy()
    face[skin] = recol[skin]
    # old baked sideburns/fringe -> locs
    hh, ww = face.shape[:2]
    face[old_hair] = hair_rgb[:hh, :ww][old_hair]
    # Dark hair remnants inside the face oval (hairline/temple fringe) - the
    # protected forehead band has no eyes/brows, so only near-black pixels here
    # are leftovers of the old hair, not features.
    yyf, xxf = np.mgrid[0:hh, 0:ww]
    hairline = island & (((yyf < 95) & (xxf > 90) & (xxf < 430)) |
                         (xxf < 80) | (xxf > 430))
    hairline &= face_orig.max(axis=2) < 60
    face[hairline] = hair_rgb[:hh, :ww][hairline]
    # photo composite (mask covers the central face; hair at its edges is photo locs)
    poly = [(120, 28), (355, 22), (395, 80), (420, 150), (455, 250), (470, 350),
            (455, 410), (420, 470), (380, 505), (330, 525), (290, 515), (250, 505),
            (215, 520), (175, 512), (120, 490), (75, 445), (45, 390), (38, 330),
            (45, 270), (55, 200), (70, 140), (95, 80)]
    a = soft_mask(poly)
    face = face * (1 - a) + new_face * a
    face = np.clip(face, 0, 255)
    face = straighten_eyes(face)

    # put the face back into the atlas
    face_back = Image.fromarray(face.astype(np.uint8)).rotate(180)
    fa = np.array(face_back)
    # only overwrite pixels inside the island silhouette in the rotated image
    ib = np.array(Image.fromarray((island * 255).astype(np.uint8)).rotate(180)) > 127
    region = rgb[470:1024, 490:1024]
    region[ib] = fa[ib]
    rgb[470:1024, 490:1024] = region

    # --- hair UV regions (exact triangles) ---
    import csv
    rows = [r for r in csv.DictReader(open(args.uv, encoding="utf-8"), delimiter="\t") if r["mat"] == "0"]
    W = 1024
    tl = Image.new("L", (W, W), 0)
    tr = Image.new("L", (W, W), 0)
    # The old hair is part of the same connected component as the head; the TR
    # atlas rectangle is also shared with sleeve triangles, so restrict the
    # repaint to the head component (the first face, face 0, belongs to it).
    parent = {}

    def find(x):
        parent.setdefault(x, x)
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    def union(a, b):
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[ra] = rb

    for r in rows:
        union(r["pa"], r["pb"])
        union(r["pa"], r["pc"])
    head_root = find(rows[0]["pa"])
    for r in rows:
        x, y = float(r["cx"]), float(r["cy"])
        pts = [((1 - float(r["u" + i])) * W, float(r["v" + i]) * W) for i in "012"]
        if abs(x) < 0.35 and y > 1.85 and find(r["pa"]) == head_root:
            in_tl = all(px < 600 and py < 520 for px, py in pts)
            in_tr = all(px >= 600 and py < 520 for px, py in pts)
            if in_tl:
                ImageDraw.Draw(tl).polygon(pts, fill=255)
            elif in_tr:
                ImageDraw.Draw(tr).polygon(pts, fill=255)
    tl_m = dilate(np.array(tl) > 127, 2)
    tr_m = dilate(np.array(tr) > 127, 2)

    # The same hair_rgb is used for the old hair-cap geometry (TL oval), the TR
    # top strip and the dedicated loc-tube strip below: one visible tone.
    rgb[tl_m] = hair_rgb[tl_m]
    rgb[tr_m] = hair_rgb[tr_m]
    yy, xx = np.mgrid[0:1024, 0:1024]
    # The old hair-cap geometry also samples the outer ring of the TL island,
    # which the exact-triangle mask above does not cover. Repaint the whole TL
    # hair island (all greys/blacks included) so no old dark strands survive.
    mouth = (xx >= 530) & (xx <= 620) & (yy >= 275) & (yy <= 480)
    cloth = (yy > 455) & (xx < 230)
    tl_all = (xx < 600) & (yy < 560) & ~mouth & ~cloth
    rgb[tl_all] = hair_rgb[tl_all]
    # Dedicated loc-tube strip on the unused upper-right edge of the TL island
    # (SnapeHair.cs samples columns 500..588, rows 40..240 here).
    tube_strip = (xx >= 500) & (xx <= 595) & (yy >= 10) & (yy <= 270)
    rgb[tube_strip] = hair_rgb[tube_strip]
    # A few side-hair strips share the bottom-left (BL) atlas area with the
    # robe. Paint only their UV triangles (not the whole BL quadrant, so the
    # costume stays untouched).
    bl = Image.new("L", (W, W), 0)
    for r in rows:
        if find(r["pa"]) != head_root:
            continue
        pts = [((1 - float(r["u" + i])) * W, float(r["v" + i]) * W) for i in "012"]
        if any(px < 520 and py >= 520 for px, py in pts) and max(py for _, py in pts) > 700:
            ImageDraw.Draw(bl).polygon(pts, fill=255)
    bl_m = dilate(np.array(bl) > 127, 2)
    rgb[bl_m] = hair_rgb[bl_m]
    # The hanging side strands fill this small BL rectangle (confirmed by an
    # in-game debug paint); the robe proper samples other pixels, so painting
    # the full rectangle only affects the hair.
    bl_rect = (xx >= 460) & (xx <= 520) & (yy >= 700) & (yy <= 1000)
    rgb[bl_rect] = hair_rgb[bl_rect]

    out = np.dstack([np.clip(rgb, 0, 255), alpha]).astype(np.uint8)
    Image.fromarray(out, "RGBA").save(args.out)
    print("saved", args.out)


if __name__ == "__main__":
    main()
