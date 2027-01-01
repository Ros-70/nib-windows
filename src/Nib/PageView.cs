using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SkiaSharp;

namespace Nib;

/// <summary>One notebook: its pages, the pens and the handwriting as text. Saves by itself.</summary>
public sealed class PageView : Screen
{
    private static readonly string[] PaperNames = ["Ruled", "Plain", "Grid", "Dotted", "Graph paper, 1 mm", "Checklist", "Cornell notes", "Daily planner", "Weekly planner", "Class timetable", "Assignments and exams", "Revision planner"];
    private static readonly (string Name, uint Color)[] Inks =
        [("Black", 0xFF000000), ("Blue", 0xFF1546A0), ("Red", 0xFFC62828), ("Green", 0xFF2E7D32), ("Purple", 0xFF6A1B9A), ("Orange", 0xFFE65100), ("Teal", 0xFF00838F), ("Grey", 0xFF616161)];
    private static readonly (string Name, Kind Kind)[] PenKinds = [("Ball", Kind.Pen), ("Fountain", Kind.Fountain), ("Pencil", Kind.Pencil), ("Brush", Kind.Brush), ("Dashed", Kind.Dashed)];

    private readonly MainWindow window;
    private readonly NoteStore store;
    private readonly Tools tools;
    private readonly Notebook notebook;
    private readonly PageRenderer renderer;
    private readonly PageSurface surface;
    private readonly HandwritingRecognizer recognizer = new(WindowsInkReader.Open);
    private readonly PageReader reader;
    private readonly DispatcherTimer readNow = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(220) }, saveNow = new() { Interval = TimeSpan.FromSeconds(2) };

    private readonly IconButton pen, eraser, finger, undo, redo, more, paper;
    private readonly TextBlock pageLabel, status;
    private readonly TextBox words;
    private readonly Border panel;
    private List<Page> pages = [];
    private int current = -1;
    private bool switching = true, dirty, closed, missingEnglish;
    private Popup? open;

    public bool Locked => notebook.Locked;
    public PenFacts Facts => surface.Facts;

    public PageView(MainWindow window, Notebook notebook)
    {
        this.window = window;
        this.notebook = notebook;
        (store, tools) = (window.Store, window.Tools);
        renderer = new PageRenderer(store.Unit, notebook.Look);
        reader = new PageReader(recognizer, renderer);
        surface = new PageSurface(tools);
        AutomationProperties.SetAutomationId(surface, "Page");

        // ---- The dark bar ----
        pen = Ui.Icon(Icons.Pen, "Pen", "Pen", () => ChooseTool(Tool.Pen));
        eraser = Ui.Icon(Icons.Eraser, "Eraser", "Eraser", () => ChooseTool(Tool.Eraser));
        finger = Ui.Icon(Icons.Finger, "Draw with finger", "Finger", () =>
        {
            tools.Change(s => s.FingerDraws = !s.FingerDraws);
            window.Toast(tools.Set.FingerDraws ? "Fingers now draw. Use two fingers to scroll." : "Only the pen draws. Use a finger to scroll.");
        });
        undo = Ui.Icon(Icons.Undo, "Undo (Ctrl+Z)", "Undo", surface.Canvas.Undo);
        redo = Ui.Icon(Icons.Redo, "Redo (Ctrl+Y)", "Redo", surface.Canvas.Redo);
        more = Ui.Icon(Icons.More, "More", "PageMore", () => Ui.Open(Ui.Menu([("Settings", "MenuSettings", () => window.OpenSettings(this))]), more!));
        var bar = Ui.Bar(Ui.Icon(Icons.Back, "Back", "Back", GoBack), notebook.Title, Ui.Row(pen, eraser, finger, undo, redo, more), out _);

        // ---- The light bar above the page ----
        pageLabel = Ui.Text("", 15, "Ink", false, new Thickness(6, 0, 6, 0), false);
        pageLabel.MinWidth = 52;
        pageLabel.TextAlignment = TextAlignment.Center;
        AutomationProperties.SetAutomationId(pageLabel, "PageLabel");
        status = Ui.Text("", 14, "Faint", false, new Thickness(16, 0, 10, 0), false);
        AutomationProperties.SetAutomationId(status, "Status");
        status.MouseLeftButtonUp += (_, _) => { if (missingEnglish) HowToAddEnglish(); };
        paper = Ui.Icon(Icons.Paper, "Paper", "Paper", ChoosePaper, true);
        var light = new DockPanel { Height = 46, Background = Ui.Brush("Cream"), LastChildFill = true };
        var left = Ui.Row(Ui.Icon(Icons.Previous, "Previous page", "PreviousPage", () => GoTo(current - 1), true), pageLabel, Ui.Icon(Icons.Next, "Next page", "NextPage", () => GoTo(current + 1), true));
        var right = Ui.Row(paper, Ui.Icon(Icons.Trash, "Clear page", "ClearPage", ClearPage, true), Ui.Icon(Icons.Panel, "Show or hide the text", "TextPanel", () => { tools.Change(s => s.TextPanel = !s.TextPanel); ShowPanel(); }, true));
        left.Margin = new Thickness(6, 0, 0, 0);
        right.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        light.Children.Add(left);
        light.Children.Add(right);
        light.Children.Add(status);

        // ---- The text at the bottom ----
        words = new TextBox
        {
            IsReadOnly = true, FontSize = 16, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = default, Padding = new Thickness(0),
            Style = null, Background = Brushes.Transparent, FontFamily = (FontFamily)Ui.Look("Roboto"), Foreground = Ui.Brush("Ink")
        };
        AutomationProperties.SetAutomationId(words, "ReadText");
        var copy = Ui.Words("Copy text", "CopyText", CopyText);
        copy.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(copy, Dock.Right);
        var foot = new DockPanel { LastChildFill = true };
        foot.Children.Add(copy);
        foot.Children.Add(words);
        panel = new Border { Height = 112, Background = Ui.Brush("Cream"), Padding = new Thickness(16, 10, 10, 8), Child = foot, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 1, 0, 0) };

        var all = new Grid();
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) all.RowDefinitions.Add(new RowDefinition { Height = h });
        UIElement[] rows = [bar, light, surface, panel];
        for (var i = 0; i < rows.Length; i++) { Grid.SetRow(rows[i], i); all.Children.Add(rows[i]); }
        Content = all;

        surface.Canvas.PenDown += () => readNow.Stop();
        surface.Canvas.ContentChanged += () =>
        {
            dirty = true;
            readNow.Stop();
            saveNow.Stop();
            readNow.Start();
            saveNow.Start();
            ShowTools();
        };
        surface.Canvas.Swiped += way => GoTo(current + way);
        surface.Touched += () => { if (open != null) open.IsOpen = false; };
        readNow.Tick += (_, _) => ReadPage();
        saveNow.Tick += (_, _) => Save();
        PreviewMouseWheel += (_, e) =>
        {
            // The wheel can arrive here instead of at the page, depending on a setting of Windows.
            var at = e.GetPosition(surface);
            if (at.X < 0 || at.Y < 0 || at.X > surface.ActualWidth || at.Y > surface.ActualHeight) return;
            var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            surface.Wheel(e.Delta, (float)(at.X * dpi), (float)(at.Y * dpi), false);
            e.Handled = true;
        };
        tools.Changed += ShowTools;
        ShowPanel();
        ShowTools();
    }

    public override async void Opened()
    {
        ShowTools();
        if (current >= 0) return; // back from the settings
        PrepareReading();
        await window.Work(async () =>
        {
            pages = await store.OpenNotebook(notebook.Id);
            await Show(Math.Clamp(tools.Set.LastPage.GetValueOrDefault(notebook.Id), 0, pages.Count - 1));
        });
    }

    public override void Left()
    {
        if (open != null) open.IsOpen = false;
        Save();
    }

    public override void Finish() => Close();

    private void Close()
    {
        if (closed) return;
        closed = true;
        readNow.Stop();
        Save();
        tools.Changed -= ShowTools;
        recognizer.Dispose();
        surface.Dispose();
    }

    public override void GoBack()
    {
        window.ShowLibrary();
        Close();
    }

    public override bool Keys(Key key, ModifierKeys with)
    {
        switch (key, with)
        {
            case (Key.Z, ModifierKeys.Control): surface.Canvas.Undo(); return true;
            case (Key.Y, ModifierKeys.Control) or (Key.Z, ModifierKeys.Control | ModifierKeys.Shift): surface.Canvas.Redo(); return true;
            case (Key.C, ModifierKeys.Control): CopyText(); return true;
            case (Key.PageDown, ModifierKeys.None): GoTo(current + 1); return true;
            case (Key.PageUp, ModifierKeys.None): GoTo(current - 1); return true;
            case (Key.P, ModifierKeys.None): tools.Choose(Tool.Pen); return true;
            case (Key.E, ModifierKeys.None): tools.Choose(Tool.Eraser); return true;
        }
        return false;
    }

    // ---- Pages ----

    private async void GoTo(int index)
    {
        if (switching || index < 0) return;
        switching = true;
        Save();
        await window.Work(async () =>
        {
            if (index >= pages.Count) pages.Add(await store.AddPage(notebook.Id, index, pages[index - 1].Paper));
            await Show(index);
        });
    }

    private async Task Show(int index)
    {
        switching = true;
        PageContent content;
        try { content = await store.LoadPage(pages[index]); }
        catch (Exception e)
        {
            // Leave without saving, so the unreadable file is not overwritten.
            dirty = false;
            current = -1;
            GoBack();
            throw new InvalidOperationException($"This page could not be opened: {e.Message}", e);
        }
        Save(); // anything written while the new page was loading belongs to the old one
        current = index;
        tools.Set.LastPage[notebook.Id] = index;
        recognizer.Reset();
        surface.Canvas.Show(content, renderer, Papers.Of(pages[index].Paper));
        words.Text = content.ReadText ?? "";
        pageLabel.Text = $"{index + 1} of {pages.Count}";
        dirty = false;
        switching = false;
        ShowTools();
        ReadPage();
    }

    private void Save()
    {
        saveNow.Stop();
        if (!dirty || current < 0) return;
        dirty = false;
        var saving = store.SavePage(pages[current].Id, surface.Canvas.Content.WithText(words.Text));
        saving.ContinueWith(t => { if (t.IsFaulted || !t.Result) Dispatcher.BeginInvoke(() => { dirty = true; window.Toast("The page could not be saved. Nib tries again at the next change."); }); });
    }

    private void ClearPage()
    {
        if (surface.Canvas.Content.IsEmpty) return;
        if (Sheet.Confirm(window, "Clear everything on this page?", "Clearing can be undone with the Undo button.", "Clear page")) surface.Canvas.ClearPage();
    }

    private void ChoosePaper()
    {
        if (switching || current < 0) return;
        var menu = Ui.Menu(PaperNames.Select((name, i) => (name, $"Paper{i}", (Action)(async () => await window.Work(async () =>
        {
            pages[current] = pages[current] with { Paper = i };
            surface.Canvas.SetPaper((Paper)i);
            await store.SetPaper(pages[current].Id, i);
            ReadPage();
        })))).Where((_, i) => !renderer.Endless || !((Paper)i).IsTemplate()));
        ((MenuItem)menu.Items[Math.Min(pages[current].Paper, menu.Items.Count - 1)]!).IsChecked = true;
        Ui.Open(menu, paper);
    }

    // ---- Handwriting to text ----

    private async void PrepareReading()
    {
        status.Text = "Getting handwriting recognition ready…";
        try
        {
            await recognizer.Prepare();
            missingEnglish = false;
            status.Text = "Ready. Write on the page.";
            ReadPage();
        }
        catch (NoEnglishHandwritingException)
        {
            missingEnglish = true;
            status.Text = "Windows has no English handwriting yet. Tap here to add it.";
            status.Foreground = Ui.Brush("Teal");
            status.Cursor = Cursors.Hand;
        }
        catch (Exception e) { status.Text = $"Handwriting cannot be read: {e.Message}"; }
    }

    private void HowToAddEnglish()
    {
        if (!Sheet.Confirm(window, "Add English handwriting to Windows",
            "This is needed once, and uses the internet once.\n\n1. Tap “Open Settings” below.\n2. Beside “Preferred languages”, tap “Add a language”.\n3. Choose “English (United States)” and tap Next.\n4. Leave “Handwriting” ticked. “Set as my Windows display language” is not needed.\n5. Tap Install and wait until it is finished.\n6. Close this notebook in Nib and open it again.", "Open Settings")) return;
        try { Process.Start(new ProcessStartInfo("ms-settings:regionlanguage") { UseShellExecute = true }); }
        catch (Exception) { window.Toast("Open Settings, then Time & language, then Language & region."); }
    }

    private async void ReadPage()
    {
        readNow.Stop();
        if (current < 0 || switching || closed || !recognizer.Ready) return;
        var page = pages[current].Id;
        try
        {
            if (await reader.Read(surface.Canvas.Content, surface.Canvas.Paper) is not { } read || closed || switching || pages[current].Id != page) return;
            if (read.Ms > 0) status.Text = $"Read in {Math.Max(1, Math.Round(read.Ms))} ms";
            if (words.Text == read.Text) return;
            words.Text = read.Text;
            dirty = true;
            saveNow.Stop();
            saveNow.Start();
        }
        catch (Exception e) when (!closed) { status.Text = $"Could not read the writing: {e.Message}"; }
    }

    private void CopyText()
    {
        if (words.Text.Length == 0) return;
        try { Clipboard.SetText(words.Text); window.Toast("Text copied"); } catch (System.Runtime.InteropServices.COMException) { window.Toast("Another program is using the clipboard. Try again."); }
    }

    private void ShowPanel() => panel.Visibility = tools.Set.TextPanel ? Visibility.Visible : Visibility.Collapsed;

    // ---- Tools ----

    private void ShowTools()
    {
        pen.IsOn = tools.Tool == Tool.Pen;
        pen.Swatch = Ui.Color(tools.Set.PenColor);
        eraser.IsOn = tools.Tool == Tool.Eraser;
        finger.IsOn = tools.Set.FingerDraws;
        undo.IsEnabled = surface.Canvas.CanUndo;
        redo.IsEnabled = surface.Canvas.CanRedo;
    }

    private DateTime closedAt;
    /// <summary>The first tap chooses a tool, the second opens its choices.</summary>
    private void ChooseTool(Tool tool)
    {
        if (tools.Tool != tool) { tools.Choose(tool); return; }
        // This very tap has just closed the panel.
        if (DateTime.Now - closedAt < TimeSpan.FromMilliseconds(300)) return;
        if (open != null) open.IsOpen = false;
        var mine = open = Ui.Panel(tool == Tool.Pen ? pen : eraser, tool == Tool.Pen ? PenChoices() : EraserChoices(tools));
        mine.Closed += (_, _) => { closedAt = DateTime.Now; if (open == mine) open = null; };
        mine.IsOpen = true;
    }

    private static InkPoint[] Wave(float w, float h, int n, float from, float high, float turns, Func<float, float> force) =>
        [.. Enumerable.Range(0, n).Select(i => { var t = i / (n - 1f); return new InkPoint(w * (from + (1 - 2 * from) * t), h * (0.5f + high * MathF.Sin(t * turns)), force(t), 0); })];

    private static void DrawOne(SKCanvas canvas, InkStroke stroke) { using var ink = new StrokeRenderer(); ink.DrawStroke(canvas, stroke); }

    private StackPanel PenChoices()
    {
        var box = new StackPanel { Width = 270 };
        void Fill()
        {
            box.Children.Clear();
            box.Children.Add(Ui.Text("Presets (hold or right-click one to save your current pen)", 13, "Faint", false, new Thickness(2, 0, 0, 6)));
            var presets = new UniformGrid { Columns = 4 };
            for (var i = 0; i < tools.Set.Presets.Length; i++)
            {
                var n = i;
                var p = tools.Set.Presets[i];
                var b = new Button
                {
                    Style = (Style)Ui.Look("Bare"), Height = 44, Margin = new Thickness(3), Padding = new Thickness(0),
                    Content = new Border { BorderBrush = Ui.Color(0xFFD9DCDCu), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = new Drawing((c, w, h) => DrawOne(c, new InkStroke(p.Color, p.Width, Wave(w, h, 24, 0.16f, 0.17f, 6.3f, t => 0.25f + 0.5f * t), p.Pen))) }
                };
                AutomationProperties.SetName(b, $"Preset {n + 1}");
                AutomationProperties.SetAutomationId(b, $"Preset{n + 1}");
                b.Click += (_, _) => { tools.Change(s => (s.Pen, s.PenColor, s.PenWidth) = (p.Pen, p.Color, p.Width)); Fill(); };
                b.ContextMenu = Ui.Menu([("Save my current pen here", "SavePreset", () =>
                {
                    tools.Change(s => s.Presets = [.. s.Presets.Select((x, k) => k == n ? new PenPreset(s.Pen, s.PenColor, s.PenWidth) : x)]);
                    window.Toast("Saved in this place");
                })]);
                presets.Children.Add(b);
            }
            box.Children.Add(presets);

            var kinds = new UniformGrid { Columns = PenKinds.Length, Margin = new Thickness(0, 8, 0, 4) };
            foreach (var (name, kind) in PenKinds)
            {
                var b = Ui.Words(name, name, () => { tools.Change(s => s.Pen = kind); Fill(); });
                b.FontSize = 13;
                b.Padding = new Thickness(0);
                b.Foreground = Ui.Brush("Ink");
                if (tools.Set.Pen == kind) { b.Style = (Style)Ui.Look("StrongButton"); b.Padding = new Thickness(0); b.FontSize = 13; b.Foreground = Ui.Brush("Ink"); b.Background = Ui.Color(0xFFD5DFE0u); }
                kinds.Children.Add(b);
            }
            box.Children.Add(kinds);

            box.Children.Add(Ui.Text("Colour", 14, "Ink", false, new Thickness(2, 6, 0, 2)));
            var colors = new UniformGrid { Columns = 5, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var (name, color) in Inks)
            {
                var chosen = unchecked((int)color) == tools.Set.PenColor;
                var dot = new Grid { Width = 48, Height = 44, Background = Brushes.Transparent };
                if (chosen) dot.Children.Add(new Ellipse { Width = 36, Height = 36, Stroke = Ui.Brush("Teal"), StrokeThickness = 2.5 });
                dot.Children.Add(new Ellipse { Width = 26, Height = 26, Fill = Ui.Color(color), Stroke = Ui.Color(0xFFBDBDBDu), StrokeThickness = 1 });
                var b = new Button { Style = (Style)Ui.Look("Bare"), Content = dot, Padding = new Thickness(0) };
                AutomationProperties.SetName(b, name);
                AutomationProperties.SetAutomationId(b, "Colour" + name);
                b.Click += (_, _) => { tools.Change(s => s.PenColor = unchecked((int)color)); Fill(); };
                colors.Children.Add(b);
            }
            box.Children.Add(colors);

            box.Children.Add(Ui.Text("Thickness", 14, "Ink", false, new Thickness(2, 6, 0, 0)));
            var preview = new Drawing((c, w, h) => DrawOne(c, new InkStroke(tools.Set.PenColor, tools.Set.PenWidth, Wave(w, h, 40, 0.06f, 0.2f, 9f, _ => 0.5f), tools.Set.Pen))) { Height = 46 };
            var slider = new Slider { Minimum = 0.8, Maximum = 12, Value = tools.Set.PenWidth };
            AutomationProperties.SetAutomationId(slider, "Thickness");
            slider.ValueChanged += (_, e) => { tools.Change(s => s.PenWidth = (float)Math.Round(e.NewValue, 1)); preview.InvalidateVisual(); };
            box.Children.Add(slider);
            box.Children.Add(preview);

            var tidy = new CheckBox { Style = (Style)Ui.Look("Tick"), Content = "Hold still to tidy a drawn shape", IsChecked = tools.Set.TidyShapes };
            tidy.Click += (_, _) => tools.Change(s => s.TidyShapes = tidy.IsChecked == true);
            box.Children.Add(tidy);
        }
        Fill();
        return box;
    }

    /// <summary>Also shown in the settings.</summary>
    public static StackPanel EraserChoices(Tools tools)
    {
        var box = new StackPanel { MinWidth = 270 };
        var group = Guid.NewGuid().ToString();
        foreach (var (name, id, parts) in new[] { ("Remove whole strokes", "EraserWhole", false), ("Remove only what it touches", "EraserParts", true) })
        {
            var r = new RadioButton { Content = name, GroupName = group, IsChecked = tools.Set.EraserParts == parts };
            AutomationProperties.SetAutomationId(r, id);
            r.Click += (_, _) => tools.Change(s => s.EraserParts = parts);
            box.Children.Add(r);
        }
        box.Children.Add(Ui.Text("Size", 14, "Ink", false, new Thickness(4, 6, 0, 0)));
        var circle = new Ellipse { Stroke = Ui.Brush("Teal"), StrokeThickness = 2, Width = 2 * tools.Set.EraserSize, Height = 2 * tools.Set.EraserSize };
        var place = new Grid { Width = 72, Height = 64 };
        place.Children.Add(circle);
        DockPanel.SetDock(place, Dock.Right);
        var slider = new Slider { Minimum = 4, Maximum = 30, Value = tools.Set.EraserSize, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(slider, "EraserSize");
        slider.ValueChanged += (_, e) => { tools.Change(s => s.EraserSize = (int)Math.Round(e.NewValue)); circle.Width = circle.Height = 2 * tools.Set.EraserSize; };
        var row = new DockPanel { MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Width = 270 };
        row.Children.Add(place);
        row.Children.Add(slider);
        box.Children.Add(row);
        return box;
    }
}
