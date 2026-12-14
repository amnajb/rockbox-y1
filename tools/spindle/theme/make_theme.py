#!/usr/bin/env python3
"""Generate the Spindle theme for the 480x360 Innioasis Y2 Rockbox build.

Mirrors Spindle (amnajb/spindle-m308): a silver title bar with the play state
on the left and the battery on the right, an iPod-classic split main menu with
the album art on the right half, a blue gradient selector, and a Now Playing
screen with the cover on the left, the song on the right and a blue progress
bar with a diamond scrubber.

Usage: make_theme.py OUT_DIR
Writes OUT_DIR/.rockbox/{themes,wps,backdrops}. Fonts are converted separately
(see build_theme.sh) because they come from the Rockbox fonts/ directory.
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFont

W, H = 480, 360
BAR = 36             # title bar height
SPLIT = 240          # main menu: list on the left, art on the right
MAGENTA = (255, 0, 255)  # Rockbox transparency colour

# Spindle "Silver" palette (spindle/src/app/spindle/Theme.java)
BAR_TOP, BAR_BOTTOM = (0xF4, 0xF4, 0xF6), (0xC4, 0xC6, 0xCB)
BAR_LINE = (0x8C, 0x90, 0x98)
SEL_TOP, SEL_BOTTOM = (0x4A, 0x9B, 0xEA), (0x1E, 0x64, 0xC8)
BLUE = (0x2A, 0x7A, 0xE2)
TRACK = (0xDD, 0xDF, 0xE4)
GREY_TEXT = "8C9098"

FONT_BOLD = "21-Adobe-Helvetica-Bold.fnt"
FONT_REG = "21-Adobe-Helvetica.fnt"
FONT_SMALL = "18-Adobe-Helvetica.fnt"
FONT_BIG = "27-Adobe-Helvetica-Bold.fnt"
FONTS = [FONT_BOLD, FONT_REG, FONT_SMALL, FONT_BIG]


def hexc(rgb):
    return "%02X%02X%02X" % rgb


def vgrad(img, box, top, bottom):
    x0, y0, x1, y1 = box
    d = ImageDraw.Draw(img)
    h = max(1, y1 - y0 - 1)
    for y in range(y0, y1):
        t = (y - y0) / h
        c = tuple(round(a + (b - a) * t) for a, b in zip(top, bottom))
        d.line([(x0, y), (x1 - 1, y)], fill=c)


def ttf(size, bold=False):
    for p in (("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf" if bold
               else "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"),):
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def save(img, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.convert("RGB").save(path, format="BMP")


def backdrop_menu():
    """Backdrop for list screens: silver bar on top, white below."""
    img = Image.new("RGB", (W, H), (255, 255, 255))
    vgrad(img, (0, 0, W, BAR), BAR_TOP, BAR_BOTTOM)
    ImageDraw.Draw(img).line([(0, BAR - 1), (W, BAR - 1)], fill=BAR_LINE)
    return img


def playstate():
    """3 frames, 16x16 each, stacked: play, pause, stop (blue, like Spindle)."""
    img = Image.new("RGB", (16, 48), MAGENTA)
    d = ImageDraw.Draw(img)
    d.polygon([(3, 1), (14, 8), (3, 15)], fill=BLUE)                 # play
    d.rectangle([3, 17, 6, 30], fill=BLUE)                            # pause
    d.rectangle([10, 17, 13, 30], fill=BLUE)
    d.rectangle([3, 35, 12, 44], fill=BLUE)                           # stop
    return img


def battery(frames=6, w=30, h=16):
    """frames stacked: charging, then empty..full in frames-1 steps."""
    img = Image.new("RGB", (w, h * frames), MAGENTA)
    d = ImageDraw.Draw(img)
    for i in range(frames):
        y = i * h
        d.rounded_rectangle([0, y + 1, w - 4, y + h - 2], radius=3, outline=(40, 40, 40), width=2)
        d.rectangle([w - 3, y + 5, w - 1, y + h - 6], fill=(40, 40, 40))
        inner = (w - 4) - 6
        if i == 0:      # charging: full green with a bolt
            d.rectangle([3, y + 4, 3 + inner, y + h - 5], fill=(0x3C, 0xB8, 0x4A))
            d.polygon([(14, y + 3), (9, y + 9), (13, y + 9), (11, y + 13), (17, y + 7), (13, y + 7)],
                      fill=(255, 255, 255))
        else:
            level = (i - 1) / (frames - 2)
            fill = (0xE0, 0x3C, 0x31) if level < 0.25 else (0x3C, 0xB8, 0x4A)
            if level > 0:
                d.rectangle([3, y + 4, 3 + max(2, round(inner * level)), y + h - 5], fill=fill)
            elif level == 0:
                d.rectangle([3, y + 4, 5, y + h - 5], fill=fill)
    return img


def artless(w, h, title="Spindle"):
    """Shown on the right half of the main menu when nothing is playing."""
    img = Image.new("RGB", (w, h))
    vgrad(img, (0, 0, w, h), (0x5A, 0xA0, 0xE6), (0x1C, 0x4F, 0x9C))
    d = ImageDraw.Draw(img)
    # a big eighth note, Spindle-style
    cx, cy = w // 2, h // 2 - 18
    d.ellipse([cx - 34, cy + 22, cx - 4, cy + 46], fill=(255, 255, 255))
    d.ellipse([cx + 14, cy + 12, cx + 44, cy + 36], fill=(255, 255, 255))
    d.rectangle([cx - 8, cy - 36, cx - 4, cy + 34], fill=(255, 255, 255))
    d.rectangle([cx + 40, cy - 46, cx + 44, cy + 24], fill=(255, 255, 255))
    d.polygon([(cx - 8, cy - 36), (cx + 44, cy - 46), (cx + 44, cy - 32), (cx - 8, cy - 22)],
              fill=(255, 255, 255))
    f = ttf(26, bold=True)
    tw = d.textlength(title, font=f)
    d.text(((w - tw) / 2, cy + 64), title, font=f, fill=(255, 255, 255))
    return img


def nocover(size):
    img = Image.new("RGB", (size, size))
    vgrad(img, (0, 0, size, size), (0xE6, 0xE7, 0xEA), (0xB5, 0xB8, 0xBE))
    d = ImageDraw.Draw(img)
    cx, cy = size // 2, size // 2
    d.ellipse([cx - 50, cy - 50, cx + 50, cy + 50], outline=(0x8C, 0x90, 0x98), width=4)
    d.ellipse([cx - 10, cy - 10, cx + 10, cy + 10], fill=(0x8C, 0x90, 0x98))
    return img


PB_H, PB_PAD = 22, 5   # bar strip height and the transparent margin above/below the bar


def progress_fill(w, h=PB_H):
    """Blue fill, PB_PAD of transparent magenta above and below so the
    diamond scrubber (as tall as the strip) sits centred on the bar."""
    img = Image.new("RGB", (w, h), MAGENTA)
    vgrad(img, (0, PB_PAD, w, h - PB_PAD), (0x5C, 0xA8, 0xF0), (0x1E, 0x64, 0xC8))
    return img


def progress_track(w, h=PB_H):
    img = Image.new("RGB", (w, h), MAGENTA)
    vgrad(img, (0, PB_PAD, w, h - PB_PAD), (0xE8, 0xE9, 0xEC), (0xC9, 0xCC, 0xD2))
    return img


def diamond(s=PB_H):
    img = Image.new("RGB", (s, s), MAGENTA)
    d = ImageDraw.Draw(img)
    m = s // 2
    d.polygon([(m, 0), (s - 1, m), (m, s - 1), (0, m)], fill=(0x1A, 0x1A, 0x1A))
    return img


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", newline="\n") as f:
        f.write(text)


def status_bar_skin():
    """Title bar, the list viewport and the split-menu artwork."""
    art = W - SPLIT
    return f"""# Spindle status bar for the Innioasis Y2 (480x360)
# Mirrors Spindle: silver bar, play state left, title centred, battery right.
# On the main menu the list takes the left half and the album art the right.
%Vd(art)
%Fl(2,{FONT_BOLD})
%Fl(3,{FONT_SMALL})
%xl(P,playstate.bmp,0,0,3)
%xl(B,battery.bmp,0,0,6)
%xl(L,artless.bmp,0,0)
%Cl(0,0,{art},{art},c,c)

# list viewport: the list takes the left half, the artwork the right.
# (Rockbox here mis-renders labelled %Vi viewports, so the split is shown
# on every list rather than only on the main menu.)
%Vi(-,0,{BAR},{SPLIT - 1},{H - BAR},1)

# title bar: "Spindle" on the main menu, the list title elsewhere
%V(56,7,{W - 112},{BAR - 8},2)%Vf(000000)
%ac%?if(%cs,=,1)<Spindle|%Lt>
%V(14,10,16,16,-)
%?mp<%xd(Pc)|%xd(Pa)|%xd(Pb)|%xd(Pa)|%xd(Pa)>
%V({W - 44},10,30,16,-)
%?bc<%xd(Ba)|%?bl<%xd(Bf)|%xd(Bb)|%xd(Bc)|%xd(Bd)|%xd(Be)|%xd(Bf)>>

# artwork panel: the playing album, or Spindle's note when idle
%Vl(art,{SPLIT - 1},{BAR},1,{H - BAR},-)%Vb(8C9098)
%dr(0,0,1,{H - BAR},8C9098)
%Vl(art,{SPLIT},{BAR},{art},{art},-)
%?C<%Cd|%xd(L)>
%Vl(art,{SPLIT},{BAR + art},{art},{H - BAR - art},3)%Vb(E6E7EA)%Vf({GREY_TEXT})
%?C<%ac%s%?it<%it|%fn>|%acNothing playing>
%?C<%ac%s%?ia<%ia|>|>
"""


def wps_skin():
    """Now Playing: cover left, song right, Spindle progress bar under both."""
    cover = 200
    cx, cy = 24, BAR + 24
    tx = cx + cover + 24
    tw = W - tx - 20
    pb_y = H - 58
    return f"""# Spindle Now Playing for the Innioasis Y2 (480x360)
%wd
%X(np-backdrop.bmp)
%Fl(2,{FONT_BOLD})
%Fl(3,{FONT_REG})
%Fl(4,{FONT_SMALL})
%Fl(5,{FONT_BIG})
%xl(P,playstate.bmp,0,0,3)
%xl(B,battery.bmp,0,0,6)
%xl(N,nocover.bmp,0,0)
%xl(T,pb-track.bmp,0,0)
%xl(D,diamond.bmp,0,0)
%Cl(0,0,{cover},{cover},c,c)

# title bar
%V(56,7,{W - 112},{BAR - 8},2)%Vf(000000)
%acNow Playing
%V(14,10,16,16,-)
%?mp<%xd(Pc)|%xd(Pa)|%xd(Pb)|%xd(Pa)|%xd(Pa)>
%V({W - 44},10,30,16,-)
%?bc<%xd(Ba)|%?bl<%xd(Bf)|%xd(Bb)|%xd(Bc)|%xd(Bd)|%xd(Be)|%xd(Bf)>>

# cover
%V({cx},{cy},{cover},{cover},-)
%?C<%Cd|%xd(N)>

# song, Spindle order: position, title, artist, album
%V({tx},{cy},{tw},26,4)%Vf({GREY_TEXT})
%pp of %pe%?ps<  -  Shuffle|>
%V({tx},{cy + 40},{tw},34,5)%Vf(000000)
%s%?it<%it|%fn>
%V({tx},{cy + 82},{tw},28,3)%Vf(333333)
%s%?ia<%ia|%?d(1)<%d(1)|>>
%V({tx},{cy + 114},{tw},28,3)%Vf({GREY_TEXT})
%s%?id<%id|%?d(2)<%d(2)|>>
%V({tx},{cy + 160},{tw},24,4)%Vf({GREY_TEXT})
%?It<%sNext: %It|%?Fn<%sNext: %Fn|>>

# progress: blue fill, grey track, black diamond
%V(24,{pb_y},{W - 48},{PB_H},-)
%pb(0,0,{W - 48},{PB_H},pb-fill.bmp,backdrop,T,slider,D)
%V(24,{pb_y + PB_H + 2},{W - 48},24,4)%Vf({GREY_TEXT})
%al%pc%ar-%pr
"""


def theme_cfg():
    return f"""# Spindle for the Innioasis Y2: an iPod Classic look after Spindle (amnajb/spindle-m308)
wps: /.rockbox/wps/Spindle.wps
sbs: /.rockbox/wps/Spindle.sbs
fms: -
font: /.rockbox/fonts/{FONT_BOLD}
backdrop: /.rockbox/backdrops/Spindle.bmp
statusbar: top
scrollbar: right
scrollbar width: 6
show icons: off
iconset: -
viewers iconset: -
foreground color: 000000
background color: FFFFFF
selector type: bar (gradient)
line selector start color: {hexc(SEL_TOP)}
line selector end color: {hexc(SEL_BOTTOM)}
line selector text color: FFFFFF
list padding: 7
list separator height: 0
scroll speed: 15
scroll step: 2
root menu order: database,coverflow,playlists,shuffle_songs,wps,settings,files,system_menu
filetype colours: -
"""


def music_menu():
    """iPod-style Music menu for the database browser. Rockbox reads
    tagnavi_custom.config before its own menu, and the first %root_menu
    wins, so this becomes the top of Music while the full Rockbox
    database menu stays reachable under "More"."""
    return """#! rockbox/tagbrowser/2.0
# Spindle: iPod-style Music menu (generated by tools/spindle/theme/make_theme.py)
%menu_start "spindle_music" "Music"
"Artists"        -> albumartist -> album -> title = "fmt_title"
"Albums"         -> album -> title = "fmt_title"
"Songs"          -> title
"Genres"         -> genre -> albumartist -> album -> title = "fmt_title"
"Composers"      -> composer -> album -> title = "fmt_title"
"Recently Added" -> album ? entryage < "4" & commitid > "0" -> title = "fmt_title"
"Search"         ==> "search"
"More"           ==> "main"

# (the blank line above ends the menu; Rockbox reads entries until one)
%root_menu "spindle_music"
"""


def main():
    out = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else "out")
    rb = os.path.join(out, ".rockbox")
    res = os.path.join(rb, "wps", "Spindle")
    write(os.path.join(rb, "themes", "Spindle.cfg"), theme_cfg())
    write(os.path.join(rb, "wps", "Spindle.sbs"), status_bar_skin())
    write(os.path.join(rb, "wps", "Spindle.wps"), wps_skin())
    write(os.path.join(rb, "tagnavi_custom.config"), music_menu())
    save(backdrop_menu(), os.path.join(rb, "backdrops", "Spindle.bmp"))
    save(backdrop_menu(), os.path.join(res, "np-backdrop.bmp"))
    save(playstate(), os.path.join(res, "playstate.bmp"))
    save(battery(), os.path.join(res, "battery.bmp"))
    save(artless(W - SPLIT, W - SPLIT), os.path.join(res, "artless.bmp"))
    save(nocover(200), os.path.join(res, "nocover.bmp"))
    save(progress_fill(W - 48), os.path.join(res, "pb-fill.bmp"))
    save(progress_track(W - 48), os.path.join(res, "pb-track.bmp"))
    save(diamond(), os.path.join(res, "diamond.bmp"))
    print("\n".join(FONTS))


if __name__ == "__main__":
    main()
