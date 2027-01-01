using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Nib;

/// <summary>What all pages of a notebook share.</summary>
public sealed record PageLook(PaperSize Size, bool Sideways, int Color);

/// <summary>Draws pages the same way on the screen, in exports and in previews. Unit is one "dp" in page units. Safe to use from several threads at once.</summary>
public sealed class PageRenderer
{
    private const uint MarkColor = 0xFF2F5D62;
    private const int White = -1;

    public float Unit { get; }
    public float LineSpacing { get; }
    /// <summary>Size of a page. Pages can still grow longer than this.</summary>
    public float PageWidth { get; }
    public float PageHeight { get; }
    /// <summary>The notebook's paper colour.</summary>
    public int PaperColor { get; }
    /// <summary>One very large sheet without edges in sight.</summary>
    public bool Endless { get; }

    public PageRenderer(float unit, PageLook? look = null)
    {
        look ??= new PageLook(PaperSize.A4, false, White);
        Unit = unit;
        LineSpacing = 52f * unit;
        Endless = look.Size == PaperSize.Endless;
        (PageWidth, PageHeight) = look.Size.Dimensions(look.Sideways, unit);
        PaperColor = look.Color;
    }

    // What has been worked out is kept as long as the text or table itself.
    private readonly ConditionalWeakTable<TypedText, TextLayout> layouts = [];
    private readonly ConditionalWeakTable<TableBlock, TableLook> tableLooks = [];

    // ---- Text ----

    public TextLayout LayoutOf(TypedText b) => layouts.GetValue(b, block =>
    {
        var height = TextLayout.FontHeight(block.Size);
        // Flowing text keeps to the ruled lines; big letters take two or more lines each.
        var step = block.Centered ? height * 1.05f : MathF.Ceiling(height * 0.85f / LineSpacing) * LineSpacing;
        return new TextLayout(block.Text, block.Size, block.Color, block.Width, block.Centered ? 1 : 0, step - height);
    });

    private float TopOf(TypedText b)
    {
        var layout = LayoutOf(b);
        return b.Centered ? b.Y - layout.Height / 2f : b.Y - layout.Baseline(0);
    }

    public Box BoxOf(TypedText b)
    {
        var layout = LayoutOf(b);
        var top = TopOf(b);
        var wide = layout.Widest;
        var left = b.Centered ? b.X + (b.Width - wide) / 2f : b.X;
        return new Box(left, top, left + wide, top + layout.Height);
    }

    // ---- Tables ----

    /// <summary>Where a table's lines are, and its cells' texts ready to draw.</summary>
    public sealed class TableLook
    {
        private readonly TableBlock table;
        private readonly float pad;
        private readonly List<(CellRange At, TextLayout Layout)> texts = [];
        /// <summary>Left edges of the columns and top edges of the rows, plus the far edge of the last one.</summary>
        public float[] X { get; }
        public float[] Y { get; }
        public Box Box { get; }

        public TableLook(TableBlock table, float unit)
        {
            this.table = table;
            pad = 7f * unit;
            X = Edges(table.X, table.Columns);
            var heights = (float[])table.Rows.Clone();
            for (var r = 0; r < table.Rows.Length; r++) for (var c = 0; c < table.Columns.Length; c++)
            {
                var block = table.BlockOf(r, c);
                if (block.Top != r || block.Left != c) continue;
                var text = table.Shown(r, c);
                if (text.Length == 0) continue;
                var cell = table.Cells[r][c];
                var heading = table.Header && r == 0;
                var color = cell.Color ?? (heading ? ReadableOn(cell.Fill ?? table.Accent) : unchecked((int)0xFF1C1C1C));
                var layout = new TextLayout(text, cell.Size ?? table.TextSize, color, X[block.Right + 1] - X[c] - 2 * pad, Math.Clamp(cell.Align, 0, 2), 0f, cell.Bold || heading);
                texts.Add((block, layout));
                // The last row of the block makes room for text that does not fit.
                var room = 0f;
                for (var k = block.Top; k <= block.Bottom; k++) room += heights[k];
                var needed = layout.Height + 2 * pad;
                if (needed > room) heights[block.Bottom] += needed - room;
            }
            Y = Edges(table.Y, heights);
            Box = new Box(table.X, table.Y, X[^1], Y[^1]);
        }

        private static float[] Edges(float from, float[] sizes)
        {
            var at = new float[sizes.Length + 1];
            at[0] = from;
            for (var i = 0; i < sizes.Length; i++) at[i + 1] = at[i] + sizes[i];
            return at;
        }

        private SKRect RectOf(CellRange r) => new(X[r.Left], Y[r.Top], X[r.Right + 1], Y[r.Bottom + 1]);

        public (int Row, int Column)? CellAt(float px, float py)
        {
            if (!Box.Contains(px, py)) return null;
            var c = Math.Clamp(Array.FindLastIndex(X, v => v <= px), 0, table.Columns.Length - 1);
            var r = Math.Clamp(Array.FindLastIndex(Y, v => v <= py), 0, table.Rows.Length - 1);
            var b = table.BlockOf(r, c);
            return (b.Top, b.Left);
        }

        public void Draw(SKCanvas canvas)
        {
            using var fill = new SKPaint();
            for (var r = 0; r < table.Rows.Length; r++) for (var c = 0; c < table.Columns.Length; c++)
            {
                var block = table.BlockOf(r, c);
                if (block.Top != r || block.Left != c) continue;
                var color = table.Cells[r][c].Fill ??
                    (table.Header && r == 0 ? table.Accent : table.Banded && (r - (table.Header ? 1 : 0)) % 2 == 1 ? Mix(White, table.Accent, 0.13f) : null);
                if (color == null) continue;
                fill.Color = (uint)color.Value;
                canvas.DrawRect(RectOf(block), fill);
            }
            foreach (var (at, layout) in texts)
            {
                var b = RectOf(at);
                canvas.Save();
                canvas.ClipRect(b);
                layout.Draw(canvas, b.Left + pad, b.Top + (b.Height - layout.Height) / 2f);
                canvas.Restore();
            }
            if (table.BorderWidth <= 0f) return;
            using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = (uint)table.BorderColor, StrokeWidth = table.BorderWidth };
            // Inner lines stop at merged cells.
            for (var r = 0; r <= table.Rows.Length; r++) for (var c = 0; c < table.Columns.Length; c++)
                if (!table.Merges.Any(m => r > m.Top && r <= m.Bottom && c >= m.Left && c <= m.Right)) canvas.DrawLine(X[c], Y[r], X[c + 1], Y[r], border);
            for (var c = 0; c <= table.Columns.Length; c++) for (var r = 0; r < table.Rows.Length; r++)
                if (!table.Merges.Any(m => c > m.Left && c <= m.Right && r >= m.Top && r <= m.Bottom)) canvas.DrawLine(X[c], Y[r], X[c], Y[r + 1], border);
        }
    }

    public TableLook LookOf(TableBlock table) => tableLooks.GetValue(table, t => new TableLook(t, Unit));

    // ---- Whole pages ----

    /// <param name="paper">Null for a PDF page.</param>
    /// <param name="area">The part that can be seen, so that the rest of a very large page costs nothing.</param>
    public void DrawPaper(SKCanvas canvas, float width, float height, Paper? paper, Box? area = null)
    {
        using var fill = new SKPaint { Color = paper == null ? SKColors.White : (uint)PaperColor };
        var seen = new Box(Math.Max(0f, area?.Left ?? 0f), Math.Max(0f, area?.Top ?? 0f), Math.Min(width, area?.Right ?? width), Math.Min(height, area?.Bottom ?? height));
        if (seen.Width <= 0 || seen.Height <= 0) return;
        canvas.DrawRect(new SKRect(seen.Left, seen.Top, seen.Right, seen.Bottom), fill);
        if (paper is null or Paper.Plain) return;
        // Lines are a darker shade of the paper.
        var line = PaperColor == White ? unchecked((int)0xFFD5DEE3) : Mix(PaperColor, 0xFF1E3F42, 0.18f);
        using var rule = new SKPaint { Color = (uint)line, StrokeWidth = Unit, IsAntialias = true };
        switch (paper)
        {
            case Paper.Ruled or Paper.Cornell: Rules(canvas, rule, seen, LineSpacing, false); break;
            case Paper.Grid: Rules(canvas, rule, seen, LineSpacing / 2f, true); break;
            case Paper.Dotted: Dots(canvas, rule, seen, LineSpacing / 2f); break;
            case Paper.Graph:
                // True millimetres: every fifth and tenth line is stronger.
                var mm = 1000f / 210f * Unit;
                var strong = PaperColor == White ? unchecked((int)0xFF8DB7A6) : Mix(PaperColor, 0xFF1E5F4C, 0.5f);
                foreach (var (step, share, thick) in new[] { (1, 0.35f, 0.5f), (5, 0.6f, 0.7f), (10, 1f, 1.1f) })
                {
                    if ((area?.Width ?? width) / (mm * step) > 700) continue;
                    rule.Color = (uint)Mix(PaperColor, (uint)strong, share);
                    rule.StrokeWidth = thick * Unit;
                    Rules(canvas, rule, seen, mm * step, true);
                }
                break;
        }
        if (!paper.Value.IsTemplate()) return;
        using var template = new Templates(canvas, Unit, LineSpacing, (uint)line, (uint)Mix(PaperColor, 0xFF1E3F42, 0.75f));
        template.Draw(width, height, paper.Value);
    }

    private void Rules(SKCanvas canvas, SKPaint paint, Box seen, float spacing, bool down)
    {
        var step = Thinned(spacing);
        for (var k = Math.Max(1, (int)MathF.Ceiling(seen.Top / step)); k * step < seen.Bottom; k++) canvas.DrawLine(seen.Left, k * step, seen.Right, k * step, paint);
        if (down) for (var k = Math.Max(1, (int)MathF.Ceiling(seen.Left / step)); k * step < seen.Right; k++) canvas.DrawLine(k * step, seen.Top, k * step, seen.Bottom, paint);
    }

    /// <summary>Page units across the screen; zoomed far out on the endless page, lines would run together.</summary>
    public float ScreenSpan { get; set; }
    private float Thinned(float spacing)
    {
        var step = spacing;
        while (Endless && ScreenSpan / step > 900) step *= 2;
        return step;
    }

    private void Dots(SKCanvas canvas, SKPaint paint, Box seen, float spacing)
    {
        var step = spacing;
        while (Endless && ScreenSpan / step > 130) step *= 2;
        paint.Color = (uint)Mix(PaperColor, 0xFF1E3F42, 0.32f);
        paint.IsAntialias = true;
        var r = 1.2f * Unit * step / spacing;
        for (var y = Math.Max(1, (int)MathF.Floor(seen.Top / step)); y <= (int)(seen.Bottom / step) + 1; y++)
            for (var x = Math.Max(1, (int)MathF.Floor(seen.Left / step)); x <= (int)(seen.Right / step) + 1; x++) canvas.DrawCircle(x * step, y * step, r, paint);
    }

    private void DrawMark(SKCanvas canvas, MarkBlock m)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = MarkColor };
        var at = new SKRect(m.X, m.Y, m.X + m.Width, m.Y + m.Height);
        if (!m.IsLink)
        {
            if (m.Text.Length == 0) return; // "not a heading"
            paint.Color = paint.Color.WithAlpha(26);
            canvas.DrawRect(at, paint);
            paint.Color = MarkColor;
            canvas.DrawRect(new SKRect(m.X - 5f * Unit, m.Y, m.X, m.Y + m.Height), paint);
            return;
        }
        var round = m.Height / 2f;
        paint.Color = 0xFFE3EFF0;
        canvas.DrawRoundRect(at, round, round, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 1.4f * Unit;
        paint.Color = MarkColor;
        canvas.DrawRoundRect(at, round, round, paint);
        // A small arrow, then the name.
        float a = m.X + 15f * Unit, b = m.Y + m.Height / 2f, e = 5.5f * Unit;
        canvas.DrawLine(a, b + e, a + 2 * e, b - e, paint);
        canvas.DrawLine(a + 2 * e, b - e, a + 0.7f * e, b - e, paint);
        canvas.DrawLine(a + 2 * e, b - e, a + 2 * e, b + 0.3f * e, paint);
        paint.Style = SKPaintStyle.Fill;
        var room = m.Width - 48f * Unit;
        var size = 20f * Unit;
        var name = m.Text;
        if (Fonts.Measure(name, size) > room)
        {
            while (name.Length > 0 && Fonts.Measure(name + "…", size) > room) name = name[..^1];
            name += "…";
        }
        Fonts.Draw(canvas, name, m.X + 36f * Unit, b + 7f * Unit, size, paint);
    }

    /// <summary>Pictures, headings, text, tables and links, which lie under the ink. Only what touches area is drawn.</summary>
    public void DrawBlocks(SKCanvas canvas, PageContent content, Box? area = null)
    {
        bool Seen(Box b) => area == null || b.Grow(8f * Unit).Touches(area);
        foreach (var p in content.Pictures)
        {
            if (!Seen(p.Box) || Pictures.Of(p) is not { } picture) continue;
            canvas.DrawImage(picture, new SKRect(p.X, p.Y, p.X + p.Width, p.Y + p.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        foreach (var m in content.Marks) if (Seen(m.Box)) DrawMark(canvas, m);
        foreach (var t in content.Tables) if (Seen(LookOf(t).Box)) LookOf(t).Draw(canvas);
        foreach (var t in content.Texts) if (Seen(BoxOf(t))) LayoutOf(t).Draw(canvas, t.X, TopOf(t));
    }

    /// <summary>Highlighting goes under the ink, revision tape on top. Only what touches area is drawn.</summary>
    public static void DrawInk(SKCanvas canvas, StrokeRenderer ink, IReadOnlyList<InkStroke> strokes, Box? area = null, IReadOnlySet<InkStroke>? open = null)
    {
        for (var layer = 0; layer <= 2; layer++) foreach (var s in strokes)
        {
            var mine = s.Kind switch { Kind.Highlighter => 0, Kind.Tape => 2, _ => 1 };
            if (mine != layer || s.Points.Length == 0 || (area != null && !s.DrawnBox.Touches(area))) continue;
            ink.DrawStroke(canvas, s, open?.Contains(s) == true);
        }
    }

    /// <summary>What is on the page, all together; null for an empty page.</summary>
    public Box? UsedBox(PageContent content)
    {
        var boxes = content.Strokes.Where(s => s.Points.Length > 0).Select(s => s.DrawnBox).Concat(content.Texts.Select(BoxOf))
            .Concat(content.Tables.Select(t => LookOf(t).Box)).Concat(content.Pictures.Select(p => p.Box)).Concat(content.Marks.Select(m => m.Box)).ToList();
        return boxes.Count == 0 ? null : boxes.Aggregate((a, b) => a.Union(b));
    }

    /// <summary>The part of a page to print or show in small: all of it, or what is used of an endless page.</summary>
    public Box PrintedArea(PageContent content)
    {
        if (!Endless) { var (w, h) = SizeOf(content); return new Box(0f, 0f, w, h); }
        return (UsedBox(content) ?? new Box(PageWidth / 2f, PageHeight / 2f, PageWidth / 2f + 1000f * Unit, PageHeight / 2f + 700f * Unit)).Grow(40f * Unit);
    }

    /// <summary>The page's size, which grows if something reaches past the normal edges.</summary>
    public (float Width, float Height) SizeOf(PageContent content)
    {
        if (Endless) return (PageWidth, PageHeight);
        float right = 0f, low = 0f;
        void See(Box b, bool wide) { if (wide) right = Math.Max(right, b.Right); low = Math.Max(low, b.Bottom); }
        foreach (var s in content.Strokes) if (s.Points.Length > 0) See(s.Box, true);
        foreach (var t in content.Texts) See(BoxOf(t), false);
        foreach (var t in content.Tables) See(LookOf(t).Box, true);
        foreach (var p in content.Pictures) See(p.Box, true);
        foreach (var m in content.Marks) See(m.Box, false);
        return (Math.Max(PageWidth, right > PageWidth ? right + 20f * Unit : 0f), Math.Max(PageHeight, low > PageHeight - LineSpacing ? low + LineSpacing : 0f));
    }

    public static int Mix(int a, uint b, float share) => Mix(a, unchecked((int)b), share);
    public static int Mix(int a, int b, float share)
    {
        int Part(int shift) { int x = a >> shift & 255, y = b >> shift & 255; return (int)(x + (y - x) * share) << shift; }
        return unchecked((int)0xFF000000) | Part(16) | Part(8) | Part(0);
    }

    public static int ReadableOn(int fill)
    {
        static double Linear(int v) { var c = v / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var light = 0.2126 * Linear(fill >> 16 & 255) + 0.7152 * Linear(fill >> 8 & 255) + 0.0722 * Linear(fill & 255);
        return light < 0.4 ? White : unchecked((int)0xFF1C1C1C);
    }
}

/// <summary>Pictures on pages, unpacked for drawing. They are forgotten together with the page.</summary>
public static class Pictures
{
    private static readonly ConditionalWeakTable<byte[], SKImage> open = [];

    public static SKImage? Of(PictureBlock p)
    {
        if (open.TryGetValue(p.Data, out var known)) return known;
        using var bitmap = SKBitmap.Decode(p.Data);
        if (bitmap == null) return null;
        var image = SKImage.FromBitmap(bitmap);
        open.AddOrUpdate(p.Data, image);
        return image;
    }
}
