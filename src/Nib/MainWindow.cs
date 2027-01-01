using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Nib;

/// <summary>A screen of Nib.</summary>
public abstract class Screen : UserControl
{
    /// <summary>It is about to be shown, perhaps again.</summary>
    public virtual void Opened() { }
    /// <summary>It is left, or Nib closes: everything has to be saved.</summary>
    public virtual void Left() { }
    /// <summary>Nib closes: nothing may still be running after this.</summary>
    public virtual void Finish() { }
    public virtual void GoBack() { }
    /// <summary>True when the keys meant something here.</summary>
    public virtual bool Keys(Key key, ModifierKeys with) => false;
}

public sealed class MainWindow : Window
{
    public NoteStore Store { get; }
    public Tools Tools { get; }
    private readonly Grid root = new();
    private readonly ContentControl stage = new() { Focusable = false };
    private readonly LibraryView library;
    private readonly DispatcherTimer away = new() { Interval = TimeSpan.FromMinutes(5) };
    private Screen current;

    public MainWindow(NoteStore store, Tools tools)
    {
        Store = store;
        Tools = tools;
        Title = Edition.Name;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Nib.ico"));
        Background = Ui.Brush("Cream");
        FontFamily = (FontFamily)Ui.Look("Roboto");
        MinWidth = 520;
        MinHeight = 480;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        PlaceWindow();
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 52, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = default, UseAeroCaptionButtons = false });

        library = new LibraryView(this);
        current = library;
        root.Children.Add(stage);
        root.Children.Add(CaptionButtons());
        Content = root;
        StateChanged += (_, _) => Fit();
        Fit();
        Show(library);

        // Locked notebooks close when Nib has not been used for five minutes.
        away.Tick += async (_, _) =>
        {
            away.Stop();
            if (!Store.Vault.IsOpen) return;
            if (current is PageView { Locked: true }) Show(library);
            await Store.CloseVault();
        };
        Deactivated += (_, _) => away.Start();
        Activated += (_, _) => away.Stop();
        PreviewKeyDown += (_, e) => e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
    }

    private bool HandleKey(Key key, ModifierKeys with)
    {
        if (Keyboard.FocusedElement is TextBoxBase) return false;
        if (key is Key.Escape or Key.BrowserBack || (key == Key.Left && with == ModifierKeys.Alt)) { current.GoBack(); return true; }
        return current.Keys(key, with);
    }

    private void PlaceWindow()
    {
        var screen = SystemParameters.WorkArea;
        if (Tools.Set.Window is { Length: 4 } w && w[0] + w[2] > SystemParameters.VirtualScreenLeft + 100 && w[0] < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            w[1] > SystemParameters.VirtualScreenTop - 20 && w[1] < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            (Left, Top, Width, Height) = (w[0], w[1], Math.Max(MinWidth, w[2]), Math.Max(MinHeight, w[3]));
        else (Width, Height, WindowStartupLocation) = (Math.Min(1180, screen.Width * 0.9), Math.Min(820, screen.Height * 0.9), WindowStartupLocation.CenterScreen);
        if (Tools.Set.Maximized) WindowState = WindowState.Maximized;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var round = 2; // rounded corners, as other windows of Windows 11
        Native.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, sizeof(int));
    }

    /// <summary>A window that fills the screen reaches a little beyond its edges.</summary>
    private void Fit()
    {
        root.Margin = WindowState == WindowState.Maximized ? new Thickness(8, 8, 8, 8) : default;
        if (maximise != null) maximise.Data = Geometry.Parse(WindowState == WindowState.Maximized ? "M2.5,0.5 H10.5 V8.5 M0.5,2.5 H8.5 V10.5 H0.5 Z" : "M0.5,0.5 H10.5 V10.5 H0.5 Z");
    }

    private Path? maximise;
    private StackPanel CaptionButtons()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Height = 52 };
        Path Shape(string data) => new() { Data = Geometry.Parse(data), Stroke = Brushes.White, StrokeThickness = 1, Width = 11, Height = 11, SnapsToDevicePixels = true };
        void Add(Path shape, string name, string id, Action action, uint? hover = null)
        {
            var b = new Button { Content = shape, Style = (Style)Ui.Look("CaptionButton"), ToolTip = name };
            if (hover != null) b.Tag = Ui.Color(hover.Value);
            AutomationProperties.SetAutomationId(b, id);
            AutomationProperties.SetName(b, name);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += (_, _) => action();
            bar.Children.Add(b);
        }
        Add(Shape("M0.5,5.5 H10.5"), "Minimise", "Minimise", () => WindowState = WindowState.Minimized);
        Add(maximise = Shape("M0.5,0.5 H10.5 V10.5 H0.5 Z"), "Maximise or restore", "Maximise", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Add(Shape("M0.5,0.5 L10.5,10.5 M10.5,0.5 L0.5,10.5"), "Close", "CloseNib", Close, 0xFFC42B1C);
        return bar;
    }

    // ---- Screens ----

    public void Show(Screen screen)
    {
        if (current != screen) current.Left();
        current = screen;
        stage.Content = screen;
        screen.Opened();
    }

    public void ShowLibrary() => Show(library);

    public void OpenSettings(Screen from) => Show(new SettingsView(this, from));

    public void ComeForward()
    {
        if (WindowState == WindowState.Minimized) WindowState = Tools.Set.Maximized ? WindowState.Maximized : WindowState.Normal;
        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    private Popup? toast;
    /// <summary>A short message at the bottom that goes away by itself.</summary>
    public void Toast(string message)
    {
        if (toast != null) toast.IsOpen = false;
        var words = Ui.Text(message, 15);
        words.Foreground = Brushes.White;
        AutomationProperties.SetAutomationId(words, "Toast");
        var mine = toast = new Popup
        {
            PlacementTarget = root, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade, Placement = PlacementMode.Custom, IsHitTestVisible = false,
            CustomPopupPlacementCallback = (size, target, _) => [new CustomPopupPlacement(new Point((target.Width - size.Width) / 2, target.Height - size.Height - 90), PopupPrimaryAxis.None)],
            Child = new Border { Background = Ui.Color(0xEE232B2Cu), CornerRadius = new CornerRadius(22), Padding = new Thickness(20, 11, 20, 11), MaxWidth = 560, Child = words }
        };
        mine.IsOpen = true;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        timer.Tick += (_, _) => { timer.Stop(); mine.IsOpen = false; };
        timer.Start();
    }

    /// <summary>Does something with the notes, and says so if it fails.</summary>
    public async Task<bool> Work(Func<Task> action)
    {
        try { await action(); return true; }
        catch (Exception e) { Sheet.Say(this, "That did not work", Sentence(e.Message)); return false; }
    }
    private static string Sentence(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..] + (s.EndsWith('.') ? "" : ".");

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        current.Left();
        Tools.Set.Maximized = WindowState == WindowState.Maximized || (WindowState == WindowState.Minimized && Tools.Set.Maximized);
        if (RestoreBounds is { IsEmpty: false } b) Tools.Set.Window = [b.Left, b.Top, b.Width, b.Height];
        Tools.Save();
    }

    protected override void OnClosed(EventArgs e)
    {
        current.Finish();
        base.OnClosed(e);
    }
}
