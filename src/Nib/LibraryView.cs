using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path = System.Windows.Shapes.Path;

namespace Nib;

/// <summary>The library: all notebooks as covers. Hold or right-click one to change it.</summary>
public sealed class LibraryView : Screen
{
    private static readonly uint[] Covers = [0xFF2F5D62, 0xFF8C4A3C, 0xFF3D5487, 0xFF7A6124, 0xFF6B4777, 0xFF4A6B3A];
    private readonly MainWindow window;
    private readonly WrapPanel shelf = new() { Margin = new Thickness(16, 16, 6, 24) };
    private readonly TextBlock title, empty;
    private readonly IconButton up, more;
    /// <summary>The folder that is open; 0 for the top.</summary>
    private long folder;
    private List<Folder> folders = [];

    public LibraryView(MainWindow window)
    {
        this.window = window;
        up = Ui.Icon(Icons.Back, "Folder above", "FolderUp", GoBack);
        more = Ui.Icon(Icons.More, "More", "LibraryMore", OpenMenu);
        var bar = Ui.Bar(up, "Library", Ui.Row(Ui.Words("New notebook", "NewNotebook", NewNotebook, "BarText"), more), out title);
        empty = Ui.Text("Your library is empty. Tap New notebook to start writing, or restore a backup from the menu.", 17, "Faint");
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        empty.Margin = new Thickness(30);
        empty.TextAlignment = TextAlignment.Center;
        var scroll = new ScrollViewer { Content = shelf, PanningMode = PanningMode.VerticalOnly, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        var page = new DockPanel { Background = Ui.Brush("Cream") };
        DockPanel.SetDock(bar, Dock.Top);
        page.Children.Add(bar);
        var inside = new Grid();
        inside.Children.Add(scroll);
        inside.Children.Add(empty);
        page.Children.Add(inside);
        Content = page;
        shelf.SizeChanged += (_, _) => FitColumns();
    }

    private void FitColumns()
    {
        var wide = ActualWidth - 32;
        if (wide <= 0) return;
        var columns = Math.Max(2, (int)(wide / 190));
        shelf.ItemWidth = Math.Floor(wide / columns);
    }

    public override async void Opened() => await window.Work(Reload);

    public override void GoBack()
    {
        if (folder == 0) return;
        folder = folders.FirstOrDefault(f => f.Id == folder)?.ParentId ?? 0;
        Opened();
    }

    public override bool Keys(Key key, ModifierKeys with)
    {
        if (key == Key.N && with == ModifierKeys.Control) { NewNotebook(); return true; }
        return false;
    }

    private async Task Reload()
    {
        var notebooks = await window.Store.Notebooks();
        folders = await window.Store.Folders();
        var labels = (await window.Store.Labels()).ToDictionary(l => l.Id, l => l.Color);
        var marks = await window.Store.NotebookLabels();
        var counts = await window.Store.PageCounts();
        // The folder may have been removed, for example by restoring a backup.
        if (folders.All(f => f.Id != folder)) folder = 0;
        title.Text = folders.FirstOrDefault(f => f.Id == folder)?.Name ?? "Library";
        up.Visibility = folder == 0 ? Visibility.Collapsed : Visibility.Visible;
        empty.Visibility = notebooks.Count == 0 && folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        shelf.Children.Clear();
        foreach (var f in folders.Where(f => f.ParentId == folder))
        {
            var inside = notebooks.Count(n => n.FolderId == f.Id) + folders.Count(x => x.ParentId == f.Id);
            shelf.Children.Add(FolderCover(f, inside));
        }
        foreach (var n in notebooks.Where(n => n.FolderId == folder))
            shelf.Children.Add(Cover(n, counts.TryGetValue(n.Id, out var c) ? c : 1, [.. marks[n.Id].Where(labels.ContainsKey).Select(l => labels[l])]));
        FitColumns();
    }

    private static Button Item(string name, string id, UIElement cover, string detail, IReadOnlyList<int> dots, Action open)
    {
        var below = Ui.Text(detail, 14, "Faint", false, new Thickness(0, 9, 0, 0), false);
        var row = Ui.Row();
        row.Margin = new Thickness(0, 5, 0, 0);
        row.Height = 12;
        foreach (var d in dots) row.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = Ui.Color(d), Margin = new Thickness(0, 0, 4, 0) });
        var b = new Button { Style = (Style)Ui.Look("Bare"), Padding = new Thickness(12), Content = Ui.Column(cover, below, row) };
        AutomationProperties.SetName(b, name);
        AutomationProperties.SetAutomationId(b, id);
        b.Click += (_, _) => open();
        return b;
    }

    private static Border Plain(Brush fill, double round, UIElement inside) => new()
    {
        Height = 200, Background = fill, CornerRadius = new CornerRadius(4, round, round, 4), Child = inside,
        Effect = new DropShadowEffect { BlurRadius = 9, ShadowDepth = 2, Opacity = 0.28, Direction = 270 }
    };

    private static Rectangle Spine() => new() { Width = 3, Fill = Ui.Color(0x33000000u), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 0) };

    private Button Cover(Notebook n, int pages, IReadOnlyList<int> dots)
    {
        var inside = new Grid();
        Brush fill = Ui.Color(Covers[Math.Clamp(n.Color, 0, Covers.Length - 1)]);
        if (n.CoverAt != 0 && Picture(window.Store.CoverFile(n.Id)) is { } picture)
        {
            fill = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            // Keeps the title readable on a picture.
            inside.Children.Add(new Border { Background = Ui.Color(0x73000000u), CornerRadius = new CornerRadius(4, 14, 14, 4) });
        }
        inside.Children.Add(Spine());
        var name = Ui.Text(n.Title, 20, "Ink", false, new Thickness(30, 28, 14, 14));
        name.Foreground = Brushes.White;
        name.VerticalAlignment = VerticalAlignment.Top;
        name.MaxHeight = 104;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        inside.Children.Add(name);
        if (n.Locked) inside.Children.Add(new Path
        {
            Data = Geometry.Parse(Icons.Lock), Stroke = Brushes.White, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, Width = 24, Height = 24,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12)
        });
        var date = DateTimeOffset.FromUnixTimeMilliseconds(n.LastOpenedAt).LocalDateTime.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var b = Item(n.Title, "Notebook", Plain(fill, 14, inside), $"{pages} {(pages == 1 ? "page" : "pages")} · {date}", dots, () => Open(n));
        b.ContextMenu = Ui.Menu([("Rename", "Rename", () => Rename(n)), ("Delete", "Delete", () => Delete(n))]);
        return b;
    }

    private Button FolderCover(Folder f, int items)
    {
        var inside = new Grid();
        inside.Children.Add(Spine());
        var name = Ui.Text(f.Name, 20, "Ink", false, new Thickness(30, 28, 14, 14));
        name.Foreground = Ui.Color(0xFF4A3F28u);
        name.VerticalAlignment = VerticalAlignment.Top;
        inside.Children.Add(name);
        inside.Children.Add(new Viewbox { Width = 66, Height = 66, Margin = new Thickness(0, 24, 0, 0), Child = new Path { Data = Geometry.Parse(Icons.Folder), Fill = Ui.Color(0xFFC9A65Au), Width = 24, Height = 24 } });
        return Item(f.Name, "Folder", Plain(Ui.Color(0xFFE9DFC8u), 14, inside), $"{items} {(items == 1 ? "item" : "items")}", [], () => { folder = f.Id; Opened(); });
    }

    /// <summary>Read completely at once, so that the file is not kept open.</summary>
    private static BitmapImage? Picture(string file)
    {
        try
        {
            var p = new BitmapImage();
            p.BeginInit();
            p.CacheOption = BitmapCacheOption.OnLoad;
            p.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            p.DecodePixelWidth = 480;
            p.StreamSource = new MemoryStream(File.ReadAllBytes(file));
            p.EndInit();
            p.Freeze();
            return p;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException) { return null; }
    }

    private void Open(Notebook n)
    {
        if (n.Locked && !window.Store.Vault.IsOpen && !Sheet.Password(window, window.Store)) return;
        window.Show(new PageView(window, n));
    }

    private async void NewNotebook()
    {
        if (Sheet.AskName(window, "New notebook", "Notebook name", "") is not { } name) return;
        await window.Work(async () =>
        {
            var id = await window.Store.CreateNotebook(name.Length == 0 ? "Untitled notebook" : name, folder);
            Open((await window.Store.Find(id))!);
        });
    }

    private async void Rename(Notebook n)
    {
        if (Sheet.AskName(window, "Rename", "Notebook name", n.Title) is { Length: > 0 } name) await window.Work(async () => { await window.Store.RenameNotebook(n.Id, name); await Reload(); });
    }

    private async void Delete(Notebook n)
    {
        if (Sheet.Confirm(window, $"Delete “{n.Title}”?", "All its pages will be deleted. This cannot be undone.", "Delete"))
            await window.Work(async () => { await window.Store.DeleteNotebook(n.Id); await Reload(); });
    }

    private void OpenMenu()
    {
        var items = new List<(string, string, Action)> { ("Settings", "MenuSettings", () => window.OpenSettings(this)), ("Back up now", "MenuBackup", Backup), ("Restore a backup", "MenuRestore", Restore) };
        if (window.Store.CanUndoRestore) items.Add(("Undo the last restore", "MenuUndoRestore", UndoRestore));
        Ui.Open(Ui.Menu(items), more);
    }

    private async void Backup()
    {
        var ask = new SaveFileDialog { Title = "Back up now", FileName = $"Nib backup {DateTime.Now:yyyy-MM-dd HHmm}", DefaultExt = NoteStore.BackupEnding, Filter = $"Nib backups|*.{NoteStore.BackupEnding}" };
        if (ask.ShowDialog(window) == true && await window.Work(() => window.Store.Backup(ask.FileName))) window.Toast("Saved");
    }

    private async void Restore()
    {
        var ask = new OpenFileDialog { Title = "Restore a backup", Filter = $"Nib backups|*.{NoteStore.BackupEnding};*.zip|All files|*.*" };
        if (ask.ShowDialog(window) == true) await Restore(ask.FileName);
    }

    public async Task Restore(string file)
    {
        if (!Sheet.Confirm(window, "Replace everything with this backup?", "All notebooks now in Nib will be replaced by the ones in the backup. You can undo this from the same menu.", "Replace")) return;
        window.Toast("One moment…");
        var done = await window.Work(() => window.Store.Restore(file));
        folder = 0;
        window.Tools.Change(s => s.LastPage.Clear());
        await window.Work(Reload);
        if (done) window.Toast("Your notes are restored");
    }

    private async void UndoRestore()
    {
        if (!Sheet.Confirm(window, "Undo the last restore?", "This brings back the notebooks you had before the last restore.", "Undo")) return;
        var done = await window.Work(window.Store.UndoRestore);
        await window.Work(Reload);
        if (done) window.Toast("Your notes are restored");
    }
}
