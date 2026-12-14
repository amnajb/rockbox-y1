using System.Text;
using System.Text.RegularExpressions;

namespace Y2Covers.Core;

public enum CoverSource { None, Embedded, FolderImage, ITunes, MusicBrainz, Chosen }

public sealed class Track
{
    public required string Path { get; init; }
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string AlbumArtist { get; set; } = "";
    public string Album { get; set; } = "";
    public bool HasEmbeddedCover { get; set; }
}

public sealed class Album
{
    public required string Key { get; init; }
    public string Artist { get; set; } = "";
    public string Title { get; set; } = "";
    public List<Track> Tracks { get; } = new();
    public HashSet<string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Square, baseline-ready cover (500x500 JPEG bytes) or null.</summary>
    public byte[]? Cover { get; set; }
    public CoverSource Source { get; set; }
    public string Status { get; set; } = "Waiting";

    public string SourceText => Source switch
    {
        CoverSource.Embedded => "In the songs",
        CoverSource.FolderImage => "Image in folder",
        CoverSource.ITunes => "Found online (iTunes)",
        CoverSource.MusicBrainz => "Found online (MusicBrainz)",
        CoverSource.Chosen => "Chosen by you",
        _ => "Missing",
    };
}

public static class Library
{
    public static readonly string[] AudioExtensions =
        { ".mp3", ".flac", ".m4a", ".mp4", ".aac", ".ogg", ".oga", ".opus", ".wma", ".wav", ".ape", ".wv", ".aiff", ".aif" };

    public static bool IsAudio(string path) =>
        AudioExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Expands dropped or chosen paths (files and folders) into audio files.</summary>
    public static IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(IsAudio).ToList(); }
                catch (Exception) { continue; }
                foreach (var f in files) yield return f;
            }
            else if (File.Exists(p) && IsAudio(p))
                yield return p;
        }
    }

    public static Track ReadTrack(string path)
    {
        var t = new Track { Path = path };
        try
        {
            using var f = TagLib.File.Create(path);
            var tag = f.Tag;
            t.Title = tag.Title ?? "";
            t.Artist = tag.FirstPerformer ?? "";
            t.AlbumArtist = tag.FirstAlbumArtist ?? "";
            t.Album = tag.Album ?? "";
            t.HasEmbeddedCover = tag.Pictures?.Length > 0;
        }
        catch (Exception) { /* unreadable tags: fall back to folder names below */ }

        // Untagged files: Music\Artist\Album\song.mp3 layout is the usual convention.
        var dir = System.IO.Path.GetDirectoryName(path) ?? "";
        if (string.IsNullOrWhiteSpace(t.Album))
            t.Album = System.IO.Path.GetFileName(dir);
        if (string.IsNullOrWhiteSpace(t.Artist) && string.IsNullOrWhiteSpace(t.AlbumArtist))
            t.Artist = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(dir) ?? "");
        if (string.IsNullOrWhiteSpace(t.Title))
            t.Title = System.IO.Path.GetFileNameWithoutExtension(path);
        return t;
    }

    public static string AlbumKey(Track t)
    {
        var artist = string.IsNullOrWhiteSpace(t.AlbumArtist) ? t.Artist : t.AlbumArtist;
        return Normalize(artist) + "\u0001" + Normalize(t.Album);
    }

    /// <summary>Groups tracks into albums, adding to an existing list (so you can add more files later).</summary>
    public static List<Album> AddTracks(List<Album> albums, IEnumerable<Track> tracks)
    {
        var byKey = albums.ToDictionary(a => a.Key);
        var known = new HashSet<string>(albums.SelectMany(a => a.Tracks).Select(t => t.Path), StringComparer.OrdinalIgnoreCase);
        foreach (var t in tracks)
        {
            if (!known.Add(t.Path)) continue;
            var key = AlbumKey(t);
            if (!byKey.TryGetValue(key, out var a))
            {
                a = new Album
                {
                    Key = key,
                    Artist = string.IsNullOrWhiteSpace(t.AlbumArtist) ? t.Artist : t.AlbumArtist,
                    Title = t.Album,
                };
                byKey[key] = a;
                albums.Add(a);
            }
            a.Tracks.Add(t);
            a.Folders.Add(System.IO.Path.GetDirectoryName(t.Path) ?? "");
        }
        return albums;
    }

    /// <summary>Lowercase, accents removed, punctuation and edition notes dropped: for matching.</summary>
    public static string Normalize(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = s.ToLowerInvariant();
        s = Regex.Replace(s, @"[\(\[][^\)\]]*(remaster|edition|deluxe|version|expanded|anniversary|bonus|mono|stereo)[^\)\]]*[\)\]]", "");
        var sb = new StringBuilder();
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        s = sb.ToString().Trim();
        if (s.StartsWith("the ")) s = s[4..];
        return s.Replace(" and ", " ").Replace("&", "");
    }

    public static string SafeName(string s, string fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) s = fallback;
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        s = s.Trim().TrimEnd('.');
        if (s.Length > 80) s = s[..80].TrimEnd();
        return s.Length == 0 ? fallback : s;
    }
}
