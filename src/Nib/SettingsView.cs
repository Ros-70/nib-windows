using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Nib;

/// <summary>The settings, and in a trial what Nib measures about the pen.</summary>
public sealed class SettingsView : Screen
{
    private readonly MainWindow window;
    private readonly Screen from;
    private readonly Tools tools;
    private readonly StackPanel column = new() { MaxWidth = 860, Margin = new Thickness(24, 8, 24, 40) };

    public SettingsView(MainWindow window, Screen from)
    {
        this.window = window;
        this.from = from;
        tools = window.Tools;
        var bar = Ui.Bar(Ui.Icon(Icons.Back, "Back", "Back", GoBack), "Settings", null, out _);
        var scroll = new ScrollViewer { Content = column, PanningMode = PanningMode.VerticalOnly, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        AutomationProperties.SetAutomationId(scroll, "SettingsScroll");
        var page = new DockPanel { Background = Ui.Brush("Cream") };
        DockPanel.SetDock(bar, Dock.Top);
        page.Children.Add(bar);
        page.Children.Add(scroll);
        Content = page;
        Fill();
    }

    public override void Finish() => from.Finish();
    public override void GoBack() => window.Show(from);

    private StackPanel Section(string name)
    {
        column.Children.Add(Ui.Text(name, 16, "Teal", true, new Thickness(4, 20, 0, 8)));
        var inside = new StackPanel();
        column.Children.Add(Ui.Card(inside, new Thickness(20, 10, 20, 14)));
        return inside;
    }

    private static void Switch(StackPanel to, string name, string id, string help, bool on, Action<bool> set)
    {
        var box = new CheckBox { Style = (Style)Ui.Look("Switch"), Content = name, IsChecked = on };
        AutomationProperties.SetAutomationId(box, id);
        box.Click += (_, _) => set(box.IsChecked == true);
        to.Children.Add(box);
        to.Children.Add(Ui.Text(help, 15, "Faint", false, new Thickness(0, 0, 70, 10)));
    }

    private void Fill()
    {
        var writing = Section("Writing");
        var rest = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        void ShowRest() => rest.Visibility = tools.Set.RestingEraser ? Visibility.Visible : Visibility.Collapsed;
        Switch(writing, "Rest the pen to erase", "RestingEraser", "Touch the page lightly and keep the pen still for a moment: it becomes an eraser. Lift it, or press harder, to write again.",
            tools.Set.RestingEraser, on => { tools.Change(s => s.RestingEraser = on); ShowRest(); });
        rest.Children.Add(Ui.Text("How long to rest"));
        var times = new WrapPanel();
        foreach (var (ms, name) in new[] { (300, "Short (0.3 s)"), (500, "Medium (0.5 s)"), (800, "Long (0.8 s)") })
        {
            var r = new RadioButton { Content = name, GroupName = "rest", IsChecked = tools.Set.RestTime == ms };
            AutomationProperties.SetAutomationId(r, $"Rest{ms}");
            r.Click += (_, _) => tools.Change(s => s.RestTime = ms);
            times.Children.Add(r);
        }
        rest.Children.Add(times);
        rest.Children.Add(Ui.Text("How much pressure still counts as light", 16, "Ink", false, new Thickness(0, 8, 0, 0)));
        var meter = new PressureMeter(tools);
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = tools.Set.RestLightness };
        AutomationProperties.SetAutomationId(slider, "RestLightness");
        slider.ValueChanged += (_, e) => { tools.Change(s => s.RestLightness = (int)Math.Round(e.NewValue)); meter.InvalidateVisual(); };
        rest.Children.Add(slider);
        rest.Children.Add(Ui.Text("Try your pen here. In the orange part it erases, beyond it writes. Nib learns your usual pressure while you write.", 15, "Faint", false, new Thickness(0, 0, 0, 8)));
        rest.Children.Add(meter);
        writing.Children.Add(rest);
        ShowRest();
        Switch(writing, "Hold still to tidy a drawn shape", "TidyShapes", "With the pen, draw a rough shape and keep the pen still at the end.", tools.Set.TidyShapes, on => tools.Change(s => s.TidyShapes = on));
        Switch(writing, "Quick ink", "QuickInk", "The line follows the pen more closely. Switch it off if you see flickering.", tools.Set.FastInk, on => tools.Change(s => s.FastInk = on));

        Section("Eraser").Children.Add(PageView.EraserChoices(tools));

        if (Edition.Trial) Trial();

        var about = Section("About Nib");
        var version = Ui.Text($"Version {Edition.FullVersion}", 17, "Ink", false, new Thickness(0, 6, 0, 4));
        AutomationProperties.SetAutomationId(version, "Version");
        about.Children.Add(version);
        about.Children.Add(Ui.Text(Edition.Trial ? "This is a trial. It keeps its notes apart from the real Nib. Your notes stay on this laptop." : "Your notes stay on this laptop.", 15, "Faint", false, new Thickness(0, 0, 0, 6)));
    }

    private void Trial()
    {
        var box = Section("For this trial");
        var facts = (from as PageView)?.Facts;
        string Report() => facts == null || facts.ReadingsPerSecond == 0
            ? "Open a notebook, write a few lines with the pen, then open Settings from there. This box then shows what Nib measured."
            : string.Join("\n",
                $"Pen: {facts.ReadingsPerSecond:F0} readings a second{(facts.Fine ? ", finer than the screen's pixels" : "")}",
                $"From the pen's reading to the finished picture: usually {facts.Usual:F1} ms, at times {facts.Slow:F1} ms",
                $"Windows draws the newest piece of the line: {(facts.Trail ? tools.Set.FastInk ? "yes" : "switched off with Quick ink" : "not available")}",
                $"Graphics chip: {(facts.Software ? "not used" : "used")}",
                $"Pressure seen: {facts.Lowest * 100:F0} to {facts.Highest * 100:F0} %, your usual {tools.Set.UsualPressure * 100:F0} %, light up to {tools.LightLimit * 100:F0} %",
                $"Buttons seen: {(facts.Buttons.Length > 0 ? facts.Buttons : "none yet")}");
        var words = Ui.Text(Report(), 15, "Ink", false, new Thickness(0, 6, 0, 6));
        words.LineHeight = 24;
        AutomationProperties.SetAutomationId(words, "TrialFacts");
        box.Children.Add(words);
        var copy = Ui.Words("Copy these details", "CopyFacts", () => { try { Clipboard.SetText($"Nib {Edition.FullVersion}\n{Report()}"); window.Toast("Copied. You can paste them into the chat."); } catch (System.Runtime.InteropServices.COMException) { } });
        var compare = Ui.Words("Try Windows’ own pen line", "Compare", () => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--compare") { UseShellExecute = false }));
        var row = new WrapPanel { Margin = new Thickness(-14, 0, 0, 0) };
        row.Children.Add(copy);
        row.Children.Add(compare);
        box.Children.Add(row);
        box.Children.Add(Ui.Text("The second button opens a small window that draws with the ready-made pen of Windows’ desktop tools, to compare its delay with Nib’s.", 15, "Faint", false, new Thickness(0, 2, 0, 4)));
    }
}
