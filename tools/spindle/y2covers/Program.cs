using Y2Covers.Core;

namespace Y2Covers;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length > 0 && args[0] == "--cli") return Cli(args.Skip(1).ToList());
        if (args.Length > 1 && args[0] == "--screenshot") return Screenshot(args[1], args.Skip(2).ToList());
        var form = new MainForm();
        if (args.Length > 0)                       // dropped onto the exe / "Open with"
            form.Shown += async (_, _) => await form.AddPaths(args);
        Application.Run(form);
        return 0;
    }

    /// <summary>Test mode: --cli --dest DIR [--player] [--offline] --report FILE paths...</summary>
    static int Cli(List<string> a)
    {
        string? dest = null, report = null; bool player = false, offline = false;
        var paths = new List<string>();
        for (int i = 0; i < a.Count; i++)
        {
            switch (a[i])
            {
                case "--dest": dest = a[++i]; break;
                case "--report": report = a[++i]; break;
                case "--player": player = true; break;
                case "--offline": offline = true; break;
                default: paths.Add(a[i]); break;
            }
        }
        var lines = new List<string>();
        var albums = Library.AddTracks(new List<Album>(), Library.ExpandPaths(paths).Select(Library.ReadTrack));
        using var finder = new CoverFinder { UseOnline = !offline };
        foreach (var al in albums)
        {
            finder.Find(al, CancellationToken.None).GetAwaiter().GetResult();
            lines.Add($"ALBUM\t{al.Artist}\t{al.Title}\t{al.Tracks.Count}\t{al.Source}\t{al.Cover?.Length ?? 0}");
        }
        if (dest != null)
        {
            var r = Transfer.Run(albums, new TransferOptions(dest, player, true, true),
                new Progress<(int, int, string)>(), CancellationToken.None);
            lines.Add($"RESULT\tcopied={r.Copied}\tembedded={r.Embedded}\tfailed={r.Failed}");
            lines.AddRange(r.Errors.Select(e => "ERROR\t" + e));
        }
        if (report != null) File.WriteAllLines(report, lines);
        return 0;
    }

    /// <summary>Test mode: renders the window with music loaded into a PNG.</summary>
    static int Screenshot(string png, List<string> paths)
    {
        var form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        form.Shown += async (_, _) =>
        {
            await form.AddPaths(paths);
            await Task.Delay(500);
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            form.Close();
        };
        Application.Run(form);
        return 0;
    }
}
