using SkiaSharp;
using static Nib.Geometry;

namespace Nib;

/// <summary>Draws finished strokes smoothly, each pen in its own way, and shapes. One for each thread.</summary>
public sealed class StrokeRenderer : IDisposable
{
    private readonly SKPaint paint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
    private readonly SKPath path = new();

    public void Dispose() { paint.Dispose(); path.Dispose(); }

    private static SKColor Clear(int color, byte alpha) => ((SKColor)(uint)color).WithAlpha(alpha);

    /// <param name="open">A revision tape that has been tapped to show what is under it.</param>
    public void DrawStroke(SKCanvas canvas, InkStroke s, bool open = false)
    {
        if (s.Points.Length == 0) return;
        switch (s.Kind)
        {
            case Kind.Highlighter: DrawHighlight(canvas, s.Color, s.BaseWidth, s.Points); break;
            case Kind.Tape: DrawTape(canvas, s, open); break;
            case Kind.Pencil: DrawPencil(canvas, s); break;
            case Kind.Dashed: DrawDashed(canvas, s.Color, s.BaseWidth, s.Points); break;
            default: if (s.Kind.IsShape()) DrawShape(canvas, s); else DrawInk(canvas, s); break;
        }
    }

    private void DrawInk(SKCanvas canvas, InkStroke s)
    {
        paint.Color = (uint)s.Color;
        var smoother = new InkSmoother(s.Kind, s.BaseWidth);
        foreach (var p in s.Points) foreach (var piece in smoother.Add(p)) Draw(canvas, piece);
        if (smoother.End() is { } last) Draw(canvas, last);
    }

    private void Draw(SKCanvas canvas, InkPiece p)
    {
        paint.StrokeWidth = p.Width;
        if (p.AX == p.BX && p.AY == p.BY) canvas.DrawPoint(p.AX, p.AY, paint);
        else if (p.Straight) canvas.DrawLine(p.AX, p.AY, p.BX, p.BY, paint);
        else
        {
            path.Rewind();
            path.MoveTo(p.AX, p.AY);
            path.QuadTo(p.CX, p.CY, p.BX, p.BY);
            canvas.DrawPath(path, paint);
        }
    }

    private void Trace(IReadOnlyList<InkPoint> pts)
    {
        path.Rewind();
        path.MoveTo(pts[0].X, pts[0].Y);
        if (pts.Count == 1) path.LineTo(pts[0].X + 0.1f, pts[0].Y);
        for (var i = 1; i < pts.Count; i++)
        {
            var a = pts[i - 1];
            var b = pts[i];
            path.QuadTo(a.X, a.Y, (a.X + b.X) / 2f, (a.Y + b.Y) / 2f);
        }
        path.LineTo(pts[^1].X, pts[^1].Y);
    }

    /// <summary>One single path, so that the see-through colour does not darken where it overlaps itself.</summary>
    public void DrawHighlight(SKCanvas canvas, int color, float width, IReadOnlyList<InkPoint> pts)
    {
        if (pts.Count == 0) return;
        paint.Color = Clear(color, 100);
        paint.StrokeWidth = width;
        Trace(pts);
        canvas.DrawPath(path, paint);
    }

    private void DrawPencil(SKCanvas canvas, InkStroke s)
    {
        var pressure = s.Points.Average(p => p.Pressure);
        using var tint = SKColorFilter.CreateBlendMode((uint)s.Color, SKBlendMode.SrcIn);
        using var shader = SKShader.CreateBitmap(Grain, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
        paint.Shader = shader;
        paint.ColorFilter = tint;
        paint.Color = SKColors.Black;
        paint.StrokeWidth = s.BaseWidth * (0.7f + 0.8f * Math.Clamp(pressure, 0f, 1f));
        Trace(s.Points);
        canvas.DrawPath(path, paint);
        paint.Shader = null;
        paint.ColorFilter = null;
    }

    private void DrawDashed(SKCanvas canvas, int color, float width, IReadOnlyList<InkPoint> pts)
    {
        using var dashes = SKPathEffect.CreateDash([width * 3f + 6f, width * 3f + 6f], 0f);
        paint.Color = (uint)color;
        paint.StrokeWidth = width;
        paint.PathEffect = dashes;
        Trace(pts);
        canvas.DrawPath(path, paint);
        paint.PathEffect = null;
    }

    private void DrawTape(SKCanvas canvas, InkStroke s, bool open)
    {
        var a = s.Points[0];
        var z = s.Points[^1];
        paint.StrokeCap = SKStrokeCap.Butt;
        paint.Color = open ? Clear(s.Color, 45) : (SKColor)(uint)s.Color;
        paint.StrokeWidth = s.BaseWidth;
        canvas.DrawLine(a.X, a.Y, z.X, z.Y, paint);
        if (!open)
        {
            // Stripes make it look like tape.
            using var stripes = SKPathEffect.CreateDash([s.BaseWidth * 0.25f, s.BaseWidth * 0.35f], 0f);
            paint.Color = 0x33FFFFFF;
            paint.PathEffect = stripes;
            canvas.DrawLine(a.X, a.Y, z.X, z.Y, paint);
            paint.PathEffect = null;
        }
        paint.StrokeCap = SKStrokeCap.Round;
    }

    private void DrawShape(SKCanvas canvas, InkStroke s)
    {
        var b = s.Box;
        var box = new SKRect(b.Left, b.Top, b.Right, b.Bottom);
        paint.Color = (uint)s.Color;
        paint.StrokeWidth = s.BaseWidth;
        switch (s.Kind)
        {
            case Kind.Rectangle: canvas.DrawRect(box, paint); break;
            case Kind.Ellipse: canvas.DrawOval(box, paint); break;
            case Kind.Diamond: Polygon(canvas, (b.CenterX, b.Top), (b.Right, b.CenterY), (b.CenterX, b.Bottom), (b.Left, b.CenterY)); break;
            case Kind.Triangle: Polygon(canvas, [.. s.Points.Take(3).Select(p => (p.X, p.Y))]); break;
            default:
                var a = s.Points[0];
                var z = s.Points[^1];
                canvas.DrawLine(a.X, a.Y, z.X, z.Y, paint);
                if (s.Kind != Kind.Arrow) break;
                var angle = MathF.Atan2(z.Y - a.Y, z.X - a.X);
                var head = Math.Min(s.BaseWidth * 4f + 14f, Hypot(z.X - a.X, z.Y - a.Y) / 2f);
                foreach (var turn in new[] { 2.65f, -2.65f })
                    canvas.DrawLine(z.X, z.Y, z.X + head * MathF.Cos(angle + turn), z.Y + head * MathF.Sin(angle + turn), paint);
                break;
        }
    }

    private void Polygon(SKCanvas canvas, params (float X, float Y)[] at)
    {
        path.Rewind();
        path.MoveTo(at[0].X, at[0].Y);
        foreach (var (x, y) in at.Skip(1)) path.LineTo(x, y);
        path.Close();
        canvas.DrawPath(path, paint);
    }

    /// <summary>How wide a pen draws at this pressure, moving in this direction.</summary>
    public static float WidthOf(Kind kind, float width, float pressure, float dx, float dy)
    {
        var p = Math.Clamp(pressure, 0f, 1f);
        switch (kind)
        {
            // A broad nib held at 45 degrees: thin along the nib, thick across it.
            case Kind.Fountain:
                var length = Hypot(dx, dy);
                var across = length < 0.01f ? 0.6f : Math.Abs(dx + dy) / (length * 1.4142f);
                return width * (0.35f + 1.15f * across) * (0.7f + 0.6f * p);
            case Kind.Brush: return width * (0.25f + 3.2f * p * p);
            case Kind.Pencil: return width * (0.7f + 0.8f * p);
            default: return width * (0.4f + 1.2f * p);
        }
    }

    private static readonly SKBitmap Grain = MakeGrain();

    /// <summary>Fine grain for the pencil: the same dots as on Android, made with Java's way of choosing numbers.</summary>
    private static SKBitmap MakeGrain()
    {
        var seed = (7L ^ 0x5DEECE66DL) & ((1L << 48) - 1);
        int Next()
        {
            while (true)
            {
                seed = (seed * 0x5DEECE66DL + 0xBL) & ((1L << 48) - 1);
                var bits = (int)(seed >> 17);
                var value = bits % 130;
                if (bits - value + 129 >= 0) return value;
            }
        }
        var grain = new SKBitmap(128, 128, SKColorType.Bgra8888, SKAlphaType.Premul);
        for (var i = 0; i < 128 * 128; i++) grain.SetPixel(i % 128, i / 128, new SKColor(255, 255, 255, (byte)(105 + Next())));
        grain.SetImmutable();
        return grain;
    }
}

/// <summary>A short piece of a pen line from A to B, bending towards C unless it is straight.</summary>
public readonly record struct InkPiece(float AX, float AY, float CX, float CY, float BX, float BY, float Width, bool Straight);

/// <summary>
/// Turns pen positions into smooth pieces, one by one. The line under the pen and the finished stroke are made by the same
/// rules, so nothing moves when the pen lifts.
/// </summary>
public sealed class InkSmoother(Kind kind, float baseWidth)
{
    private InkPoint last;
    private int count;
    private float startX, startY, width = -1f;

    public IEnumerable<InkPiece> Add(InkPoint p)
    {
        if (count++ == 0)
        {
            last = p;
            startX = p.X;
            startY = p.Y;
            return [];
        }
        // The piece up to the last position ends halfway to this one.
        var piece = Piece(last, p, (last.X + p.X) / 2f, (last.Y + p.Y) / 2f);
        last = p;
        return [piece];
    }

    private InkPiece Piece(InkPoint control, InkPoint to, float endX, float endY)
    {
        var wanted = StrokeRenderer.WidthOf(kind, baseWidth, to.Pressure, to.X - control.X, to.Y - control.Y);
        // Widths change gradually, so that the line has no steps.
        width = width < 0f ? wanted : width + (wanted - width) * 0.4f;
        var piece = new InkPiece(startX, startY, control.X, control.Y, endX, endY, width, Math.Abs(endX - startX) + Math.Abs(endY - startY) < 4f);
        startX = endX;
        startY = endY;
        return piece;
    }

    /// <summary>The short way that is still missing to the pen's last position; a dot when it never moved.</summary>
    public InkPiece? End()
    {
        if (count == 0) return null;
        if (count == 1)
        {
            var dot = StrokeRenderer.WidthOf(kind, baseWidth, last.Pressure, 1f, 1f);
            return new InkPiece(last.X, last.Y, last.X, last.Y, last.X, last.Y, dot, true);
        }
        return new InkPiece(startX, startY, startX, startY, last.X, last.Y, width, true);
    }
}
