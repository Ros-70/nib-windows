using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;

namespace Nib;

/// <summary>Only in the trial: the ready-made pen of Windows' desktop tools, to compare its delay with Nib's.</summary>
public sealed class CompareWindow : Window
{
    public CompareWindow()
    {
        Title = "Windows’ own pen line";
        (Width, Height, WindowStartupLocation) = (900, 620, WindowStartupLocation.CenterScreen);
        Background = Ui.Brush("Cream");
        var ink = new System.Windows.Controls.InkCanvas { Background = Brushes.White, DefaultDrawingAttributes = new DrawingAttributes { Color = Colors.Black, Width = 2.4, Height = 2.4, FitToCurve = false } };
        System.Windows.Input.Stylus.SetIsPressAndHoldEnabled(ink, false);
        var words = Ui.Text("Write here with the pen, then write the same in Nib. Which line stays closer to the tip? Nothing here is saved.", 15, "Ink", false, new Thickness(16, 12, 16, 12));
        var clear = Ui.Words("Clear", "ClearCompare", ink.Strokes.Clear);
        DockPanel.SetDock(clear, Dock.Right);
        var top = new DockPanel();
        top.Children.Add(clear);
        top.Children.Add(words);
        DockPanel.SetDock(top, Dock.Top);
        var all = new DockPanel();
        all.Children.Add(top);
        all.Children.Add(ink);
        Content = all;
    }
}
