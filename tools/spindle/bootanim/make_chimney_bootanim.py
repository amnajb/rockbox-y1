#!/usr/bin/env python3
"""Chimney Coffee boot animation for the Y2 (/system/media/bootanimation.zip).

  make_chimney_bootanim.py LOGO.png OUT.zip [--preview SHEET.png] [--gif PREVIEW.gif]

LOGO is the transparent Chimney Coffee logo (steam over the brick mug over
"CHIMNEY COFFEE"). The steam waves and rises and a shine sweeps across the
mug and lettering; the logo itself stays still and fully visible.

The result keeps the shape the V2.5 boot route depends on: one looping part of
exactly 39 480x360 JPEG frames at 20 fps named part0/SPYCE_00000.jpg ...
SPYCE_00038.jpg. Y2RouteShieldService loads those 39 names from the same file
and keeps playing them (time-aligned) after Android's own boot animation ends,
so the loop is seamless: frame 38 runs straight back into frame 0.
"""
import argparse, io, math, zipfile
import numpy as np
from PIL import Image

W, H, FPS, FRAMES = 480, 360, 20, 39
LOGO_HEIGHT = 292


def split_layers(logo):
    """(steam, body) RGBA images at full size. Steam is everything above the
    mug's rim: the first row where the drawing suddenly gets much wider."""
    a = np.asarray(logo)[:, :, 3] > 40
    rows = np.where(a.any(axis=1))[0]
    widths = [(np.where(a[y])[0][-1] - np.where(a[y])[0][0]) if a[y].any() else 0
              for y in range(logo.height)]
    top = rows[0]
    rim = next(y for y in range(top + 20, rows[-1])
               if widths[y] > 2.5 * max(1, widths[y - 6]) and widths[y] > logo.width * 0.15)
    arr = np.asarray(logo).copy()
    steam = arr.copy(); steam[rim:, :, 3] = 0
    body = arr.copy(); body[:rim, :, 3] = 0
    return Image.fromarray(steam), Image.fromarray(body), rim


def fit(logo):
    box = logo.getbbox()
    logo = logo.crop(box)
    s = LOGO_HEIGHT / logo.height
    return logo.resize((round(logo.width * s), LOGO_HEIGHT), Image.LANCZOS)


def premul(img):
    f = np.asarray(img).astype(np.float32) / 255.0
    rgb = f[:, :, :3] * f[:, :, 3:4]
    return rgb, f[:, :, 3]


def wave_steam(rgb, alpha, rim, t):
    """Each row of steam shifts sideways; the higher, the more it sways.
    A soft brightness band climbs the steam. t in [0,1) loops."""
    h, w = alpha.shape
    out_rgb = np.zeros_like(rgb)
    out_a = np.zeros_like(alpha)
    rows = np.where(alpha[:rim].any(axis=1))[0]
    if len(rows) == 0:
        return out_rgb, out_a
    top = rows[0]
    xs = np.arange(w, dtype=np.float32)
    for y in range(top, rim):
        hgt = (rim - y) / max(1, rim - top)              # 0 at the mug, 1 at the top
        dx = 5.0 * hgt ** 1.3 * math.sin(2 * math.pi * t - hgt * 2.6 * math.pi)
        src = xs - dx
        i0 = np.clip(np.floor(src).astype(int), 0, w - 1)
        i1 = np.clip(i0 + 1, 0, w - 1)
        fr = (src - np.floor(src))[:, None]
        r = rgb[y, i0] * (1 - fr) + rgb[y, i1] * fr
        a = alpha[y, i0] * (1 - fr[:, 0]) + alpha[y, i1] * fr[:, 0]
        glow = 0.80 + 0.20 * math.sin(2 * math.pi * t * 1 - hgt * 3 * math.pi)
        fade = 1.0 - 0.25 * hgt ** 2                     # thins out as it rises
        k = glow * fade
        out_rgb[y] = r * k
        out_a[y] = a * k
    return out_rgb, out_a


def shine(rgb, alpha, t):
    """A slanted light band crosses the logo during the first 60% of the loop."""
    sweep = t / 0.6
    if sweep >= 1.0:
        return rgb
    e = 0.5 - 0.5 * math.cos(math.pi * sweep)
    h, w = alpha.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    pos = -60 + e * (w + 120 + 0.45 * h)
    d = (xx + 0.45 * yy) - pos
    band = np.exp(-(d / 18.0) ** 2)
    # Gold parts brighten toward white; the pale lettering glints gold.
    straight = rgb / np.maximum(alpha[:, :, None], 1e-4)
    sat = straight.max(axis=2) - straight.min(axis=2)
    pale = (sat < 0.25)[:, :, None]
    gold = np.array([1.0, 0.78, 0.28], np.float32)
    target = np.where(pale, gold, 1.0) * alpha[:, :, None]
    k = (band * np.where(pale[:, :, 0], 0.85, 0.55))[:, :, None]
    return rgb + k * (target - rgb)


def frames_for(logo_path):
    logo = fit(Image.open(logo_path).convert("RGBA"))
    steam, body, rim = split_layers(logo)
    s_rgb, s_a = premul(steam)
    b_rgb, b_a = premul(body)
    ox, oy = (W - logo.width) // 2, (H - logo.height) // 2
    out = []
    for f in range(FRAMES):
        t = f / FRAMES
        sr, sa = wave_steam(s_rgb, s_a, rim, t)
        br = shine(b_rgb, b_a, t)
        rgb = br + sr * (1 - b_a[:, :, None])            # steam sits behind nothing; layers don't overlap
        frame = np.zeros((H, W, 3), np.float32)
        frame[oy:oy + logo.height, ox:ox + logo.width] = rgb
        out.append(Image.fromarray((np.clip(frame, 0, 1) * 255 + 0.5).astype(np.uint8)))
    return out


def write_zip(frames, out):
    with zipfile.ZipFile(out, "w", zipfile.ZIP_STORED) as z:
        z.writestr("desc.txt", f"{W} {H} {FPS}\np 0 0 part0\n")
        for i, f in enumerate(frames):
            b = io.BytesIO()
            f.save(b, "JPEG", quality=92)
            z.writestr(f"part0/SPYCE_{i:05d}.jpg", b.getvalue())


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("logo")
    ap.add_argument("out")
    ap.add_argument("--preview")
    ap.add_argument("--gif")
    a = ap.parse_args()
    frames = frames_for(a.logo)
    write_zip(frames, a.out)
    if a.preview:
        sheet = Image.new("RGB", (8 * 240, 5 * 180), (40, 40, 40))
        for i, f in enumerate(frames):
            sheet.paste(f.resize((240, 180)), ((i % 8) * 240, (i // 8) * 180))
        sheet.save(a.preview)
    if a.gif:
        frames[0].save(a.gif, save_all=True, append_images=frames[1:] * 3,
                       duration=1000 // FPS, loop=0)
    print(a.out, len(frames), "frames")


if __name__ == "__main__":
    main()
