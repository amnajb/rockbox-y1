#!/usr/bin/env bash
# Screenshot tour of the Spindle theme in the simulator (no window, no sound).
# Writes OUT/tour.png: main menu, a folder, an album, Now Playing, menu while playing.
set -euo pipefail
OUT="${1:-$HOME/work/y2-sim/shots}"; ROOT="${SIM_ROOT:-$HOME/work/y2-sim/root}"; BUILD="${SIM_BUILD:-$HOME/work/y2-sim/build}"
. "$(dirname "$0")/sim-env.sh"
mkdir -p "$OUT"; rm -f "$ROOT"/dump_*.bmp
SCRIPT="$OUT/tour.txt"
cat > "$SCRIPT" <<'T'
wait 3500
shot
key enter
wait 700
key enter
wait 700
shot
key enter
wait 600
key enter
wait 700
shot
key enter
wait 6000
shot
key back
wait 500
key back
wait 400
key back
wait 400
key back
wait 400
key back
wait 1500
shot
wait 300
quit
T
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=disk SDL_DISKAUDIOFILE="$OUT/audio.raw" RB_SIM_SCRIPT="$SCRIPT" \
  timeout 90 "$BUILD/rockboxui" --nobackground --root "$ROOT" > "$OUT/sim.log" 2>&1 || true
python3 - "$ROOT" "$OUT" <<'PY'
import glob, sys
from PIL import Image
root, out = sys.argv[1:3]
fs = sorted(glob.glob(root + "/dump_*.bmp"))
sheet = Image.new("RGB", (960, 360 * ((len(fs) + 1) // 2)), (40, 40, 40))
for i, f in enumerate(fs):
    im = Image.open(f); im.save(f"{out}/{i + 1:02d}.png")
    sheet.paste(im, ((i % 2) * 480, (i // 2) * 360))
sheet.save(out + "/tour.png"); print(out + "/tour.png", len(fs), "screens")
PY
