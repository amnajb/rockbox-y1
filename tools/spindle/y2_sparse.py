#!/usr/bin/env python3
"""Android sparse image helpers for the Y2 system.img (no host img2simg needed).

  unsparse SPARSE RAW   expand an Android sparse image
  sparse RAW SPARSE     img2simg (libsparse read_normal) followed by the V2.5
                        y2_sparse_compat.py --rewrite-no-fill pass: zero FILL
                        blocks become DONT_CARE, non-zero FILL blocks RAW
  diff RAW_A RAW_B      list files whose blocks differ between two ext4 images
"""

import subprocess
import struct
import sys

MAGIC = 0xED26FF3A
RAW, FILL, DONT_CARE, CRC32 = 0xCAC1, 0xCAC2, 0xCAC3, 0xCAC4
BLK = 4096


def unsparse(src, dst):
    with open(src, "rb") as f, open(dst, "wb") as o:
        magic, _, _, fhs, chs, blk, total, chunks, _ = struct.unpack("<IHHHHIIII", f.read(28))
        if magic != MAGIC:
            raise SystemExit("not sparse")
        f.read(fhs - 28)
        for _ in range(chunks):
            ctype, _, csz, tsz = struct.unpack("<HHII", f.read(12))
            f.read(chs - 12)
            n = csz * blk
            if ctype == RAW:
                while n:
                    d = f.read(min(n, 1 << 20))
                    o.write(d)
                    n -= len(d)
            elif ctype == FILL:
                pat = f.read(4)
                o.write(pat * (n // 4))
            elif ctype == DONT_CARE:
                o.write(b"\0" * n)
            elif ctype == CRC32:
                f.read(tsz - chs)
        o.truncate(total * blk)


def sparse(src, dst):
    # Classify every block the way libsparse sparse_file_read_normal does:
    # a block whose 32-bit words are all equal is a FILL block.  Adjacent
    # blocks of the same kind merge into one chunk (FILL only with the same
    # value).  The no-FILL rewrite then turns zero FILL into DONT_CARE and
    # non-zero FILL into RAW, keeping the original chunk boundaries.
    runs = []  # [kind, value, start, count]
    with open(src, "rb") as f:
        size = f.seek(0, 2)
        if size % BLK:
            raise SystemExit("raw size not block aligned")
        f.seek(0)
        blk = 0
        while True:
            buf = f.read(BLK * 256)
            if not buf:
                break
            for off in range(0, len(buf), BLK):
                b = buf[off:off + BLK]
                w = b[:4]
                if b == w * (BLK // 4):
                    kind, val = FILL, w
                else:
                    kind, val = RAW, None
                if runs and runs[-1][0] == kind and runs[-1][1] == val:
                    runs[-1][3] += 1
                else:
                    runs.append([kind, val, blk, 1])
                blk += 1
    total = size // BLK
    with open(src, "rb") as f, open(dst, "wb") as o:
        o.write(struct.pack("<IHHHHIIII", MAGIC, 1, 0, 28, 12, BLK, total, len(runs), 0))
        for kind, val, start, count in runs:
            if kind == FILL and val == b"\0\0\0\0":
                o.write(struct.pack("<HHII", DONT_CARE, 0, count, 12))
                continue
            o.write(struct.pack("<HHII", RAW, 0, count, 12 + count * BLK))
            if kind == FILL:
                o.write(val * (count * BLK // 4))
            else:
                f.seek(start * BLK)
                n = count * BLK
                while n:
                    d = f.read(min(n, 1 << 20))
                    o.write(d)
                    n -= len(d)


def debugfs(img, req):
    return subprocess.run(["debugfs", "-R", req, img], capture_output=True, text=True).stdout


def diff(a, b):
    changed = []
    with open(a, "rb") as fa, open(b, "rb") as fb:
        blk = 0
        while True:
            x = fa.read(BLK * 256)
            y = fb.read(BLK * 256)
            if not x and not y:
                break
            for off in range(0, max(len(x), len(y)), BLK):
                if x[off:off + BLK] != y[off:off + BLK]:
                    changed.append(blk + off // BLK)
            blk += 256
    print("changed 4K blocks: %d" % len(changed))
    inodes = {}
    for img in (a, b):
        for i in range(0, len(changed), 500):
            out = debugfs(img, "icheck " + " ".join(map(str, changed[i:i + 500])))
            for line in out.splitlines()[1:]:
                parts = line.split()
                if len(parts) >= 2 and parts[1].isdigit():
                    inodes.setdefault(int(parts[1]), set()).add(img)
    names = {}
    if inodes:
        for img in (a, b):
            out = debugfs(img, "ncheck " + " ".join(map(str, sorted(inodes))))
            for line in out.splitlines()[1:]:
                parts = line.split(None, 1)
                if len(parts) == 2 and parts[0].isdigit():
                    names.setdefault(int(parts[0]), set()).add(parts[1])
    print("files with changed data blocks (inode: path):")
    for ino in sorted(inodes):
        print("  %d: %s" % (ino, ", ".join(sorted(names.get(ino, {"<no name>"})))))
    print("(remaining changed blocks are filesystem metadata: inode tables, "
          "bitmaps, group descriptors, directory blocks)")
    # File-level content comparison of the whole tree.
    fa = listing(a)
    fb = listing(b)
    print("tree comparison (path, A sha/mode -> B sha/mode):")
    for p in sorted(set(fa) | set(fb)):
        if fa.get(p) != fb.get(p):
            print("  %s: %s -> %s" % (p, fa.get(p), fb.get(p)))


def listing(img):
    """path -> (mode, uid, gid, size, sha256) for every inode via debugfs."""
    import hashlib
    import os
    import tempfile
    out = {}
    tmp = tempfile.mkdtemp()
    try:
        subprocess.run(["debugfs", "-R", "rdump / " + tmp, img],
                       capture_output=True)
        for root, dirs, files in os.walk(tmp):
            for n in dirs + files:
                p = os.path.join(root, n)
                rel = "/" + os.path.relpath(p, tmp)
                if os.path.islink(p):
                    out[rel] = ("link", os.readlink(p))
                elif os.path.isfile(p):
                    h = hashlib.sha256(open(p, "rb").read()).hexdigest()[:16]
                    out[rel] = ("file", os.path.getsize(p), h)
    finally:
        subprocess.run(["rm", "-rf", tmp])
    return out


if __name__ == "__main__":
    cmd = sys.argv[1]
    {"unsparse": unsparse, "sparse": sparse, "diff": diff}[cmd](*sys.argv[2:])
