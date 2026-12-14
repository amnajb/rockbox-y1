#!/usr/bin/env bash
# Run the simulator offscreen with a key script and save every screendump.
#   sim-run.sh SCRIPT OUTDIR [TIMEOUT_S]
# SCRIPT lines: wait MS | key NAME [MS] | shot | quit   (see uisimulator/common/sim_drive.c)
# Uses SIM_BUILD / SIM_ROOT (defaults ~/work/y2-sim/{build,root}). Writes OUTDIR/NN.png + sheet.png.
set -euo pipefail
SCRIPT="$(realpath "$1")"; OUT="$2"; TMO="${3:-120}"
ROOT="${SIM_ROOT:-$HOME/work/y2-sim/root}"; BUILD="${SIM_BUILD:-$HOME/work/y2-sim/build}"
. "$(dirname "$0")/sim-env.sh"
mkdir -p "$OUT"; rm -f "$ROOT"/dump_*.bmp "$OUT"/[0-9][0-9].png
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=disk SDL_DISKAUDIOFILE="$OUT/audio.raw" RB_SIM_SCRIPT="$SCRIPT" \
  timeout "$TMO" "$BUILD/rockboxui" --nobackground --root "$ROOT" > "$OUT/sim.log" 2>&1 || true
python3 - "$ROOT" "$OUT" <<'PY'
import glob, sys
from PIL import Image
root, out = sys.argv[1:3]
fs = sorted(glob.glob(root + "/dump_*.bmp"))
if not fs: print("no screens"); sys.exit(0)
cols = 3; rows = (len(fs) + cols - 1) // cols
sheet = Image.new("RGB", (480 * cols, 360 * rows), (40, 40, 40))
for i, f in enumerate(fs):
    im = Image.open(f).convert("RGB"); im.save(f"{out}/{i + 1:02d}.png")
    sheet.paste(im, ((i % cols) * 480, (i // cols) * 360))
sheet.save(out + "/sheet.png"); print(out + "/sheet.png", len(fs), "screens")
PY
