using System.Collections.Concurrent;
using SkiaSharp;

namespace Nib;

/// <summary>Nib's letters: Roboto, as on Android, so that typed text breaks at the same words on both.</summary>
public static class Fonts
{
    public static readonly SKTypeface Regular = Load("Roboto-Regular.ttf");
    public static readonly SKTypeface Medium = Load("Roboto-Medium.ttf");
    public static readonly SKTypeface Bold = Load("Roboto-Bold.ttf");
    private static readonly ConcurrentDictionary<(int, bool), SKTypeface> others = new();

    private static SKTypeface Load(string name)
    {
        using var s = typeof(Fonts).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is missing");
        return SKTypeface.FromStream(s);
    }

    public static SKFont Of(float size, bool bold = false) => Make(bold ? Bold : Regular, size);

    private static SKFont Make(SKTypeface face, float size) =>
        new(face, size) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias };

    /// <summary>The text in pieces that one font can draw: arrows and other signs are not in Roboto.</summary>
    private static IEnumerable<(string Text, SKTypeface Face)> Runs(string text, bool bold)
    {
        var main = bold ? Bold : Regular;
        if (main.ContainsGlyphs(text)) { yield return (text, main); yield break; }
        var run = new System.Text.StringBuilder();
        SKTypeface? face = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var f = main.ContainsGlyph(rune.Value) ? main : others.GetOrAdd((rune.Value, bold), k =>
                SKFontManager.Default.MatchCharacter(null, k.Item2 ? SKFontStyle.Bold : SKFontStyle.Normal, null, k.Item1) ?? main);
            if (face != null && f != face) { yield return (run.ToString(), face); run.Clear(); }
            face = f;
            run.Append(rune);
        }
        if (face != null) yield return (run.ToString(), face);
    }

    public static float Measure(string text, float size, bool bold = false)
    {
        var width = 0f;
        foreach (var (t, face) in Runs(text, bold)) { using var font = Make(face, size); width += font.MeasureText(t); }
        return width;
    }

    public static void Draw(SKCanvas canvas, string text, float x, float y, float size, SKPaint paint, bool bold = false)
    {
        foreach (var (t, face) in Runs(text, bold))
        {
            using var font = Make(face, size);
            canvas.DrawText(t, x, y, font, paint);
            x += font.MeasureText(t);
        }
    }
}

/// <summary>Text broken into lines, with the same rounding as Android's StaticLayout, so that it takes the same space.</summary>
public sealed class TextLayout
{
    private readonly record struct Line(string Text, float Width);
    private readonly List<Line> lines = [];
    private readonly float size, width;
    private readonly int color, align, ascent, descent, extra;
    private readonly bool bold;

    /// <param name="align">0 left, 1 middle, 2 right.</param>
    /// <param name="spacingAdd">Added to the height of each line but the last.</param>
    public TextLayout(string text, float size, int color, float width, int align = 0, float spacingAdd = 0f, bool bold = false)
    {
        this.size = size;
        this.color = color;
        this.align = align;
        this.bold = bold;
        this.width = Math.Max(1, (int)width);
        // Roboto's letters reach 1900/2048 above the line and 500/2048 below it; Android rounds both.
        ascent = (int)MathF.Floor(-1900f / 2048f * size + 0.5f);
        descent = (int)MathF.Floor(500f / 2048f * size + 0.5f);
        extra = spacingAdd >= 0 ? (int)(spacingAdd + 0.5f) : -(int)(-spacingAdd + 0.5f);
        foreach (var paragraph in text.Split('\n')) Break(paragraph);
    }

    public static float FontHeight(float size) => 2400f / 2048f * size;

    private void Break(string text)
    {
        if (text.Length == 0) { lines.Add(new Line("", 0f)); return; }
        float Wide(int from, int to) => Fonts.Measure(text[from..to], size, bold);
        var start = 0;
        while (start < text.Length)
        {
            // Goes on word by word while the words fit; spaces at the end of a line take no room.
            int end = start, scan = start;
            while (scan < text.Length)
            {
                var word = scan;
                while (word < text.Length && text[word] != ' ') word++;
                if (Wide(start, word) > width) break;
                while (word < text.Length && text[word] == ' ') word++;
                end = scan = word;
            }
            if (end == start)
            {
                // One word wider than the line is cut where it no longer fits.
                end = start + 1;
                while (end < text.Length && Wide(start, end + 1) <= width) end++;
                if (end < text.Length && char.IsLowSurrogate(text[end])) end++;
            }
            var shown = text[start..end].TrimEnd(' ');
            lines.Add(new Line(shown, Fonts.Measure(shown, size, bold)));
            start = end;
        }
    }

    private int Step => descent - ascent + extra;
    public int LineCount => lines.Count;
    public float Height => (lines.Count - 1) * Step + descent - ascent;
    public float Baseline(int line) => line * Step - ascent;
    public float Widest => lines.Max(l => l.Width);

    public void Draw(SKCanvas canvas, float x, float y)
    {
        using var paint = new SKPaint { Color = (uint)color, IsAntialias = true };
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Text.Length == 0) continue;
            var left = align switch { 1 => (width - lines[i].Width) / 2f, 2 => width - lines[i].Width, _ => 0f };
            Fonts.Draw(canvas, lines[i].Text, x + left, y + Baseline(i), size, paint, bold);
        }
    }
}
