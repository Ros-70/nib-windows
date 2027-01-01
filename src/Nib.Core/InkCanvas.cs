using static Nib.Geometry;

namespace Nib;

public enum Pointer { Pen, Touch, Mouse }

/// <summary>What shows the page: told what changed, so that only that is drawn again.</summary>
public interface ICanvasView
{
    /// <summary>Something has to be shown again; the finished ink is unchanged.</summary>
    void Refresh();
    /// <summary>All finished ink has to be drawn again, for example at another size.</summary>
    void DrawAll();
    /// <summary>The finished ink in this area has to be drawn again.</summary>
    void DrawAgain(Box area);
    /// <summary>A stroke was added on top of everything else.</summary>
    void DrawOnTop(InkStroke stroke);
    /// <summary>The line under the pen starts, goes on or is gone.</summary>
    void LiveStart(Kind kind, int color, float width);
    void LivePoint(InkPoint point);
    void LiveEnd();
}

/// <summary>
/// The writing surface without its picture: pen, palm, eraser, resting eraser, scrolling, zooming and undo. Positions come in
/// screen pixels, times in ms of PenClock. The pen always writes. One finger scrolls or swipes and two fingers zoom; when
/// fingers are set to draw, two fingers do both. The mouse writes too.
/// </summary>
public sealed class InkCanvas(Tools tools, ICanvasView view)
{
    private const float MaxZoom = 4f;
    /// <summary>How long the pen has to rest to tidy a shape.</summary>
    private const int HoldMs = 550;

    public PageRenderer Renderer { get; private set; } = new(2f);
    public Paper Paper { get; private set; }
    public PageContent Content { get; private set; } = PageContent.Empty;
    private readonly List<PageContent> undo = [], redo = [];
    /// <summary>Revision tapes that have been tapped to look under them. They close again when the page is reopened.</summary>
    public HashSet<InkStroke> OpenTapes { get; } = [];

    /// <summary>After any change to the page.</summary>
    public event Action? ContentChanged;
    public event Action? PenDown;
    /// <summary>A finger swiped sideways: 1 for the next page, -1 for the one before.</summary>
    public event Action<int>? Swiped;
    public event Action? ZoomChanged;

    public float PageWidth { get; private set; } = 2000f;
    public float PageHeight { get; private set; } = 2828f;
    private float Unit => Renderer.Unit;
    private bool Endless => Renderer.Endless;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    // ---- Where the page is on the screen ----

    private float width, height, density = 1f, userZoom = 1f;
    /// <summary>Screen pixels per page unit: the size that fits the width, times the user's own zoom.</summary>
    public float Zoom { get; private set; } = 1f;
    public float UserZoom => userZoom;
    /// <summary>The page position shown at the top left corner.</summary>
    public float PanX { get; private set; }
    public float PanY { get; private set; }
    /// <summary>Space beside a page that is narrower than the window.</summary>
    public float SideMargin => Math.Max(0f, (width - PageWidth * Zoom) / 2f);
    public Box Visible => new(Math.Max(0f, PanX - SideMargin / Zoom), PanY, Math.Min(PageWidth, PanX + width / Zoom), Math.Min(PageHeight, PanY + height / Zoom));

    private float FitZoom => Endless ? density / Unit : Math.Min(density / Unit, width / PageWidth);
    private float ToPageX(float x) => (x - SideMargin) / Zoom + PanX;
    private float ToPageY(float y) => y / Zoom + PanY;

    /// <param name="newDensity">Screen pixels for one "dp": 1 at 100 %, 2 at 200 %.</param>
    public void Resize(float newWidth, float newHeight, float newDensity)
    {
        if (newWidth <= 0 || newHeight <= 0) return;
        var changed = newWidth != width || newDensity != density;
        (width, height, density) = (newWidth, newHeight, newDensity);
        Refit();
        if (changed) view.DrawAll(); else view.Refresh();
    }

    private void Refit()
    {
        if (width <= 0) return;
        Zoom = FitZoom * userZoom;
        PanTo(PanX, PanY);
    }

    private void PanTo(float x, float y)
    {
        PanX = Math.Clamp(x, 0f, Math.Max(0f, PageWidth - width / Zoom));
        PanY = Math.Clamp(y, 0f, Math.Max(0f, PageHeight - height / Zoom));
        view.Refresh();
    }

    /// <summary>Scrolls by screen pixels.</summary>
    public void Scroll(float dx, float dy) => PanTo(PanX + dx / Zoom, PanY + dy / Zoom);

    /// <summary>Zooms and keeps the place under (x, y) where it is.</summary>
    public void ZoomBy(float factor, float x, float y)
    {
        float anchorX = ToPageX(x), anchorY = ToPageY(y);
        SetZoom(userZoom * factor);
        PanTo(anchorX - (x - SideMargin) / Zoom, anchorY - y / Zoom);
        settleAt = PenClock.Now + 160;
    }

    private void SetZoom(float to)
    {
        userZoom = Math.Clamp(to, Endless ? 0.15f : 1f, MaxZoom);
        Zoom = FitZoom * userZoom;
        ZoomChanged?.Invoke();
    }

    // ---- Page content ----

    public void Show(PageContent page, PageRenderer renderer, Paper paper)
    {
        // First end whatever was being done on the old page.
        CancelLive();
        Renderer = renderer;
        Paper = paper;
        Content = page;
        (PageWidth, PageHeight) = renderer.SizeOf(page);
        PanX = PanY = 0f;
        undo.Clear();
        redo.Clear();
        OpenTapes.Clear();
        Refit();
        if (Endless && width > 0)
        {
            // Where the writing is, or the middle of an empty page.
            if (renderer.UsedBox(page) is { } used) PanTo(used.Left - 40f * Unit, used.Top - 40f * Unit);
            else PanTo(PageWidth / 2f, PageHeight / 2f);
        }
        view.DrawAll();
    }

    public void SetPaper(Paper paper) { Paper = paper; view.DrawAll(); }

    public void ClearPage()
    {
        if (Content.IsEmpty) return;
        CancelLive();
        Commit(PageContent.Empty);
        view.DrawAll();
    }

    public void Undo() => Step(undo, redo);
    public void Redo() => Step(redo, undo);

    private void Step(List<PageContent> from, List<PageContent> to)
    {
        if (from.Count == 0 || active != null) return;
        var old = Content;
        to.Add(old);
        Content = from[^1];
        from.RemoveAt(from.Count - 1);
        ShowDifference(old, Content);
        ContentChanged?.Invoke();
    }

    /// <summary>Draws again where two contents differ.</summary>
    private void ShowDifference(PageContent old, PageContent now)
    {
        var before = old.Strokes.ToHashSet();
        var after = now.Strokes.ToHashSet();
        var changed = old.Strokes.Where(s => !after.Contains(s)).Concat(now.Strokes.Where(s => !before.Contains(s))).ToList();
        if (changed.Count > 200 || old.Texts != now.Texts || old.Tables != now.Tables || old.Pictures != now.Pictures || old.Marks != now.Marks) view.DrawAll();
        else foreach (var s in changed) view.DrawAgain(s.DrawnBox);
        view.Refresh();
    }

    private void Commit(PageContent now, PageContent? previous = null)
    {
        undo.Add(previous ?? Content);
        if (undo.Count > 100) undo.RemoveAt(0);
        redo.Clear();
        Content = now;
        ContentChanged?.Invoke();
    }

    private void AddStroke(InkStroke stroke)
    {
        Commit(Content.With([.. Content.Strokes, stroke]));
        // Highlighting belongs under the ink, and ink under tape, so those places are drawn again.
        if (stroke.Kind == Kind.Highlighter || Content.Strokes.Any(t => t.Kind == Kind.Tape && t != stroke && t.DrawnBox.Touches(stroke.DrawnBox))) view.DrawAgain(stroke.DrawnBox);
        else view.DrawOnTop(stroke);
    }

    // ---- Pen ----

    private uint? active;
    private Pointer activeKind;
    public bool Erasing { get; private set; }
    /// <summary>The eraser's circle, in page units.</summary>
    public (float X, float Y, float Radius) EraserCircle => (nowX, nowY, tools.Set.EraserSize * density / Zoom);
    private PageContent beforeErase = PageContent.Empty;
    private float nowX, nowY;
    private readonly List<InkPoint> live = [];
    private long penSeenAt = -10_000;
    /// <summary>A rough shape that was made neat, shown instead of the line.</summary>
    public InkStroke? Tidied { get; private set; }
    public bool Writing => active != null && !Erasing;

    /// <summary>A pen on or just above the screen means a touching hand is resting, not scrolling.</summary>
    private bool PenNearby(long now) => now - penSeenAt < 600;

    /// <summary>The pen moves above the screen without touching it.</summary>
    public void PenHovers(long now) => penSeenAt = now;

    public void Down(uint id, Pointer kind, float x, float y, float pressure, long now, bool eraserButton = false)
    {
        if (kind == Pointer.Pen)
        {
            if (active != null && activeKind == Pointer.Pen) return;
            EndGesture();
            CancelLive();
            StartStroke(id, kind, x, y, pressure, now, eraserButton);
        }
        else if (kind == Pointer.Mouse)
        {
            if (active == null) StartStroke(id, kind, x, y, pressure, now, eraserButton);
        }
        else if (PenNearby(now)) return; // a palm
        else if (!tools.Set.FingerDraws) AddFinger(id, x, y, now);
        else if (active == null && finger1 == null) StartStroke(id, kind, x, y, pressure, now, false);
        else if (active != null && !Erasing && activeKind == Pointer.Touch)
        {
            // A second finger: this is a scroll or zoom after all, not a stroke.
            var (firstId, fx, fy) = (active.Value, lastScreenX, lastScreenY);
            CancelLive();
            AddFinger(firstId, fx, fy, now);
            AddFinger(id, x, y, now);
        }
    }

    public void Move(uint id, float x, float y, float pressure, long now)
    {
        if (id == finger1 || id == finger2) { MoveFinger(id, x, y, now); return; }
        if (id != active) return;
        if (activeKind == Pointer.Pen) penSeenAt = now;
        Handle(x, y, pressure, now);
        view.Refresh();
    }

    public void Up(uint id, float x, float y, long now)
    {
        if (id == active)
        {
            // The lift itself carries the stroke's true end point.
            Handle(x, y, restErasing ? 0f : live.Count > 0 ? live[^1].Pressure : 1f, now);
            FinishStroke();
        }
        else if (id == finger1 || id == finger2) LiftFinger(id, now);
    }

    public void Cancel(uint id)
    {
        if (id == active) { if (Erasing && Content != beforeErase) FinishStroke(); else CancelLive(); }
        else if (id == finger1 || id == finger2) EndGesture();
    }

    private void StartStroke(uint id, Pointer kind, float sx, float sy, float pressure, long now, bool eraserButton)
    {
        var pen = kind == Pointer.Pen;
        if (pen) penSeenAt = now;
        float x = ToPageX(sx), y = ToPageY(sy);
        if (x < 0f || x > PageWidth || y > PageHeight) return;
        active = id;
        activeKind = kind;
        Erasing = tools.Tool == Tool.Eraser || eraserButton;
        beforeErase = Content;
        nowX = x;
        nowY = y;
        live.Clear();
        Tidied = null;
        holdX = sx;
        holdY = sy;
        StartInk();
        restErasing = false;
        resting = pen && tools.Set.RestingEraser && !Erasing && tools.Tool == Tool.Pen;
        if (resting)
        {
            restX = sx;
            restY = sy;
            lightSince = null;
            restAt = now + tools.Set.RestTime;
        }
        PenDown?.Invoke();
        Handle(sx, sy, pressure, now);
        view.Refresh();
    }

    private void StartInk()
    {
        if (!Erasing) view.LiveStart(tools.Set.Pen, tools.Set.PenColor, tools.Set.PenWidth * Unit);
    }

    // ---- Resting the pen lightly turns it into an eraser ----

    /// <summary>The pen has hardly moved since it came down, so it may still become an eraser.</summary>
    private bool resting;
    /// <summary>It is one now, until it is lifted or pressed.</summary>
    private bool restErasing, restMoved;
    private float restX, restY;
    /// <summary>Since when the touch is light; null while it is not.</summary>
    private long? lightSince;
    private int pressedFor;
    private long restAt, tidyAt, settleAt;

    /// <summary>When Tick should be called next, or null when nothing is waiting.</summary>
    public long? NextTick
    {
        get
        {
            long? next = resting && active != null ? restAt : null;
            if (tidyAt != 0 && !(next < tidyAt)) next = tidyAt;
            if (settleAt != 0 && !(next < settleAt)) next = settleAt;
            return next;
        }
    }

    /// <summary>Does what depends on time passing while nothing moves.</summary>
    public void Tick(long now)
    {
        if (settleAt != 0 && now >= settleAt) { settleAt = 0; view.DrawAll(); }
        if (tidyAt != 0 && now >= tidyAt) { tidyAt = 0; TidyShape(); }
        if (!resting || active == null || now < restAt) return;
        var light = lightSince == null ? 0 : now - lightSince.Value;
        if (light < tools.Set.RestTime)
        {
            restAt = now + (light == 0 ? 60 : tools.Set.RestTime - light);
            return;
        }
        resting = false;
        restErasing = true;
        restMoved = false;
        pressedFor = 0;
        Erasing = true;
        tidyAt = 0;
        Tidied = null;
        live.Clear();
        view.LiveEnd();
        beforeErase = Content;
        nowX = ToPageX(restX);
        nowY = ToPageY(restY);
        view.Refresh();
    }

    private void FollowRest(float x, float y, float pressure, long now)
    {
        if (Hypot(x - restX, y - restY) > 4f * density) resting = false;
        else if (pressure > tools.LightLimit) lightSince = null;
        else lightSince ??= now;
    }

    /// <summary>False when there is nothing to erase here: the pen has not moved yet, or it writes again.</summary>
    private bool RestErases(float x, float y, float pressure)
    {
        // One odd reading is not a press.
        pressedFor = pressure >= tools.PressLimit ? pressedFor + 1 : 0;
        if (pressedFor >= 3)
        {
            restErasing = false;
            Erasing = false;
            if (Content != beforeErase) Commit(Content, beforeErase);
            beforeErase = Content;
            StartInk();
            return false;
        }
        // Resting to think must not rub out anything: only moving does.
        if (!restMoved && Hypot(x - restX, y - restY) > 6f * density) restMoved = true;
        return restMoved;
    }

    private float lastScreenX, lastScreenY;

    private void Handle(float sx, float sy, float pressure, long now)
    {
        (lastScreenX, lastScreenY) = (sx, sy);
        if (resting) FollowRest(sx, sy, pressure, now);
        if (restErasing && !RestErases(sx, sy, pressure) && restErasing) return;
        var x = Math.Clamp(ToPageX(sx), 0f, PageWidth);
        var y = Math.Clamp(ToPageY(sy), 0f, PageHeight);
        if (Erasing) EraseTo(x, y); else AddPoint(x, y, pressure, now, sx, sy);
    }

    private void AddPoint(float x, float y, float pressure, long now, float sx, float sy)
    {
        if (Tidied != null) return;
        // Positions that hardly differ add nothing but work.
        if (live.Count > 0 && Hypot(x - live[^1].X, y - live[^1].Y) < 0.35f * Unit) return;
        var point = new InkPoint(x, y, pressure, now);
        live.Add(point);
        view.LivePoint(point);
        if (tools.Tool == Tool.Pen && tools.Set.TidyShapes && (live.Count == 1 || Hypot(sx - holdX, sy - holdY) > 5f * density))
        {
            holdX = sx;
            holdY = sy;
            tidyAt = now + HoldMs;
        }
    }

    // Holding the pen still at the end of a rough shape makes it neat.
    private float holdX, holdY;

    private void TidyShape()
    {
        if (active == null || Erasing || tools.Tool != Tool.Pen || live.Count == 0 || ShapeFinder.Shape(live, 62f * Unit) is not { } shape) return;
        Tidied = new InkStroke(tools.Set.PenColor, tools.Set.PenWidth * Unit, [.. shape.Corners.Select(p =>
            shape.Kind.IsConnector() && ShapeFinder.Attach(p.X, p.Y, Content.Strokes, 18f * density / Zoom) is { } held ? p with { X = held.X, Y = held.Y } : p)], shape.Kind);
        view.LiveEnd();
        view.Refresh();
    }

    /// <summary>Erases along the whole way from the last position, so that quick movements leave no gaps.</summary>
    private void EraseTo(float x, float y)
    {
        var reach = tools.Set.EraserSize * density / Zoom;
        float fromX = nowX, fromY = nowY;
        nowX = x;
        nowY = y;
        var inParts = restErasing || tools.Set.EraserParts;
        var steps = Math.Clamp((int)MathF.Ceiling(Hypot(x - fromX, y - fromY) / (reach * 0.7f)), 1, 60);
        var path = new Box(Math.Min(x, fromX), Math.Min(y, fromY), Math.Max(x, fromX), Math.Max(y, fromY)).Grow(reach);
        Dictionary<InkStroke, List<InkStroke>>? changed = null;
        foreach (var s in Content.Strokes)
        {
            var half = s.BaseWidth / 2f;
            if (s.Points.Length == 0 || !s.Box.Grow(half).Touches(path)) continue;
            List<InkStroke>? left;
            if (inParts && Eraser.CanCut(s)) left = Eraser.Cut(s, fromX, fromY, x, y, reach, 2.5f * Unit);
            else
            {
                left = null;
                for (var k = 1; k <= steps && left == null; k++)
                {
                    var t = k / (float)steps;
                    if (s.Distance(fromX + (x - fromX) * t, fromY + (y - fromY) * t) < reach + half) left = [];
                }
            }
            if (left != null) (changed ??= [])[s] = left;
        }
        if (changed == null) return;
        Content = Content.With([.. Content.Strokes.SelectMany(s => changed.TryGetValue(s, out var left) ? left : [s])]);
        foreach (var s in changed.Keys) view.DrawAgain(s.DrawnBox);
    }

    private void FinishStroke()
    {
        var withPen = activeKind == Pointer.Pen;
        active = null;
        tidyAt = 0;
        resting = false;
        InkPoint[] points = [.. live];
        live.Clear();
        var neat = Tidied;
        Tidied = null;
        if (Erasing)
        {
            Erasing = false;
            restErasing = false;
            if (Content != beforeErase) Commit(Content, beforeErase);
        }
        else if (neat != null) AddStroke(neat);
        else if (points.Length > 0)
        {
            AddStroke(new InkStroke(tools.Set.PenColor, tools.Set.PenWidth * Unit, points, tools.Set.Pen));
            if (withPen && points.Length >= 8) tools.LearnPressure(points.Select(p => p.Pressure).Order().ElementAt(points.Length / 2));
        }
        view.LiveEnd();
        view.Refresh();
    }

    private void CancelLive()
    {
        active = null;
        tidyAt = 0;
        resting = false;
        restErasing = false;
        Tidied = null;
        if (Erasing)
        {
            Erasing = false;
            if (Content != beforeErase) Commit(Content, beforeErase);
        }
        live.Clear();
        view.LiveEnd();
        view.Refresh();
    }

    // ---- Fingers: scroll, zoom, tap ----

    private uint? finger1, finger2;
    private (float X, float Y) at1, at2;
    private bool gestureMoved, zooming, swiping;
    private float swipeFrom, lastX, lastY, startSpread, lastSpread;
    private long downAt;
    /// <summary>How far a finger may move and still tap.</summary>
    private float Slop => 8f * density;

    private void AddFinger(uint id, float x, float y, long now)
    {
        if (finger1 == null)
        {
            finger1 = id;
            at1 = (x, y);
            gestureMoved = swiping = false;
            swipeFrom = x;
            downAt = now;
        }
        else if (finger2 == null) { finger2 = id; at2 = (x, y); }
        else return;
        Measure();
        startSpread = lastSpread;
    }

    private void Measure()
    {
        if (finger2 == null) { (lastX, lastY) = at1; lastSpread = 0f; }
        else
        {
            lastX = (at1.X + at2.X) / 2f;
            lastY = (at1.Y + at2.Y) / 2f;
            lastSpread = Hypot(at1.X - at2.X, at1.Y - at2.Y);
        }
    }

    private void MoveFinger(uint id, float x, float y, long now)
    {
        if (PenNearby(now)) { EndGesture(); return; }
        float oldX = lastX, oldY = lastY, oldSpread = lastSpread;
        if (id == finger1) at1 = (x, y); else at2 = (x, y);
        Measure();
        if (!gestureMoved && finger2 == null && Hypot(lastX - oldX, lastY - oldY) < Slop)
        {
            // Not a scroll yet: keep measuring from where the finger landed.
            (lastX, lastY) = (oldX, oldY);
            return;
        }
        if (!gestureMoved && finger2 == null && PageWidth * Zoom <= width + 1f && !Endless && Math.Abs(lastX - oldX) > 2f * Math.Abs(lastY - oldY)) swiping = true;
        gestureMoved = true;
        if (swiping && finger2 == null) return;
        swiping = false;
        if (finger2 != null && !zooming && Math.Abs(lastSpread - startSpread) > 2 * Slop) zooming = true;
        float anchorX = ToPageX(oldX), anchorY = ToPageY(oldY);
        if (zooming && oldSpread > 0f) SetZoom(userZoom * lastSpread / oldSpread);
        PanTo(anchorX - (lastX - SideMargin) / Zoom, anchorY - lastY / Zoom);
    }

    private void LiftFinger(uint id, long now)
    {
        var tap = !gestureMoved && finger2 == null && now - downAt < 300;
        if (swiping && finger2 == null)
        {
            var way = lastX - swipeFrom;
            swiping = false;
            if (Math.Abs(way) > 60f * density) Swiped?.Invoke(way < 0 ? 1 : -1);
        }
        if (id == finger1) (finger1, at1) = (finger2, at2);
        finger2 = null;
        if (zooming) view.DrawAll();
        zooming = false;
        if (finger1 != null) { gestureMoved = true; Measure(); }
        if (tap) FlipTape(ToPageX(lastX), ToPageY(lastY));
    }

    private void EndGesture()
    {
        finger1 = finger2 = null;
        swiping = false;
        if (zooming) view.DrawAll();
        zooming = false;
    }

    /// <summary>Shows or hides what is under a tape.</summary>
    private void FlipTape(float x, float y)
    {
        var tape = Content.Strokes.LastOrDefault(s => s.Kind == Kind.Tape && s.Distance(x, y) < s.BaseWidth / 2f + 4f * density / Zoom);
        if (tape == null) return;
        if (!OpenTapes.Remove(tape)) OpenTapes.Add(tape);
        view.DrawAgain(tape.DrawnBox);
        view.Refresh();
    }
}
