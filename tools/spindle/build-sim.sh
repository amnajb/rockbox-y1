#!/usr/bin/env bash
# Build the 480x360 Y2 Rockbox UI simulator from this checkout, no sudo.
# SDL dev packages are unpacked into ~/work/y2-sim/deps.
set -euo pipefail
SRC="$(cd "$(dirname "$0")/../.." && pwd)"
WORK="$HOME/work/y2-sim"; DEPS="$WORK/deps"; BUILD="${SIM_BUILD:-$WORK/build}"
mkdir -p "$WORK"
if [ ! -x "$DEPS/usr/bin/sdl2-config" ]; then
  mkdir -p "$DEPS" "$WORK/debs"; cd "$WORK/debs"; rm -f ./*.deb
  apt-get download libsdl1.2-dev libsdl1.2debian libsdl2-2.0-0 libsdl2-classic libsdl2-dev \
    libdecor-0-0 libsamplerate0 libxss1 libpkgconf7 pkgconf pkgconf-bin zip
  for d in ./*.deb; do dpkg-deb -x "$d" "$DEPS"; done
  sed -i "s|^prefix=/usr$|prefix=$DEPS/usr|" "$DEPS/usr/bin/sdl-config" "$DEPS/usr/bin/sdl2-config"
fi
. "$(dirname "$0")/sim-env.sh"
mkdir -p "$BUILD"; cd "$BUILD"
[ -f Makefile ] || "$SRC/tools/configure" --target=android --lcdwidth=480 --lcdheight=360 --type=s
# GCC 14+ turns these old-C warnings into errors; the Android-only menu code
# they come from is never reached in the simulator.
grep -q "Wno-error=implicit-function-declaration" Makefile || \
  sed -i 's/^export GCCOPTS=/export GCCOPTS=-Wno-error=implicit-function-declaration -Wno-error=incompatible-pointer-types -Wno-error=int-conversion /' Makefile
make -j"$(nproc)" bin codecs ${SIM_EXTRA_TARGETS:-}
echo "built: $BUILD/rockboxui"; exit 0
echo "built: $BUILD/rockboxui"
