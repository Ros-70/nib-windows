using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SkiaSharp;

namespace Nib;

/// <summary>A round button with a line drawing, and for tools a bar underneath in the colour they draw with.</summary>
public sealed class IconButton : Button
{
    public static readonly DependencyProperty IconProperty = Make<Geometry?>("Icon", null), SwatchProperty = Make<Brush?>("Swatch", null), HoverProperty = Make<Brush?>("Hover", null),
        ChosenProperty = Make<Brush?>("Chosen", null), IsOnProperty = Make("IsOn", false), HasSwatchProperty = Make("HasSwatch", false), ThicknessProperty = Make("Thickness", 1.8);
    private static DependencyProperty Make<T>(string name, T value) => DependencyProperty.Register(name, typeof(T), typeof(IconButton), new PropertyMetadata(value));
    public Geometry? Icon { get => (Geometry?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public Brush? Swatch { get => (Brush?)GetValue(SwatchProperty); set { SetValue(SwatchProperty, value); HasSwatch = value != null; } }
    public Brush? Hover { get => (Brush?)GetValue(HoverProperty); set => SetValue(HoverProperty, value); }
    public Brush? Chosen { get => (Brush?)GetValue(ChosenProperty); set => SetValue(ChosenProperty, value); }
    public bool IsOn { get => (bool)GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public bool HasSwatch { get => (bool)GetValue(HasSwatchProperty); set => SetValue(HasSwatchProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
}

/// <summary>The drawings on the buttons, the same as on Android.</summary>
public static class Icons
{
    public const string
        Pen = "M4,20 L5,15.5 L16,4.5 L19.5,8 L8.5,19 Z M13.5,7 L17,10.5", Eraser = "M8.5,19 L3.5,14 L14,3.5 L20.5,10 L11.5,19 Z M9,8.5 L15.5,15 M8.5,19 H20",
        Finger = "M9,12.5 V5 A1.5,1.5 0 0 1 12,5 V11 L16.5,11.8 A2.5,2.5 0 0 1 18.5,14.4 L17.8,20.5 H10.5 L6,15.5 A1.5,1.5 0 0 1 8,13.4 L9,14.2",
        Undo = "M9,5 L4,10 L9,15 M4,10 H14 A5,5 0 0 1 14,20 H9", Redo = "M15,5 L20,10 L15,15 M20,10 H10 A5,5 0 0 0 10,20 H15", Back = "M15,5 L8,12 L15,19",
        Previous = "M14,7 L9,12 L14,17", Next = "M10,7 L15,12 L10,17", More = "M12,5.4 V5.6 M12,11.9 V12.1 M12,18.4 V18.6", Paper = "M5,3 H19 V21 H5 Z M8,8 H16 M8,12 H16 M8,16 H16",
        Trash = "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7 M10,11 V16 M14,11 V16", Panel = "M4,4 H20 V20 H4 Z M4,14 H20 M7,17 H14", Lock = "M6,11 H18 V20 H6 Z M8.5,11 V8 A3.5,3.5 0 0 1 15.5,8 V11",
        Folder = "M3,6.5 C3,5.7 3.7,5 4.5,5 H9 L11,7.5 H19.5 C20.3,7.5 21,8.2 21,9 V17.5 C21,18.3 20.3,19 19.5,19 H4.5 C3.7,19 3,18.3 3,17.5 Z";
}


/// <summary>Small helpers for building Nib's screens.</summary>
public static class Ui
{
    public static object Look(string key) => Application.Current.FindResource(key);
    public static Brush Brush(string key) => (Brush)Look(key);
    public static Brush Color(int argb) { var b = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb)); b.Freeze(); return b; }
    public static Brush Color(uint argb) => Color(unchecked((int)argb));

    public static TextBlock Text(string text, double size = 16, string brush = "Ink", bool bold = false, Thickness margin = default, bool wrap = true) => new()
    {
        Text = text, FontSize = size, FontFamily = (FontFamily)Look("Roboto"), Foreground = Brush(brush), FontWeight = bold ? FontWeights.Medium : FontWeights.Normal, Margin = margin,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    /// <param name="id">For the automatic test and for screen readers.</param>
    public static IconButton Icon(string icon, string name, string id, Action action, bool light = false)
    {
        var b = new IconButton { Icon = Geometry.Parse(icon), ToolTip = name };
        if (icon == Icons.More) b.Thickness = 3;
        if (light) (b.Foreground, b.Hover, b.Chosen, b.Width, b.Height) = (Brush("Teal"), Color(0x142F5D62u), Color(0x2E2F5D62u), 44, 44);
        AutomationProperties.SetName(b, name);
        AutomationProperties.SetAutomationId(b, id);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => action();
        return b;
    }

    public static Button Words(string text, string id, Action action, string style = "TextButton")
    {
        var b = new Button { Content = text, Style = (Style)Look(style) };
        AutomationProperties.SetAutomationId(b, id);
        AutomationProperties.SetName(b, text);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => action();
        return b;
    }

    public static StackPanel Column(params UIElement[] parts) => Fill(new StackPanel(), parts);
    public static StackPanel Row(params UIElement[] parts) => Fill(new StackPanel { Orientation = Orientation.Horizontal }, parts);
    private static StackPanel Fill(StackPanel p, UIElement[] parts) { foreach (var x in parts) p.Children.Add(x); return p; }

    /// <summary>The dark bar at the top of every screen. Nib's window is moved by it, so there is no separate title bar.</summary>
    public static Border Bar(UIElement left, string title, UIElement? right, out TextBlock titleText)
    {
        titleText = Text(title, 20, "Ink", false, new Thickness(8, 0, 10, 0), false);
        titleText.Foreground = Brushes.White;
        var row = new Grid();
        foreach (var w in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        row.ColumnDefinitions[1].MaxWidth = 420;
        UIElement?[] parts = [left, titleText, Edition.Trial ? Badge() : null, null, right];
        for (var i = 0; i < parts.Length; i++) if (parts[i] is { } p) { Grid.SetColumn(p, i); row.Children.Add(p); }
        return new Border { Height = 52, Background = Brush("Teal"), Padding = new Thickness(6, 0, 146, 0), Child = row };
    }

    private static Border Badge()
    {
        var words = Text($"DEBUG {Edition.Version}", 12, "Ink", true, default, false);
        AutomationProperties.SetAutomationId(words, "DebugLabel");
        return new Border { Background = Brush("Amber"), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center, Child = words };
    }

    public static Border Card(UIElement content, Thickness padding) => new()
    {
        Background = Brushes.White, CornerRadius = new CornerRadius(12), Padding = padding, Child = content,
        Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.10 }
    };

    /// <summary>A panel under a button. It closes when something else is touched.</summary>
    public static Popup Panel(UIElement under, UIElement content) => new()
    {
        PlacementTarget = under, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade, HorizontalOffset = -14,
        Child = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(12), Margin = new Thickness(14, 4, 14, 20), Padding = new Thickness(16, 12, 16, 14), Child = content,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.28 }
        }
    };

    public static ContextMenu Menu(IEnumerable<(string Name, string Id, Action Action)> items)
    {
        var menu = new ContextMenu();
        foreach (var (name, id, action) in items)
        {
            var item = new MenuItem { Header = name };
            AutomationProperties.SetAutomationId(item, id);
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        return menu;
    }

    public static void Open(ContextMenu menu, UIElement under)
    {
        menu.PlacementTarget = under;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}

/// <summary>Something drawn with the same pens as the pages.</summary>
public sealed class Drawing(Action<SKCanvas, float, float> draw) : FrameworkElement
{
    protected override unsafe void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int w = (int)Math.Ceiling(ActualWidth * dpi), h = (int)Math.Ceiling(ActualHeight * dpi);
        using var bitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)dpi);
            draw(canvas, (float)ActualWidth, (float)ActualHeight);
        }
        var picture = BitmapSource.Create(w, h, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32, null, bitmap.GetPixels(), bitmap.ByteCount, bitmap.RowBytes);
        dc.DrawImage(picture, new Rect(0, 0, w / dpi, h / dpi));
    }
}

/// <summary>Shows how hard the pen presses, and up to where that counts as light.</summary>
public sealed class PressureMeter : FrameworkElement
{
    private readonly Tools tools;
    private float pressure;

    public PressureMeter(Tools tools)
    {
        this.tools = tools;
        Height = 72;
        AutomationProperties.SetAutomationId(this, "PressureMeter");
        Stylus.SetIsPressAndHoldEnabled(this, false);
        StylusDown += (_, e) => { CaptureStylus(); See(e); };
        StylusMove += (_, e) => See(e);
        StylusUp += (_, e) => { pressure = 0f; ReleaseStylusCapture(); InvalidateVisual(); e.Handled = true; };
    }

    private void See(StylusEventArgs e)
    {
        if (e.InAir) return;
        var points = e.GetStylusPoints(this);
        if (points.Count > 0) pressure = points[^1].PressureFactor;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double low = ActualHeight - 20, wide = ActualWidth;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, wide, ActualHeight));
        // The right end is somewhat more than usual writing.
        var most = tools.Set.UsualPressure * 1.6f;
        double At(float p) => wide * Math.Clamp(p / most, 0f, 1f);
        dc.DrawRoundedRectangle(Ui.Color(0xFFF1F1ECu), null, new Rect(0, 0, wide, low), 8, 8);
        dc.DrawRoundedRectangle(Ui.Color(0x55E8A33Du), null, new Rect(0, 0, At(tools.LightLimit), low), 8, 8);
        if (pressure > 0f) dc.DrawRoundedRectangle(Ui.Color(pressure <= tools.LightLimit ? 0xFFE8A33Du : 0xFF2F5D62u), null, new Rect(0, low * 0.3, Math.Max(At(pressure), 8), low * 0.4), 6, 6);
        FormattedText Words(string t) => new(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface((FontFamily)Ui.Look("Roboto"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 14, Ui.Brush("Faint"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(Words("Light: erases"), new Point(2, low + 2));
        var firm = Words("Firm: writes");
        dc.DrawText(firm, new Point(wide - firm.Width - 2, low + 2));
    }
}
