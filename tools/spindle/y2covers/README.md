# Y2 Covers

Windows program that adds album covers to music and copies it to the
Innioasis Y2 (or any folder).

- Add folders (several at once, subfolders included), pick songs, or drag
  them onto the window.
- For each album the cover comes from, in order: a picture already inside
  the songs, a picture beside them (cover/folder/front.jpg/png, else the
  largest), iTunes, then MusicBrainz / Cover Art Archive. Covers that don't
  match the artist are never used. "Use my own picture…" overrides.
- Sending copies each album to `<player>\Music\<Artist>\<Album>\` and
  - puts a 500x500 baseline JPEG inside each song (ID3v2.3 / FLAC / MP4 /
    Ogg pictures), read by Rockbox and the stock player;
  - writes `cover.jpg` plus `cover.240x240.bmp` and `cover.200x200.bmp`, the
    exact sizes the Spindle theme draws, so Rockbox shows them without
    decoding or resizing.
- Songs on the PC are never changed. Progressive JPEGs (which Rockbox can't
  show) are always re-encoded as baseline.

Build (WSL or Windows, .NET 10 SDK; runs on the .NET 10 desktop runtime):

    dotnet publish -c Release -o <dir>

Test modes: `Y2Covers.exe --cli --dest DIR [--player] [--offline] --report FILE paths…`
and `Y2Covers.exe --screenshot out.png paths…`.
