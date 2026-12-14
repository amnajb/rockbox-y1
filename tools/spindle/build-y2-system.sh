#!/usr/bin/env bash
# Build a Y2 Rockbox system.img (ANDROID partition) from this Rockbox tree,
# following the published V2.5 pipeline:
#
#   1. Rockbox Android build (00_tools/build_rockbox_y2_v29_*  ->  v84/v92/v99
#      -> p14 "v25darkrc1"):  configure target 201 (android) 480x360,
#      make apk with VERSION=-260728 and BUILDDATE 2026-07-28, JDK + SDK
#      build-tools 19.1.0 + platform android-19 + NDK r10e.
#   2. APK assembly: freshly compiled classes.dex/manifest/resources and
#      lib/armeabi/librockbox.so; every other lib/armeabi/*.so (codecs, from
#      the V65 "stable" APK) and libmisc.so (the accepted P12 resource ZIP) are
#      carried over unchanged.  Here they are taken from the Rockbox.apk inside
#      the released V2.5 system.img, which holds exactly those bytes.
#      Fixed ZIP timestamps, jarsigner SHA1withRSA, timestamp normalisation,
#      zipalign 4 (build-tools 19.1.0).
#   3. system.img (build_y2_beta_v25_stock_320_dark_default_rc1.py):
#      unsparse the base image, debugfs rm/write /app/Rockbox.apk and
#      /lib/librockbox.so, mode 0100644, security.selinux
#      u:object_r:system_file:s0, E2FSPROGS_FAKE_TIME=1787814000, e2fsck -fn,
#      re-sparse without FILL chunks (00_tools/y2_sparse_compat.py
#      --rewrite-no-fill equivalent).
#
# Build only.  Touches no device.
#
# Usage: build-y2-system.sh [ROCKBOX_TREE] [NAME]
#   ROCKBOX_TREE  default: the tree containing this script
#   NAME          default: spindle   (output: $Y2_BUILD_ROOT/NAME/)
# Inputs (env):
#   Y2_BUILD_ROOT  default ~/work/y2.5-build
#   Y2_RELEASE_ZIP default $Y2_BUILD_ROOT/release/rom_y2.zip  (V2.5 rom_y2.zip,
#                  sha256 bbdd139a...bee9a; gh release download v0.2.5-beta
#                  -R spycemagic/y2-rockbox -p rom_y2.zip)
#   Y2_SDK         SDK root holding build-tools/19.1.0 and platforms/android-19
#                  (default ~/work/deps/android-sdk; 32-bit aapt/zipalign are
#                  wrapped to run with i386 libs from ~/work/deps/i386)
#   Y2_BOOTANIM    optional bootanimation.zip for /system/media (480x360);
#                  unset keeps the release's SPYCE animation
#   ANDROID_NDK_PATH default ~/android/android-ndk-r10e
#   JAVA_HOME      default ~/work/deps/jdk8 if present, else ~/.local/opt/jdk17
#                  (JDK 8 + dx 19.1.0 reproduce the release classes.dex
#                  byte for byte; JDK 17 is untested for that)
#
# Control result (V2.5 tree 4fdd2b4222): librockbox.so, classes.dex, every
# codec .so and all resources are byte-identical to the release; only the
# META-INF signature differs.  Re-inserting the release's own APK with these
# debugfs steps reproduces the release raw image exactly, and y2_sparse.py
# re-sparses it to the release system.img byte for byte.
#
# One-time deps (no sudo): sdkmanager "build-tools;19.1.0" "platforms;android-19"
# into ~/work/deps/android-sdk (kept out of ~/android/sdk, whose rockbox
# builds pick the oldest build-tools); i386 libc6/libstdc++6/libgcc-s1/zlib1g
# .debs dpkg -x'd to ~/work/deps/i386 with aapt/zipalign wrappers calling its
# ld-linux.so.2; zip .deb in ~/work/deps/host; Temurin 8 in ~/work/deps/jdk8.
#   Y2_KEYSTORE    default $Y2_BUILD_ROOT/keys/debug.keystore (created if
#                  missing; the release's own debug key is not published, so
#                  the APK signature always differs from the release)
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
SRC="$(cd "${1:-$HERE/../..}" && pwd)"
NAME="${2:-spindle}"
ROOT="${Y2_BUILD_ROOT:-$HOME/work/y2.5-build}"
RELEASE_ZIP="${Y2_RELEASE_ZIP:-$ROOT/release/rom_y2.zip}"
RELEASE_SHA256=bbdd139a9a52f90570ef04dec4aeb143a361a1d28a90f7be6d37d44c554bee9a
export ANDROID_SDK_PATH="${Y2_SDK:-$HOME/work/deps/android-sdk}"
export ANDROID_NDK_PATH="${ANDROID_NDK_PATH:-$HOME/android/android-ndk-r10e}"
if [ -z "${JAVA_HOME:-}" ]; then
    if [ -x "$HOME/work/deps/jdk8/bin/javac" ]; then
        JAVA_HOME="$HOME/work/deps/jdk8"
    else
        JAVA_HOME="$HOME/.local/opt/jdk17"
    fi
fi
export JAVA_HOME
KEYSTORE="${Y2_KEYSTORE:-$ROOT/keys/debug.keystore}"
BT="$ANDROID_SDK_PATH/build-tools/19.1.0"
export PATH="$JAVA_HOME/bin:$HOME/work/deps/host/usr/bin:/usr/sbin:/usr/bin:/sbin:/bin:$BT"
export VERSION="-260728"
BUILDDATE='-DYEAR=2026 -DMONTH=07 -DDAY=28'
FS_TIMESTAMP=1787814000

W="$ROOT/$NAME"
STAGE="$W/src/rockbox-y1"
BUILD="$W/build"
OUT="$W/out"
RAW="$W/system.raw.img"
REL="$ROOT/release/extracted"

for t in "$BT/aapt" "$BT/zipalign" "$BT/dx" \
         "$ANDROID_SDK_PATH/platforms/android-19/android.jar" \
         "$ANDROID_NDK_PATH/ndk-build" "$JAVA_HOME/bin/javac" \
         "$RELEASE_ZIP"; do
    test -e "$t" || { echo "missing: $t" >&2; exit 2; }
done
command -v zip debugfs e2fsck >/dev/null

# ---- release reference: sparse + raw system.img, Rockbox.apk --------------
mkdir -p "$REL"
if ! test -s "$REL/system.raw.img"; then
    test "$(sha256sum "$RELEASE_ZIP" | cut -d' ' -f1)" = "$RELEASE_SHA256"
    unzip -o -q "$RELEASE_ZIP" system.img -d "$REL"
    python3 "$HERE/y2_sparse.py" unsparse "$REL/system.img" "$REL/system.raw.img"
fi
if ! test -s "$REL/Rockbox.apk"; then
    (cd "$REL" && debugfs -R "dump /app/Rockbox.apk Rockbox.apk" system.raw.img \
        && debugfs -R "dump /lib/librockbox.so librockbox.so" system.raw.img)
fi

# ---- 1. Rockbox Android build -------------------------------------------
rm -rf "$W"
mkdir -p "$STAGE" "$BUILD" "$OUT"
rsync -a --delete --exclude .git/ "$SRC/" "$STAGE/"
# Same build-time edits the V2.5 scripts apply to their staged copy.
sed -i 's/--system=windows-x86_64/--system=linux-x86_64/g' "$STAGE/tools/configure"
sed -i 's/-c \$^ \$(GCCOPTS)/-c $< $(GCCOPTS)/' "$STAGE/android/android.make"

if ! test -f "$KEYSTORE"; then
    mkdir -p "$(dirname "$KEYSTORE")"
    keytool -genkey -alias androiddebugkey -keystore "$KEYSTORE" \
        -storepass android -keypass android -validity 10000 \
        -sigalg SHA1withRSA -keyalg RSA -keysize 2048 \
        -dname "CN=Android Debug,O=Android,C=US"
fi

cd "$BUILD"
printf '201\n480\n360\n' | "$STAGE/tools/configure" >configure.log
make -j"$(nproc)" BUILDDATE="$BUILDDATE" KEYSTORE="$KEYSTORE" >make.log 2>&1 || {
    tail -40 make.log; exit 1; }
make BUILDDATE="$BUILDDATE" KEYSTORE="$KEYSTORE" apk >>make.log 2>&1 || {
    tail -40 make.log; exit 1; }

# ---- 2. APK assembly (V2.5 p14/v92/v84 member rules) ----------------------
python3 - rockbox.apk "$REL/Rockbox.apk" "$OUT/unsigned.apk" <<'PY'
import sys, zipfile
fresh, release, out = sys.argv[1:4]
with zipfile.ZipFile(release) as r:
    carried = {n: r.read(n) for n in r.namelist()
               if n.startswith("lib/armeabi/") and n.endswith(".so")
               and n != "lib/armeabi/librockbox.so"}
with zipfile.ZipFile(fresh) as s, zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as o:
    infos = {i.filename: i for i in s.infolist() if not i.filename.startswith("META-INF/")}
    missing = set(carried) - set(infos)
    if missing:
        raise SystemExit("release libs absent from fresh APK: %s" % sorted(missing))
    for name in sorted(infos):
        old = infos[name]
        data = carried.get(name, s.read(name))
        info = zipfile.ZipInfo(name, (2026, 8, 27, 8, 0, 0))
        info.compress_type = old.compress_type
        info.external_attr = old.external_attr
        info.internal_attr = old.internal_attr
        info.create_system = old.create_system
        o.writestr(info, data)
PY
jarsigner -keystore "$KEYSTORE" -storepass android -keypass android \
    -signedjar "$OUT/signed.apk" "$OUT/unsigned.apk" androiddebugkey \
    -sigalg SHA1withRSA -digestalg SHA1 >/dev/null
python3 - "$OUT/signed.apk" "$OUT/normalized.apk" <<'PY'
import sys, zipfile
src, out = sys.argv[1:3]
with zipfile.ZipFile(src) as s, zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as o:
    for old in s.infolist():
        info = zipfile.ZipInfo(old.filename, (2026, 8, 27, 8, 5, 0))
        info.compress_type = old.compress_type
        info.external_attr = old.external_attr
        info.internal_attr = old.internal_attr
        info.create_system = old.create_system
        o.writestr(info, s.read(old.filename))
PY
zipalign -f 4 "$OUT/normalized.apk" "$OUT/Rockbox.apk"
jarsigner -verify "$OUT/Rockbox.apk" >/dev/null
rm -f "$OUT/unsigned.apk" "$OUT/signed.apk" "$OUT/normalized.apk"
unzip -p "$OUT/Rockbox.apk" lib/armeabi/librockbox.so >"$OUT/librockbox.so"

# ---- 3. system.img ---------------------------------------------------------
cp "$REL/system.raw.img" "$RAW"
cd "$OUT"
printf 'u:object_r:system_file:s0\0' >system-file.selinux
export E2FSPROGS_FAKE_TIME=$FS_TIMESTAMP
PAIRS="/app/Rockbox.apk:Rockbox.apk /lib/librockbox.so:librockbox.so"
# Optional boot animation (tools/spindle/bootanim/make_bootanim.py); unset keeps SPYCE.
if [ -n "${Y2_BOOTANIM:-}" ]; then
    cp "$Y2_BOOTANIM" "$OUT/bootanimation.zip"
    PAIRS="$PAIRS /media/bootanimation.zip:bootanimation.zip"
fi
for pair in $PAIRS; do
    target=${pair%%:*}; file=${pair#*:}
    debugfs -w -R "rm $target" "$RAW" >/dev/null 2>&1
    debugfs -w -R "write $file $target" "$RAW" >/dev/null 2>&1
    debugfs -w -R "sif $target mode 0100644" "$RAW" >/dev/null 2>&1
    debugfs -w -R "ea_set -f system-file.selinux $target security.selinux" "$RAW" >/dev/null 2>&1
    debugfs -R "dump $target readback.tmp" "$RAW" >/dev/null 2>&1
    cmp -s readback.tmp "$file" || { echo "readback differs: $target" >&2; exit 1; }
    debugfs -R "ea_list $target" "$RAW" 2>/dev/null | grep -q system_file:s0
done
rm -f readback.tmp system-file.selinux
e2fsck -fn "$RAW" >e2fsck.txt 2>&1 || { rc=$?; [ $rc -le 1 ] || { cat e2fsck.txt; exit 1; }; }
python3 "$HERE/y2_sparse.py" sparse "$RAW" "$OUT/system.img"

# ---- report ----------------------------------------------------------------
python3 "$HERE/y2_sparse.py" diff "$REL/system.raw.img" "$RAW" >"$OUT/diff-vs-release.txt"
(cd "$OUT" && sha256sum system.img Rockbox.apk librockbox.so >SHA256SUMS.txt
 echo "$(sha256sum "$RAW" | cut -d' ' -f1)  system.raw.img" >>SHA256SUMS.txt)
cat "$OUT/SHA256SUMS.txt" "$OUT/diff-vs-release.txt"
rm -f "$RAW"
