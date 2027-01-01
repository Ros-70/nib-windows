using SkiaSharp;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using AlphaMode = Vortice.DCommon.AlphaMode;

namespace Nib;

/// <summary>
/// The page with its finished ink as a set of small pictures. After a stroke only the small pictures it touched are drawn and
/// handed to the graphics chip again. Pictures are made when they first come into view.
/// </summary>
internal sealed class TileLayer : IDisposable
{
    public const int Size = 512;
    /// <summary>More than a screen shows at once.</summary>
    private const int Most = 150;

    private sealed class Tile
    {
        public required SKBitmap Picture;
        public ID2D1Bitmap? Shown;
        public int Column, Row;
        /// <summary>The part that has to be drawn again; everything when it is new.</summary>
        public Box? Stale;
        public bool New = true, Changed;
        public long Used;
    }

    private readonly Dictionary<(int, int), Tile> tiles = [];
    private readonly Stack<(SKBitmap, ID2D1Bitmap?)> spare = [];
    private readonly ThreadLocal<StrokeRenderer> ink = new(() => new StrokeRenderer(), true);
    private long clock;
    /// <summary>Screen pixels per page unit for which the pictures are made.</summary>
    public float Scale { get; private set; } = 1f;
    private float Span => Size / Scale;

    public void Dispose()
    {
        Clear(Scale);
        while (spare.TryPop(out var s)) { s.Item1.Dispose(); s.Item2?.Dispose(); }
        foreach (var r in ink.Values) r.Dispose();
        ink.Dispose();
    }

    public void Clear(float newScale)
    {
        foreach (var t in tiles.Values) spare.Push((t.Picture, t.Shown));
        tiles.Clear();
        Scale = newScale;
    }

    /// <summary>The graphics chip was reset: everything has to be handed to it again.</summary>
    public void Forget()
    {
        foreach (var t in tiles.Values) { t.Shown?.Dispose(); t.Shown = null; t.Changed = true; }
        var pictures = spare.Select(s => s.Item1).ToList();
        foreach (var (_, shown) in spare) shown?.Dispose();
        spare.Clear();
        foreach (var p in pictures) spare.Push((p, null));
    }

    private IEnumerable<(int Column, int Row)> Within(Box area)
    {
        int c1 = (int)Math.Floor(area.Left / Span), c2 = (int)Math.Floor(area.Right / Span), r1 = (int)Math.Floor(area.Top / Span), r2 = (int)Math.Floor(area.Bottom / Span);
        for (var r = Math.Max(0, r1); r <= r2; r++) for (var c = Math.Max(0, c1); c <= c2; c++) yield return (c, r);
    }

    public void DrawAgain(Box area)
    {
        foreach (var at in Within(area)) if (tiles.TryGetValue(at, out var t)) t.Stale = t.Stale?.Union(area) ?? area;
    }

    public void DrawOnTop(InkStroke stroke)
    {
        foreach (var at in Within(stroke.DrawnBox))
        {
            if (!tiles.TryGetValue(at, out var t) || t.New || t.Stale != null) { if (t != null) DrawAgain(stroke.DrawnBox); continue; }
            using var canvas = Canvas(t);
            ink.Value!.DrawStroke(canvas, stroke);
            t.Changed = true;
        }
    }

    private SKCanvas Canvas(Tile t)
    {
        var canvas = new SKCanvas(t.Picture);
        canvas.Translate(-t.Column * Size, -t.Row * Size);
        canvas.Scale(Scale);
        return canvas;
    }

    private void Draw(Tile t, InkCanvas page)
    {
        var whole = new Box(t.Column * Span, t.Row * Span, (t.Column + 1) * Span, (t.Row + 1) * Span);
        var area = t.New ? whole : t.Stale!;
        using var canvas = Canvas(t);
        if (!t.New) canvas.ClipRect(new SKRect(area.Left, area.Top, area.Right, area.Bottom));
        canvas.Clear(SKColors.Transparent);
        page.Renderer.DrawPaper(canvas, page.PageWidth, page.PageHeight, page.Paper, whole);
        page.Renderer.DrawBlocks(canvas, page.Content, area);
        PageRenderer.DrawInk(canvas, ink.Value!, page.Content.Strokes, area, page.OpenTapes);
        t.New = false;
        t.Stale = null;
        t.Changed = true;
    }

    /// <summary>Shows the part of the page that can be seen. (x, y) is where the page's corner is on the screen.</summary>
    public void Show(ID2D1DeviceContext screen, InkCanvas page, float x, float y)
    {
        clock++;
        var seen = Within(page.Visible with { Right = page.Visible.Right - 0.01f, Bottom = page.Visible.Bottom - 0.01f }).ToList();
        var work = new List<Tile>();
        foreach (var (c, r) in seen)
        {
            if (!tiles.TryGetValue((c, r), out var t))
            {
                var (picture, shown) = spare.TryPop(out var s) ? s : (new SKBitmap(Size, Size, SKColorType.Bgra8888, SKAlphaType.Premul), null);
                tiles[(c, r)] = t = new Tile { Picture = picture, Shown = shown, Column = c, Row = r };
            }
            t.Used = clock;
            if (t.New || t.Stale != null) work.Add(t);
        }
        if (work.Count == 1) Draw(work[0], page);
        else if (work.Count > 1) Parallel.ForEach(work, t => Draw(t, page));

        var factor = page.Zoom / Scale;
        var exact = Math.Abs(factor - 1f) < 0.0001f;
        var side = Size * (exact ? 1f : factor);
        foreach (var at in seen)
        {
            var t = tiles[at];
            t.Shown ??= screen.CreateBitmap(new Vortice.Mathematics.SizeI(Size, Size), IntPtr.Zero, 0, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied), 96f, 96f));
            if (t.Changed) { t.Shown.CopyFromMemory(t.Picture.GetPixels(), (uint)t.Picture.RowBytes); t.Changed = false; }
            float left = x + t.Column * side, top = y + t.Row * side;
            ((ID2D1RenderTarget)screen).DrawBitmap(t.Shown, new Vortice.RawRectF(left, top, left + side, top + side), 1f, exact ? BitmapInterpolationMode.NearestNeighbor : BitmapInterpolationMode.Linear, null);
        }
        // Pictures that went out of sight longest ago are given back.
        if (tiles.Count <= Most) return;
        foreach (var (key, t) in tiles.OrderBy(p => p.Value.Used).Take(tiles.Count - Most).ToList())
        {
            if (t.Used == clock) break;
            tiles.Remove(key);
            spare.Push((t.Picture, t.Shown));
        }
    }
}
