using SkiaSharp;

namespace Nib;

/// <summary>The printed parts of the ready-made pages. Everything follows the page's size and the ruled lines.</summary>
public sealed class Templates(SKCanvas canvas, float unit, float line, SKColor lineColor, SKColor inkColor) : IDisposable
{
    private readonly SKPaint rule = new() { Color = lineColor, StrokeWidth = 1.2f * unit };
    private readonly SKPaint strong = new() { Color = inkColor, StrokeWidth = 1.6f * unit, Style = SKPaintStyle.Stroke, IsAntialias = true };
    private readonly SKPaint words = new() { Color = inkColor, IsAntialias = true };
    private readonly float margin = 40f * unit;

    public void Dispose() { rule.Dispose(); strong.Dispose(); words.Dispose(); }

    public void Draw(float w, float h, Paper paper)
    {
        switch (paper)
        {
            case Paper.Checklist: Title("Checklist", w); Checks(margin, w - margin, 3, RowsIn(h) - 2); break;
            case Paper.Cornell: Cornell(w, h); break;
            case Paper.Daily: Daily(w, h); break;
            case Paper.Weekly: Weekly(w, h); break;
            case Paper.Timetable: Timetable(w, h); break;
            case Paper.Assignments: Assignments(w, h); break;
            case Paper.Revision: Revision(w, h); break;
        }
    }

    private void Word(string text, float x, float y, float size = 17f, bool bold = false, bool middle = false)
    {
        var s = size * unit;
        Fonts.Draw(canvas, text, middle ? x - Fonts.Measure(text, s, bold) / 2f : x, y, s, words, bold);
    }

    /// <summary>A title on the second line, with a strong line under it.</summary>
    private void Title(string text, float w)
    {
        Word(text, margin, 2 * line - 12f * unit, 26f, true);
        canvas.DrawLine(margin, 2 * line, w - margin, 2 * line, strong);
    }

    private void TickBox(float x, float b) => canvas.DrawRoundRect(new SKRect(x, b - 30f * unit, x + 22f * unit, b - 8f * unit), 4f * unit, 4f * unit, strong);

    private void Checks(float x, float right, int first, int count)
    {
        for (var k = first; k < first + count; k++)
        {
            TickBox(x, k * line);
            canvas.DrawLine(x + 36f * unit, k * line, right, k * line, rule);
        }
    }

    private int RowsIn(float h) => (int)((h - margin / 2) / line);

    private void Cornell(float w, float h)
    {
        // The ruled lines are already there.
        var foot = (RowsIn(h) - 4) * line;
        var cue = w * 0.28f;
        Word("Topic", margin / 2, line - 12f * unit);
        Word("Date", w * 0.74f, line - 12f * unit);
        canvas.DrawLine(0f, 2 * line, w, 2 * line, strong);
        canvas.DrawLine(cue, 2 * line, cue, foot, strong);
        canvas.DrawLine(0f, foot, w, foot, strong);
        Word("Questions", margin / 2, 2 * line + 20f * unit, 15f);
        Word("Notes", cue + margin / 2, 2 * line + 20f * unit, 15f);
        Word("Summary", margin / 2, foot + 20f * unit, 15f);
    }

    private void Daily(float w, float h)
    {
        Title("Daily planner", w);
        Word("Date", w * 0.62f, 2 * line - 12f * unit);
        var middle = w * 0.5f;
        var rows = RowsIn(h);
        // An hour on each line, from 7 in the morning; short pages end earlier.
        for (var k = 3; k <= Math.Min(rows, 17); k++)
        {
            var hour = k + 4;
            Word($"{(hour > 12 ? hour - 12 : hour)} {(hour < 12 ? "am" : "pm")}", margin, k * line - 10f * unit, 15f);
            canvas.DrawLine(margin + 58f * unit, k * line, middle - 16f * unit, k * line, rule);
        }
        var x = middle + 16f * unit;
        Word("Most important", x, 3 * line - 10f * unit, 18f, true);
        Checks(x, w - margin, 4, 3);
        Word("To do", x, 7.7f * line, 18f, true);
        var tasks = Math.Clamp((rows - 8) * 6 / 10, 2, 9);
        Checks(x, w - margin, 9, tasks);
        Word("Notes", x, (9 + tasks + 0.7f) * line - 10f * unit, 18f, true);
        for (var k = 9 + tasks + 1; k <= rows; k++) canvas.DrawLine(x, k * line, w - margin, k * line, rule);
    }

    private void Weekly(float w, float h)
    {
        Title("Weekly planner", w);
        Word("Week of", w * 0.6f, 2 * line - 12f * unit);
        string[] names = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday", "Notes"];
        var columns = w > h ? 4 : 2;
        var down = 8 / columns;
        var top = 2 * line + 16f * unit;
        var gap = 12f * unit;
        var wide = (w - 2 * margin - (columns - 1) * gap) / columns;
        var high = (h - top - margin / 2 - (down - 1) * gap) / down;
        for (var i = 0; i < names.Length; i++)
        {
            var x = margin + i % columns * (wide + gap);
            var y = top + i / columns * (high + gap);
            canvas.DrawRoundRect(new SKRect(x, y, x + wide, y + high), 8f * unit, 8f * unit, strong);
            Word(names[i], x + 12f * unit, y + 26f * unit, 18f, true);
            for (var at = y + 78f * unit; at < y + high - 8f * unit; at += 44f * unit) canvas.DrawLine(x + 12f * unit, at, x + wide - 12f * unit, at, rule);
        }
    }

    /// <summary>A grid with headings above it. Shares are the widths of the columns. Gives the foot of each row and the edges of the columns.</summary>
    private (List<float> Rows, float[] Edges) Grid(float w, float h, string[] headings, float[] shares, float rowHeight)
    {
        var top = 2 * line + 16f * unit;
        var whole = w - 2 * margin;
        var x = new float[shares.Length + 1];
        x[0] = margin;
        for (var i = 0; i < shares.Length; i++) x[i + 1] = x[i] + shares[i] / shares.Sum() * whole;
        var rows = (int)((h - margin / 2 - top - 40f * unit) / rowHeight);
        var head = top + 40f * unit;
        var bottom = head + rows * rowHeight;
        rule.Color = rule.Color.WithAlpha(90);
        canvas.DrawRect(new SKRect(margin, top, w - margin, head), rule);
        rule.Color = rule.Color.WithAlpha(255);
        for (var i = 0; i < headings.Length; i++) Word(headings[i], (x[i] + x[i + 1]) / 2f, top + 27f * unit, 17f, true, true);
        for (var r = 0; r <= rows; r++) canvas.DrawLine(margin, head + r * rowHeight, w - margin, head + r * rowHeight, r == 0 ? strong : rule);
        foreach (var v in x) canvas.DrawLine(v, top, v, bottom, strong);
        canvas.DrawLine(margin, top, w - margin, top, strong);
        canvas.DrawLine(margin, bottom, w - margin, bottom, strong);
        return ([.. Enumerable.Range(1, Math.Max(0, rows)).Select(r => head + r * rowHeight)], x);
    }

    private void Timetable(float w, float h)
    {
        Title("Class timetable", w);
        var room = h - margin / 2 - 2 * line - 56f * unit;
        Grid(w, h, ["Time", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"], [0.8f, 1f, 1f, 1f, 1f, 1f, 1f], Math.Max(line, room / (w > h ? 8 : 10) - 0.01f));
    }

    private void Assignments(float w, float h)
    {
        Title("Assignments and exams", w);
        var (done, _) = Grid(w, h, ["Subject", "Task or exam", "Date", "Done"], [1.1f, 2.4f, 0.8f, 0.45f], line);
        var x = w - margin - 0.45f / 4.75f * (w - 2 * margin) / 2f - 11f * unit;
        foreach (var b in done) TickBox(x, b - 7f * unit);
    }

    private void Revision(float w, float h)
    {
        Title("Revision planner", w);
        Word("Exam date", w * 0.62f, 2 * line - 12f * unit);
        var (rows, x) = Grid(w, h, ["Topic", "1st", "2nd", "3rd", "How sure am I?"], [2.2f, 0.55f, 0.55f, 0.55f, 1.4f], line);
        foreach (var b in rows)
        {
            for (var c = 1; c <= 3; c++) TickBox((x[c] + x[c + 1]) / 2f - 11f * unit, b - 7f * unit);
            // Colour in the circles as the topic gets easier.
            for (var k = 0; k <= 4; k++) canvas.DrawCircle(x[4] + (k + 0.75f) / 5.5f * (x[5] - x[4]), b - line / 2f, 9f * unit, strong);
        }
    }
}
