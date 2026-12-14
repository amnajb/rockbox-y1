# Spindle for Rockbox (Innioasis Y2, 480x360)

Brings the look of [Spindle](https://github.com/amnajb/spindle-m308) to the Y2
Rockbox port: an iPod Classic style title bar, a split main menu with the album
art on the right, a blue gradient selector and Spindle's Now Playing screen.

| File | What it does |
|---|---|
| `theme/make_theme.py OUT` | Writes the theme (`.rockbox/themes/Spindle.cfg`, `wps/Spindle.{sbs,wps}`, bitmaps). Prints the fonts it needs. |
| `build-sim.sh` | Builds the 480x360 UI simulator in `~/work/y2-sim` without sudo (SDL unpacked locally; needs NDK r10e at `~/android/android-ndk-r10e`). |
| `sim-root.sh` | Fills the simulator root: codecs, theme, fonts converted from `fonts/*.bdf`, and three test albums with covers. |
| `sim-shots.sh [OUT]` | Drives the simulator offscreen and saves a screenshot tour (`tour.png`). |

The simulator can be scripted: set `RB_SIM_SCRIPT` to a file of `wait MS`,
`key NAME [MS]`, `shot` and `quit` lines (`uisimulator/common/sim_drive.c`).

## Installing the theme on a player

Copy the `.rockbox` folder written by `sim-root.sh` (theme, `wps/`, `backdrops/`,
`fonts/`) onto the player and pick **Spindle** under Settings > Theme Settings >
Browse Theme Files.

## Known limits

- The split (list left, art right) shows on every list: labelled `%Vi`
  viewports stop later viewports from drawing in this Rockbox, so the
  main-menu-only split is not used yet.
- Covers re-encoded by ffmpeg's `mjpeg` encoder decode in grey; covers embedded
  unchanged, or `cover.jpg` beside the music, show in colour.
