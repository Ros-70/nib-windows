namespace Nib;

/// <summary>One pen position, in page units. Ms is calendar time (see PenClock): for the writing order, and to find it in a recording.</summary>
public readonly record struct InkPoint(float X, float Y, float Pressure, long Ms);

/// <summary>What a stroke is. The order is part of the file format: only add at the end.</summary>
public enum Kind { Pen, Highlighter, Line, Arrow, Rectangle, Ellipse, Diamond, Fountain, Pencil, Brush, Dashed, Tape, Triangle }

public static class Kinds
{
    /// <summary>Handwriting, which is read as text.</summary>
    public static bool IsPen(this Kind k) => k == Kind.Pen || (k >= Kind.Fountain && k <= Kind.Dashed);
    public static bool IsShape(this Kind k) => (k >= Kind.Line && k <= Kind.Diamond) || k == Kind.Triangle;
    public static bool IsConnector(this Kind k) => k is Kind.Line or Kind.Arrow;
}

public sealed record Box(float Left, float Top, float Right, float Bottom)
{
    public float Width => Right - Left;
    public float Height => Bottom - Top;
    public float CenterX => (Left + Right) / 2f;
    public float CenterY => (Top + Bottom) / 2f;
    public bool Contains(float x, float y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
    public Box Grow(float by) => new(Left - by, Top - by, Right + by, Bottom + by);
    public Box Union(Box o) => new(Math.Min(Left, o.Left), Math.Min(Top, o.Top), Math.Max(Right, o.Right), Math.Max(Bottom, o.Bottom));
    public bool Touches(Box o) => Left <= o.Right && Right >= o.Left && Top <= o.Bottom && Bottom >= o.Top;

    public static Box Of(IReadOnlyList<InkPoint> points)
    {
        float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
        foreach (var p in points)
        {
            if (p.X < l) l = p.X;
            if (p.X > r) r = p.X;
            if (p.Y < t) t = p.Y;
            if (p.Y > b) b = p.Y;
        }
        return new Box(l, t, r, b);
    }
}

/// <summary>
/// One pen-down-to-pen-up stroke, or a shape given by the two corners it was dragged between. Never changed once
/// finished, so finished strokes can be shared safely with the saver and the recognizer. Two strokes are equal only
/// if they are the same object, which makes "has this line changed?" a cheap check.
/// </summary>
public sealed class InkStroke(int color, float baseWidth, InkPoint[] points, Kind kind = Kind.Pen)
{
    public int Color => color;
    public float BaseWidth => baseWidth;
    public InkPoint[] Points => points;
    public Kind Kind => kind;

    private Box? box, drawn;
    private float[]? outline;
    public Box Box => box ??= Box.Of(points);
    public float Top => Box.Top;
    public float Bottom => Box.Bottom;
    public float Middle => (Top + Bottom) / 2f;
    /// <summary>The space the drawn line takes up, with its thickness.</summary>
    public Box DrawnBox => drawn ??= Box.Grow(baseWidth * (kind == Kind.Arrow ? 5f : 1.6f) + 16f);

    /// <summary>The outline of a closed shape as x, y, x, y…</summary>
    private float[]? Outline()
    {
        if (outline != null) return outline;
        var b = Box;
        return outline = kind switch
        {
            Kind.Rectangle => [b.Left, b.Top, b.Right, b.Top, b.Right, b.Bottom, b.Left, b.Bottom, b.Left, b.Top],
            Kind.Diamond => [b.CenterX, b.Top, b.Right, b.CenterY, b.CenterX, b.Bottom, b.Left, b.CenterY, b.CenterX, b.Top],
            Kind.Triangle => [.. Enumerable.Range(0, 4).SelectMany(i => new[] { points[i % 3].X, points[i % 3].Y })],
            Kind.Ellipse => [.. Enumerable.Range(0, 37).SelectMany(i => new[] {
                b.CenterX + b.Width / 2 * (float)Math.Cos(i * Math.PI / 18), b.CenterY + b.Height / 2 * (float)Math.Sin(i * Math.PI / 18) })],
            _ => null
        };
    }

    /// <summary>How far a position is from the drawn line.</summary>
    public float Distance(float x, float y)
    {
        var best = float.MaxValue;
        if (Outline() is { } o)
        {
            for (var i = 0; i < o.Length - 2; i += 2) best = Math.Min(best, Geometry.ToSegment(x, y, o[i], o[i + 1], o[i + 2], o[i + 3]));
            return best;
        }
        if (points.Length == 1) return Geometry.Hypot(points[0].X - x, points[0].Y - y);
        for (var i = 1; i < points.Length; i++)
            best = Math.Min(best, Geometry.ToSegment(x, y, points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y));
        return best;
    }

    /// <summary>Where connecting lines attach: the middle of each side.</summary>
    public IReadOnlyList<(float X, float Y)> Anchors
    {
        get
        {
            if (!kind.IsShape() || kind.IsConnector()) return [];
            if (kind == Kind.Triangle)
                return [.. Enumerable.Range(0, 3).Select(i => ((points[i].X + points[(i + 1) % 3].X) / 2f, (points[i].Y + points[(i + 1) % 3].Y) / 2f))];
            var b = Box;
            return [(b.CenterX, b.Top), (b.Right, b.CenterY), (b.CenterX, b.Bottom), (b.Left, b.CenterY)];
        }
    }
}

public static class Geometry
{
    public static float Hypot(float a, float b) => MathF.Sqrt(a * a + b * b);

    public static float ToSegment(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
        var t = length == 0f ? 0f : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0f, 1f);
        return Hypot(ax + t * dx - x, ay + t * dy - y);
    }
}

/// <summary>
/// Typed or dictated text. Flowing text starts at X with its first line written on height Y.
/// A centred label (inside a shape) has its middle at height Y.
/// </summary>
public sealed class TextBlock(string text, float size, int color, float x, float y, float width, bool centered)
{
    public string Text => text;
    public float Size => size;
    public int Color => color;
    public float X => x;
    public float Y => y;
    public float Width => width;
    public bool Centered => centered;
}

/// <summary>A picture on the page. Data is a JPEG file, kept with the page so that it is locked and backed up with it.</summary>
public sealed class PictureBlock(byte[] data, float x, float y, float width, float height)
{
    public byte[] Data => data;
    public float X => x;
    public float Y => y;
    public float Width => width;
    public float Height => height;
    public Box Box => new(x, y, x + width, y + height);
}

/// <summary>A heading for the contents list, or a link to another page. A heading without a name says: this is not a heading.</summary>
public sealed class MarkBlock(bool isLink, string text, float x, float y, float width, float height, long pageId = 0)
{
    public bool IsLink => isLink;
    public string Text => text;
    public float X => x;
    public float Y => y;
    public float Width => width;
    public float Height => height;
    /// <summary>The page a link leads to.</summary>
    public long PageId => pageId;
    public Box Box => new(x, y, x + width, y + height);
}

/// <summary>Everything on one page. ReadText is the handwriting and typed text, as last read.</summary>
public sealed class PageContent(
    IReadOnlyList<InkStroke> strokes, IReadOnlyList<TextBlock> texts, IReadOnlyList<TableBlock>? tables = null, string? readText = null,
    IReadOnlyList<PictureBlock>? pictures = null, IReadOnlyList<MarkBlock>? marks = null)
{
    public IReadOnlyList<InkStroke> Strokes => strokes;
    public IReadOnlyList<TextBlock> Texts => texts;
    public IReadOnlyList<TableBlock> Tables { get; } = tables ?? [];
    public string? ReadText => readText;
    public IReadOnlyList<PictureBlock> Pictures { get; } = pictures ?? [];
    public IReadOnlyList<MarkBlock> Marks { get; } = marks ?? [];

    public static readonly PageContent Empty = new([], []);
    public bool IsEmpty => Strokes.Count == 0 && Texts.Count == 0 && Tables.Count == 0 && Pictures.Count == 0 && Marks.Count == 0;
    /// <summary>The same page with other strokes. Its text has to be read again.</summary>
    public PageContent With(IReadOnlyList<InkStroke> newStrokes) => new(newStrokes, Texts, Tables, null, Pictures, Marks);
    public PageContent WithText(string text) => new(Strokes, Texts, Tables, text, Pictures, Marks);
}

/// <summary>What is printed on a page. The order is stored with each page: only add at the end.</summary>
public enum Paper { Ruled, Plain, Grid, Dotted, Graph, Checklist, Cornell, Daily, Weekly, Timetable, Assignments, Revision }

public static class Papers
{
    public static Paper Of(int number) => Enum.IsDefined((Paper)number) ? (Paper)number : Paper.Ruled;
    /// <summary>Writing stands on lines at the usual distance.</summary>
    public static bool HasRules(this Paper p) => p is Paper.Ruled or Paper.Grid or Paper.Dotted or Paper.Checklist or Paper.Cornell;
    /// <summary>Laid out for a page of a certain size, so not for the endless page.</summary>
    public static bool IsTemplate(this Paper p) => p >= Paper.Checklist;
}

/// <summary>Paper sizes. The order is stored with each notebook: only add at the end.</summary>
public enum PaperSize { A4, A3, A5, Letter, Legal, Endless }

public static class PaperSizes
{
    /// <summary>In millimetres. The endless page is one very large page, about 40 A4 pages wide.</summary>
    private static (float Wide, float High) Millimetres(PaperSize s) => s switch
    {
        PaperSize.A3 => (297f, 420f), PaperSize.A5 => (148f, 210f), PaperSize.Letter => (215.9f, 279.4f),
        PaperSize.Legal => (215.9f, 355.6f), PaperSize.Endless => (8400f, 8400f), _ => (210f, 297f)
    };

    public static PaperSize Of(int number) => Enum.IsDefined((PaperSize)number) ? (PaperSize)number : PaperSize.A4;

    /// <summary>Width and height in page units. An A4 page is 1000 "dp" wide.</summary>
    public static (float Width, float Height) Dimensions(this PaperSize size, bool sideways, float unit)
    {
        var (wide, high) = Millimetres(size);
        var scale = 1000f / 210f * unit;
        // A4 keeps the exact height that pages had before other sizes existed.
        var h = size == PaperSize.A4 ? 1414f * unit : high * scale;
        return sideways ? (h, wide * scale) : (wide * scale, h);
    }
}
