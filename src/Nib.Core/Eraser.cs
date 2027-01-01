using static Nib.Geometry;

namespace Nib;

/// <summary>Rubs out only the part of a stroke that the eraser passes over; what is left stays, in pieces.</summary>
public static class Eraser
{
    /// <summary>Shapes and tape are one thing and go as a whole.</summary>
    public static bool CanCut(InkStroke s) => s.Kind.IsPen() || s.Kind is Kind.Highlighter or Kind.Line;

    /// <summary>
    /// The eraser, a circle of size reach, moved from a to b. Returns null when it missed the stroke.
    /// Pieces shorter than crumb are not worth keeping.
    /// </summary>
    public static List<InkStroke>? Cut(InkStroke s, float ax, float ay, float bx, float by, float reach, float crumb)
    {
        var r = reach + s.BaseWidth / 2f;
        float dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
        bool Gone(float x, float y)
        {
            var t = length == 0f ? 0f : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0f, 1f);
            return Hypot(ax + t * dx - x, ay + t * dy - y) < r;
        }
        var pts = s.Points;
        if (pts.Length == 0) return null;
        var inside = Gone(pts[0].X, pts[0].Y);
        if (pts.Length == 1) return inside ? [] : null;
        var touched = inside;
        var pieces = new List<List<InkPoint>>();
        var piece = new List<InkPoint>();
        if (!inside) piece.Add(pts[0]);
        for (var i = 1; i < pts.Length; i++)
        {
            var p = pts[i - 1];
            var q = pts[i];
            InkPoint At(float t) => new(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, p.Pressure + (q.Pressure - p.Pressure) * t, p.Ms + (long)((q.Ms - p.Ms) * t));
            var steps = Math.Clamp((int)MathF.Ceiling(Hypot(q.X - p.X, q.Y - p.Y) / (r * 0.5f)), 1, 2000);
            for (var k = 1; k <= steps; k++)
            {
                var t = k / (float)steps;
                var now = Gone(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t);
                if (now == inside) continue;
                // The exact place where the eraser's edge crosses the line.
                var before = (k - 1) / (float)steps;
                var after = t;
                for (var n = 0; n < 8; n++)
                {
                    var middle = (before + after) / 2f;
                    if (Gone(p.X + (q.X - p.X) * middle, p.Y + (q.Y - p.Y) * middle) == inside) before = middle; else after = middle;
                }
                if (now)
                {
                    touched = true;
                    piece.Add(At(before));
                    pieces.Add(piece);
                    piece = [];
                }
                else piece.Add(At(after));
                inside = now;
            }
            if (!inside) piece.Add(q);
        }
        if (!touched) return null;
        if (piece.Count > 0) pieces.Add(piece);
        static double Length(List<InkPoint> l)
        {
            double sum = 0;
            for (var i = 1; i < l.Count; i++) sum += Hypot(l[i].X - l[i - 1].X, l[i].Y - l[i - 1].Y);
            return sum;
        }
        return [.. pieces.Where(l => Length(l) >= crumb)
            .Select(l => new InkStroke(s.Color, s.BaseWidth, s.Kind == Kind.Line ? [l[0], l[^1]] : [.. l], s.Kind))];
    }
}
