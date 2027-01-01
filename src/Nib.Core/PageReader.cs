namespace Nib;

/// <summary>Puts handwriting, typed text and tables of a page together as text, in the order they appear.</summary>
public sealed class PageReader(HandwritingRecognizer recognizer, PageRenderer renderer)
{
    public async Task<(string Text, double Ms)?> Read(PageContent content, Paper paper)
    {
        var spacing = renderer.LineSpacing;
        // Writing in a table is read cell by cell; the rest of the page line by line.
        var cells = new List<(TableBlock Table, int Row, int Column, List<InkStroke[]> Lines)>();
        var inTables = new HashSet<InkStroke>();
        foreach (var table in content.Tables)
        {
            var look = renderer.LookOf(table);
            var mine = new Dictionary<(int, int), List<InkStroke>>();
            foreach (var s in content.Strokes)
            {
                if (s.Points.Length == 0 || s.Kind.IsShape() || inTables.Contains(s) || look.CellAt(s.Box.CenterX, s.Box.CenterY) is not { } at) continue;
                inTables.Add(s);
                if (!mine.TryGetValue(at, out var list)) mine[at] = list = [];
                if (s.Kind.IsPen()) list.Add(s);
            }
            foreach (var ((r, c), ink) in mine) if (ink.Count > 0) cells.Add((table, r, c, LineSplitter.ByPosition(ink, spacing / 5f)));
        }
        var strokes = content.Strokes.Where(s => s.Kind.IsPen() && !inTables.Contains(s)).ToList();
        var rows = paper.HasRules() ? LineSplitter.ByRules(strokes, spacing) : LineSplitter.ByPosition(strokes, spacing / 5f);
        // Boxes ticked on a planner, or notes side by side on the endless page, are not one line.
        var lines = renderer.Endless || paper.IsTemplate() ? LineSplitter.Apart(rows, spacing * 3f) : rows;
        if (await recognizer.Read([.. lines, .. cells.SelectMany(c => c.Lines)], spacing, renderer.PageWidth) is not { } read) return null;

        var found = read.Lines.ToDictionary(l => l.Strokes, l => l.Text);
        var parts = read.Lines.Where(l => !inTables.Contains(l.Strokes[0])).Select(l => (l.Y, l.Text)).ToList();
        parts.AddRange(content.Texts.Select(t => (t.Centered ? t.Y : t.Y - 0.2f * spacing, t.Text)));
        foreach (var table in content.Tables)
        {
            var written = cells.Where(c => c.Table == table)
                .ToDictionary(c => (c.Row, c.Column), c => string.Join(" ", c.Lines.Select(l => found.GetValueOrDefault(l)).Where(t => !string.IsNullOrEmpty(t))));
            parts.Add((table.Y, string.Join("\n", table.Lines(written))));
        }
        return (string.Join("\n", parts.OrderBy(p => p.Item1).Select(p => p.Item2)), read.Ms);
    }
}
