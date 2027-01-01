using System.Buffers.Binary;
using System.Text;

namespace Nib;

/// <summary>
/// The page file, the same as on Android, byte for byte. Version 1 (Nib 1.x) had ink only, version 2 added text on the
/// ruled lines, version 3 highlighter, shapes, free text with size and colour, and the text read from the page.
/// Version 4 added tables and more kinds of pen. Version 5 added pictures, headings and links.
/// </summary>
public static class InkCodec
{
    private const int Version = 5;
    private const float Rule = 52f;

    private sealed class Writer
    {
        private readonly MemoryStream stream = new();
        private readonly byte[] b = new byte[8];
        public void Int(int v) { BinaryPrimitives.WriteInt32BigEndian(b, v); stream.Write(b, 0, 4); }
        public void Long(long v) { BinaryPrimitives.WriteInt64BigEndian(b, v); stream.Write(b, 0, 8); }
        public void Float(float v) { BinaryPrimitives.WriteSingleBigEndian(b, v); stream.Write(b, 0, 4); }
        public void Byte(int v) => stream.WriteByte((byte)v);
        public void Bool(bool v) => stream.WriteByte(v ? (byte)1 : (byte)0);
        public void Bytes(byte[] v) { Int(v.Length); stream.Write(v); }
        public void Text(string v) => Bytes(Encoding.UTF8.GetBytes(v));
        public byte[] Done() => stream.ToArray();
    }

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> left = data;
        private ReadOnlySpan<byte> Take(int n)
        {
            if (n < 0 || n > left.Length) throw new InvalidDataException("the page is incomplete");
            var part = left[..n];
            left = left[n..];
            return part;
        }
        public int Int() => BinaryPrimitives.ReadInt32BigEndian(Take(4));
        public long Long() => BinaryPrimitives.ReadInt64BigEndian(Take(8));
        public float Float() => BinaryPrimitives.ReadSingleBigEndian(Take(4));
        public int Byte() => Take(1)[0];
        public bool Bool() => Take(1)[0] != 0;
        public byte[] Bytes() => Take(Int()).ToArray();
        public string Text() => Encoding.UTF8.GetString(Take(Int()));
        /// <summary>How many things follow; a damaged number must not ask for endless memory.</summary>
        public int Count()
        {
            var n = Int();
            if (n < 0 || n > left.Length) throw new InvalidDataException("the page is damaged");
            return n;
        }
    }

    public static byte[] Write(PageContent page)
    {
        var w = new Writer();
        w.Int(Version);
        w.Int(page.Strokes.Count);
        foreach (var s in page.Strokes)
        {
            w.Byte((int)s.Kind);
            w.Int(s.Color);
            w.Float(s.BaseWidth);
            w.Int(s.Points.Length);
            foreach (var p in s.Points) { w.Float(p.X); w.Float(p.Y); w.Float(p.Pressure); w.Long(p.Ms); }
        }
        w.Int(page.Texts.Count);
        foreach (var t in page.Texts)
        {
            w.Text(t.Text);
            w.Float(t.Size);
            w.Int(t.Color);
            w.Float(t.X);
            w.Float(t.Y);
            w.Float(t.Width);
            w.Bool(t.Centered);
        }
        w.Int(page.Tables.Count);
        foreach (var t in page.Tables)
        {
            w.Float(t.X);
            w.Float(t.Y);
            w.Int(t.Columns.Length);
            foreach (var c in t.Columns) w.Float(c);
            w.Int(t.Rows.Length);
            foreach (var r in t.Rows) w.Float(r);
            foreach (var row in t.Cells) foreach (var c in row)
            {
                w.Text(c.Text);
                w.Bool(c.Bold);
                w.Byte(c.Align);
                w.Float(c.Size ?? 0f);
                // Colours are optional: a mark first, then the colour.
                foreach (var color in new[] { c.Color, c.Fill })
                {
                    w.Bool(color != null);
                    if (color != null) w.Int(color.Value);
                }
            }
            w.Int(t.Merges.Length);
            foreach (var m in t.Merges) { w.Int(m.Top); w.Int(m.Left); w.Int(m.Bottom); w.Int(m.Right); }
            w.Int(t.BorderColor);
            w.Float(t.BorderWidth);
            w.Bool(t.Header);
            w.Bool(t.Banded);
            w.Int(t.Accent);
            w.Float(t.TextSize);
        }
        w.Bool(page.ReadText != null);
        if (page.ReadText != null) w.Text(page.ReadText);
        w.Int(page.Pictures.Count);
        foreach (var p in page.Pictures)
        {
            w.Float(p.X); w.Float(p.Y); w.Float(p.Width); w.Float(p.Height);
            w.Bytes(p.Data);
        }
        w.Int(page.Marks.Count);
        foreach (var m in page.Marks)
        {
            w.Bool(m.IsLink);
            w.Text(m.Text);
            w.Float(m.X); w.Float(m.Y); w.Float(m.Width); w.Float(m.Height);
            w.Long(m.PageId);
        }
        return w.Done();
    }

    /// <summary>Unit is the size of one "dp" in page units; only needed to place text from version 2.</summary>
    public static PageContent Read(ReadOnlySpan<byte> data, float unit)
    {
        var r = new Reader(data);
        var version = r.Int();
        if (version is < 1 or > Version) throw new InvalidDataException($"Unknown ink file version {version}");
        var strokes = new InkStroke[r.Count()];
        for (var i = 0; i < strokes.Length; i++)
        {
            var kind = version >= 3 ? (Kind)r.Byte() : Kind.Pen;
            if (!Enum.IsDefined(kind)) throw new InvalidDataException("the page has a kind of stroke this version does not know");
            var color = r.Int();
            var width = r.Float();
            var points = new InkPoint[r.Count()];
            for (var k = 0; k < points.Length; k++) points[k] = new InkPoint(r.Float(), r.Float(), r.Float(), r.Long());
            strokes[i] = new InkStroke(color, width, points, kind);
        }
        TextBlock[] texts = [];
        if (version >= 2)
        {
            texts = new TextBlock[r.Count()];
            for (var i = 0; i < texts.Length; i++)
            {
                if (version == 2)
                {
                    var rule = r.Int();
                    texts[i] = new TextBlock(r.Text(), 25f * unit, unchecked((int)0xFF1C1C1C), 40f * unit, (rule * Rule - 6f) * unit, 920f * unit, false);
                }
                else texts[i] = new TextBlock(r.Text(), r.Float(), r.Int(), r.Float(), r.Float(), r.Float(), r.Bool());
            }
        }
        TableBlock[] tables = [];
        if (version >= 4)
        {
            tables = new TableBlock[r.Count()];
            for (var i = 0; i < tables.Length; i++)
            {
                float x = r.Float(), y = r.Float();
                var columns = new float[r.Count()];
                for (var c = 0; c < columns.Length; c++) columns[c] = r.Float();
                var rows = new float[r.Count()];
                for (var c = 0; c < rows.Length; c++) rows[c] = r.Float();
                var cells = new Cell[rows.Length][];
                for (var a = 0; a < rows.Length; a++)
                {
                    cells[a] = new Cell[columns.Length];
                    for (var c = 0; c < columns.Length; c++)
                    {
                        var text = r.Text();
                        var bold = r.Bool();
                        var align = r.Byte();
                        var size = r.Float();
                        int? color = r.Bool() ? r.Int() : null;
                        int? fill = r.Bool() ? r.Int() : null;
                        cells[a][c] = new Cell(text, bold, align, size > 0f ? size : null, color, fill);
                    }
                }
                var merges = new CellRange[r.Count()];
                for (var m = 0; m < merges.Length; m++) merges[m] = new CellRange(r.Int(), r.Int(), r.Int(), r.Int());
                tables[i] = new TableBlock(x, y, columns, rows, cells, merges, r.Int(), r.Float(), r.Bool(), r.Bool(), r.Int(), r.Float());
            }
        }
        var readText = version >= 3 && r.Bool() ? r.Text() : null;
        if (version < 5) return new PageContent(strokes, texts, tables, readText);
        var pictures = new PictureBlock[r.Count()];
        for (var i = 0; i < pictures.Length; i++)
        {
            float x = r.Float(), y = r.Float(), w = r.Float(), h = r.Float();
            pictures[i] = new PictureBlock(r.Bytes(), x, y, w, h);
        }
        var marks = new MarkBlock[r.Count()];
        for (var i = 0; i < marks.Length; i++)
            marks[i] = new MarkBlock(r.Bool(), r.Text(), r.Float(), r.Float(), r.Float(), r.Float(), r.Long());
        return new PageContent(strokes, texts, tables, readText, pictures, marks);
    }
}
