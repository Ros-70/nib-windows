using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.UI.Input.Inking;
using Windows.UI.Input.Inking.Analysis;

static class P {
    static readonly Dictionary<char, float[][]> L = new() {
        ['H'] = new[]{ new[]{0f,0,0,1}, new[]{0,.5f,.6f,.5f}, new[]{.6f,0,.6f,1} }, ['E'] = new[]{ new[]{0f,0,0,1,.6f,1}, new[]{0f,0,.6f,0}, new[]{0,.5f,.5f,.5f} },
        ['L'] = new[]{ new[]{0f,0,0,1,.6f,1} }, ['T'] = new[]{ new[]{0f,0,.7f,0}, new[]{.35f,0,.35f,1} }, ['N'] = new[]{ new[]{0f,1,0,0,.6f,1,.6f,0} },
        ['1'] = new[]{ new[]{.05f,.25f,.3f,0,.3f,1} }, ['7'] = new[]{ new[]{0f,0,.55f,0,.2f,1} }, ['4'] = new[]{ new[]{.35f,0,0,.6f,.6f,.6f}, new[]{.45f,.3f,.45f,1} }, ['I']=new[]{new[]{.2f,0,.2f,1}}, ['M']=new[]{new[]{0f,1,.1f,0,.4f,.8f,.7f,0,.8f,1}} };
    static List<List<Point>> Word(string w, float size) {
        var all = new List<List<Point>>(); float x = 50;
        foreach (var c in w) { if (c != ' ') foreach (var s in L[c]) { var p = new List<Point>();
            for (int i = 0; i + 3 < s.Length; i += 2) for (int k = 0; k <= 12; k++) { float t = k/12f; p.Add(new Point(x + size*(s[i]+(s[i+2]-s[i])*t), 100 + size*(s[i+1]+(s[i+3]-s[i+1])*t))); }
            all.Add(p); } x += size*1.05f; }
        return all; }
    static string Alts(dynamic r) { try { var l = new List<string>(); dynamic a = r.AlternatesFromSelection(0, -1, 6); for (int i = 0; i < a.Count; i++) l.Add((string)a.Item(i).String); return string.Join(",", l); } catch (Exception e) { return e.Message; } }
    static void Try(string n, Action a) { try { a(); } catch (Exception e) { Console.WriteLine($"{n}: FAILED {e.GetType().Name} {e.Message}"); } }
    static void Dump(string asm, params string[] names) {
        var a = System.Reflection.Assembly.Load(asm); Console.WriteLine("ASM " + a.GetName());
        foreach (var n in names) foreach (var t in a.GetExportedTypes().Where(t => t.Name == n)) {
            Console.WriteLine("TYPE " + t.FullName + (t.IsEnum ? " = " + string.Join(",", Enum.GetNames(t)) : ""));
            if (!t.IsEnum) foreach (var m in t.GetMembers(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.DeclaredOnly)) if (!m.Name.StartsWith("get_") && !m.Name.StartsWith("set_")) Console.WriteLine("  M " + m); } }
    [MTAThread] static void Main() {
        Dump("Vortice.DirectComposition", "DComp", "IDCompositionDevice", "IDCompositionDevice2", "IDCompositionDesktopDevice", "IDCompositionVisual", "IDCompositionVisual2", "IDCompositionTarget", "IDCompositionInkTrailDevice", "IDCompositionDelegatedInkTrail", "InkTrailPoint");
        Dump("Vortice.DXGI", "IDXGIFactory2", "IDXGISwapChain1", "IDXGISwapChain2", "SwapChainDescription1", "DXGI");
        Dump("Vortice.Direct3D11", "D3D11");
        Dump("Vortice.Direct2D1", "D2D1", "ID2D1Factory1", "ID2D1Device", "ID2D1DeviceContext", "ID2D1RenderTarget", "ID2D1Bitmap", "ID2D1Bitmap1", "BitmapProperties", "BitmapProperties1", "StrokeStyleProperties", "ID2D1SolidColorBrush");
        Dump("SkiaSharp", "SKPathEffect", "SKFont");

        Console.WriteLine($"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture} proc {RuntimeInformation.ProcessArchitecture}");
        var words = new[]{"HELLTEN","TEN","MINT","LINE","NET","1747","HE TEN 14","MEN","NINE MEN","LIMIT","HELLMET","714","41"};
        Try("WinRT", () => {
            var c = new InkRecognizerContainer(); foreach (var r in c.GetRecognizers()) Console.WriteLine("winrt recognizer: " + r.Name);
            var b = new InkStrokeBuilder(); 
            foreach (var w in words) { var box = new InkStrokeContainer();
                foreach (var s in Word(w, 40)) box.AddStroke(b.CreateStrokeFromInkPoints(s.Select(p => new InkPoint(p, .5f)).ToList(), Matrix3x2.Identity));
                var t = Stopwatch.StartNew(); var res = c.RecognizeAsync(box, InkRecognitionTarget.All).AsTask().Result;
                Console.WriteLine($"winrt {w} -> {string.Join(" ", res.Select(r => r.GetTextCandidates()[0]))} | {string.Join(",", res.SelectMany(r => r.GetTextCandidates().Take(5)))} {t.ElapsedMilliseconds} ms"); } });
        Try("Analyzer", () => { foreach (var w in words) { var a = new InkAnalyzer(); var b = new InkStrokeBuilder();
                foreach (var s in Word(w, 40)) { var st = b.CreateStrokeFromInkPoints(s.Select(p => new InkPoint(p, .5f)).ToList(), Matrix3x2.Identity); a.AddDataForStroke(st); a.SetStrokeDataKind(st.Id, InkAnalysisStrokeKind.Writing);}
                var t = Stopwatch.StartNew(); var r = a.AnalyzeAsync().AsTask().Result;
                Console.WriteLine($"analyzer {w} -> {a.AnalysisRoot.RecognizedText} {r.Status} {t.ElapsedMilliseconds} ms"); } });
        Try("COM", () => {
            dynamic recs = Activator.CreateInstance(Type.GetTypeFromProgID("msinkaut.InkRecognizers", true));
            Console.WriteLine("com recognizers: " + recs.Count); for (int i = 0; i < recs.Count; i++) Console.WriteLine("  " + recs.Item(i).Name);
            dynamic reco = recs.GetDefaultRecognizer(1033); Console.WriteLine("default " + reco.Name + " caps " + reco.Capabilities);
            foreach (var w in words) { dynamic ink = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("937C1A34-151D-4610-9CA6-A8CC9BDB5D83"), true));
                foreach (var s in Word(w, 40)) { var a = new int[s.Count*2]; for (int i = 0; i < s.Count; i++) { a[2*i] = (int)(s[i].X*26); a[2*i+1] = (int)(s[i].Y*26); } ink.CreateStroke(a, null); }
                dynamic ctx = reco.CreateRecognizerContext(); ctx.Strokes = ink.Strokes; int st = 0; ctx.EndInkInput();
                var t = Stopwatch.StartNew(); dynamic res = ctx.Recognize(ref st); Console.WriteLine($"com {w} -> {(res == null ? "null" : (string)res.TopString)} {t.ElapsedMilliseconds} ms " + Alts(res)); } });
    } }
