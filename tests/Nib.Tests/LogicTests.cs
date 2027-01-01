using System.Buffers.Binary;
using Nib;
using Xunit;
using static Nib.Kind;

namespace Nib.Tests;

/// <summary>The same cases as the Android tests InkLogicTest, EraserTest, WritingTest, TableTest and GuideTest.</summary>
public class LogicTests
{
    private static InkStroke Stroke(float top, float bottom) => new(-1, 2f, [new(1f, top, .5f, 10), new(2f, bottom, .7f, 20)]);
    private static InkStroke Shape(Kind kind, float l, float t, float r, float b) => new(5, 3f, [new(l, t, .5f, 0), new(r, b, .5f, 1)], kind);

    [Fact] public void StrokesGoToTheRuleTheySitOn()
    {
        InkStroke word = Stroke(70, 100), tail = Stroke(90, 125), iDot = Stroke(50, 52), next = Stroke(165, 200);
        Assert.Equal([[word, tail, iDot], [next]], LineSplitter.ByRules([word, next, tail, iDot], 100f));
    }

    [Fact] public void AHighTopBarStaysWithItsLetter()
    {
        InkStroke above = Stroke(70, 100), stem = Stroke(128, 195), bar = Stroke(128, 128);
        Assert.Equal([[above], [stem, bar]], LineSplitter.ByRules([above, stem, bar], 100f));
    }

    [Fact] public void PlainPaperLinesAreFoundByPosition()
    {
        InkStroke[] first = [Stroke(110, 150), Stroke(110, 110), Stroke(130, 130), Stroke(150, 150), Stroke(113, 152)];
        InkStroke[] second = [Stroke(178, 217), Stroke(181, 220), Stroke(178, 178)];
        Assert.Equal([first, second], LineSplitter.ByPosition([.. first, .. second], 10f));
    }

    [Fact] public void SavedPageReadsBackTheSame()
    {
        var label = new TypedText("₹25 – done", 40f, 7, 1f, 2f, 3f, true);
        var back = InkCodec.Read(InkCodec.Write(new PageContent([Stroke(1, 2), Shape(Arrow, 1, 2, 3, 4)], [label], [], "read")), 2f);
        Assert.Equal([Kind.Pen, Arrow], back.Strokes.Select(s => s.Kind));
        Assert.Equal(4f, back.Strokes[1].Points[1].Y);
        Assert.Equal(20L, back.Strokes[0].Points[1].Ms);
        var text = Assert.Single(back.Texts);
        Assert.Equal(("₹25 – done", 40f, true), (text.Text, text.Size, text.Centered));
        Assert.Equal("read", back.ReadText);
    }

    private static byte[] Old(int version)
    {
        var m = new MemoryStream();
        void Int(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); m.Write(b); }
        void Float(float v) { var b = new byte[4]; BinaryPrimitives.WriteSingleBigEndian(b, v); m.Write(b); }
        Int(version); Int(1); Int(-1); Float(2f); Int(1); Float(5f); Float(6f); Float(.5f); Int(0); Int(7);
        if (version == 2) { Int(1); Int(3); Int(2); m.Write("hi"u8); }
        return m.ToArray();
    }

    [Fact] public void PagesFromNib1AndNib2StillOpen()
    {
        var one = InkCodec.Read(Old(1), 2f);
        Assert.Equal((6f, 7L, 0), (one.Strokes[0].Points[0].Y, one.Strokes[0].Points[0].Ms, one.Texts.Count));
        var two = Assert.Single(InkCodec.Read(Old(2), 2f).Texts);
        Assert.Equal(("hi", (3 * 52f - 6f) * 2f), (two.Text, two.Y));
    }

    [Fact] public void PicturesHeadingsLinksAndTablesAreSaved()
    {
        var table = new TableBlock(1, 2, [30, 40], [50, 60], [[new("a", true, 1, 9f, 5, null), new("b")], [new("c"), new("", Fill: 7)]], [new(0, 0, 0, 1)], 1, 2f, true, false, 3, 4f);
        var page = new PageContent([], [], [table], null, [new([1, 2, 3], 4, 5, 6, 7)], [new(false, "Head", 1, 2, 3, 4), new(true, "There", 5, 6, 7, 8, 99)]);
        var bytes = InkCodec.Write(page);
        var back = InkCodec.Read(bytes, 2f);
        Assert.Equal(new byte[] { 1, 2, 3 }, back.Pictures[0].Data);
        Assert.Equal(("There", true, 99L), (back.Marks[1].Text, back.Marks[1].IsLink, back.Marks[1].PageId));
        Assert.Equal(table.Cells.SelectMany(c => c), back.Tables[0].Cells.SelectMany(c => c));
        Assert.Equal(table.Merges, back.Tables[0].Merges);
        Assert.Equal(bytes, InkCodec.Write(back));
    }

    [Fact] public void ADamagedPageIsRefused()
    {
        var bytes = InkCodec.Write(new PageContent([Stroke(1, 2)], []));
        Assert.Throws<InvalidDataException>(() => InkCodec.Read(bytes.AsSpan(0, 20), 2f));
        bytes[4] = 0x7F; // claims to hold two thousand million strokes
        Assert.Throws<InvalidDataException>(() => InkCodec.Read(bytes, 2f));
    }

    [Fact] public void ConnectorsAttachAndShapesAreFoundByTheirOutline()
    {
        var box = Shape(Rectangle, 0, 0, 100, 60);
        Assert.Equal((100f, 30f), ShapeFinder.Attach(108, 25, [box, Shape(Ellipse, 300, 0, 400, 60)], 20f));
        Assert.Equal(0f, box.Distance(50, 0), .01f);
        Assert.Equal(30f, box.Distance(50, 30), .01f);
    }

    [Fact] public void AnA4PageIsStillTheFirstSize()
    {
        Assert.Equal((2000f, 2828f), PaperSize.A4.Dimensions(false, 2f));
        Assert.Equal((2828f, 2000f), PaperSize.A4.Dimensions(true, 2f));
        Assert.Equal(40000f, PaperSize.Endless.Dimensions(false, 1f).Width, 1f);
    }

    [Fact] public void SumsUseIndianCommasWhenTheNumbersDo()
    {
        static string Sum(params string[] above) => new TableBlock(0, 0, [10], [.. above.Select(_ => 10f), 10f], [.. above.Select(t => new[] { new Cell(t) }), [new("=SUM")]], [], 0, 1, false, false, 0, 1).Shown(above.Length, 0);
        Assert.Equal("1,20,000", Sum("1,00,000", "20000"));
        Assert.Equal("12,34,567.5", Sum("12,34,567", "0.50"));
        Assert.Equal("150", Sum("₹100/-", "50", "total"));
        Assert.Equal("0", Sum("none"));
    }

    // ---- The eraser ----

    private static InkStroke Line(Kind kind, params float[] x) => new(7, 2f, [.. x.Select((v, i) => new InkPoint(v, 50f, .4f, 1000 + i * 10))], kind);
    private static List<InkStroke>? Cut(InkStroke s, float ax, float ay, float? bx = null, float? by = null) => Eraser.Cut(s, ax, ay, bx ?? ax, by ?? ay, 9f, 2f);

    [Fact] public void OnlyThePartUnderTheCircleGoes()
    {
        // Also when the pen moved fast and left few points.
        foreach (var s in new[] { Line(Kind.Pen, 0, 200), Line(Kind.Pen, [.. Enumerable.Range(0, 101).Select(i => i * 2f)]) })
        {
            var parts = Cut(s, 100, 50)!;
            Assert.Equal(2, parts.Count);
            Assert.Equal(0f, parts[0].Points[0].X);
            Assert.Equal(90f, parts[0].Points[^1].X, .2f);
            Assert.Equal(110f, parts[1].Points[0].X, .2f);
            Assert.Equal(200f, parts[1].Points[^1].X);
            Assert.Equal(7, parts[0].Color);
            Assert.InRange(parts[1].Points[0].Ms, s.Points[0].Ms, s.Points[^1].Ms);
        }
    }

    [Fact] public void AMissChangesNothingAndTheEndCanGo()
    {
        Assert.Null(Cut(Line(Kind.Pen, 0, 200), 100, 61));
        Assert.Null(Cut(Line(Kind.Pen, 0, 200), 212, 50));
        Assert.Equal(190f, Assert.Single(Cut(Line(Kind.Pen, 0, 200), 200, 50)!).Points[^1].X, .2f);
        Assert.Empty(Cut(Line(Kind.Pen, 100), 104, 50)!);
        Assert.Empty(Cut(Line(Kind.Pen, 95, 100, 105), 100, 50)!);
        // What is left is shorter than anyone could see.
        Assert.Empty(Cut(Line(Kind.Pen, 89, 111), 100, 50)!);
    }

    [Fact] public void AQuickSweepLeavesNoGaps()
    {
        Assert.Equal([0f, 160f], Cut(Line(Kind.Pen, 0, 200), 50, 50, 150, 50)!.Select(s => MathF.Round(s.Points[0].X)));
        // Across a round letter: two arcs stay.
        var o = new InkStroke(1, 2f, [.. Enumerable.Range(0, 41).Select(i => new InkPoint(100 + 30 * MathF.Cos(i / 40f * 6.2832f), 50 + 30 * MathF.Sin(i / 40f * 6.2832f), .4f, i))]);
        var arcs = Cut(o, 100, 0, 100, 100)!;
        Assert.Equal(3, arcs.Count); // the right one is split where the pen began
        Assert.All(arcs.SelectMany(a => a.Points), p => Assert.True(Math.Abs(p.X - 100f) > 9.8f));
    }

    [Fact] public void StraightLinesAndShapes()
    {
        Assert.All(Cut(Line(Kind.Line, 0, 200), 100, 50)!, s => Assert.True(s.Kind == Kind.Line && s.Points.Length == 2));
        Assert.False(Eraser.CanCut(Line(Rectangle, 0, 200)) || Eraser.CanCut(Line(Tape, 0, 200)));
    }

    // ---- Arrows, neat shapes and getting written lines ready to read ----

    private long clock;
    /// <summary>A slightly shaky line through the given corners.</summary>
    private InkPoint[] Path(params (float X, float Y)[] at)
    {
        var points = new List<InkPoint>();
        for (var n = 1; n < at.Length; n++) for (var i = 0; i <= 12; i++)
        {
            var t = i / 12f;
            var shake = i % 2 == 0 ? .7f : -.7f;
            clock += 8;
            points.Add(new InkPoint(at[n - 1].X + (at[n].X - at[n - 1].X) * t + shake, at[n - 1].Y + (at[n].Y - at[n - 1].Y) * t - shake, .5f, clock));
        }
        clock += 150;
        return [.. points];
    }
    private InkStroke Ink(params (float, float)[] at) => new(0, 2f, Path(at));

    [Fact] public void ArrowsAreFoundHoweverTheyAreDrawn()
    {
        var shaft = Path((0, 50), (100, 50));
        static string? Sign(params InkPoint[][] s) => ShapeFinder.FindArrow(s)?.Sign;
        Assert.Equal("→", Sign(shaft, Path((75, 32), (100, 50), (75, 68))));
        Assert.Equal("→", Sign(shaft, Path((100, 50), (78, 35)), Path((100, 50), (78, 66))));
        Assert.Equal("→", Sign(Path((0, 50), (100, 50), (78, 34), (100, 50), (78, 66))));
        Assert.Equal("←", Sign(shaft, Path((25, 32), (0, 50), (25, 68))));
        Assert.Equal("↓", Sign(Path((50, 0), (50, 90)), Path((35, 68), (50, 90), (65, 68))));
        Assert.Equal("↔", Sign(shaft, Path((75, 32), (100, 50), (75, 68)), Path((25, 32), (0, 50), (25, 68))));
    }

    [Fact] public void LettersAndDigitsAreNotArrows()
    {
        InkPoint[][][] others =
        [
            [Path((30, 20), (45, 0), (45, 80))], [Path((0, 0), (50, 0), (20, 80))], [Path((30, 0), (0, 50), (50, 50)), Path((35, 25), (35, 80))],
            [Path((0, 0), (60, 0)), Path((30, 0), (30, 80))], [Path((0, 0), (25, 35)), Path((50, 0), (25, 35), (25, 90))], [Path((0, 0), (0, 80)), Path((45, 0), (0, 42), (45, 80))],
            [Path((0, 0), (0, 80)), Path((0, 0), (45, 0)), Path((0, 40), (40, 40)), Path((0, 80), (45, 80))], [Path((0, 80), (0, 0), (50, 80), (50, 0))],
            [Path((0, 80), (8, 0), (33, 60), (58, 0), (66, 80))], [Path((0, 0), (50, 0), (0, 60), (50, 60))], [Path((0, 30), (60, 30)), Path((30, 0), (30, 60))], [Path((0, 0), (50, 50)), Path((50, 0), (0, 50))]
        ];
        for (var i = 0; i < others.Length; i++) Assert.True(ShapeFinder.FindArrow(others[i]) == null, $"letter {i}");
    }

    [Fact] public void RoughShapesAreRecognised()
    {
        static Kind? Of(InkPoint[] p) => ShapeFinder.Shape(p, 60f)?.Kind;
        Assert.Equal(Kind.Line, Of(Path((0, 0), (200, 6))));
        Assert.Equal(Rectangle, Of(Path((0, 0), (204, 4), (200, 103), (-4, 98), (3, 6))));
        Assert.Equal(Triangle, Of(Path((100, 0), (200, 150), (0, 154), (96, 5))));
        Assert.Equal(Diamond, Of(Path((100, 0), (200, 80), (98, 160), (0, 82), (97, 4))));
        Assert.Equal(Arrow, Of(Path((0, 50), (200, 50), (165, 25), (200, 50), (165, 75))));
        Assert.Equal(Ellipse, Of([.. Enumerable.Range(0, 50).Select(i => new InkPoint(100 + 97 * MathF.Cos(i * MathF.PI / 24), 60 + 62 * MathF.Sin(i * MathF.PI / 24), .5f, i * 8))]));
        Assert.Null(Of(Path((0, 0), (20, 0)))); // too small
        Assert.Null(Of(Path((0, 0), (100, 40), (20, 80), (120, 90), (60, 0), (130, 60)))); // a scribble
    }

    [Fact] public void ALaterCorrectionIsReadInItsPlace()
    {
        InkStroke a = Ink((0, 0), (0, 60)), c = Ink((80, 0), (80, 60));
        clock += 9000;
        var b = Ink((40, 0), (40, 60));
        var ink = Assert.Single(Reading.Pieces([a, c, b], 100f)).Ink!;
        Assert.Equal([0f, 40f, 80f], ink.Select(s => MathF.Round(s[0].X - .7f)));
        var times = ink.SelectMany(s => s).Select(p => p.Ms).ToList();
        Assert.Equal(times.Order(), times);
        Assert.True(times[^1] < 2000);
    }

    [Fact] public void LettersGoneOverTwiceAreReadOnce() =>
        Assert.Equal(2, Assert.Single(Reading.Pieces([Ink((0, 0), (0, 60)), Ink((2, 1), (1, 58)), Ink((20, 0), (20, 60))], 100f)).Ink!.Length);

    [Fact] public void AnArrowInALineIsItsOwnPiece()
    {
        var pieces = Reading.Pieces([Ink((0, 0), (0, 60)), Ink((60, 30), (160, 30)), Ink((140, 15), (160, 30), (140, 45)), Ink((220, 0), (220, 60))], 100f);
        Assert.Equal([null, "→", null], pieces.Select(p => p.Sign));
    }

    [Fact] public void NumbersWithoutLettersArePreferred()
    {
        Assert.Equal("Rs 1050", Reading.Best(["Rs 1O5O", "Rs 1050", "Rs 105O"]));
        Assert.Equal("hello", Reading.Best(["hello", "hell0"]));
    }

    /// <summary>Wherever a word stands between the rules, its letters stay together, and two lines stay apart.</summary>
    [Fact] public void WordsBetweenTheRulesAreNotSplit()
    {
        static InkStroke[] Men(float x, float y)
        {
            const float h = 70f;
            InkStroke S(float a, float b, float c, float d) => new(0, 2f, [new(x + a * h, y - h + b * h, .5f, 0), new(x + c * h, y - h + d * h, .5f, 9)]);
            return [S(0, 1, .1f, 0), S(.1f, 0, .4f, .8f), S(.4f, .8f, .7f, 0), S(.7f, 0, .8f, 1), S(1.1f, 0, 1.1f, 1), S(1.1f, 0, 1.7f, 0), S(1.1f, .5f, 1.6f, .5f), S(1.1f, 1, 1.7f, 1),
                S(2.1f, 1, 2.1f, 0), S(2.1f, 0, 2.7f, 1), S(2.7f, 1, 2.7f, 0)];
        }
        for (var shift = 0; shift <= 100; shift += 2)
        {
            InkStroke[] first = Men(40, 200 + shift), second = Men(40, 300 + shift);
            var lines = LineSplitter.ByRules([.. first, .. second], 100f);
            Assert.Equal(2, lines.Count);
            Assert.Equal(first.ToHashSet(), lines[0].ToHashSet());
        }
    }

    [Fact] public void TheLineDoesNotChangeWhenThePenLifts()
    {
        // The pieces made while writing are the pieces of the finished stroke; only the short end differs.
        var points = Strokes.Write("o", 0, 100, 100)[0].Points;
        var smoother = new InkSmoother(Kind.Pen, 4f);
        var pieces = points.SelectMany(smoother.Add).ToList();
        for (var i = 1; i < pieces.Count; i++) Assert.Equal((pieces[i - 1].BX, pieces[i - 1].BY), (pieces[i].AX, pieces[i].AY));
        var end = smoother.End()!.Value;
        Assert.Equal((points[^1].X, points[^1].Y), (end.BX, end.BY));
        Assert.Equal((pieces[^1].BX, pieces[^1].BY), (end.AX, end.AY));
    }
}
