using System.Drawing.Imaging;

namespace PcTuneUp;

public sealed class MainForm : Form
{
    readonly Header header = new();
    readonly TabBar tabs = new();
    readonly List<Page> pages = [new CleanerPage(), new StartupPage(), new UpdatesPage(), new ShortcutsPage()];
    readonly LogCard log = new();
    readonly string? shotPath;
    readonly int shotTab;
    readonly bool shotDialog;

    Page Active => pages[tabs.Active];

    public MainForm(string? shotPath = null, int shotTab = 0, bool shotDialog = false)
    {
        this.shotPath = shotPath;
        this.shotTab = shotTab;
        this.shotDialog = shotDialog;
        Text = "PC TuneUp";
        BackColor = Theme.Window;
        ForeColor = Theme.TextPrimary;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.S(780), this.S(640));
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        ClientSize = new Size(this.S(980), Math.Min(this.S(960), work.Height - this.S(60)));

        log.Box.Text = "Activity log. Nothing gets deleted or changed until you confirm.\r\n";
        tabs.Pages = pages;
        Controls.Add(header);
        Controls.Add(tabs);
        Controls.Add(log);
        foreach (var p in pages)
        {
            p.Visible = p == pages[0];
            p.Log = line => log.Box.AppendText(line + "\r\n");
            p.Changed += () => { if (p == Active) SyncHeader(); tabs.Invalidate(); };
            Controls.Add(p);
        }
        tabs.ActiveChanged += async _ =>
        {
            foreach (var p in pages) p.Visible = p == Active;
            SyncHeader();
            await Active.EnsureLoadedAsync();
        };

        Shown += async (_, _) =>
        {
            await pages[0].EnsureLoadedAsync();
            // Load the other tabs in the background so their counts show up
            foreach (var p in pages.Skip(1)) await p.EnsureLoadedAsync();
            if (this.shotPath != null) await Snap(this.shotPath);
        };
    }

    void SyncHeader()
    {
        var p = Active;
        header.Subtitle = p.Subtitle;
        header.Badge = p.Badge;
        header.HeroValue = p.HeroValue;
        header.HeroLabel = p.HeroLabel;
        header.Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int p = this.S(24), w = ClientSize.Width - p * 2, h = ClientSize.Height;
        header.Bounds = new Rectangle(p, p, w, this.S(64));
        tabs.Bounds = new Rectangle(p, header.Bottom + this.S(18), w, this.S(40));
        log.Bounds = new Rectangle(p, h - p - this.S(86), w, this.S(86));
        int top = tabs.Bottom + this.S(14);
        foreach (var pg in pages) pg.Bounds = new Rectangle(p, top, w, log.Top - this.S(16) - top);
    }

    // --screenshot path [tab] / --screenshot-dialog path: save a preview image, then close
    async Task Snap(string path)
    {
        tabs.Select(shotTab);
        await Task.Delay(300);
        Form target = this;
        ConfirmDialog? dlg = null;
        if (shotDialog)
        {
            dlg = new ConfirmDialog("Clean 5.2 GB?", "Deletes junk from 10 spots. Anything in use gets skipped.",
                "The Recycle Bin gets emptied for good. No undo.") { StartPosition = FormStartPosition.Manual };
            dlg.Location = new Point(Left + (Width - dlg.Width) / 2, Top + (Height - dlg.Height) / 2);
            dlg.Show(this);
            target = dlg;
        }
        target.TopMost = true;
        target.Activate();
        await Task.Delay(900);
        using var bmp = new Bitmap(target.Width, target.Height);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(target.Location, Point.Empty, target.Size);
        }
        catch { target.DrawToBitmap(bmp, new Rectangle(Point.Empty, target.Size)); }
        bmp.Save(path, ImageFormat.Png);
        dlg?.Close();
        Close();
    }
}
