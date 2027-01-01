using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Nib;
using Nib.Drive;
using Nib.Tests;
using SkiaSharp;

// Uses the real, installed app with a simulated pen, fingers and mouse, in landscape and portrait, and takes pictures.
// Arguments: Nib.exe, the Android backup, the folder for pictures, and what to do.
var (exe, backup, shots, part) = (args[0], Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), args[3]);
Directory.CreateDirectory(shots);
var nib = new Driver(exe, shots);
try
{
    switch (part)
    {
        case "first": First(); break;
        case "again": Again(); break;
        case "trail": Trail(); break;
        case "big": Big(); break;
    }
    Console.WriteLine($"{part}: " + (nib.Wrong == 0 ? "everything worked" : $"{nib.Wrong} things are wrong"));
    return nib.Wrong;
}
catch (Exception e)
{
    Console.WriteLine(e);
    nib.Shot("failed-" + part);
    nib.Kill();
    return 1;
}

void First()
{
    nib.Start();
    nib.Check(nib.Text("DebugLabel").StartsWith("DEBUG"), "the trial says that it is one");
    nib.Shot("library-empty");
    nib.Tap("NewNotebook");
    nib.Type("SheetText", "Trial writing");
    nib.Shot("new-notebook");
    nib.Tap("SheetOk");
    var page = nib.Page();
    nib.WaitFor(() => nib.Text("Status").StartsWith("Ready"), "handwriting is ready");

    // ---- Writing ----
    nib.Write("hello", 1);
    nib.Write("order the pumps", 2);
    nib.Write("room 24", 3);
    nib.WaitFor(() => nib.Value("ReadText").ToLower() == "hello\norder the pumps\nroom 24", () => "the writing is read: " + nib.Value("ReadText"));
    Console.WriteLine("status: " + nib.Text("Status"));
    Hand.PenAway();
    nib.Shot("writing");

    // While the pen is still down, the line is already there.
    var y = page.Top + page.Height * 0.62f;
    nib.Stroke(Hand.Line(page.Left + page.Width * .3f, y, page.Left + page.Width * .6f, y + 40, 60), beforeLift: () =>
    {
        Thread.Sleep(150);
        nib.Check(nib.Ink(page.Left + page.Width * .45f, y + 20, 14), "the line is shown while the pen is down");
        nib.Shot("pen-down");
    });
    Thread.Sleep(150);
    nib.Check(nib.Ink(page.Left + page.Width * .45f, y + 20, 14), "the line stays after the pen lifts");

    // ---- Resting eraser ----
    nib.Stroke(Hand.Line(page.Left + page.Width * .45f, y - 40, page.Left + page.Width * .45f, y + 80), force: .06f, wait: 900, beforeLift: () => { Thread.Sleep(120); nib.Shot("resting-eraser"); });
    Thread.Sleep(200);
    Hand.PenAway();
    Hand.MouseTo(page.Left + 5, page.Bottom - 5);
    nib.Check(!nib.Ink(page.Left + page.Width * .45f, y + 20, 6), "resting the pen erased a gap");
    nib.Check(nib.Ink(page.Left + page.Width * .35f, y + 7, 14), "the rest of the line is still there");
    nib.Shot("erased-gap");
    nib.Tap("Undo");
    Thread.Sleep(300);
    nib.Check(nib.Ink(page.Left + page.Width * .45f, y + 20, 14), "undo brings it back");
    // The button on the pen removes the whole stroke.
    nib.Stroke(Hand.Line(page.Left + page.Width * .5f, y - 30, page.Left + page.Width * .5f, y + 90), button: true);
    Thread.Sleep(200);
    Hand.PenAway();
    Hand.MouseTo(page.Left + 5, page.Bottom - 5);
    nib.Check(!nib.Ink(page.Left + page.Width * .35f, y + 7, 14), "the pen's button erased the stroke");

    // ---- Pens ----
    nib.Tap("Pen");
    nib.Shot("pen-choices");
    nib.Tap("ColourRed");
    nib.Tap("Brush");
    nib.Shot("pen-choices-changed");
    nib.Stroke([.. Enumerable.Range(0, 80).Select(i => (page.Left + page.Width * (.3f + i * .004f), y + 40 * MathF.Sin(i / 8f)))], forceAt: i => .15f + .5f * MathF.Abs(MathF.Sin(i / 12f)));
    Hand.PenAway();
    nib.Shot("brush");
    nib.Tap("Undo");
    nib.Tap("Pen");
    nib.Tap("Preset1");
    nib.Tap("Eraser");
    nib.Tap("Eraser");
    nib.Shot("eraser-choices");
    nib.Tap("EraserWhole");
    nib.Tap("Pen");

    // ---- A rough shape, held still ----
    float left = page.Left + page.Width * .6f, top = y - 30, right = left + 230, bottom = top + 120;
    nib.Stroke([.. Hand.Line(left, top, right, top + 5), .. Hand.Line(right, top + 5, right - 4, bottom), .. Hand.Line(right - 4, bottom, left + 3, bottom - 4), .. Hand.Line(left + 3, bottom - 4, left + 2, top + 6)], hold: 800);
    Thread.Sleep(200);
    Hand.PenAway();
    nib.Shot("tidied-shape");

    // ---- Mouse, keys and wheel ----
    Hand.Mouse(Hand.Line(page.Left + page.Width * .35f, y + 130, page.Left + page.Width * .5f, y + 130));
    Console.WriteLine(Hand.UnderMouse());
    nib.Check(nib.Ink(page.Left + page.Width * .42f, y + 130, 8), "the mouse draws");
    Hand.Keys(0x11, 0x5A);
    Thread.Sleep(250);
    Hand.MouseTo(page.Left + 5, page.Bottom - 5);
    nib.Check(!nib.Ink(page.Left + page.Width * .42f, y + 130, 8), "Ctrl+Z takes it back");
    Hand.Wheel(page.Left + page.Width / 2, page.Top + 200, -360);
    nib.Shot("scrolled");
    Hand.Wheel(page.Left + page.Width / 2, page.Top + 200, 1200);

    // ---- Fingers ----
    Thread.Sleep(700);
    float cx = page.Left + page.Width / 2, cy = page.Top + page.Height / 2;
    Hand.Fingers(Hand.Line(cx - 60, cy, cx - 220, cy), Hand.Line(cx + 60, cy, cx + 220, cy));
    Thread.Sleep(400);
    nib.Shot("zoomed");
    Hand.Fingers(Hand.Line(cx - 260, cy, cx - 40, cy), Hand.Line(cx + 260, cy, cx + 40, cy));
    Thread.Sleep(400);
    Hand.Fingers(Hand.Line(cx + 200, cy, cx - 200, cy + 6));
    nib.WaitFor(() => nib.Text("PageLabel") == "2 of 2", "a swipe adds the next page");
    Thread.Sleep(300);
    nib.Tap("Paper");
    nib.Shot("paper-choices");
    nib.Tap("Paper2");
    nib.Write("water", 2);
    Hand.PenAway();
    nib.WaitFor(() => nib.Value("ReadText").ToLower() == "water", "the second page is read");
    nib.Shot("second-page");

    // ---- Settings ----
    nib.Tap("PageMore");
    nib.Tap("MenuSettings");
    nib.Shot("settings");
    nib.ScrollDown("SettingsScroll");
    nib.Shot("settings-end");
    Console.WriteLine("measured here:\n" + nib.Text("TrialFacts"));
    nib.Tap("Back");
    nib.Check(nib.Text("PageLabel") == "2 of 2", "the page is still open after the settings");

    // ---- Portrait and a small window ----
    nib.Resize(820, 1000);
    nib.Shot("portrait-page");
    nib.Tap("Back");
    nib.Shot("portrait-library");
    nib.Resize(560, 700);
    nib.Shot("small-library");
    nib.Maximise();
    nib.Shot("library");

    // ---- A backup from Android ----
    nib.Tap("LibraryMore");
    nib.Shot("library-menu");
    nib.Tap("MenuRestore");
    nib.ChooseFile(backup);
    nib.Shot("restore-question");
    nib.Tap("SheetOk");
    nib.WaitFor(() => nib.Names("Notebook").SequenceEqual(["Trial"]), () => "the Android notebook is there: " + string.Join(", ", nib.Names("Notebook")));
    Thread.Sleep(500);
    nib.Shot("restored-library");
    nib.Tap("Notebook");
    nib.WaitFor(() => nib.Text("PageLabel") == "1 of 3", "its three pages are there");
    nib.WaitFor(() => nib.Text("Status").StartsWith("Read"), "its writing is read");
    nib.Shot("restored-1");
    nib.Tap("NextPage");
    nib.WaitFor(() => nib.Text("PageLabel") == "2 of 3", "page 2");
    Thread.Sleep(600);
    nib.Shot("restored-2");
    nib.Tap("NextPage");
    nib.WaitFor(() => nib.Text("PageLabel") == "3 of 3", "page 3");
    Thread.Sleep(600);
    nib.Shot("restored-3");
    nib.Check(nib.Value("ReadText").Contains("Approved") && nib.Value("ReadText").Contains("Request"), "typed text is there");
    nib.Tap("Back");
    nib.Tap("LibraryMore");
    nib.Tap("MenuUndoRestore");
    nib.Tap("SheetOk");
    nib.WaitFor(() => nib.Names("Notebook").SequenceEqual(["Trial writing"]), "undoing the restore brings the first notebook back");
    nib.Stop();
}

// After installing over it: the notes are still there and can be written on.
void Again()
{
    nib.Start();
    nib.WaitFor(() => nib.Names("Notebook").SequenceEqual(["Trial writing"]), "the notebook is still there after an update");
    nib.Tap("Notebook");
    nib.WaitFor(() => nib.Text("PageLabel") == "2 of 2", "it opens at the page that was open last");
    nib.WaitFor(() => nib.Value("ReadText").ToLower() == "water", "its text is still there");
    nib.Tap("PreviousPage");
    nib.WaitFor(() => nib.Value("ReadText").ToLower().StartsWith("hello\norder the pumps\nroom 24"), () => "page 1 is complete: " + nib.Value("ReadText"));
    nib.Shot("after-update");
    nib.Stop();
}

// Everything larger, as on a laptop with a small sharp screen.
void Big()
{
    if (!Hand.Scale(2)) { Console.WriteLine("the scale of this screen cannot be changed"); return; }
    Thread.Sleep(1500);
    nib.Start();
    nib.Check(nib.Dpi == 144, $"the screen is at 150 % ({nib.Dpi})");
    nib.Shot("big-library");
    nib.Tap("Notebook");
    nib.WaitFor(() => nib.Text("PageLabel").Contains(" of "), "the notebook opens");
    var page = nib.Page();
    nib.WaitFor(() => nib.Text("Status").StartsWith("Read"), "handwriting is ready");
    var (x, y) = (page.Left + page.Width * .3f, page.Top + page.Height * .75f);
    nib.Stroke(Hand.Line(x, y, x + 300, y + 30, 60), beforeLift: () =>
    {
        Thread.Sleep(150);
        nib.Check(nib.Ink(x + 150, y + 15, 5), "the line is exactly under the pen");
    });
    Thread.Sleep(300);
    Hand.PenAway();
    nib.Write("meeting at ten", 2);
    nib.WaitFor(() => nib.Value("ReadText").ToLower().Contains("meeting at ten"), "writing at 150 % is read");
    Hand.PenAway();
    nib.Shot("big-page");
    nib.Tap("Undo");
    nib.Tap("Undo");
    nib.Tap("Pen");
    nib.Shot("big-pen-choices");
    nib.Tap("PageMore");
    nib.Shot("big-page-menu");
    nib.Tap("MenuSettings");
    nib.Shot("big-settings");
    nib.Tap("Back");
    nib.Stop();
    Hand.Scale(0);

    // Windows' ready-made pen, for comparison.
    nib.StartPlain("--compare");
    nib.Stroke(Hand.Line(700, 400, 1100, 500, 40));
    Thread.Sleep(400);
    nib.Shot("compare");
    nib.Check(nib.Ink(900, 450, 20), "the window for comparing draws");
    nib.Kill();
}

// Is the line that Windows itself draws really there? Only on machines that can show it.
void Trail()
{
    nib.Start("--only-trail");
    nib.Tap("NewNotebook");
    nib.Type("SheetText", "Trail");
    nib.Tap("SheetOk");
    var page = nib.Page();
    nib.Stroke(Hand.Line(page.Left + 300, page.Top + 200, page.Left + 700, page.Top + 300, 60), beforeLift: () =>
    {
        Thread.Sleep(200);
        Console.WriteLine("ink trail alone: " + (nib.Ink(page.Left + 500, page.Top + 250, 20) ? "visible" : "not visible on this machine"));
        nib.Shot("trail-only");
    });
    nib.Kill();
}

public sealed class Driver(string exe, string shots)
{
    public int Wrong;
    private Process? process;
    private IntPtr window;

    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref Hand.Point p);
    [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool paint);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref Header h, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, uint how);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr o);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; }

    public void Start(string arguments = "")
    {
        var t = Stopwatch.StartNew();
        process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })!;
        WaitFor(() => { process.Refresh(); return process.MainWindowHandle != IntPtr.Zero && Find("NewNotebook", 0) != null; }, "Nib opens", 60);
        Console.WriteLine($"opened after {t.ElapsedMilliseconds} ms");
        window = process.MainWindowHandle;
        Thread.Sleep(600);
    }

    public uint Dpi => GetDpiForWindow(window);
    public void StartPlain(string arguments) { process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })!; Thread.Sleep(4000); }

    public void Stop()
    {
        Tap("CloseNib");
        if (!process!.WaitForExit(15_000)) throw new Exception("Nib did not close");
        Check(process.ExitCode == 0, "Nib closes normally" + (process.ExitCode == 0 ? "" : $" ({process.ExitCode:X8})"));
        var crash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nib DEBUG notes", "last-crash.txt");
        if (File.Exists(crash)) throw new Exception("Nib had a fault:\n" + File.ReadAllText(crash));
    }

    public void Kill() { try { process?.Kill(); process?.WaitForExit(5000); } catch (InvalidOperationException) { } }

    private AutomationElement? Find(string id, double seconds = 12)
    {
        var end = DateTime.Now.AddSeconds(seconds);
        var mine = new PropertyCondition(AutomationElement.ProcessIdProperty, process!.Id);
        do
        {
            try
            {
                foreach (AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children, mine))
                    if (top.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id)) is { } found && !found.Current.IsOffscreen) return found;
            }
            catch (Exception e) when (e is ElementNotAvailableException or COMException) { }
            if (seconds > 0) Thread.Sleep(80);
        } while (DateTime.Now < end);
        return null;
    }
    private AutomationElement Need(string id) => Find(id) ?? throw new Exception($"not on the screen: {id}");

    public void Tap(string id)
    {
        var e = Need(id);
        if (e.TryGetCurrentPattern(InvokePattern.Pattern, out var p)) Task.Run(() => { try { ((InvokePattern)p).Invoke(); } catch (ElementNotAvailableException) { } });
        else { var r = e.Current.BoundingRectangle; Hand.Click(r.X + r.Width / 2, r.Y + r.Height / 2); }
        Thread.Sleep(450);
    }

    public string Text(string id) => Need(id).Current.Name;
    public string Value(string id) => ((ValuePattern)Need(id).GetCurrentPattern(ValuePattern.Pattern)).Current.Value.Replace("\r", "");
    public void Type(string id, string text) { ((ValuePattern)Need(id).GetCurrentPattern(ValuePattern.Pattern)).SetValue(text); Thread.Sleep(150); }
    public List<string> Names(string id)
    {
        var all = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
        return [.. all.Cast<AutomationElement>().Select(e => e.Current.Name)];
    }
    public void ScrollDown(string id) { ((ScrollPattern)Need(id).GetCurrentPattern(ScrollPattern.Pattern)).SetScrollPercent(ScrollPattern.NoScroll, 100); Thread.Sleep(300); }

    /// <summary>Windows' own window for choosing a file.</summary>
    public void ChooseFile(string file)
    {
        AutomationElement? name = null;
        WaitFor(() => (name = AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "1148"),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)))) != null, "the window for choosing a file");
        ((ValuePattern)name!.GetCurrentPattern(ValuePattern.Pattern)).SetValue(file);
        name.SetFocus();
        Hand.Keys(0x0D);
        Thread.Sleep(900);
    }

    public (float Left, float Top, float Width, float Height, float Bottom) Page()
    {
        var r = Need("Page").Current.BoundingRectangle;
        return ((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height, (float)r.Bottom);
    }

    /// <summary>Writes on a ruled line of the page that fills the window's width or is in its middle.</summary>
    public void Write(string text, int rule)
    {
        var page = Page();
        var scale = GetDpiForWindow(window) / 96f;
        var zoom = Math.Min(scale, page.Width / 1000f);
        var left = page.Left + Math.Max(0, (page.Width - 1000 * zoom) / 2) + 60 * zoom;
        foreach (var s in Strokes.Write(text, left, page.Top + rule * 52 * zoom, 31 * zoom, rule)) Hand.Stroke([.. s.Points.Select(p => (p.X, p.Y))]);
    }

    public void Stroke(List<(float X, float Y)> way, float force = .4f, int wait = 0, bool button = false, Action? beforeLift = null, int hold = 0, Func<int, float>? forceAt = null) =>
        Hand.Stroke(way, force, wait, button, beforeLift, hold, forceAt);

    public void Resize(int w, int h)
    {
        ShowWindow(window, 9);
        Thread.Sleep(300);
        MoveWindow(window, 10, 0, w, Math.Min(h, GetSystemMetrics(1)), true);
        Thread.Sleep(600);
    }
    public void Maximise() { ShowWindow(window, 3); Thread.Sleep(600); }

    public void Check(bool good, string what)
    {
        Console.WriteLine((good ? "ok   " : "WRONG ") + what);
        if (good) return;
        Wrong++;
        Shot($"wrong-{Wrong}");
    }
    public void WaitFor(Func<bool> good, string what, double seconds = 12) => WaitFor(good, () => what, seconds);
    public void WaitFor(Func<bool> good, Func<string> what, double seconds = 12)
    {
        var end = DateTime.Now.AddSeconds(seconds);
        while (DateTime.Now < end)
        {
            try { if (good()) { Console.WriteLine("ok   " + what()); return; } } catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or COMException) { }
            Thread.Sleep(100);
        }
        throw new Exception("waited in vain: " + what());
    }

    private static SKBitmap Screen(int x, int y, int w, int h)
    {
        var screen = GetDC(IntPtr.Zero);
        var dc = CreateCompatibleDC(screen);
        var head = new Header { Size = Marshal.SizeOf<Header>(), Width = w, Height = -h, Planes = 1, Bits = 32 };
        var bitmap = CreateDIBSection(dc, ref head, 0, out var bits, IntPtr.Zero, 0);
        var old = SelectObject(dc, bitmap);
        BitBlt(dc, 0, 0, w, h, screen, x, y, 0x00CC0020 | 0x40000000);
        var made = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque);
        unsafe { Buffer.MemoryCopy((void*)bits, (void*)made.GetPixels(), (long)w * h * 4, (long)w * h * 4); }
        SelectObject(dc, old);
        DeleteObject(bitmap);
        DeleteDC(dc);
        ReleaseDC(IntPtr.Zero, screen);
        return made;
    }

    /// <summary>Is there dark ink near this place on the screen?</summary>
    public bool Ink(float x, float y, int around)
    {
        using var b = Screen((int)x - around, (int)y - around, 2 * around, 2 * around);
        for (var i = 0; i < b.Width; i++) for (var k = 0; k < b.Height; k++) if (b.GetPixel(i, k) is { Red: < 90, Green: < 90, Blue: < 90 }) return true;
        return false;
    }

    public void Shot(string name)
    {
        using var b = Screen(0, 0, GetSystemMetrics(0), GetSystemMetrics(1));
        using var s = File.Create(Path.Combine(shots, name + ".png"));
        b.Encode(s, SKEncodedImageFormat.Png, 90);
    }
}
