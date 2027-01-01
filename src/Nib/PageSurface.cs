using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SharpGen.Runtime;
using SkiaSharp;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using static Nib.Native;
using AlphaMode = Vortice.DXGI.AlphaMode;
using BitmapInterpolationMode = Vortice.Direct2D1.BitmapInterpolationMode;

namespace Nib;

/// <summary>What the trial measures about the pen on this laptop.</summary>
public sealed class PenFacts
{
    public double ReadingsPerSecond { get; internal set; }
    /// <summary>From the pen's reading to the moment its picture is handed to Windows, in ms: usual and slow.</summary>
    public double Usual { get; internal set; }
    public double Slow { get; internal set; }
    public bool Trail { get; internal set; }
    public bool Software { get; internal set; }
    public float Lowest { get; internal set; } = 1f;
    public float Highest { get; internal set; }
    public bool Fine { get; internal set; }
    public string Buttons { get; internal set; } = "";
}

/// <summary>
/// The page on the screen. It is a window of its own inside Nib's window, so that pen positions arrive without detours and the
/// line is shown as early as Windows can. The newest piece of the line is drawn by Windows itself (its "ink trail").
/// </summary>
public sealed unsafe class PageSurface : HwndHost, ICanvasView
{
    private const int FrameReady = WM_APP + 1;
    private static readonly Color4 Desk = Rgb(0xFFB9BFC1);

    public InkCanvas Canvas { get; }
    private readonly Tools tools;
    public PenFacts Facts { get; } = new();

    private IntPtr window;
    private int width, height;
    private readonly TileLayer tiles = new();
    private readonly DispatcherTimer timer = new(DispatcherPriority.Input);

    public PageSurface(Tools tools)
    {
        this.tools = tools;
        Canvas = new InkCanvas(tools, this);
        timer.Tick += (_, _) => { timer.Stop(); Canvas.Tick(PenClock.Now); Schedule(); };
        tools.Changed += () => { ResetCursor(); };
        Focusable = false;
    }

    private static Color4 Rgb(uint argb) => new((argb >> 16 & 255) / 255f, (argb >> 8 & 255) / 255f, (argb & 255) / 255f, (argb >> 24) / 255f);

    // ---- The window ----

    private static bool registered;
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        var instance = GetModuleHandleW(null);
        if (!registered)
        {
            var c = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), hInstance = instance, lpszClassName = "NibPage", lpfnWndProc = GetProcAddress(GetModuleHandleW("user32.dll"), "DefWindowProcW") };
            RegisterClassExW(ref c);
            registered = true;
        }
        const int child = 0x40000000, visible = 0x10000000, clip = 0x04000000;
        window = CreateWindowExW(0, "NibPage", "Page", child | visible | clip, 0, 0, 10, 10, parent.Handle, IntPtr.Zero, instance, IntPtr.Zero);
        if (window == IntPtr.Zero) throw new InvalidOperationException("the page could not be made");
        // No rings and circles from Windows around a resting pen or finger.
        var off = 0;
        for (var i = 1; i <= 11; i++) SetWindowFeedbackSetting(window, i, 0, sizeof(int), &off);
        return new HandleRef(this, window);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        timer.Stop();
        ReleaseScreen();
        tiles.Dispose();
        DestroyWindow(hwnd.Handle);
        window = IntPtr.Zero;
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        handled = true;
        switch (msg)
        {
            case WM_SIZE: Resized(); return IntPtr.Zero;
            case WM_PAINT: ValidateRect(hwnd, IntPtr.Zero); Render(); return IntPtr.Zero;
            case WM_ERASEBKGND: return 1;
            case FrameReady: waiting = false; if (wanted) Render(); return IntPtr.Zero;
            case WM_SETCURSOR: SetCursor(Canvas.Writing && penDown ? IntPtr.Zero : PageCursor()); return 1;
            // Keeping the pen still must not become a right-click.
            case WM_TABLET_QUERYSYSTEMGESTURESTATUS: return 0x1 | 0x8 | 0x100 | 0x200 | 0x10000;
            case WM_POINTERDOWN or WM_POINTERUPDATE or WM_POINTERUP: if (PointerMessage(msg, (uint)(w.ToInt64() & 0xFFFF))) return IntPtr.Zero; break;
            case WM_POINTERLEAVE: return IntPtr.Zero;
            case WM_POINTERCAPTURECHANGED: Canvas.Cancel((uint)(w.ToInt64() & 0xFFFF)); penDown = false; Schedule(); return IntPtr.Zero;
            case WM_LBUTTONDOWN or WM_LBUTTONUP or WM_MOUSEMOVE or WM_MBUTTONDOWN or WM_MBUTTONUP: if (MouseMessage(msg, l)) return IntPtr.Zero; break;
            case WM_CAPTURECHANGED: Canvas.Cancel(Mouse); panning = false; return IntPtr.Zero;
            case WM_MOUSEWHEEL or WM_MOUSEHWHEEL:
                var at = new POINT { X = (short)(l.ToInt64() & 0xFFFF), Y = (short)(l.ToInt64() >> 16 & 0xFFFF) };
                ScreenToClient(hwnd, ref at);
                Wheel((short)(w.ToInt64() >> 16 & 0xFFFF), at.X, at.Y, msg == WM_MOUSEHWHEEL);
                return IntPtr.Zero;
        }
        handled = false;
        return IntPtr.Zero;
    }

    private float Density => window == IntPtr.Zero ? 1f : Math.Max(0.5f, GetDpiForWindow(window) / 96f);

    private void Resized()
    {
        GetClientRect(window, out var r);
        if (r.Right <= 0 || r.Bottom <= 0) return;
        (width, height) = (r.Right, r.Bottom);
        if (swap == null) { try { MakeScreen(); } catch (SharpGenException e) { Trace.WriteLine(e); ReleaseScreen(); return; } }
        else ResizeScreen();
        Canvas.Resize(width, height, Density);
        Render();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ResetCursor();
        if (width > 0) Canvas.Resize(width, height, Density);
    }

    // ---- Pen and fingers ----

    private const uint Mouse = uint.MaxValue;
    private bool penDown, panning;
    private (int X, int Y) panFrom;
    private readonly POINTER_PEN_INFO[] history = new POINTER_PEN_INFO[256];
    private POINT origin;

    private bool PointerMessage(int msg, uint id)
    {
        if (!GetPointerType(id, out var type)) return false;
        origin = default;
        ClientToScreen(window, ref origin);
        if (type == PT_PEN)
        {
            if (!GetPointerPenInfo(id, out var pen)) return false;
            var flags = pen.pointerInfo.pointerFlags;
            var touching = (flags & POINTER_FLAG_INCONTACT) != 0;
            if (msg == WM_POINTERUP && (flags & POINTER_FLAG_CANCELED) != 0) Canvas.Cancel(id);
            else if (msg == WM_POINTERDOWN)
            {
                penDown = true;
                See(pen);
                var (x, y) = Place(pen.pointerInfo);
                Canvas.Down(id, Pointer.Pen, x, y, Pressure(pen), Time(pen.pointerInfo), (pen.penFlags & (PEN_FLAG_BARREL | PEN_FLAG_INVERTED | PEN_FLAG_ERASER)) != 0);
                SetCursor(IntPtr.Zero);
            }
            else if (msg == WM_POINTERUP)
            {
                penDown = false;
                var (x, y) = Place(pen.pointerInfo);
                Canvas.Up(id, x, y, Time(pen.pointerInfo));
            }
            else if (!touching) Canvas.PenHovers(Time(pen.pointerInfo));
            else
            {
                // All positions since the last message, the oldest first.
                var count = (uint)history.Length;
                fixed (POINTER_PEN_INFO* h = history) if (!GetPointerPenInfoHistory(id, ref count, h)) { history[0] = pen; count = 1; }
                for (var i = (int)Math.Min(count, (uint)history.Length) - 1; i >= 0; i--)
                {
                    ref var p = ref history[i];
                    if ((p.pointerInfo.pointerFlags & POINTER_FLAG_INCONTACT) == 0) continue;
                    See(p);
                    var (x, y) = Place(p.pointerInfo);
                    Canvas.Move(id, x, y, Pressure(p), Time(p.pointerInfo));
                }
            }
        }
        else if (type == PT_TOUCH)
        {
            if (!GetPointerInfo(id, out var finger)) return false;
            var (x, y) = Place(finger);
            var now = Time(finger);
            if (msg == WM_POINTERUP && (finger.pointerFlags & POINTER_FLAG_CANCELED) != 0) Canvas.Cancel(id);
            else if (msg == WM_POINTERDOWN) Canvas.Down(id, Pointer.Touch, x, y, 0.5f, now);
            else if (msg == WM_POINTERUP) Canvas.Up(id, x, y, now);
            else Canvas.Move(id, x, y, 0.5f, now);
        }
        else return false;
        if (msg == WM_POINTERDOWN) Touched?.Invoke();
        Schedule();
        return true;
    }

    /// <summary>The page was touched: open panels close.</summary>
    public event Action? Touched;

    private static long Time(in POINTER_INFO p) => p.PerformanceCount == 0 ? PenClock.Now : Math.Min(PenClock.Now, PenClock.At((long)p.PerformanceCount));
    /// <summary>A pen without pressure writes as with usual pressure.</summary>
    private static float Pressure(in POINTER_PEN_INFO p) => (p.penMask & 1) == 0 ? 0.5f : Math.Clamp(p.pressure / 1024f, 0f, 1f);

    /// <summary>
    /// Where a pointer is in this window. Windows gives whole pixels, and also finer positions in hundredths of a millimetre;
    /// those make a smoother line and are used when they agree with the pixels.
    /// </summary>
    private (float X, float Y) Place(in POINTER_INFO p)
    {
        float x = p.ptPixelLocationRaw.X, y = p.ptPixelLocationRaw.Y;
        if (p.sourceDevice != IntPtr.Zero)
        {
            if (p.sourceDevice != device) { device = p.sourceDevice; deviceKnown = false; }
            if (!deviceKnown) deviceKnown = GetPointerDeviceRects(device, out deviceRect, out displayRect);
            float dw = deviceRect.Right - deviceRect.Left, dh = deviceRect.Bottom - deviceRect.Top;
            if (deviceKnown && dw > 0 && dh > 0)
            {
                var fx = displayRect.Left + (p.ptHimetricLocationRaw.X - deviceRect.Left) * (displayRect.Right - displayRect.Left) / dw;
                var fy = displayRect.Top + (p.ptHimetricLocationRaw.Y - deviceRect.Top) * (displayRect.Bottom - displayRect.Top) / dh;
                if (Math.Abs(fx - x) <= 2f && Math.Abs(fy - y) <= 2f) { (x, y) = (fx, fy); Facts.Fine = true; }
                else { Facts.Fine = false; deviceKnown = false; } // the screen may have been turned
            }
        }
        return (x - origin.X, y - origin.Y);
    }
    private IntPtr device;
    private bool deviceKnown;
    private RECT deviceRect, displayRect;

    private long firstReading, lastReading;
    private int readings;
    private void See(in POINTER_PEN_INFO p)
    {
        var t = (long)p.pointerInfo.PerformanceCount;
        if (t - lastReading > Stopwatch.Frequency / 10) { firstReading = t; readings = 0; } else readings++;
        lastReading = newest = t;
        if (readings >= 40) Facts.ReadingsPerSecond = readings * (double)Stopwatch.Frequency / (t - firstReading);
        var force = Pressure(p);
        Facts.Lowest = Math.Min(Facts.Lowest, force);
        Facts.Highest = Math.Max(Facts.Highest, force);
        foreach (var (flag, name) in new[] { (PEN_FLAG_BARREL, "side button"), (PEN_FLAG_ERASER, "eraser button"), (PEN_FLAG_INVERTED, "eraser end") })
            if ((p.penFlags & flag) != 0 && !Facts.Buttons.Contains(name)) Facts.Buttons += (Facts.Buttons.Length > 0 ? ", " : "") + name;
    }

    // ---- Mouse ----

    private bool MouseMessage(int msg, IntPtr l)
    {
        // Windows also turns pen and finger into mouse messages; those were seen already.
        if ((GetMessageExtraInfo().ToInt64() & 0xFFFFFF00) == 0xFF515700) return true;
        int x = (short)(l.ToInt64() & 0xFFFF), y = (short)(l.ToInt64() >> 16 & 0xFFFF);
        var now = PenClock.Now;
        switch (msg)
        {
            case WM_LBUTTONDOWN:
                SetCapture(window);
                newest = Stopwatch.GetTimestamp();
                Canvas.Down(Mouse, Pointer.Mouse, x, y, 0.5f, now);
                Touched?.Invoke();
                break;
            case WM_LBUTTONUP:
                Canvas.Up(Mouse, x, y, now);
                ReleaseCapture();
                break;
            case WM_MBUTTONDOWN: SetCapture(window); panning = true; panFrom = (x, y); break;
            case WM_MBUTTONUP: panning = false; ReleaseCapture(); break;
            case WM_MOUSEMOVE:
                if (panning) { Canvas.Scroll(panFrom.X - x, panFrom.Y - y); panFrom = (x, y); }
                else { newest = Stopwatch.GetTimestamp(); Canvas.Move(Mouse, x, y, 0.5f, now); }
                break;
        }
        Schedule();
        return true;
    }

    /// <summary>The wheel scrolls, with Ctrl it zooms, with Shift it scrolls sideways. Two fingers on the touchpad do the same.</summary>
    public void Wheel(int turned, float x, float y, bool sideways)
    {
        var step = turned / 120f * 96f * Density;
        if (GetKeyState(0x11) < 0) Canvas.ZoomBy(MathF.Pow(1.0015f, turned), x, y, PenClock.Now);
        else if (sideways) Canvas.Scroll(step, 0f);
        else if (GetKeyState(0x10) < 0) Canvas.Scroll(-step, 0f);
        else Canvas.Scroll(0f, -step);
        Schedule();
    }

    private IntPtr cursor;
    private void ResetCursor()
    {
        if (cursor != IntPtr.Zero) DestroyIcon(cursor);
        cursor = IntPtr.Zero;
    }

    /// <summary>A small dot in the pen's colour, or the eraser's circle.</summary>
    private IntPtr PageCursor()
    {
        if (cursor != IntPtr.Zero) return cursor;
        var eraser = tools.Tool == Tool.Eraser;
        var radius = eraser ? Math.Min(tools.Set.EraserSize * Density, 60f) : 3f * Density;
        var size = Math.Max(32, (int)(2 * radius + 8));
        using var picture = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(picture))
        using (var p = new SKPaint { IsAntialias = true })
        {
            c.Clear(SKColors.Transparent);
            float middle = size / 2f;
            p.Color = SKColors.White.WithAlpha(eraser ? (byte)110 : (byte)230);
            c.DrawCircle(middle, middle, radius + 1.5f, p);
            p.Color = eraser ? 0xFF2F7DD1 : (uint)tools.Set.PenColor;
            if (eraser) { p.IsStroke = true; p.StrokeWidth = 1.5f * Density; }
            c.DrawCircle(middle, middle, radius, p);
        }
        return cursor = MakeCursor(picture);
    }

    private void Schedule()
    {
        timer.Stop();
        if (Canvas.NextTick is not { } next) return;
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, next - PenClock.Now));
        timer.Start();
    }

    // ---- The screen ----

    private ID3D11Device? chip;
    private ID2D1Factory1? factory;
    private ID2D1DeviceContext? context;
    private IDXGISwapChain2? swap;
    private ID2D1Bitmap1? target, liveLayer;
    private IDCompositionDesktopDevice? composition;
    private IDCompositionTarget? place;
    private IDCompositionVisual? visual;
    private IDCompositionDelegatedInkTrail? trail;
    private ID2D1SolidColorBrush? brush;
    private ID2D1StrokeStyle? round;
    private IntPtr frameHandle;
    private WaitHandle? frameWait;
    /// <summary>A frame has to be drawn; Windows will say when it can take one.</summary>
    private bool wanted, waiting;

    private sealed class FrameHandle : WaitHandle { public FrameHandle(IntPtr h) => SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(h, false); }

    private void MakeScreen()
    {
        var made = D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, null!, out chip);
        if (Facts.Software = made.Failure || chip == null) D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Warp, DeviceCreationFlags.BgraSupport, null!, out chip).CheckError();
        using var dxgi = chip!.QueryInterface<IDXGIDevice>();
        using var adapter = dxgi.GetAdapter();
        using var maker = adapter.GetParent<IDXGIFactory2>();
        using (var first = maker.CreateSwapChainForComposition(chip, new SwapChainDescription1((uint)width, (uint)height, Format.B8G8R8A8_UNorm, false, Usage.RenderTargetOutput, 2,
            Scaling.Stretch, SwapEffect.FlipSequential, AlphaMode.Ignore, SwapChainFlags.FrameLatencyWaitableObject), null!)) swap = first.QueryInterface<IDXGISwapChain2>();
        // Never more than one picture waiting: each one in the queue would be a delay.
        swap.MaximumFrameLatency = 1;
        frameHandle = swap.FrameLatencyWaitableObject;
        frameWait = new FrameHandle(frameHandle);

        factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.SingleThreaded, DebugLevel.None);
        using var drawing = factory.CreateDevice(dxgi);
        context = drawing.CreateDeviceContext(DeviceContextOptions.None);
        context.SetDpi(96f, 96f);
        brush = context.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 1f), null);
        round = ((ID2D1Factory)factory).CreateStrokeStyle(new StrokeStyleProperties { StartCap = CapStyle.Round, EndCap = CapStyle.Round, DashCap = CapStyle.Round, LineJoin = LineJoin.Round, MiterLimit = 10f });
        MakeTargets();

        var desktop = new Guid("5F4633FE-1E08-4CB8-8C75-CE24333F5602");
        Marshal.ThrowExceptionForHR(DCompositionCreateDevice3(dxgi.NativePointer, ref desktop, out var made3));
        composition = new IDCompositionDesktopDevice(made3);
        composition.CreateTargetForHwnd(window, true, out place).CheckError();
        visual = composition.CreateVisual();
        visual.SetContent(swap);
        place!.SetRoot(visual);
        composition.Commit();
        try
        {
            using var trails = composition.QueryInterfaceOrNull<IDCompositionInkTrailDevice>();
            trail = trails?.CreateDelegatedInkTrailForSwapChain(swap);
        }
        catch (SharpGenException) { trail = null; }
        Facts.Trail = trail != null;
    }

    private void MakeTargets()
    {
        using var surface = swap!.GetBuffer<IDXGISurface>(0);
        target = context!.CreateBitmapFromDxgiSurface(surface, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore), 96f, 96f, BitmapOptions.Target | BitmapOptions.CannotDraw));
        liveLayer = context.CreateBitmap(new SizeI(width, height), IntPtr.Zero, 0, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96f, 96f, BitmapOptions.Target));
        liveClear = true;
    }

    private void ResizeScreen()
    {
        context!.Target = null;
        target?.Dispose();
        liveLayer?.Dispose();
        target = liveLayer = null;
        try { swap!.ResizeBuffers(2, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, SwapChainFlags.FrameLatencyWaitableObject).CheckError(); MakeTargets(); }
        catch (SharpGenException) { Renew(); }
    }

    private void ReleaseScreen()
    {
        if (context != null) context.Target = null;
        foreach (var d in new IDisposable?[] { trail, visual, place, composition, target, liveLayer, brush, round, context, factory, swap, chip }) d?.Dispose();
        frameWait = null;
        (trail, visual, place, composition, target, liveLayer, brush, round, context, factory, swap, chip) = (null, null, null, null, null, null, null, null, null, null, null, null);
        waiting = false;
        tiles.Forget();
    }

    /// <summary>The graphics chip was reset, for example by an update of its driver or after sleep.</summary>
    private void Renew()
    {
        ReleaseScreen();
        try { MakeScreen(); } catch (SharpGenException) { ReleaseScreen(); }
    }

    // ---- What the canvas asks for ----

    public void DrawAll() { tiles.Clear(Canvas.Zoom); Ask(); }
    public void DrawAgain(Box area) { tiles.DrawAgain(area); Ask(); }
    public void DrawOnTop(InkStroke stroke) { tiles.DrawOnTop(stroke); Ask(); }
    public void Refresh() => Ask();

    private InkSmoother? smoother;
    private readonly List<InkPiece> fresh = [];
    private readonly List<InkPoint> livePoints = [];
    private Kind liveKind;
    private Color4 liveColor;
    private float liveWidth, lastWidth;
    private bool liveClear = true, layerUsed;
    private uint lastToken, shownToken;
    private bool trailing, trailEnding;
    private long newest;
    /// <summary>Only for a test: the line is then shown by the ink trail alone.</summary>
    public static bool OnlyTrail { get; set; }

    public void LiveStart(Kind kind, int color, float w)
    {
        smoother = new InkSmoother(kind, w);
        liveKind = kind;
        // The pencil's grain comes when the line is finished; until then it is paler.
        liveColor = Rgb((uint)(kind == Kind.Pencil ? PageRenderer.Mix(color, Canvas.Renderer.PaperColor, 0.3f) : color));
        liveWidth = lastWidth = w;
        fresh.Clear();
        livePoints.Clear();
        liveClear = true;
        trailing = tools.Set.FastInk && trail != null && kind is not (Kind.Dashed or Kind.Pencil);
        trailEnding = false;
        if (trailing) trail!.StartNewTrail(liveColor);
        lastToken = shownToken = 0;
    }

    public void LivePoint(InkPoint point)
    {
        if (smoother == null) return;
        foreach (var piece in smoother.Add(point)) { fresh.Add(piece); lastWidth = piece.Width; }
        if (livePoints.Count == 0) lastWidth = StrokeRenderer.WidthOf(liveKind, liveWidth, point.Pressure, 1f, 1f);
        livePoints.Add(point);
        if (trailing)
        {
            var (x, y) = Corner;
            lastToken = trail!.AddTrailPoints([new DCompositionInkTrailPoint { X = point.X * Canvas.Zoom + x, Y = point.Y * Canvas.Zoom + y, Radius = lastWidth * Canvas.Zoom / 2f }], 1);
        }
    }

    public void LiveEnd()
    {
        smoother = null;
        fresh.Clear();
        livePoints.Clear();
        liveClear = true;
        // The trail goes one picture later than the finished stroke comes, so nothing flickers.
        if (trailing) trailEnding = true;
        trailing = false;
    }

    /// <summary>Where the page's corner is on the screen, in whole pixels so that the page is sharp.</summary>
    private (float X, float Y) Corner => (MathF.Round(Canvas.SideMargin - Canvas.PanX * Canvas.Zoom), MathF.Round(-Canvas.PanY * Canvas.Zoom));

    private void Ask()
    {
        wanted = true;
        if (window == IntPtr.Zero || waiting || frameWait == null) return;
        // Drawing starts at the first moment at which Windows can take a new picture.
        waiting = true;
        ThreadPool.RegisterWaitForSingleObject(frameWait, (_, _) => PostMessageW(window, FrameReady, IntPtr.Zero, IntPtr.Zero), null, 250, true);
    }

    private readonly List<double> delays = [];

    private void Render()
    {
        if (context == null || target == null || swap == null) { if (width > 0 && window != IntPtr.Zero && swap == null) Renew(); if (context == null || target == null || swap == null) return; }
        wanted = false;
        var (x, y) = Corner;
        Canvas.Renderer.ScreenSpan = width / Canvas.Zoom;
        context.BeginDraw();
        if (smoother != null && liveKind != Kind.Dashed && !OnlyTrail && (fresh.Count > 0 || liveClear))
        {
            // The line so far is kept in a layer of its own, and only its new pieces are added.
            context.Target = liveLayer;
            context.Transform = Matrix3x2.Identity;
            if (liveClear) context.Clear(new Color4(0f, 0f, 0f, 0f));
            brush!.Color = liveColor;
            foreach (var p in fresh) Draw(p, x, y);
            fresh.Clear();
            liveClear = false;
            layerUsed = true;
        }
        context.Target = target;
        context.Transform = Matrix3x2.Identity;
        context.Clear(Desk);
        tiles.Show(context, Canvas, x, y);
        if (smoother != null && livePoints.Count > 0 && !OnlyTrail)
        {
            brush!.Color = liveColor;
            if (liveKind == Kind.Dashed) DrawDashes(x, y);
            else
            {
                if (layerUsed) ((ID2D1RenderTarget)context).DrawBitmap(liveLayer!, null, 1f, BitmapInterpolationMode.NearestNeighbor, null);
                if (smoother.End() is { } end) Draw(end, x, y);
            }
        }
        if (Canvas.Tidied is { } neat) DrawShape(neat, x, y);
        if (Canvas.Erasing)
        {
            var (ex, ey, r) = Canvas.EraserCircle;
            brush!.Color = Rgb(0xFF2F7DD1);
            context.DrawEllipse(new Ellipse(new Vector2(ex * Canvas.Zoom + x, ey * Canvas.Zoom + y), r * Canvas.Zoom, r * Canvas.Zoom), brush, 1.5f * Density);
        }
        var drawn = context.EndDraw();
        if (shownToken != 0 && !OnlyTrail) { trail?.RemoveTrailPoints(shownToken); shownToken = 0; }
        var given = drawn.Failure ? drawn : swap.Present(1, PresentFlags.None);
        if (given.Failure) { Renew(); Ask(); return; }
        if (trailing || trailEnding) { shownToken = lastToken; if (trailEnding) { trailEnding = false; Ask(); } }
        if (newest != 0)
        {
            delays.Add((Stopwatch.GetTimestamp() - newest) * 1000.0 / Stopwatch.Frequency);
            newest = 0;
            if (delays.Count > 400) delays.RemoveRange(0, 100);
            if (delays.Count % 50 == 0)
            {
                var order = delays.Order().ToList();
                Facts.Usual = order[order.Count / 2];
                Facts.Slow = order[order.Count * 95 / 100];
            }
        }
    }

    private void Draw(in InkPiece p, float x, float y)
    {
        var z = Canvas.Zoom;
        var thick = Math.Max(0.5f, p.Width * z);
        Vector2 a = new(p.AX * z + x, p.AY * z + y), b = new(p.BX * z + x, p.BY * z + y), c = new(p.CX * z + x, p.CY * z + y);
        if (a == b)
        {
            context!.FillEllipse(new Ellipse(a, thick / 2f, thick / 2f), brush!);
            return;
        }
        var steps = p.Straight ? 1 : Math.Clamp((int)(Vector2.Distance(a, b) / 3f), 1, 12);
        var from = a;
        for (var i = 1; i <= steps; i++)
        {
            var t = i / (float)steps;
            var to = (1 - t) * (1 - t) * a + 2 * t * (1 - t) * c + t * t * b;
            if (p.Straight) to = b;
            context!.DrawLine(from, to, brush!, thick, round);
            from = to;
        }
    }

    private void DrawDashes(float x, float y)
    {
        var z = Canvas.Zoom;
        var dash = (liveWidth * 3f + 6f) / liveWidth;
        using var style = ((ID2D1Factory)factory!).CreateStrokeStyle(new StrokeStyleProperties { StartCap = CapStyle.Round, EndCap = CapStyle.Round, DashCap = CapStyle.Round, LineJoin = LineJoin.Round, MiterLimit = 10f, DashStyle = Vortice.Direct2D1.DashStyle.Custom }, [dash, dash]);
        using var path = factory!.CreatePathGeometry();
        using (var sink = path.Open())
        {
            Vector2 At(InkPoint p) => new(p.X * z + x, p.Y * z + y);
            sink.BeginFigure(At(livePoints[0]), FigureBegin.Hollow);
            for (var i = 1; i < livePoints.Count; i++) sink.AddLine(At(livePoints[i]));
            sink.EndFigure(FigureEnd.Open);
            sink.Close();
        }
        context!.DrawGeometry(path, brush!, liveWidth * z, style);
    }

    /// <summary>The neat shape that a rough one has become, while the pen is still down.</summary>
    private void DrawShape(InkStroke s, float x, float y)
    {
        var z = Canvas.Zoom;
        brush!.Color = Rgb((uint)s.Color);
        var thick = s.BaseWidth * z;
        Vector2 At(float px, float py) => new(px * z + x, py * z + y);
        void Lines(params Vector2[] v) { for (var i = 1; i < v.Length; i++) context!.DrawLine(v[i - 1], v[i], brush!, thick, round); }
        var b = s.Box;
        switch (s.Kind)
        {
            case Kind.Ellipse: context!.DrawEllipse(new Ellipse(At(b.CenterX, b.CenterY), b.Width * z / 2f, b.Height * z / 2f), brush, thick); break;
            case Kind.Rectangle: Lines(At(b.Left, b.Top), At(b.Right, b.Top), At(b.Right, b.Bottom), At(b.Left, b.Bottom), At(b.Left, b.Top)); break;
            case Kind.Diamond: Lines(At(b.CenterX, b.Top), At(b.Right, b.CenterY), At(b.CenterX, b.Bottom), At(b.Left, b.CenterY), At(b.CenterX, b.Top)); break;
            case Kind.Triangle: Lines([.. s.Points.Append(s.Points[0]).Select(p => At(p.X, p.Y))]); break;
            default:
                InkPoint from = s.Points[0], to = s.Points[^1];
                Lines(At(from.X, from.Y), At(to.X, to.Y));
                if (s.Kind != Kind.Arrow) break;
                var angle = MathF.Atan2(to.Y - from.Y, to.X - from.X);
                var head = Math.Min(s.BaseWidth * 4f + 14f, Plane.Hypot(to.X - from.X, to.Y - from.Y) / 2f);
                foreach (var turn in new[] { 2.65f, -2.65f }) Lines(At(to.X, to.Y), At(to.X + head * MathF.Cos(angle + turn), to.Y + head * MathF.Sin(angle + turn)));
                break;
        }
    }
}
