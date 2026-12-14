#!/usr/bin/env python3
"""Make a Y2 boot animation (/system/media/bootanimation.zip).

Same shape as the V2.5 SPYCE animation it replaces, so V2.5's tuned boot
timing is unchanged: 39 frames of 480x360 JPEG at 20 fps, one part that
loops until Android has booted ("p 0 0 part0"), stored without compression
as Android requires. Frames are named part0/SPYCE_%05d.jpg because the Rockbox
app (Y2RouteShieldService) loads those names to continue the animation.

  make_bootanim.py OUT.zip                 Spindle tile turning in 3D
  make_bootanim.py OUT.zip --image LOGO    your picture turning in 3D
  make_bootanim.py OUT.zip --frames GIF|DIR  your own animation (fitted to
                                           480x360, resampled to 39 frames)
"""
import argparse, io, math, os, sys, zipfile
from PIL import Image, ImageSequence

W, H, FPS, FRAMES = 480, 360, 20, 39
BG = (0, 0, 0)


def spindle_tile(size=200):
    sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "theme"))
    import make_theme  # the same artwork as the menu's "nothing playing" tile
    return make_theme.artless(size, size).convert("RGB")


def fit(img, box_w, box_h):
    img = img.convert("RGB")
    s = min(box_w / img.width, box_h / img.height)
    return img.resize((max(1, round(img.width * s)), max(1, round(img.height * s))), Image.LANCZOS)


def coeffs(dst, src):
    """Perspective coefficients mapping output quad dst onto source quad src."""
    import numpy as np
    m = []
    for (x, y), (u, v) in zip(dst, src):
        m.append([x, y, 1, 0, 0, 0, -u * x, -u * y])
        m.append([0, 0, 0, x, y, 1, -v * x, -v * y])
    a = np.array(m, dtype=float)
    b = np.array([c for p in src for c in p], dtype=float)
    return np.linalg.solve(a, b).tolist()


def turned(tile, angle):
    """tile rotated `angle` radians about its vertical axis, centred on BG."""
    frame = Image.new("RGB", (W, H), BG)
    c = math.cos(angle)
    if abs(c) < 0.02:
        return frame
    face = tile if c > 0 else tile.transpose(Image.FLIP_LEFT_RIGHT)
    w, h = face.size
    d = 3.0 * w                      # camera distance: gentle perspective
    s = math.sin(angle)
    xs, hs = [], []
    for side in (-1, 1):             # left and right edges
        z = side * (w / 2) * s
        k = d / (d + z)
        xs.append(W / 2 + side * (w / 2) * abs(c) * k)
        hs.append(h * k)
    if c < 0:                        # seen from behind: edges swap sides
        hs.reverse()
    quad = [(xs[0], H / 2 - hs[0] / 2), (xs[1], H / 2 - hs[1] / 2),
            (xs[1], H / 2 + hs[1] / 2), (xs[0], H / 2 + hs[0] / 2)]
    src = [(0, 0), (w, 0), (w, h), (0, h)]
    warped = face.transform((W, H), Image.PERSPECTIVE, coeffs(quad, src), Image.BICUBIC)
    mask = Image.new("L", face.size, 255).transform((W, H), Image.PERSPECTIVE,
                                                    coeffs(quad, src), Image.BICUBIC)
    frame.paste(warped, (0, 0), mask)
    return frame


def turning_frames(tile):
    spin = 30                        # 30 frames (1.5 s) per turn, then a short hold
    out = []
    for i in range(FRAMES):
        t = min(i / spin, 1.0)
        ease = 0.5 - 0.5 * math.cos(math.pi * t)
        out.append(turned(tile, 2 * math.pi * ease))
    return out


def user_frames(path):
    if os.path.isdir(path):
        src = [Image.open(os.path.join(path, f)) for f in sorted(os.listdir(path))
               if f.lower().endswith((".png", ".jpg", ".jpeg", ".bmp"))]
    else:
        src = [f.copy() for f in ImageSequence.Iterator(Image.open(path))]
    if not src:
        sys.exit("no frames in " + path)
    out = []
    for i in range(FRAMES):
        f = fit(src[i * len(src) // FRAMES], W, H)
        frame = Image.new("RGB", (W, H), BG)
        frame.paste(f, ((W - f.width) // 2, (H - f.height) // 2))
        out.append(frame)
    return out


def write_zip(frames, out):
    with zipfile.ZipFile(out, "w", zipfile.ZIP_STORED) as z:
        z.writestr("desc.txt", f"{W} {H} {FPS}\np 0 0 part0\n")
        for i, f in enumerate(frames):
            b = io.BytesIO()
            f.save(b, "JPEG", quality=90)
            # Y2RouteShieldService replays exactly these 39 names after Android's
            # boot animation ends, so they must keep the V2.5 naming.
            z.writestr(f"part0/SPYCE_{i:05d}.jpg", b.getvalue())


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("out")
    g = ap.add_mutually_exclusive_group()
    g.add_argument("--image", help="picture to turn in 3D instead of the Spindle tile")
    g.add_argument("--frames", help="GIF or folder of frames to use as is")
    ap.add_argument("--preview", help="also write a contact sheet PNG here")
    a = ap.parse_args()
    if a.frames:
        frames = user_frames(a.frames)
    else:
        tile = fit(Image.open(a.image), 240, 240) if a.image else spindle_tile()
        frames = turning_frames(tile)
    write_zip(frames, a.out)
    if a.preview:
        sheet = Image.new("RGB", (8 * 160, 5 * 120), (40, 40, 40))
        for i, f in enumerate(frames):
            sheet.paste(f.resize((160, 120)), ((i % 8) * 160, (i // 8) * 120))
        sheet.save(a.preview)
    print(a.out, len(frames), "frames")


if __name__ == "__main__":
    main()
