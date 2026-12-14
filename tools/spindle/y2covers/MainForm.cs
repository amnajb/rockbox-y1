using System.Drawing.Drawing2D;
using Y2Covers.Core;

namespace Y2Covers;

public sealed class MainForm : Form
{
    static readonly Color Blue = Color.FromArgb(0x1E, 0x64, 0xC8);
    static readonly Color LightBlue = Color.FromArgb(0x4A, 0x9B, 0xEA);
    static readonly Color Grey = Color.FromArgb(0x6B, 0x6E, 0x75);

    readonly List<Album> albums = new();
    readonly CoverFinder finder = new();
    readonly ListView list = new();
    readonly ImageList thumbs = new() { ImageSize = new Size(48, 48), ColorDepth = ColorDepth.Depth24Bit };
    readonly PictureBox preview = new();
    readonly Label previewTitle = new(), previewArtist = new(), previewSource = new();
    readonly Button chooseImage = new(), searchAgain = new(), send = new(), addFolder = new(), addFiles = new(), remove = new(), clear = new();
    readonly ComboBox destination = new();
    readonly CheckBox embed = new(), coverFiles = new(), online = new();
    readonly ProgressBar progress = new();
    readonly Label status = new(), dropHint = new();
    readonly SemaphoreSlim findLock = new(1, 1);
    CancellationTokenSource? sendCancel;
    string? otherFolder;
    bool busy;

    public Task? Searching { get; private set; }

    public MainForm()
    {
        Text = "Y2 Covers – album art for the Innioasis Y2";
        Font = new Font("Segoe UI", 9.75f);
        ClientSize = new Size(1040, 680);
        MinimumSize = new Size(860, 560);
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        Icon = MakeIcon();

        // --- header -------------------------------------------------------------
        var header = new Panel { Dock = DockStyle.Top, Height = 64 };
        header.Paint += (_, e) =>
        {
            using var b = new LinearGradientBrush(header.ClientRectangle, Color.FromArgb(0xF4, 0xF5, 0xF7), Color.FromArgb(0xD9, 0xDB, 0xE0), 90f);
            e.Graphics.FillRectangle(b, header.ClientRectangle);
            e.Graphics.DrawLine(Pens.Silver, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        var title = new Label { Text = "Y2 Covers", Font = new Font("Segoe UI Semibold", 15f), AutoSize = true, Location = new Point(16, 8), BackColor = Color.Transparent };
        var subtitle = new Label { Text = "Add music, check the covers, send it to your player.", ForeColor = Grey, AutoSize = true, Location = new Point(18, 38), BackColor = Color.Transparent };
        header.Controls.AddRange(new Control[] { title, subtitle });

        // --- toolbar ------------------------------------------------------------
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(12, 8, 12, 4), WrapContents = false };
        Style(addFolder, "Add folders…", true); addFolder.Click += (_, _) => PickFolders();
        Style(addFiles, "Add songs…", true); addFiles.Click += (_, _) => PickFiles();
        Style(remove, "Remove", false); remove.Click += (_, _) => RemoveSelected();
        Style(clear, "Clear all", false); clear.Click += (_, _) => { albums.Clear(); RefreshList(); };
        dropHint.Text = "…or drag folders and songs anywhere onto this window";
        dropHint.ForeColor = Grey; dropHint.AutoSize = true; dropHint.Margin = new Padding(12, 9, 0, 0);
        toolbar.Controls.AddRange(new Control[] { addFolder, addFiles, remove, clear, dropHint });

        // --- album list ---------------------------------------------------------
        list.View = View.Details;
        list.FullRowSelect = true;
        list.HideSelection = false;
        list.BorderStyle = BorderStyle.None;
        list.SmallImageList = thumbs;
        list.Dock = DockStyle.Fill;
        list.Columns.Add("Album", 300);
        list.Columns.Add("Artist", 200);
        list.Columns.Add("Songs", 60, HorizontalAlignment.Right);
        list.Columns.Add("Cover", 190);
        list.SelectedIndexChanged += (_, _) => ShowSelected();
        list.AllowDrop = true;

        // --- preview side -------------------------------------------------------
        var side = new Panel { Dock = DockStyle.Right, Width = 300, Padding = new Padding(16), BackColor = Color.FromArgb(0xF7, 0xF8, 0xFA) };
        preview.Size = new Size(228, 228);
        preview.Location = new Point(36, 14);
        preview.SizeMode = PictureBoxSizeMode.Zoom;
        preview.BackColor = Color.FromArgb(0x22, 0x22, 0x24);
        previewTitle.Location = new Point(16, 250); previewTitle.Size = new Size(268, 24);
        previewTitle.Font = new Font("Segoe UI Semibold", 11f); previewTitle.AutoEllipsis = true;
        previewArtist.Location = new Point(16, 274); previewArtist.Size = new Size(268, 22);
        previewArtist.ForeColor = Grey; previewArtist.AutoEllipsis = true;
        previewSource.Location = new Point(16, 296); previewSource.Size = new Size(268, 22);
        previewSource.ForeColor = Blue;
        Style(chooseImage, "Use my own picture…", false); chooseImage.Location = new Point(16, 324); chooseImage.Width = 268;
        chooseImage.Click += (_, _) => ChooseImage();
        Style(searchAgain, "Look again (online)", false); searchAgain.Location = new Point(16, 362); searchAgain.Width = 268;
        searchAgain.Click += async (_, _) => await FindCovers(SelectedAlbums().ToList(), force: true);
        side.Controls.AddRange(new Control[] { preview, previewTitle, previewArtist, previewSource, chooseImage, searchAgain });

        // --- bottom: destination and send ---------------------------------------
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 150, Padding = new Padding(16, 10, 16, 10) };
        bottom.Paint += (_, e) => e.Graphics.DrawLine(Pens.Gainsboro, 0, 0, bottom.Width, 0);
        var sendTo = new Label { Text = "Send to:", AutoSize = true, Location = new Point(16, 16) };
        destination.DropDownStyle = ComboBoxStyle.DropDownList;
        destination.Location = new Point(84, 12); destination.Width = 430;
        var refresh = new Button(); Style(refresh, "Refresh", false); refresh.Location = new Point(522, 10); refresh.Width = 84;
        refresh.Click += (_, _) => LoadDestinations();
        var other = new Button(); Style(other, "Other folder…", false); other.Location = new Point(612, 10); other.Width = 120;
        other.Click += (_, _) => PickOtherFolder();
        embed.Text = "Put the cover inside each song (Rockbox and the stock player)"; embed.Checked = true; embed.AutoSize = true; embed.Location = new Point(16, 46);
        coverFiles.Text = "Add ready-sized cover files (faster on the Y2)"; coverFiles.Checked = true; coverFiles.AutoSize = true; coverFiles.Location = new Point(16, 70);
        online.Text = "Look up missing covers online"; online.Checked = true; online.AutoSize = true; online.Location = new Point(440, 46);
        online.CheckedChanged += (_, _) => finder.UseOnline = online.Checked;
        progress.Location = new Point(16, 124); progress.Size = new Size(716, 12);
        status.Location = new Point(16, 98); status.Size = new Size(716, 22); status.ForeColor = Grey; status.AutoEllipsis = true;
        Style(send, "Send to Y2", true);
        send.Size = new Size(190, 48);
        send.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        send.Font = new Font("Segoe UI Semibold", 11.5f);
        send.Click += async (_, _) => await SendOrCancel();
        bottom.Controls.AddRange(new Control[] { sendTo, destination, refresh, other, embed, coverFiles, online, progress, status, send });
        bottom.Resize += (_, _) =>
        {
            send.Location = new Point(bottom.Width - send.Width - 16, 40);
            progress.Width = Math.Max(200, send.Left - 32);
            status.Width = Math.Max(200, send.Left - 32);
        };

        Controls.Add(list);
        Controls.Add(side);
        Controls.Add(bottom);
        Controls.Add(toolbar);
        Controls.Add(header);

        DragEnter += OnDragEnter; DragDrop += OnDragDrop;
        list.DragEnter += OnDragEnter; list.DragDrop += OnDragDrop;

        LoadDestinations();
        RefreshList();
        UpdateButtons();
    }

    // ---------------------------------------------------------------- styling
    static void Style(Button b, string text, bool primary)
    {
        b.Text = text;
        b.AutoSize = false;
        b.Height = 32;
        b.Width = TextRenderer.MeasureText(text, new Font("Segoe UI", 9.75f)).Width + 28;
        b.FlatStyle = FlatStyle.Flat;
        b.Cursor = Cursors.Hand;
        b.Margin = new Padding(0, 0, 8, 0);
        if (primary)
        {
            b.BackColor = Blue; b.ForeColor = Color.White;
            b.FlatAppearance.BorderColor = Blue;
            b.FlatAppearance.MouseOverBackColor = LightBlue;
        }
        else
        {
            b.BackColor = Color.White; b.ForeColor = Color.Black;
            b.FlatAppearance.BorderColor = Color.Silver;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(0xEE, 0xF4, 0xFC);
        }
    }

    static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var b = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), LightBlue, Blue, 90f);
            g.FillRectangle(b, 2, 2, 28, 28);
            using var f = new Font("Segoe UI Symbol", 15f, FontStyle.Bold);
            TextRenderer.DrawText(g, "♫", f, new Rectangle(0, 0, 32, 32), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    // ---------------------------------------------------------------- adding music
    void OnDragEnter(object? s, DragEventArgs e) =>
        e.Effect = !busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;

    async void OnDragDrop(object? s, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) await AddPaths(paths);
    }

    async void PickFolders()
    {
        using var d = new FolderBrowserDialog
        {
            Description = "Choose one or more music folders (subfolders are included)",
            UseDescriptionForTitle = true,
            Multiselect = true,
        };
        if (d.ShowDialog(this) == DialogResult.OK) await AddPaths(d.SelectedPaths);
    }

    async void PickFiles()
    {
        using var d = new OpenFileDialog
        {
            Title = "Choose songs",
            Multiselect = true,
            Filter = "Music|" + string.Join(";", Library.AudioExtensions.Select(x => "*" + x)) + "|All files|*.*",
        };
        if (d.ShowDialog(this) == DialogResult.OK) await AddPaths(d.FileNames);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        if (busy) return;
        var input = paths.ToList();
        SetStatus("Reading songs…");
        var tracks = await Task.Run(() => Library.ExpandPaths(input).Select(Library.ReadTrack).ToList());
        if (tracks.Count == 0) { SetStatus("No music found there."); return; }
        int before = albums.Count;
        Library.AddTracks(albums, tracks);
        RefreshList();
        var added = albums.Skip(before).ToList();
        var touched = albums.Where(a => a.Status == "Waiting").ToList();
        SetStatus($"Added {tracks.Count} songs in {added.Count} new albums. Finding covers…");
        if (list.SelectedItems.Count == 0 && list.Items.Count > 0) list.Items[0].Selected = true;
        Searching = FindCovers(touched, force: false);
        await Searching;
    }

    async Task FindCovers(List<Album> todo, bool force)
    {
        if (todo.Count == 0) return;
        await findLock.WaitAsync();
        try
        {
            int n = 0;
            foreach (var a in todo)
            {
                n++;
                if (!albums.Contains(a)) continue;
                if (!force && a.Status != "Waiting") continue;
                if (force && a.Source == CoverSource.Chosen) a.Source = CoverSource.None;
                a.Status = "Looking…";
                UpdateRow(a);
                SetStatus($"Finding covers… {n} of {todo.Count}");
                try { await finder.Find(a, CancellationToken.None); } catch (Exception) { }
                a.Status = "Done";
                UpdateRow(a);
            }
            int missing = albums.Count(x => x.Cover == null);
            SetStatus(missing == 0 ? $"All {albums.Count} albums have covers." :
                $"{missing} of {albums.Count} albums still have no cover – pick one with \"Use my own picture…\".");
        }
        finally { findLock.Release(); UpdateButtons(); }
    }

    void RemoveSelected()
    {
        foreach (var a in SelectedAlbums().ToList()) albums.Remove(a);
        RefreshList();
    }

    void ChooseImage()
    {
        var sel = SelectedAlbums().ToList();
        if (sel.Count == 0) return;
        using var d = new OpenFileDialog { Title = "Choose a cover picture", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif|All files|*.*" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var jpeg = Images.Prepare(File.ReadAllBytes(d.FileName));
        if (jpeg == null) { MessageBox.Show(this, "That file isn't a picture this program can read.", Text); return; }
        foreach (var a in sel) { a.Cover = jpeg; a.Source = CoverSource.Chosen; a.Status = "Done"; UpdateRow(a); }
        ShowSelected();
    }

    // ---------------------------------------------------------------- list display
    IEnumerable<Album> SelectedAlbums() => list.SelectedItems.Cast<ListViewItem>().Select(i => (Album)i.Tag!);

    void RefreshList()
    {
        list.BeginUpdate();
        list.Items.Clear();
        thumbs.Images.Clear();
        thumbs.Images.Add("none", Placeholder(48));
        foreach (var a in albums.OrderBy(a => a.Artist, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new ListViewItem(new[] { Display(a.Title, "Unknown Album"), Display(a.Artist, "Unknown Artist"), a.Tracks.Count.ToString(), "" }) { Tag = a };
            list.Items.Add(item);
            FillRow(item, a);
        }
        list.EndUpdate();
        ShowSelected();
        UpdateButtons();
    }

    static string Display(string s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s;

    void UpdateRow(Album a)
    {
        if (InvokeRequired) { BeginInvoke(() => UpdateRow(a)); return; }
        var item = list.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag == a);
        if (item == null) return;
        FillRow(item, a);
        if (item.Selected) ShowSelected();
    }

    void FillRow(ListViewItem item, Album a)
    {
        string key = "none";
        if (a.Cover != null)
        {
            key = a.Key + "#" + a.Cover.Length + "#" + a.Source;
            if (!thumbs.Images.ContainsKey(key))
            {
                using var big = Images.Load(a.Cover);
                if (big != null) thumbs.Images.Add(key, Images.Square(big, 48)); else key = "none";
            }
        }
        item.ImageKey = key;
        item.SubItems[3].Text = a.Status == "Looking…" ? "Looking…" : a.Status == "Waiting" ? "Waiting" : a.SourceText;
        item.SubItems[3].ForeColor = a.Cover == null && a.Status == "Done" ? Color.Firebrick : Color.Black;
        item.UseItemStyleForSubItems = false;
    }

    void ShowSelected()
    {
        var a = SelectedAlbums().FirstOrDefault();
        preview.Image?.Dispose();
        preview.Image = null;
        if (a == null)
        {
            previewTitle.Text = albums.Count == 0 ? "No music yet" : "Select an album";
            previewArtist.Text = albums.Count == 0 ? "Add folders or songs to start." : "";
            previewSource.Text = "";
            preview.Image = Placeholder(228);
        }
        else
        {
            previewTitle.Text = Display(a.Title, "Unknown Album");
            previewArtist.Text = $"{Display(a.Artist, "Unknown Artist")} · {a.Tracks.Count} song{(a.Tracks.Count == 1 ? "" : "s")}";
            previewSource.Text = a.Status == "Done" ? "Cover: " + a.SourceText : a.Status;
            previewSource.ForeColor = a.Cover == null && a.Status == "Done" ? Color.Firebrick : Blue;
            preview.Image = a.Cover != null ? Images.Load(a.Cover) : Placeholder(228);
        }
        UpdateButtons();
    }

    static Bitmap Placeholder(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        using var b = new LinearGradientBrush(new Rectangle(0, 0, size, size), Color.FromArgb(0xC9, 0xCC, 0xD2), Color.FromArgb(0x9C, 0xA0, 0xA8), 90f);
        g.FillRectangle(b, 0, 0, size, size);
        using var f = new Font("Segoe UI Symbol", size * 0.38f, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, "♫", f, new Rectangle(0, 0, size, size), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return bmp;
    }

    void SetStatus(string s)
    {
        if (InvokeRequired) { BeginInvoke(() => SetStatus(s)); return; }
        status.Text = s;
    }

    void UpdateButtons()
    {
        if (InvokeRequired) { BeginInvoke(UpdateButtons); return; }
        bool sel = list.SelectedItems.Count > 0;
        chooseImage.Enabled = sel && !busy;
        searchAgain.Enabled = sel && !busy && online.Checked;
        remove.Enabled = sel && !busy;
        clear.Enabled = albums.Count > 0 && !busy;
        addFolder.Enabled = addFiles.Enabled = !busy;
        send.Enabled = busy || (albums.Count > 0 && destination.SelectedItem != null);
    }

    // ---------------------------------------------------------------- destination
    sealed record Dest(string Root, string Label, bool IsPlayer) { public override string ToString() => Label; }

    void LoadDestinations()
    {
        var prev = (destination.SelectedItem as Dest)?.Root;
        destination.Items.Clear();
        foreach (var (root, label) in Transfer.FindPlayers())
            destination.Items.Add(new Dest(root, label, true));
        if (otherFolder != null)
            destination.Items.Add(new Dest(otherFolder, "Folder: " + otherFolder, false));
        if (destination.Items.Count == 0)
            destination.Items.Add(new Dest("", "No player found – connect the Y2 and turn on USB storage", false));
        var match = destination.Items.Cast<Dest>().FirstOrDefault(d => d.Root == prev && d.Root != "");
        destination.SelectedItem = match ?? destination.Items[0];
        send.Text = destination.SelectedItem is Dest { IsPlayer: true } ? "Send to Y2" : "Save";
        destination.SelectedIndexChanged -= DestinationChanged;
        destination.SelectedIndexChanged += DestinationChanged;
        UpdateButtons();
    }

    void DestinationChanged(object? s, EventArgs e)
    {
        send.Text = destination.SelectedItem is Dest { IsPlayer: true } ? "Send to Y2" : "Save";
        UpdateButtons();
    }

    void PickOtherFolder()
    {
        using var d = new FolderBrowserDialog { Description = "Save the albums with covers into this folder", UseDescriptionForTitle = true };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        otherFolder = d.SelectedPath;
        LoadDestinations();
        destination.SelectedItem = destination.Items.Cast<Dest>().First(x => x.Root == otherFolder);
    }

    // ---------------------------------------------------------------- send
    async Task SendOrCancel()
    {
        if (busy) { sendCancel?.Cancel(); return; }
        if (destination.SelectedItem is not Dest { Root.Length: > 0 } dest) { LoadDestinations(); return; }
        if (!Directory.Exists(dest.Root))
        {
            MessageBox.Show(this, "That drive isn't connected any more. Connect the player, turn on USB storage and press Refresh.", Text);
            LoadDestinations();
            return;
        }
        await findLock.WaitAsync(); findLock.Release();   // let cover searches finish first

        var todo = albums.ToList();
        long need = Transfer.BytesNeeded(todo);
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(dest.Root)!).AvailableFreeSpace;
            if (need > free)
            {
                MessageBox.Show(this, $"Not enough space: this needs {need / 1e9:0.00} GB and the drive has {free / 1e9:0.00} GB free.", Text);
                return;
            }
        }
        catch (Exception) { }
        int missing = todo.Count(a => a.Cover == null);
        if (missing > 0 && MessageBox.Show(this,
                $"{missing} album{(missing == 1 ? " has" : "s have")} no cover. Send anyway?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        busy = true; sendCancel = new CancellationTokenSource();
        send.Text = "Cancel"; UpdateButtons();
        var opts = new TransferOptions(dest.Root, dest.IsPlayer, embed.Checked, coverFiles.Checked);
        var prog = new Progress<(int done, int total, string what)>(p =>
        {
            progress.Maximum = Math.Max(1, p.total);
            progress.Value = Math.Min(p.done, progress.Maximum);
            status.Text = p.what;
        });
        try
        {
            var r = await Task.Run(() => Transfer.Run(todo, opts, prog, sendCancel.Token));
            var msg = $"Copied {r.Copied} songs, covers inside {r.Embedded}.";
            if (r.Failed > 0 || r.Errors.Count > 0)
                msg += $"\n\n{r.Errors.Count} problem(s):\n" + string.Join("\n", r.Errors.Take(8));
            if (dest.IsPlayer)
                msg += "\n\nOn the Y2: eject it in Windows, turn off USB storage, then\nSettings → General Settings → Database → Update Now.\n(Cover Flow picks up new covers when it next opens.)";
            status.Text = $"Done: {r.Copied} songs sent.";
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, r.Failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (OperationCanceledException) { status.Text = "Cancelled. Songs already copied stay on the player."; }
        catch (Exception e) { MessageBox.Show(this, "Sending stopped: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally
        {
            busy = false; sendCancel.Dispose(); sendCancel = null;
            LoadDestinations();
            UpdateButtons();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { finder.Dispose(); base.OnFormClosed(e); }
}
