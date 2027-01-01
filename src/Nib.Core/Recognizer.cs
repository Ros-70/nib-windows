namespace Nib;

/// <summary>Turns one line of ink into guesses, the best first. The Windows recognizer is behind it.</summary>
public interface ILineReader
{
    /// <param name="before">The text just before this ink, which can help.</param>
    IReadOnlyList<string> Read(InkPoint[][] strokes, float lineHeight, float pageWidth, string before);
}

/// <summary>
/// English handwriting to text, on this laptop. Each line is read separately and remembered, so after a pen stroke only the
/// line that changed is read again. The reading itself happens on its own thread.
/// </summary>
public sealed class HandwritingRecognizer(Func<ILineReader> open) : IDisposable
{
    private sealed class SameStrokes : IEqualityComparer<InkStroke[]>
    {
        public bool Equals(InkStroke[]? a, InkStroke[]? b) => a!.AsSpan().SequenceEqual(b!);
        public int GetHashCode(InkStroke[] line)
        {
            var h = new HashCode();
            foreach (var s in line) h.Add(s);
            return h.ToHashCode();
        }
    }

    /// <summary>A line of text and where its middle is on the page.</summary>
    public sealed record ReadLine(float Y, string Text, InkStroke[] Strokes);

    private readonly Worker worker = new("reading");
    // Used on the worker's thread only. A line's key is its strokes, so any change makes a new key.
    private readonly Dictionary<InkStroke[], string> cache = new(new SameStrokes());
    private ILineReader? reader;
    private int request;

    public bool Ready { get; private set; }

    /// <summary>Fails when Windows has no English handwriting.</summary>
    public async Task Prepare()
    {
        await worker.Run(() => reader ??= open());
        Ready = true;
    }

    /// <summary>Forget everything about the previous page, including answers still on their way.</summary>
    public void Reset()
    {
        Interlocked.Increment(ref request);
        worker.Run(cache.Clear);
    }

    /// <summary>The lines from top to bottom and the time taken in milliseconds (0 when nothing had changed). Null when a newer question came meanwhile.</summary>
    public Task<(List<ReadLine> Lines, double Ms)?> Read(IReadOnlyList<InkStroke[]> lines, float lineHeight, float pageWidth)
    {
        var mine = Interlocked.Increment(ref request);
        return worker.Run<(List<ReadLine>, double)?>(() =>
        {
            if (mine != Volatile.Read(ref request)) return null;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var known = lines.ToHashSet(new SameStrokes());
            foreach (var old in cache.Keys.Where(k => !known.Contains(k)).ToList()) cache.Remove(old);
            var changed = false;
            for (var i = 0; i < lines.Count; i++)
            {
                if (cache.ContainsKey(lines[i])) continue;
                // The pen is writing again: what it writes now will be read after it.
                if (mine != Volatile.Read(ref request)) return null;
                changed = true;
                var above = i > 0 ? cache.GetValueOrDefault(lines[i - 1]) ?? "" : "";
                cache[lines[i]] = ReadOne(lines[i], lineHeight, pageWidth, above);
            }
            var ms = changed ? System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds : 0;
            return ([.. lines.Select(l => new ReadLine((l.Min(s => s.Top) + l.Max(s => s.Bottom)) / 2f, cache[l], l)).Where(l => !string.IsNullOrWhiteSpace(l.Text))], ms);
        });
    }

    private string ReadOne(InkStroke[] line, float lineHeight, float pageWidth, string above)
    {
        var texts = new List<string>();
        foreach (var piece in Reading.Pieces(line, lineHeight))
        {
            if (piece.Sign != null) { texts.Add(piece.Sign); continue; }
            var before = texts.Count == 0 && above.Length > 0 ? above[Math.Max(0, above.Length - 19)..] + " " : "";
            texts.Add(Reading.Best([.. reader!.Read(piece.Ink!, lineHeight, pageWidth, before).Select(t => t.Trim())]));
        }
        return string.Join(" ", texts.Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    public void Dispose()
    {
        Interlocked.Increment(ref request);
        worker.Dispose();
    }
}
