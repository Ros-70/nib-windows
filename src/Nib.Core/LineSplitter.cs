using static Nib.Geometry;

namespace Nib;

/// <summary>The recognizer reads one line of writing at a time, so strokes are first grouped into lines.</summary>
public static class LineSplitter
{
    /// <summary>Rule k is drawn at y = k * spacing. A stroke belongs to rule k when its middle lies from 0.7 of a line above the rule to 0.3 below it.</summary>
    public static int RuleOf(InkStroke stroke, float spacing) => (int)MathF.Floor(stroke.Middle / spacing + 0.7f);

    /// <summary>
    /// For ruled and grid paper. Lines come back from top to bottom. Small marks (the bar of a T, the dot of an i) go with
    /// the nearest letter, because by themselves they can sit closer to the line above.
    /// </summary>
    public static List<InkStroke[]> ByRules(IEnumerable<InkStroke> strokes, float spacing)
    {
        var drawn = strokes.Where(s => s.Points.Length > 0).ToList();
        bool Tall(InkStroke s) => s.Bottom - s.Top >= 0.25f * spacing;
        var rules = RulesOf([.. drawn.Where(Tall)], spacing);
        var letters = drawn.Where(Tall).ToList();
        int Place(InkStroke s)
        {
            if (Tall(s)) return rules[s];
            InkStroke? nearest = null;
            var gap = float.MaxValue;
            foreach (var l in letters) if (Gap(l.Box, s.Box) is var d && d < gap) { gap = d; nearest = l; }
            return nearest != null && gap < 0.4f * spacing ? rules[nearest] : RuleOf(s, spacing);
        }
        return [.. drawn.GroupBy(Place).OrderBy(g => g.Key).Select(g => g.ToArray())];
    }

    /// <summary>The gap between two boxes; 0 when they touch.</summary>
    private static float Gap(Box a, Box b) =>
        Hypot(Math.Max(0f, Math.Max(b.Left - a.Right, a.Left - b.Right)), Math.Max(0f, Math.Max(b.Top - a.Bottom, a.Top - b.Bottom)));

    /// <summary>
    /// Writing between two rules would be shared out over both lines, even the strokes of one letter.
    /// So strokes that are close to that border, and beside each other, go to one line together.
    /// </summary>
    private static Dictionary<InkStroke, int> RulesOf(List<InkStroke> tall, float spacing)
    {
        var rules = new Dictionary<InkStroke, int>();
        var unsure = new List<InkStroke>();
        foreach (var s in tall)
        {
            var place = s.Middle / spacing + 0.7f;
            rules[s] = (int)MathF.Floor(place);
            if (Math.Abs(place - MathF.Floor(place + 0.5f)) < 0.25f) unsure.Add(s);
        }
        unsure = [.. unsure.OrderBy(s => s.Box.Left)];
        while (unsure.Count > 0)
        {
            var group = new List<InkStroke> { unsure[0] };
            unsure.RemoveAt(0);
            for (var at = 0; at < group.Count; at++)
            {
                var a = group[at];
                var beside = unsure.Where(b =>
                {
                    var shared = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                    return Math.Max(a.Box.Left - b.Box.Right, b.Box.Left - a.Box.Right) < 1.2f * spacing && shared >= 0.6f * Math.Min(a.Box.Height, b.Box.Height);
                }).ToHashSet();
                group.AddRange(unsure.Where(beside.Contains));
                unsure.RemoveAll(beside.Contains);
            }
            if (group.Count == 1) continue;
            // Tall strokes say more about where the line is than short ones.
            var middle = group.Sum(s => (double)(s.Middle * s.Box.Height)) / group.Sum(s => (double)s.Box.Height);
            var rule = (int)Math.Floor(middle / spacing + 0.7f);
            foreach (var s in group) rules[s] = rule;
        }
        return rules;
    }

    /// <summary>For the endless page: writing far apart on the same height belongs to different lines.</summary>
    public static List<InkStroke[]> Apart(IEnumerable<InkStroke[]> lines, float gap)
    {
        var result = new List<InkStroke[]>();
        foreach (var line in lines)
        {
            var parts = new List<HashSet<InkStroke>>();
            var right = 0f;
            foreach (var s in line.OrderBy(s => s.Box.Left))
            {
                if (parts.Count == 0 || s.Box.Left - right > gap) { parts.Add([s]); right = s.Box.Right; }
                else { parts[^1].Add(s); right = Math.Max(right, s.Box.Right); }
            }
            if (parts.Count == 1) result.Add(line);
            else result.AddRange(parts.Select(p => line.Where(p.Contains).ToArray()));
        }
        return result;
    }

    private sealed class Line(InkStroke first)
    {
        public readonly HashSet<InkStroke> Strokes = [first];
        public float Top = first.Top, Bottom = first.Bottom;
        public float Middle => (Top + Bottom) / 2f;
    }

    /// <summary>For plain paper: a stroke joins the line whose middle is near its own.</summary>
    public static List<InkStroke[]> ByPosition(IEnumerable<InkStroke> strokes, float smallestLetter)
    {
        var drawn = strokes.Where(s => s.Points.Length > 0).ToList();
        if (drawn.Count == 0) return [];
        var heights = drawn.Select(s => s.Bottom - s.Top).Order().ToList();
        var letter = Math.Max(heights[heights.Count * 3 / 4], smallestLetter);
        var lines = new List<Line>();
        // Tallest first, so that dots and dashes join lines that are already known.
        foreach (var s in drawn.OrderByDescending(s => s.Bottom - s.Top))
        {
            var line = lines.MinBy(l => Math.Abs(l.Middle - s.Middle));
            if (line == null || Math.Abs(line.Middle - s.Middle) > 0.75f * letter) lines.Add(new Line(s));
            else
            {
                line.Strokes.Add(s);
                line.Top = Math.Min(line.Top, s.Top);
                line.Bottom = Math.Max(line.Bottom, s.Bottom);
            }
        }
        return [.. lines.OrderBy(l => l.Middle).Select(l => drawn.Where(l.Strokes.Contains).ToArray())];
    }
}
