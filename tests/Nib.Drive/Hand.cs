using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nib.Drive;

/// <summary>A simulated pen, fingers, mouse and keyboard. Windows treats them like real ones.</summary>
public static unsafe class Hand
{
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PointerInfo
    {
        public uint Type, Id, Frame, Flags;
        public IntPtr Device, Window;
        public Point Pixel, Himetric, PixelRaw, HimetricRaw;
        public uint Time, History;
        public int Data;
        public uint Keys;
        public ulong Counter;
        public int Button;
    }
    [StructLayout(LayoutKind.Explicit, Size = 152)]
    private struct TypeInfo
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public PointerInfo Pointer;
        // Pen
        [FieldOffset(104)] public uint PenFlags;
        [FieldOffset(108)] public uint PenMask;
        [FieldOffset(112)] public uint PenPressure;
        // Touch
        [FieldOffset(104)] public uint TouchFlags;
        [FieldOffset(108)] public uint TouchMask;
        [FieldOffset(112)] public int Left;
        [FieldOffset(116)] public int Top;
        [FieldOffset(120)] public int Right;
        [FieldOffset(124)] public int Bottom;
        [FieldOffset(144)] public uint Orientation;
        [FieldOffset(148)] public uint TouchPressure;
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateSyntheticPointerDevice(uint type, uint max, uint feedback);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool InjectSyntheticPointerInput(IntPtr device, TypeInfo* info, uint count);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);

    private const uint InRange = 2, InContact = 4, First = 0x10, Primary = 0x2000, Confident = 0x4000, Down = 0x10000, Update = 0x20000, Up = 0x40000;
    private static readonly IntPtr pen = Made(3, 1), touch = Made(2, 5);
    private static IntPtr Made(uint type, uint max) => CreateSyntheticPointerDevice(type, max, 3) is var d && d != IntPtr.Zero ? d : throw new Win32Exception();

    private static void Send(IntPtr device, ReadOnlySpan<TypeInfo> info)
    {
        fixed (TypeInfo* p = info) if (!InjectSyntheticPointerInput(device, p, (uint)info.Length)) throw new Win32Exception(Marshal.GetLastWin32Error(), "the simulated pointer did not work");
    }

    private static void Pen(float x, float y, float force, uint flags, bool button)
    {
        var i = new TypeInfo { Type = 3, PenMask = 1, PenPressure = (uint)(force * 1024), PenFlags = button ? 1u : 0u };
        i.Pointer.Type = 3;
        i.Pointer.Flags = flags;
        i.Pointer.Pixel = new Point { X = (int)MathF.Round(x), Y = (int)MathF.Round(y) };
        Send(pen, [i]);
    }

    /// <summary>One stroke: comes down, follows the way, lifts. Wait: how long it rests first, in ms.</summary>
    public static void Stroke(IReadOnlyList<(float X, float Y)> way, float force = 0.4f, int wait = 0, bool button = false, Action? beforeLift = null, int hold = 0, Func<int, float>? forceAt = null)
    {
        var (x, y) = way[0];
        Pen(x, y, 0, InRange | Update, button);
        Thread.Sleep(4);
        Pen(x, y, forceAt?.Invoke(0) ?? force, InRange | InContact | Down, button);
        for (var t = 0; t < wait; t += 10) { Thread.Sleep(10); Pen(x, y, forceAt?.Invoke(0) ?? force, InRange | InContact | Update, button); }
        for (var i = 1; i < way.Count; i++) { Thread.Sleep(4); Pen(way[i].X, way[i].Y, forceAt?.Invoke(i) ?? force, InRange | InContact | Update, button); }
        (x, y) = way[^1];
        for (var t = 0; t < hold; t += 10) { Thread.Sleep(10); Pen(x, y, force, InRange | InContact | Update, button); }
        if (beforeLift != null)
        {
            // The pen has to go on reporting while something else is done, or Windows lifts it.
            var work = Task.Run(beforeLift);
            while (!work.IsCompleted) { Thread.Sleep(10); Pen(x, y, force, InRange | InContact | Update, button); }
            work.GetAwaiter().GetResult();
        }
        Pen(x, y, 0, InRange | Up, button);
        Thread.Sleep(4);
    }

    public static void PenAway() { Pen(0, 0, 0, Update, false); Thread.Sleep(50); }

    public static List<(float X, float Y)> Line(float x1, float y1, float x2, float y2, int steps = 24) => [.. Enumerable.Range(0, steps + 1).Select(i => (x1 + (x2 - x1) * i / steps, y1 + (y2 - y1) * i / steps))];

    /// <summary>Fingers that move along lines at the same time.</summary>
    public static void Fingers(params List<(float X, float Y)>[] ways)
    {
        var steps = ways.Max(w => w.Count);
        for (var i = 0; i <= steps; i++)
        {
            var infos = new TypeInfo[ways.Length];
            for (var f = 0; f < ways.Length; f++)
            {
                var (x, y) = ways[f][Math.Min(i, ways[f].Count - 1)];
                infos[f] = new TypeInfo { Type = 2, TouchMask = 1, Left = (int)x - 4, Right = (int)x + 4, Top = (int)y - 4, Bottom = (int)y + 4 };
                infos[f].Pointer.Type = 2;
                infos[f].Pointer.Id = (uint)f;
                infos[f].Pointer.Flags = i == 0 ? InRange | InContact | Down : i == steps ? Up : InRange | InContact | Update;
                infos[f].Pointer.Pixel = new Point { X = (int)x, Y = (int)y };
            }
            Send(touch, infos);
            Thread.Sleep(10);
        }
    }

    public static void Mouse(List<(float X, float Y)> way)
    {
        SetCursorPos((int)way[0].X, (int)way[0].Y);
        Thread.Sleep(30);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        foreach (var (x, y) in way) { SetCursorPos((int)x, (int)y); Thread.Sleep(8); }
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        Thread.Sleep(30);
    }

    public static void Wheel(float x, float y, int turned)
    {
        SetCursorPos((int)x, (int)y);
        Thread.Sleep(50);
        mouse_event(0x800, 0, 0, turned, IntPtr.Zero);
        Thread.Sleep(200);
    }

    public static void Click(double x, double y, bool right = false)
    {
        SetCursorPos((int)x, (int)y);
        Thread.Sleep(60);
        mouse_event(right ? 8u : 2u, 0, 0, 0, IntPtr.Zero);
        Thread.Sleep(30);
        mouse_event(right ? 16u : 4u, 0, 0, 0, IntPtr.Zero);
        Thread.Sleep(150);
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr h, char* name, int max);
    public static string UnderMouse()
    {
        GetCursorPos(out var p);
        var name = stackalloc char[200];
        return $"the mouse is at {p.X}, {p.Y} over {new string(name, 0, GetClassNameW(WindowFromPoint(p), name, 200))}";
    }

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, byte* path, ref uint modes, byte* mode, IntPtr topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigSetDeviceInfo(byte* packet);

    /// <summary>Makes everything on the screen larger, as in Windows' display settings. 0 is 100 %, 2 is 150 %.</summary>
    public static bool Scale(int steps)
    {
        if (GetDisplayConfigBufferSizes(2, out var paths, out var modes) != 0 || paths == 0) return false;
        var path = stackalloc byte[(int)paths * 72];
        var mode = stackalloc byte[(int)modes * 64];
        if (QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero) != 0) return false;
        var packet = stackalloc byte[24];
        *(int*)packet = -4;
        *(int*)(packet + 4) = 24;
        *(long*)(packet + 8) = *(long*)path;
        *(int*)(packet + 16) = *(int*)(path + 8);
        *(int*)(packet + 20) = steps;
        return DisplayConfigSetDeviceInfo(packet) == 0;
    }

    public static void MouseTo(double x, double y) { SetCursorPos((int)x, (int)y); Thread.Sleep(100); }

    public static void Keys(params byte[] keys)
    {
        foreach (var k in keys) keybd_event(k, 0, 0, IntPtr.Zero);
        foreach (var k in keys.Reverse()) keybd_event(k, 0, 2, IntPtr.Zero);
        Thread.Sleep(120);
    }
}
