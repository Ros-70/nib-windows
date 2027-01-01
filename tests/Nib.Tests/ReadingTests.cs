using System.Diagnostics;
using Nib;
using Xunit;
using Xunit.Abstractions;

namespace Nib.Tests;

/// <summary>Windows' recognizer itself, offline, with made-up handwriting.</summary>
public class ReadingTests(ITestOutputHelper log)
{
    private static readonly string[] Words =
    [
        "hello", "water", "patient", "the blood pressure", "notes", "meeting at ten", "line", "minute", "garden", "order the pumps", "delivery", "hospital", "study", "chemistry", "please read",
        "HELL", "TEN", "MINT", "LINE", "MEN", "NINE", "LIMIT", "HOTEL", "REPORT", "1747", "2027", "105", "36 90", "800", "room 24", "50 tablets", "Hello there", "Monday", "The plan", "Send it today"
    ];

    /// <summary>1 when every letter is right, less for each wrong one.</summary>
    private static double Right(string wanted, string got)
    {
        string a = wanted.ToLowerInvariant(), b = got.ToLowerInvariant();
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) for (var j = 0; j <= b.Length; j++)
            d[i, j] = i == 0 ? j : j == 0 ? i : Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return Math.Max(0, 1 - d[a.Length, b.Length] / (double)a.Length);
    }

    [Fact] public async Task MadeUpWordsAreRead()
    {
        var readers = new (string, Func<ILineReader>)[]
        {
            ("desktop interface", WindowsInkReader.Open), ("newer interface", () => WindowsInkReader.OpenStoreReader()!)
        };
        foreach (var (name, open) in readers)
        {
            using var r = new HandwritingRecognizer(open);
            await r.Prepare();
            double right = 0, whole = 0, ms = 0;
            var wrong = new List<string>();
            var n = 0;
            for (var seed = 1; seed <= 3; seed++) foreach (var w in Words)
            {
                var ink = Strokes.Write(w, 120, 208, 62, seed * 100 + w.Length, .05f * (seed - 1), .1f * (seed - 1)).ToArray();
                var above = Strokes.Write("notes for", 120, 104, 62, seed).ToArray();
                r.Reset();
                var read = (await r.Read([above, ink], 104))!.Value;
                var got = read.Lines.FirstOrDefault(l => l.Strokes == ink)?.Text ?? "";
                n++;
                right += Right(w, got);
                ms += read.Ms / 2;
                if (got.Equals(w, StringComparison.OrdinalIgnoreCase)) whole++; else wrong.Add($"{w}>{got}");
            }
            log.WriteLine($"{name}: {whole}/{n} lines, {right / n:P1} letters, {ms / n:F1} ms; {string.Join("  ", wrong)}");
            Assert.True(right / n > 0.95, $"{name} reads only {right / n:P1} of the letters");
        }
    }

    [Fact] public void Guesses()
    {
        using var r = WindowsInkReader.Open();
        var any = new Random(5);
        InkPoint[] Rough(InkPoint[] s, float by) => [.. s.Select(p => p with { X = p.X + ((float)any.NextDouble() - .5f) * 2 * by, Y = p.Y + ((float)any.NextDouble() - .5f) * 2 * by })];
        foreach (var noise in new[] { 0f, .3f, .8f }) foreach (var size in new[] { 100f, 150f, 200f, 300f, 400f, 1092f, 2600f })
        {
            WindowsInkReader.LineHeight = size;
            double right = 0, n = 0;
            var wrong = new List<string>();
            for (var seed = 1; seed <= 6; seed++) foreach (var w in Words)
            {
                var got = Reading.Best(r.Read([.. Strokes.Write(w, 120, 208, 62, seed * 100 + w.Length, .05f * (seed - 1), .1f * (seed % 3)).Select(s => Rough(s.Points, noise))], 104));
                right += Right(w, got);
                n++;
                if (!got.Equals(w, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{w}>{got}");
            }
            log.WriteLine($"guesses for {size} noise {noise}: {right / n:P1}, wrong {wrong.Count}: " + string.Join("  ", wrong.Take(30)));
            log.WriteLine($"guesses for {size} noise {noise}: " + string.Join("   ", "ABCDEFGHILMNOPRSTWY0123456789".Select(c => c + ">" + r.Read([.. Strokes.Write(c.ToString(), 120, 208, 62).Select(s => Rough(s.Points, noise))], 104).FirstOrDefault())));
        }
        WindowsInkReader.LineHeight = 1092f;
    }

    [Fact] public async Task OnlyTheChangedLineIsReadAgain()
    {
        using var r = new HandwritingRecognizer(WindowsInkReader.Open);
        await r.Prepare();
        InkStroke[] one = [.. Strokes.Write("hello", 120, 104, 62)], two = [.. Strokes.Write("water", 120, 208, 62)];
        var first = (await r.Read([one, two], 104))!.Value;
        Assert.Equal("hello water", string.Join(" ", first.Lines.Select(l => l.Text)).ToLowerInvariant());
        Assert.Equal(0, (await r.Read([[.. one], [.. two]], 104))!.Value.Ms);
        var t = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) await r.Read([one, two, [.. Strokes.Write("notes", 120, 312, 62, i)]], 104);
        log.WriteLine($"one line: {t.ElapsedMilliseconds / 20.0} ms");
        Assert.True(t.ElapsedMilliseconds < 20 * 150);
    }

    [Fact] public async Task APageIsReadInOrderWithItsTypedTextAndTable()
    {
        var renderer = new PageRenderer(2f);
        using var r = new HandwritingRecognizer(WindowsInkReader.Open);
        await r.Prepare();
        var table = new TableBlock(100, 700, [400, 400], [104, 104], [[new("Item"), new("Number")], [new(""), new("5")]], [], 0, 2, true, false, 0, 40);
        var page = new PageContent([.. Strokes.Write("hello", 120, 208, 62), .. Strokes.Write("water", 120, 890, 62)],
            [new TypedText("typed words", 50, 0, 80, 404, 1800, false)], [table]);
        var read = (await new PageReader(r, renderer).Read(page, Paper.Ruled))!.Value;
        Assert.Equal("hello\ntyped words\nitem\tnumber\nwater\t5", read.Text.ToLowerInvariant());
    }
}
