using static Nib.Geometry;

namespace Nib;

/// <summary>Finds arrows and neat shapes in rough drawing.</summary>
public static class ShapeFinder
{
    /// <summary>Leaves out the points of a line that are nearly straight between their neighbours.</summary>
    public static List<InkPoint> Corners(IReadOnlyList<InkPoint> points, float tolerance)
    {
        if (points.Count < 3) return [.. points];
        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var work = new Stack<(int, int)>();
        work.Push((0, points.Count - 1));
        while (work.TryPop(out var w))
        {
            var (a, b) = w;
            var far = -1;
            var distance = tolerance;
            for (var i = a + 1; i < b; i++)
            {
                var d = OffLine(points[i], points[a], points[b]);
                if (d > distance) { distance = d; far = i; }
            }
            if (far <= 0) continue;
            keep[far] = true;
            work.Push((a, far));
            work.Push((far, b));
        }
        return [.. points.Where((_, i) => keep[i])];
    }

    private static float OffLine(InkPoint p, InkPoint a, InkPoint b) => ToSegment(p.X, p.Y, a.X, a.Y, b.X, b.Y);

    /// <summary>An arrow's line, from tail to tip.</summary>
    public sealed record Arrow(InkPoint Tail, InkPoint Tip, bool Both)
    {
        /// <summary>The matching sign, or null when it is too slanted to be one.</summary>
        public string? Sign
        {
            get
            {
                float dx = Tip.X - Tail.X, dy = Tip.Y - Tail.Y;
                if (Math.Abs(dy) <= 0.6f * Math.Abs(dx)) return Both ? "↔" : dx > 0 ? "→" : "←";
                if (Math.Abs(dx) <= 0.6f * Math.Abs(dy)) return Both ? "↕" : dy > 0 ? "↓" : "↑";
                return null;
            }
        }
    }

    /// <summary>An arrow is one long line with two short ones folding back from its end, one on each side.</summary>
    public static Arrow? FindArrow(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        var all = strokes.SelectMany(s => s).ToList();
        if (all.Count < 4 || strokes.Count > 4) return null;
        var box = Box.Of(all);
        var size = Hypot(box.Width, box.Height);
        var segments = new List<(InkPoint A, InkPoint B)>();
        foreach (var s in strokes)
        {
            var c = Corners(s, 0.05f * size);
            for (var i = 1; i < c.Count; i++) if (Hypot(c[i - 1].X - c[i].X, c[i - 1].Y - c[i].Y) > 0.06f * size) segments.Add((c[i - 1], c[i]));
        }
        static float Length((InkPoint A, InkPoint B) s) => Hypot(s.A.X - s.B.X, s.A.Y - s.B.Y);
        if (segments.Count == 0) return null;
        var longest = 0;
        for (var i = 1; i < segments.Count; i++) if (Length(segments[i]) > Length(segments[longest])) longest = i;
        var shaft = segments[longest];
        var l = Length(shaft);
        segments.RemoveAt(longest);
        if (segments.Count is < 2 or > 6 || segments.Any(s => Length(s) > 0.65f * l)) return null;
        // For each end of the shaft: is there a wing on the left and on the right?
        var wings = new bool[2, 2];
        foreach (var s in segments)
        {
            var fits = false;
            for (var end = 0; end <= 1; end++)
            {
                var e = end == 0 ? shaft.A : shaft.B;
                var o = end == 0 ? shaft.B : shaft.A;
                float backX = (o.X - e.X) / l, backY = (o.Y - e.Y) / l;
                float Gap(InkPoint p) => Hypot(p.X - e.X, p.Y - e.Y);
                var (near, far) = Gap(s.A) <= Gap(s.B) ? (s.A, s.B) : (s.B, s.A);
                var along = ((far.X - near.X) * backX + (far.Y - near.Y) * backY) / Length(s);
                if (Gap(near) < 0.2f * l && along > 0.17f && along < 0.97f)
                {
                    var side = (far.X - near.X) * backY - (far.Y - near.Y) * backX;
                    wings[end, side > 0 ? 1 : 0] = true;
                    fits = true;
                }
                else if (Math.Abs(along) < 0.3f && Gap(near) < 0.5f * l && Gap(far) < 0.55f * l && Length(s) > 0.1f * l)
                    fits = true; // the closing side of a filled arrow head
            }
            if (!fits) return null;
        }
        var atStart = wings[0, 0] && wings[0, 1];
        var atEnd = wings[1, 0] && wings[1, 1];
        if (atStart && atEnd) return new Arrow(shaft.A, shaft.B, true);
        if (atEnd && !wings[0, 0] && !wings[0, 1]) return new Arrow(shaft.A, shaft.B, false);
        if (atStart && !wings[1, 0] && !wings[1, 1]) return new Arrow(shaft.B, shaft.A, false);
        return null;
    }

    /// <summary>What one rough stroke was meant to be: its kind and corner points, or null.</summary>
    public static (Kind Kind, InkPoint[] Corners)? Shape(IReadOnlyList<InkPoint> points, float smallest)
    {
        if (points.Count < 5) return null;
        var b = Box.Of(points);
        var size = Hypot(b.Width, b.Height);
        if (size < smallest) return null;
        var first = points[0];
        var last = points[^1];
        var gap = Hypot(first.X - last.X, first.Y - last.Y);
        var travelled = 0f;
        for (var i = 1; i < points.Count; i++) travelled += Hypot(points[i].X - points[i - 1].X, points[i].Y - points[i - 1].Y);

        if (gap > 0.9f * size && points.Max(p => OffLine(p, first, last)) < 0.06f * gap)
        {
            // Nearly level or upright lines become exactly so.
            float dx = Math.Abs(last.X - first.X), dy = Math.Abs(last.Y - first.Y);
            var end = dy < 0.07f * dx ? last with { Y = first.Y } : dx < 0.07f * dy ? last with { X = first.X } : last;
            return (Kind.Line, [first, end]);
        }
        if (FindArrow([points]) is { Both: false } arrow) return (Kind.Arrow, [arrow.Tail, arrow.Tip]);

        if (gap > 0.22f * travelled || Math.Min(b.Width, b.Height) < 0.15f * size) return null;
        InkPoint[] corners = [new(b.Left, b.Top, 0.5f, first.Ms), new(b.Right, b.Bottom, 0.5f, last.Ms)];
        // On an ellipse this measure is 1 everywhere.
        var uneven = points.Average(p => (double)Math.Abs(Hypot((p.X - b.CenterX) / (b.Width / 2), (p.Y - b.CenterY) / (b.Height / 2)) - 1f));
        if (uneven < 0.085) return (Kind.Ellipse, corners);

        // Start from a real corner, so that the place where the pen began does not count as one.
        var start = 0;
        for (var i = 1; i < points.Count; i++)
            if (Hypot(points[i].X - b.CenterX, points[i].Y - b.CenterY) > Hypot(points[start].X - b.CenterX, points[start].Y - b.CenterY)) start = i;
        var turned = points.Skip(start).Concat(points.Take(start)).ToList();
        turned.Add(turned[0]);
        var found = Corners(turned, 0.09f * size);
        found.RemoveAt(found.Count - 1);
        double Area() => Math.Abs(found.Select((p, i) => { var q = found[(i + 1) % found.Count]; return (double)(p.X * q.Y - q.X * p.Y); }).Sum()) / 2 / (b.Width * b.Height);
        return found.Count switch
        {
            3 => (Kind.Triangle, [.. found]),
            4 => Area() > 0.72 ? (Kind.Rectangle, corners) : Area() < 0.62 ? (Kind.Diamond, corners) : null,
            _ => uneven < 0.13 ? (Kind.Ellipse, corners) : null
        };
    }

    /// <summary>The nearest side-middle of a shape within reach, so that connectors attach neatly.</summary>
    public static (float X, float Y)? Attach(float x, float y, IEnumerable<InkStroke> strokes, float reach)
    {
        (float X, float Y)? best = null;
        var near = reach;
        foreach (var s in strokes) foreach (var a in s.Anchors)
            if (Hypot(a.X - x, a.Y - y) is var d && d <= near) { near = d; best = a; }
        return best;
    }
}
