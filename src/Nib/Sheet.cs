using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Nib;

/// <summary>A question or message on a white card, with the rest of Nib dimmed behind it.</summary>
public sealed class Sheet : Window
{
    private Sheet(Window owner, string title, UIElement content, double wide, params (string Name, string Id, Func<bool> Action, bool Strong)[] buttons)
    {
        Owner = owner;
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Ui.Color(0x80101A1Bu);
        if (owner.Content is FrameworkElement inside)
        {
            // Exactly over Nib's window, also when that fills the screen.
            var corner = inside.PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(owner);
            (Left, Top, Width, Height) = (corner.X / dpi.DpiScaleX, corner.Y / dpi.DpiScaleY, inside.ActualWidth, inside.ActualHeight);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        foreach (var (name, id, action, strong) in buttons)
        {
            var b = Ui.Words(name, id, () => { if (action()) Close(); }, strong ? "StrongButton" : "TextButton");
            b.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(b);
        }
        var heading = Ui.Text(title, 20, "Ink", true, new Thickness(0, 0, 0, 12));
        AutomationProperties.SetAutomationId(heading, "SheetTitle");
        Content = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(26, 22, 26, 20), MaxWidth = wide, Margin = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MinWidth = Math.Min(wide, 320),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.35 }, Child = Ui.Column(heading, content, row)
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            if (e.Key == Key.Enter && buttons.Length > 0 && !(Keyboard.FocusedElement is TextBox { AcceptsReturn: true }) && buttons[^1].Action()) Close();
        };
    }

    public static void Say(Window owner, string title, string message, string button = "OK") =>
        new Sheet(owner, title, Ui.Text(message), 520, (button, "SheetOk", () => true, true)).ShowDialog();

    public static bool Confirm(Window owner, string title, string message, string yes)
    {
        var said = false;
        new Sheet(owner, title, Ui.Text(message), 520, ("Cancel", "SheetCancel", () => true, false), (yes, "SheetOk", () => said = true, true)).ShowDialog();
        return said;
    }

    public static string? AskName(Window owner, string title, string hint, string now)
    {
        string? answer = null;
        var box = new TextBox { Text = now, Width = 380, MaxLength = 200 };
        AutomationProperties.SetAutomationId(box, "SheetText");
        AutomationProperties.SetName(box, hint);
        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        new Sheet(owner, title, Ui.Column(Ui.Text(hint, 14, "Faint"), box), 460, ("Cancel", "SheetCancel", () => true, false),
            ("OK", "SheetOk", () => { answer = box.Text.Trim(); return true; }, true)).ShowDialog();
        return answer;
    }

    /// <summary>Asks for the password until it is right. False when the person gives up.</summary>
    public static bool Password(Window owner, NoteStore store)
    {
        var open = false;
        var box = new PasswordBox { Width = 380 };
        AutomationProperties.SetAutomationId(box, "SheetPassword");
        var wrong = Ui.Text("That is not the right password", 14);
        wrong.Foreground = Ui.Color(0xFFC62828u);
        wrong.Visibility = Visibility.Hidden;
        box.Loaded += (_, _) => box.Focus();
        box.PasswordChanged += (_, _) => wrong.Visibility = Visibility.Hidden;
        new Sheet(owner, "Enter your Nib password", Ui.Column(box, wrong), 460, ("Cancel", "SheetCancel", () => true, false), ("Open", "SheetOk", () =>
        {
            var word = box.Password;
            Mouse.OverrideCursor = Cursors.Wait;
            try { open = Task.Run(() => store.OpenVault(word)).GetAwaiter().GetResult(); } finally { Mouse.OverrideCursor = null; }
            if (!open) { wrong.Visibility = Visibility.Visible; box.SelectAll(); }
            return open;
        }, true)).ShowDialog();
        return open;
    }
}
