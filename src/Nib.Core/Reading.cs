using static Nib.Plane;

namespace Nib;

/// <summary>
/// Prepares a written line for the recognizer, which expects strokes in the order they are read. Corrections made later
/// are put in their place, letters gone over twice (to make them bold) are used once, and arrows, which the recognizer
/// does not know, are found here.
/// </summary>
public static class Reading
{
    /// <summary>A piece of a line: ink to be read, or a sign that is already known.</summary>
    public sealed record Piece(InkPoint[][]? Ink, string? Sign);

    public static List<Piece> Pieces(IReadOnlyList<InkStroke> line, float spacing)
    {
        var result = new List<Piece>();
        var waiting = new List<InkStroke>();
        void Flush()
        {
            if (waiting.Count > 0) result.Add(new Piece(Steady(waiting, spacing / 26f), null));
            waiting.Clear();
        }
        foreach (var group in Groups(WithoutRetracing(line, spacing)))
        {
            var length = group.Max(s => Math.Max(s.Box.Width, s.Box.Height));
            var sign = length < 0.4f * spacing ? null : ShapeFinder.FindArrow([.. group.Select(s => s.Points)])?.Sign;
            if (sign == null) waiting.AddRange(group);
            else
            {
                Flush();
                result.Add(new Piece(null, sign));
            }
        }
        Flush();
        return result;
    }

    /// <summary>Strokes that overlap from left to right belong together; inside a group the writing order is kept.</summary>
    private static List<List<InkStroke>> Groups(List<InkStroke> line)
    {
        var order = line.Select((s, i) => (s, i)).ToDictionary(p => p.s, p => p.i);
        var result = new List<List<InkStroke>>();
        var right = float.NegativeInfinity;
        foreach (var s in line.OrderBy(s => s.Box.Left))
        {
            if (s.Box.Left <= right) result[^1].Add(s); else result.Add([s]);
            right = Math.Max(right, s.Box.Right);
        }
        foreach (var g in result) g.Sort((a, b) => order[a].CompareTo(order[b]));
        return result;
    }

    /// <summary>Leaves out strokes that lie almost completely on top of earlier ones.</summary>
    private static List<InkStroke> WithoutRetracing(IReadOnlyList<InkStroke> line, float spacing)
    {
        var near = 0.075f * spacing;
        var kept = new List<InkStroke>();
        foreach (var s in line)
        {
            var below = Math.Max(s.Box.Width, s.Box.Height) < 0.15f * spacing ? [] : kept.Where(k => k.Box.Grow(near).Touches(s.Box)).ToList();
            var covered = false;
            if (below.Count > 0)
            {
                var step = Math.Max(1, s.Points.Length / 24);
                int samples = 0, on = 0;
                for (var i = 0; i < s.Points.Length; i += step)
                {
                    samples++;
                    if (below.Any(k => k.Distance(s.Points[i].X, s.Points[i].Y) < near)) on++;
                }
                covered = on >= 0.92f * samples;
            }
            if (!covered) kept.Add(s);
        }
        return kept;
    }

    /// <summary>
    /// The strokes as if written once, from left to right, at one steady speed. Pauses and uneven movements then make no
    /// difference, so the same writing is always read the same way.
    /// </summary>
    private static InkPoint[][] Steady(List<InkStroke> strokes, float step)
    {
        long now = 0;
        return [.. strokes.Select(s =>
        {
            InkPoint At(float x, float y) => new(x, y, 0.5f, now);
            var points = new List<InkPoint> { At(s.Points[0].X, s.Points[0].Y) };
            var next = step; // how far along the coming piece the next point is
            for (var i = 1; i < s.Points.Length; i++)
            {
                var a = s.Points[i - 1];
                var b = s.Points[i];
                var length = Hypot(b.X - a.X, b.Y - a.Y);
                while (next <= length)
                {
                    now += 10;
                    points.Add(At(a.X + (b.X - a.X) * next / length, a.Y + (b.Y - a.Y) * next / length));
                    next += step;
                }
                next -= length;
            }
            now += 10;
            points.Add(At(s.Points[^1].X, s.Points[^1].Y));
            now += 200;
            return points.ToArray();
        })];
    }

    /// <summary>Parts of a line with a gap between them, from left to right: in capitals and numbers usually one letter each.</summary>
    public static List<List<InkPoint[]>> Groups(InkPoint[][] ink)
    {
        var groups = new List<List<InkPoint[]>>();
        var end = float.NegativeInfinity;
        foreach (var s in ink.Where(s => s.Length > 0).OrderBy(s => s.Min(p => p.X)))
        {
            if (groups.Count == 0 || s.Min(p => p.X) > end) groups.Add([]);
            groups[^1].Add(s);
            end = Math.Max(end, s.Max(p => p.X));
        }
        return groups;
    }

    /// <summary>Windows joins numbers that stand apart: "36 90" becomes "3690". The gap on the page brings the space back.</summary>
    public static string SpaceNumbers(string guess, InkPoint[][] ink, float lineHeight)
    {
        if (guess.Length < 2 || !guess.All(char.IsDigit)) return guess;
        var groups = Groups(ink);
        if (groups.Count != guess.Length) return guess;
        float Left(int i) => groups[i].Min(s => s.Min(p => p.X));
        float Right(int i) => groups[i].Max(s => s.Max(p => p.X));
        var gaps = Enumerable.Range(1, groups.Count - 1).Select(i => Left(i) - Right(i - 1)).ToList();
        var usual = gaps.Order().ElementAt((gaps.Count - 1) / 2);
        var text = guess[..1];
        for (var i = 1; i < guess.Length; i++) text += (gaps[i - 1] > lineHeight * 0.3f && gaps[i - 1] > usual * 2f ? " " : "") + guess[i];
        return text;
    }

    /// <summary>Letters that are easily mistaken for digits.</summary>
    private const string Lookalikes = "OoDQIl|iSsBZzGgqb";

    /// <summary>Prefers "105" to "1O5": a guess whose numbers have no letters in them.</summary>
    public static string Best(IReadOnlyList<string> guesses)
    {
        if (guesses.Count == 0) return "";
        static int Odd(string guess) => guess.Split(' ').Count(word =>
        {
            var core = word.Trim('.', ',', ')', '(', ':', ';', '%', '₹', '$', '/', '-');
            return core.Any(char.IsDigit) && core.Any(c => char.IsLetter(c) || c == '|') &&
                core.All(c => char.IsDigit(c) || Lookalikes.Contains(c) || ".,:/-".Contains(c));
        });
        var few = guesses.Take(5).ToList();
        var least = few.Min(Odd);
        return few.First(g => Odd(g) == least);
    }
}
