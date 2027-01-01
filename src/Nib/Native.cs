using System.Runtime.InteropServices;

namespace Nib;

/// <summary>The parts of Windows that are called directly.</summary>
internal static unsafe partial class Native
{
    public const int WM_SIZE = 0x5, WM_PAINT = 0xF, WM_ERASEBKGND = 0x14, WM_SETCURSOR = 0x20, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202,
        WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_MOUSEWHEEL = 0x20A, WM_MOUSEHWHEEL = 0x20E, WM_CAPTURECHANGED = 0x215, WM_POINTERUPDATE = 0x245, WM_POINTERDOWN = 0x246,
        WM_POINTERUP = 0x247, WM_POINTERLEAVE = 0x24A, WM_POINTERCAPTURECHANGED = 0x24C, WM_TABLET_QUERYSYSTEMGESTURESTATUS = 0x2CC, WM_APP = 0x8000;
    public const uint PT_TOUCH = 2, PT_PEN = 3;
    public const uint POINTER_FLAG_INCONTACT = 4, POINTER_FLAG_CANCELED = 0x8000, PEN_FLAG_BARREL = 1, PEN_FLAG_INVERTED = 2, PEN_FLAG_ERASER = 4;

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_INFO
    {
        public uint pointerType, pointerId, frameId, pointerFlags;
        public IntPtr sourceDevice, hwndTarget;
        public POINT ptPixelLocation, ptHimetricLocation, ptPixelLocationRaw, ptHimetricLocationRaw;
        public uint dwTime, historyCount;
        public int inputData;
        public uint dwKeyStates;
        public ulong PerformanceCount;
        public int ButtonChangeType;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_PEN_INFO
    {
        public POINTER_INFO pointerInfo;
        public uint penFlags, penMask, pressure, rotation;
        public int tiltX, tiltY;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX
    {
        public int cbSize, style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassExW(ref WNDCLASSEX c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowExW(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr DefWindowProcW(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetProcAddress(IntPtr module, [MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ValidateRect(IntPtr h, IntPtr r);
    [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr GetMessageExtraInfo();
    [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr c);
    [DllImport("user32.dll")] public static extern short GetKeyState(int key);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetPointerType(uint id, out uint type);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetPointerInfo(uint id, out POINTER_INFO info);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetPointerPenInfo(uint id, out POINTER_PEN_INFO info);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetPointerPenInfoHistory(uint id, ref uint count, POINTER_PEN_INFO* infos);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetPointerDeviceRects(IntPtr device, out RECT deviceRect, out RECT displayRect);
    [DllImport("user32.dll")] public static extern bool SetWindowFeedbackSetting(IntPtr h, int feedback, uint flags, uint size, int* setting);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObjectEx(IntPtr handle, uint ms, bool alertable);
    [DllImport("dcomp.dll")] public static extern int DCompositionCreateDevice3(IntPtr renderingDevice, ref Guid iid, out IntPtr device);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)] private struct ICONINFO { public int fIcon, xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, void* data);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);

    /// <summary>A mouse pointer from a picture, pointing with its middle.</summary>
    public static IntPtr MakeCursor(SkiaSharp.SKBitmap picture)
    {
        var size = picture.Width;
        var mask = new byte[(size + 15) / 16 * 2 * size];
        fixed (byte* m = mask)
        {
            var info = new ICONINFO { xHotspot = size / 2, yHotspot = size / 2, hbmMask = CreateBitmap(size, size, 1, 1, m), hbmColor = CreateBitmap(size, size, 1, 32, (void*)picture.GetPixels()) };
            var cursor = CreateIconIndirect(ref info);
            DeleteObject(info.hbmMask);
            DeleteObject(info.hbmColor);
            return cursor;
        }
    }
}
