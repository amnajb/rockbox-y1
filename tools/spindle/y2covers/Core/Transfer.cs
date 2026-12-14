namespace Y2Covers.Core;

public sealed record TransferOptions(string DestinationRoot, bool IsPlayer, bool EmbedInSongs, bool WriteCoverFiles);

public sealed record TransferResult(int Copied, int Embedded, int Failed, List<string> Errors);

/// <summary>Copies albums to the player (or a folder) with their covers.
/// The songs on the PC are never changed: covers go into the copies.</summary>
public static class Transfer
{
    /// <summary>Removable drives, the Y2 (a drive with a .rockbox folder) first.</summary>
    public static List<(string Root, string Label)> FindPlayers()
    {
        var list = new List<(string, string, bool)>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Removable || !d.IsReady) continue;
                bool y2 = Directory.Exists(Path.Combine(d.RootDirectory.FullName, ".rockbox"));
                var gb = d.TotalSize / 1e9;
                var label = $"{d.Name.TrimEnd('\\')}  {(y2 ? "Innioasis Y2 (Rockbox)" : d.VolumeLabel.Length > 0 ? d.VolumeLabel : "Removable drive")}  –  {d.AvailableFreeSpace / 1e9:0.0} GB free of {gb:0.0} GB";
                list.Add((d.RootDirectory.FullName, label, y2));
            }
            catch (Exception) { }
        }
        return list.OrderByDescending(x => x.Item3).Select(x => (x.Item1, x.Item2)).ToList();
    }

    public static string AlbumFolder(TransferOptions o, Album a)
    {
        var root = o.IsPlayer ? Path.Combine(o.DestinationRoot, "Music") : o.DestinationRoot;
        return Path.Combine(root, Library.SafeName(a.Artist, "Unknown Artist"), Library.SafeName(a.Title, "Unknown Album"));
    }

    public static long BytesNeeded(IEnumerable<Album> albums) =>
        albums.SelectMany(a => a.Tracks).Sum(t => { try { return new FileInfo(t.Path).Length; } catch { return 0L; } })
        + albums.Count() * 400_000L;

    public static TransferResult Run(IReadOnlyList<Album> albums, TransferOptions o,
        IProgress<(int done, int total, string what)> progress, CancellationToken ct)
    {
        TagLib.Id3v2.Tag.DefaultVersion = 3;          // ID3v2.3: read by Rockbox and the stock player
        TagLib.Id3v2.Tag.ForceDefaultVersion = true;

        int total = albums.Sum(a => a.Tracks.Count), done = 0, copied = 0, embedded = 0, failed = 0;
        var errors = new List<string>();
        foreach (var album in albums)
        {
            var dir = AlbumFolder(o, album);
            Directory.CreateDirectory(dir);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in album.Tracks)
            {
                ct.ThrowIfCancellationRequested();
                progress.Report((done, total, $"{album.Artist} – {album.Title}: {Path.GetFileName(t.Path)}"));
                var name = Path.GetFileName(t.Path);
                // Two songs with the same file name from different folders of one album.
                for (int n = 2; !usedNames.Add(name); n++)
                    name = $"{Path.GetFileNameWithoutExtension(t.Path)} ({n}){Path.GetExtension(t.Path)}";
                var dest = Path.Combine(dir, name);
                try
                {
                    if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
                    if (!string.Equals(Path.GetFullPath(dest), Path.GetFullPath(t.Path), StringComparison.OrdinalIgnoreCase))
                        File.Copy(t.Path, dest, true);
                    File.SetAttributes(dest, FileAttributes.Normal);
                    copied++;
                    if (o.EmbedInSongs && album.Cover != null && Embed(dest, album.Cover)) embedded++;
                }
                catch (Exception e) { failed++; errors.Add($"{t.Path}: {e.Message}"); }
                done++;
            }
            if (o.WriteCoverFiles && album.Cover != null)
            {
                try
                {
                    File.WriteAllBytes(Path.Combine(dir, "cover.jpg"), album.Cover);
                    foreach (var s in Images.SkinSizes)
                        Images.SaveBmp(album.Cover, s, Path.Combine(dir, $"cover.{s}x{s}.bmp"));
                }
                catch (Exception e) { errors.Add($"{dir}: cover files: {e.Message}"); }
            }
        }
        progress.Report((done, total, "Done"));
        return new TransferResult(copied, embedded, failed, errors);
    }

    /// <summary>Replaces the pictures in one song file with the cover. False if the format has no pictures.</summary>
    public static bool Embed(string path, byte[] jpeg)
    {
        try
        {
            using var f = TagLib.File.Create(path);
            var pic = new TagLib.Picture(new TagLib.ByteVector(jpeg))
            {
                Type = TagLib.PictureType.FrontCover,
                MimeType = "image/jpeg",
                Description = "Cover",
            };
            if (f is TagLib.Mpeg.AudioFile)
                f.GetTag(TagLib.TagTypes.Id3v2, true);   // make sure MP3s get an ID3v2 tag
            f.Tag.Pictures = new TagLib.IPicture[] { pic };
            f.Save();
            using var check = TagLib.File.Create(path);
            return check.Tag.Pictures.Length > 0;
        }
        catch (Exception) { return false; }
    }
}
