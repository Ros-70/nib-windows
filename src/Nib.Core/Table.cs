using System.Globalization;

namespace Nib;

/// <summary>One cell. A null size or colour follows the table's own style. Align: 0 left, 1 middle, 2 right.</summary>
public sealed record Cell(string Text = "", bool Bold = false, int Align = 0, float? Size = null, int? Color = null, int? Fill = null);

/// <summary>A block of cells, both ends included.</summary>
public readonly record struct CellRange(int Top, int Left, int Bottom, int Right)
{
    public bool Contains(int row, int column) => row >= Top && row <= Bottom && column >= Left && column <= Right;
}

/// <summary>A table. Never changed: every action gives a new table. Rows holds the smallest height of each row; a row grows when its text needs more room.</summary>
public sealed class TableBlock(
    float x, float y, float[] columns, float[] rows, Cell[][] cells, CellRange[] merges,
    int borderColor, float borderWidth, bool header, bool banded, int accent, float textSize)
{
    public float X => x;
    public float Y => y;
    public float[] Columns => columns;
    public float[] Rows => rows;
    public Cell[][] Cells => cells;
    public CellRange[] Merges => merges;
    public int BorderColor => borderColor;
    public float BorderWidth => borderWidth;
    public bool Header => header;
    public bool Banded => banded;
    public int Accent => accent;
    public float TextSize => textSize;

    /// <summary>The merged block a cell belongs to, or the cell alone.</summary>
    public CellRange BlockOf(int r, int c)
    {
        foreach (var m in merges) if (m.Contains(r, c)) return m;
        return new CellRange(r, c, r, c);
    }

    private static double? Number(string text)
    {
        var t = new string([.. text.Where(c => !", ₹$€£%".Contains(c) && !char.IsWhiteSpace(c))]);
        if (t.EndsWith("/-")) t = t[..^2];
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    /// <summary>What a cell shows. "=SUM" and "=AVG" work out the column above and stay up to date.</summary>
    public string Shown(int r, int c)
    {
        var text = cells[r][c].Text;
        var formula = text.Trim().ToUpperInvariant();
        if (formula != "=SUM" && formula != "=AVG") return text;
        var above = Enumerable.Range(0, r).Select(i => cells[i][c].Text).ToList();
        var numbers = above.Select(Number).OfType<double>().ToList();
        if (numbers.Count == 0) return "0";
        return Format(formula == "=SUM" ? numbers.Sum() : numbers.Average(), above.Any(t => t.Contains(',') && Number(t) != null));
    }

    /// <summary>Up to two decimals, with Indian commas (1,20,000) when the numbers above have commas.</summary>
    private static string Format(double value, bool commas)
    {
        var cents = (long)Math.Floor(Math.Abs(value) * 100 + 0.5);
        var whole = (cents / 100).ToString(CultureInfo.InvariantCulture);
        var part = cents % 100;
        if (commas && whole.Length > 3)
        {
            var front = whole[..^3];
            var groups = new List<string>();
            for (var end = front.Length; end > 0; end -= 2) groups.Insert(0, front[Math.Max(0, end - 2)..end]);
            whole = string.Join(",", groups) + "," + whole[^3..];
        }
        var decimals = part == 0 ? "" : part % 10 == 0 ? $".{part / 10}" : $".{part:00}";
        return (value < 0 && cents > 0 ? "-" : "") + whole + decimals;
    }

    /// <summary>One line per row, cells separated by tabs: for the text panel, for search and for Excel. Written is handwriting in the cells.</summary>
    public IEnumerable<string> Lines(IReadOnlyDictionary<(int, int), string>? written = null) => Enumerable.Range(0, rows.Length).Select(r =>
        string.Join("\t", Enumerable.Range(0, columns.Length).Select(c =>
            string.Join(" ", new[] { Shown(r, c), written?.GetValueOrDefault((r, c)) ?? "" }.Where(t => !string.IsNullOrWhiteSpace(t))).Replace('\n', ' ').Replace('\t', ' '))));
}
