#!/usr/bin/env bash
# Make a simulator root with codecs, the Spindle theme, its fonts and a few
# test albums with covers, so the theme can be previewed without a player.
set -euo pipefail
SRC="$(cd "$(dirname "$0")/../.." && pwd)"
WORK="$HOME/work/y2-sim"; BUILD="$WORK/build"; ROOT="${1:-$WORK/root}"
RB="$ROOT/.rockbox"
mkdir -p "$RB/codecs" "$RB/fonts" "$WORK/tools"
cp "$BUILD"/lib/rbcodec/codecs/*.codec "$RB/codecs/" 2>/dev/null || true
[ -x "$WORK/tools/convbdf" ] || gcc -O2 -o "$WORK/tools/convbdf" "$SRC/tools/convbdf.c"
for f in $(python3 "$SRC/tools/spindle/theme/make_theme.py" "$ROOT"); do
  "$WORK/tools/convbdf" -f -o "$RB/fonts/$f" "$SRC/fonts/${f%.fnt}.bdf" >/dev/null
done
# select the theme
cp "$RB/themes/Spindle.cfg" "$RB/config.cfg"
# test library: three albums, four short songs each, covers embedded
python3 - "$ROOT/Music" <<'PY'
import os, subprocess, sys
from PIL import Image, ImageDraw, ImageFont
root = sys.argv[1]
albums = [("Desert Tones", "Amber Waves", (0xE0, 0x86, 0x2C)),
          ("Green Fields", "Juniper", (0x5B, 0x9E, 0x3A)),
          ("Night Shift", "Blue Hour", (0x2A, 0x5F, 0xD6))]
big = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 44)
small = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 24)
for artist, album, colour in albums:
    d = os.path.join(root, artist, album)
    os.makedirs(d, exist_ok=True)
    cover = os.path.join(d, "cover.jpg")
    img = Image.new("RGB", (500, 500), colour)
    dr = ImageDraw.Draw(img)
    for text, font, y in ((album, big, 210), (artist, small, 275)):
        w = dr.textlength(text, font=font)
        dr.text(((500 - w) / 2, y), text, font=font, fill=(255, 255, 255))
    img.save(cover, quality=90)
    for n in range(1, 5):
        out = os.path.join(d, f"{n:02d} {album} Track {n}.mp3")
        if os.path.exists(out):
            continue
        subprocess.run(["ffmpeg", "-loglevel", "error", "-y",
            "-f", "lavfi", "-i", f"sine=frequency={220 * n}:duration=45",
            "-i", cover, "-map", "0:a", "-map", "1:v", "-c:a", "libmp3lame", "-b:a", "96k",
            "-c:v", "copy", "-id3v2_version", "3", "-disposition:v", "attached_pic",
            "-metadata", f"title={album} Track {n}", "-metadata", f"artist={artist}",
            "-metadata", f"album={album}", "-metadata", f"track={n}/4", out], check=True)
PY
echo "root ready: $ROOT"
