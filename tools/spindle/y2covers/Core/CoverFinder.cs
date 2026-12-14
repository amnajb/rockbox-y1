using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Y2Covers.Core;

/// <summary>Finds a cover for an album: in the songs, beside the songs, then online.</summary>
public sealed class CoverFinder : IDisposable
{
    static readonly string[] PreferredNames = { "cover", "folder", "front", "albumart", "album", "albumartlarge" };
    static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };

    readonly HttpClient http;
    DateTime lastMusicBrainz = DateTime.MinValue;

    public bool UseOnline { get; set; } = true;

    public CoverFinder()
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        // Generic client name: MusicBrainz asks automated clients to identify themselves.
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Y2Covers", "1.0"));
    }

    public void Dispose() => http.Dispose();

    public async Task Find(Album album, CancellationToken ct)
    {
        if (album.Source == CoverSource.Chosen && album.Cover != null) return;

        if (FromSongs(album) is { } embedded) { Set(album, embedded, CoverSource.Embedded); return; }
        if (FromFolder(album) is { } folder) { Set(album, folder, CoverSource.FolderImage); return; }
        if (UseOnline)
        {
            try
            {
                if (await FromITunes(album, ct) is { } it) { Set(album, it, CoverSource.ITunes); return; }
                if (await FromMusicBrainz(album, ct) is { } mb) { Set(album, mb, CoverSource.MusicBrainz); return; }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { /* offline or service error: report missing */ }
        }
        album.Cover = null;
        album.Source = CoverSource.None;
    }

    static void Set(Album a, byte[] jpeg, CoverSource s) { a.Cover = jpeg; a.Source = s; }

    static byte[]? FromSongs(Album album)
    {
        foreach (var t in album.Tracks.Where(t => t.HasEmbeddedCover))
        {
            try
            {
                using var f = TagLib.File.Create(t.Path);
                var pics = f.Tag.Pictures;
                var pic = pics.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? pics.FirstOrDefault();
                if (pic != null && Images.Prepare(pic.Data.Data) is { } jpeg) return jpeg;
            }
            catch (Exception) { }
        }
        return null;
    }

    static byte[]? FromFolder(Album album)
    {
        foreach (var dir in album.Folders)
        {
            List<string> images;
            try
            {
                images = Directory.EnumerateFiles(dir)
                    .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .ToList();
            }
            catch (Exception) { continue; }
            if (images.Count == 0) continue;

            // Named covers first (cover.jpg, folder.jpg, front.png...), then the largest picture.
            var ordered = images
                .OrderBy(f =>
                {
                    var n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    int i = Array.FindIndex(PreferredNames, p => n == p || n.StartsWith(p));
                    return i < 0 ? PreferredNames.Length : i;
                })
                .ThenByDescending(f => new FileInfo(f).Length);
            foreach (var f in ordered)
            {
                var n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (n.Contains("back") || n.StartsWith("cd") || n.StartsWith("disc") || n.Contains("inlay")) continue;
                try { if (Images.Prepare(File.ReadAllBytes(f)) is { } jpeg) return jpeg; }
                catch (Exception) { }
            }
        }
        return null;
    }

    async Task<byte[]?> FromITunes(Album album, CancellationToken ct)
    {
        var term = Uri.EscapeDataString($"{album.Artist} {album.Title}".Trim());
        if (term.Length == 0) return null;
        var url = $"https://itunes.apple.com/search?media=music&entity=album&limit=15&term={term}";
        using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct));
        string? best = null; double bestScore = 0;
        foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
        {
            var name = r.TryGetProperty("collectionName", out var c) ? c.GetString() ?? "" : "";
            var artist = r.TryGetProperty("artistName", out var a) ? a.GetString() ?? "" : "";
            var art = r.TryGetProperty("artworkUrl100", out var u) ? u.GetString() : null;
            if (art == null) continue;
            double s = Match(album, name, artist);
            if (s > bestScore) { bestScore = s; best = art; }
        }
        if (best == null || bestScore < 0.6) return null;
        var big = best.Replace("100x100bb", "600x600bb");
        return Images.Prepare(await http.GetByteArrayAsync(big, ct));
    }

    async Task<byte[]?> FromMusicBrainz(Album album, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(album.Title)) return null;
        // MusicBrainz allows one request a second.
        var wait = lastMusicBrainz.AddSeconds(1.1) - DateTime.UtcNow;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
        lastMusicBrainz = DateTime.UtcNow;

        static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        var query = "releasegroup:" + Q(album.Title);
        if (!string.IsNullOrWhiteSpace(album.Artist)) query += " AND artist:" + Q(album.Artist);
        var url = "https://musicbrainz.org/ws/2/release-group/?fmt=json&limit=8&query=" + Uri.EscapeDataString(query);
        using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct));
        var candidates = new List<(string id, double score)>();
        foreach (var g in doc.RootElement.GetProperty("release-groups").EnumerateArray())
        {
            var title = g.GetProperty("title").GetString() ?? "";
            var artist = "";
            if (g.TryGetProperty("artist-credit", out var ac) && ac.GetArrayLength() > 0)
                artist = string.Concat(ac.EnumerateArray().Select(x =>
                    (x.TryGetProperty("name", out var n) ? n.GetString() : "") +
                    (x.TryGetProperty("joinphrase", out var j) ? j.GetString() : "")));
            double s = Match(album, title, artist);
            if (s >= 0.6) candidates.Add((g.GetProperty("id").GetString()!, s));
        }
        foreach (var (id, _) in candidates.OrderByDescending(c => c.score).Take(3))
        {
            using var resp = await http.GetAsync($"https://coverartarchive.org/release-group/{id}/front-500", ct);
            if (!resp.IsSuccessStatusCode) continue;
            if (Images.Prepare(await resp.Content.ReadAsByteArrayAsync(ct)) is { } jpeg) return jpeg;
        }
        return null;
    }

    /// <summary>0..1: how well a found album matches ours. Album title counts most.</summary>
    public static double Match(Album album, string title, string artist)
    {
        double t = Similar(Library.Normalize(album.Title), Library.Normalize(title));
        if (string.IsNullOrWhiteSpace(album.Artist)) return t * 0.9;
        double a = Similar(Library.Normalize(album.Artist), Library.Normalize(artist));
        if (a < 0.5) return 0;            // never take another artist's cover
        return t * 0.7 + a * 0.3;
    }

    static double Similar(string x, string y)
    {
        if (x.Length == 0 || y.Length == 0) return 0;
        if (x == y) return 1;
        if (x.Contains(y) || y.Contains(x)) return 0.85;
        var a = x.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var b = y.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        int common = a.Intersect(b).Count();
        return (double)common / a.Union(b).Count();
    }
}
