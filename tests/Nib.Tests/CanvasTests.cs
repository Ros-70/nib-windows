using Nib;
using Xunit;

namespace Nib.Tests;

/// <summary>The same cases as the Android tests RestEraserTest and ZoomTest, with a made-up clock.</summary>
public class CanvasTests
{
    private sealed class NoView : ICanvasView
    {
        public void Refresh() { }
        public void DrawAll() { }
        public void DrawAgain(Box area) { }
        public void DrawOnTop(InkStroke stroke) { }
        public void LiveStart(Kind kind, int color, float width) { }
        public void LivePoint(InkPoint point) { }
        public void LiveEnd() { }
    }

    private readonly Tools tools = new();
    private readonly InkCanvas canvas;
    private long now = 100_000;

    public CanvasTests()
    {
        tools.Set.UsualPressure = .5f;
        canvas = new InkCanvas(tools, new NoView());
        canvas.Resize(2560, 1400, 2f);
        canvas.Show(PageContent.Empty, new PageRenderer(2f), Paper.Ruled);
    }

    private IReadOnlyList<InkStroke> Ink => canvas.Content.Strokes;
    private void Wait(int ms) { for (var end = now + ms; now < end;) { now += 5; if (canvas.NextTick <= now) canvas.Tick(now); } }
    private void Down(float x, float y, float force, bool button = false) { canvas.Down(1, Pointer.Pen, x, y, force, now, button); Wait(8); }
    private void To(float x1, float y1, float x2, float y2, float force) { for (var k = 1; k <= 30; k++) { canvas.Move(1, x1 + (x2 - x1) * k / 30, y1 + (y2 - y1) * k / 30, force, now); Wait(8); } }
    private void Up(float x, float y) { canvas.Up(1, x, y, now); Wait(8); }

    [Fact] public void RestingErasesUntilPressedOrLifted()
    {
        const float a = 400f, b = 1000f, mid = 700f, y = 300f;
        Down(a, y, .5f); To(a, y, b, y, .5f); Up(b, y);
        var written = Assert.Single(Ink);

        // Resting without moving, to think, changes nothing: not even a dot is left.
        Down(mid, y, .1f); Wait(800); Assert.True(canvas.Erasing); Up(mid, y);
        Assert.Same(written, Assert.Single(Ink));

        // Resting, then moving down across the line: a gap.
        Down(mid, y - 60, .1f); Wait(800); To(mid, y - 60, mid, y + 60, .15f); Up(mid, y + 60);
        Assert.Equal(2, Ink.Count);
        Assert.True(Ink[0].Points[^1].X < Ink[1].Points[0].X);

        // Pressing turns it back into a pen at once, without lifting.
        Down(a, y + 200, .1f); Wait(800); To(a, y + 200, mid, y + 200, .1f);
        Assert.Equal(2, Ink.Count);
        To(mid, y + 200, b, y + 200, .8f); Up(b, y + 200);
        Assert.Equal(3, Ink.Count);
        Assert.True(Ink[2].Box.Width > .4f * written.Box.Width);

        // The next stroke is ordinary, also a light one that does not rest. A firm long touch is a dot.
        Down(a, y + 300, .1f); To(a, y + 300, b, y + 300, .1f); Up(b, y + 300);
        Assert.Equal(4, Ink.Count);
        Down(a, y + 400, .6f); Wait(800); Up(a, y + 400);
        Assert.Equal(5, Ink.Count);

        // Undo brings back what was rubbed out.
        for (var i = 0; i < 4; i++) canvas.Undo();
        Assert.Same(written, Assert.Single(Ink));
        canvas.Redo();
        Assert.Equal(2, Ink.Count);
        canvas.Undo();

        // Switched off: only writing.
        tools.Set.RestingEraser = false;
        Down(mid, y - 60, .1f); Wait(800); To(mid, y - 60, mid, y + 60, .1f); Up(mid, y + 60);
        Assert.Equal(2, Ink.Count);
    }

    [Fact] public void ThePensButtonErasesWholeStrokes()
    {
        Down(400, 300, .5f); To(400, 300, 1000, 300, .5f); Up(1000, 300);
        Down(700, 200, .5f, true); To(700, 200, 700, 400, .5f); Up(700, 400);
        Assert.Empty(Ink);
        canvas.Undo();
        Assert.Single(Ink);
    }

    [Fact] public void HoldingStillMakesAShapeNeat()
    {
        // Firmly, so that it does not become an eraser.
        Down(500, 300, .6f); To(500, 300, 900, 304, .6f); To(900, 304, 896, 560, .6f); To(896, 560, 498, 556, .6f); To(498, 556, 502, 306, .6f);
        Wait(700);
        Assert.Equal(Kind.Rectangle, canvas.Tidied?.Kind);
        Up(502, 306);
        Assert.Equal(Kind.Rectangle, Assert.Single(Ink).Kind);
    }

    private float StrokeLength()
    {
        Down(700, 300, .5f); canvas.Move(1, 800, 300, .5f, now); Wait(8); Up(900, 300);
        return Ink[^1].Points[^1].X - Ink[^1].Points[0].X;
    }

    [Fact] public void TwoFingersZoomAndAPalmLeavesNoMark()
    {
        var before = StrokeLength();
        canvas.Down(5, Pointer.Touch, 900, 600, 1f, now); // the palm, while the pen is still near
        canvas.Move(5, 950, 700, 1f, now);
        canvas.Up(5, 950, 700, now);
        Assert.Equal((1, 0f), (Ink.Count, canvas.PanY));
        Wait(900); // the pen is away again

        canvas.Down(2, Pointer.Touch, 900, 400, 1f, now);
        canvas.Down(3, Pointer.Touch, 1100, 400, 1f, now);
        for (var d = 0; d <= 100; d += 10) { canvas.Move(2, 900 - d, 400, 1f, now); canvas.Move(3, 1100 + d, 400, 1f, now); Wait(8); }
        canvas.Up(3, 1200, 400, now);
        canvas.Up(2, 800, 400, now);
        Assert.Single(Ink); // fingers must not draw
        Assert.Equal(1.8f, before / StrokeLength(), .35f);
    }

    [Fact] public void AFingerScrollsSwipesAndDrawsOnlyWhenAllowed()
    {
        var turned = 0;
        canvas.Swiped += way => turned += way;
        canvas.Down(2, Pointer.Touch, 900, 900, 1f, now); canvas.Move(2, 905, 600, 1f, now); canvas.Up(2, 905, 600, now);
        Assert.True(canvas.PanY > 250 / canvas.Zoom);
        canvas.Down(2, Pointer.Touch, 1200, 500, 1f, now); canvas.Move(2, 1100, 505, 1f, now); canvas.Move(2, 900, 505, 1f, now); canvas.Up(2, 900, 505, now);
        Assert.Equal(1, turned);
        tools.Set.FingerDraws = true;
        canvas.Down(2, Pointer.Touch, 900, 500, 1f, now); canvas.Move(2, 1100, 505, 1f, now); canvas.Up(2, 1100, 505, now);
        Assert.Single(Ink);
    }

    [Fact] public void TheMouseWritesAndTheWheelZoomsAroundThePointer()
    {
        canvas.Down(0, Pointer.Mouse, 700, 300, .5f, now); canvas.Move(0, 900, 320, .5f, now); canvas.Up(0, 900, 320, now);
        var p = Assert.Single(Ink).Points[0];
        float X() => (p.X - canvas.PanX) * canvas.Zoom + canvas.SideMargin;
        var x = X();
        canvas.ZoomBy(2f, x, 300, now);
        Assert.Equal(x, X(), 1f);
        Wait(300);
        Assert.Null(canvas.NextTick);
    }

    [Fact] public void ThePenLearnsTheUsualPressure()
    {
        for (var i = 0; i < 60; i++) { Down(400, 300, .2f); To(400, 300, 1000, 300, .2f); Up(1000, 300); }
        Assert.InRange(tools.Set.UsualPressure, .2f, .23f);
    }
}
