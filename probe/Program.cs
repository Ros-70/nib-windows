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
    static void Try(string n, Action a) { try { a(); } catch (Exception e) { Console.WriteLine($"{n}: FAILED {e.GetType().Name} {e.Message}"); } }
    [STAThread] static void Main() {
        Console.WriteLine($"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture} proc {RuntimeInformation.ProcessArchitecture}");
        var words = new[]{"HELLTEN","TEN","MINT","LINE","NET","1747","HE TEN 14"};
        Try("WinRT", () => {
            var c = new InkRecognizerContainer(); foreach (var r in c.GetRecognizers()) Console.WriteLine("winrt recognizer: " + r.Name);
            var b = new InkStrokeBuilder(); 
            foreach (var w in words) { var box = new InkStrokeContainer();
                foreach (var s in Word(w, 40)) box.AddStroke(b.CreateStrokeFromInkPoints(s.Select(p => new InkPoint(p, .5f)).ToList(), Matrix3x2.Identity));
                var t = Stopwatch.StartNew(); var res = Task.Run(async () => await c.RecognizeAsync(box, InkRecognitionTarget.All)).Result;
                Console.WriteLine($"winrt {w} -> {string.Join(" ", res.Select(r => r.GetTextCandidates()[0]))} | {string.Join(",", res.SelectMany(r => r.GetTextCandidates().Take(5)))} {t.ElapsedMilliseconds} ms"); } });
        Try("Analyzer", () => { foreach (var w in words) { var a = new InkAnalyzer(); var b = new InkStrokeBuilder();
                foreach (var s in Word(w, 40)) { var st = b.CreateStrokeFromInkPoints(s.Select(p => new InkPoint(p, .5f)).ToList(), Matrix3x2.Identity); a.AddDataForStroke(st); a.SetStrokeDataKind(st.Id, InkAnalysisStrokeKind.Writing);}
                var t = Stopwatch.StartNew(); var r = Task.Run(async () => await a.AnalyzeAsync()).Result;
                Console.WriteLine($"analyzer {w} -> {a.AnalysisRoot.RecognizedText} {r.Status} {t.ElapsedMilliseconds} ms"); } });
        Try("COM", () => {
            dynamic recs = Activator.CreateInstance(Type.GetTypeFromProgID("msinkaut.InkRecognizers", true));
            Console.WriteLine("com recognizers: " + recs.Count); for (int i = 0; i < recs.Count; i++) Console.WriteLine("  " + recs.Item(i).Name);
            dynamic reco = recs.GetDefaultRecognizer(1033); Console.WriteLine("default " + reco.Name + " caps " + reco.Capabilities);
            foreach (var w in words) { dynamic ink = Activator.CreateInstance(Type.GetTypeFromProgID("msinkaut.InkDisp", true));
                foreach (var s in Word(w, 40)) { var a = new int[s.Count*2]; for (int i = 0; i < s.Count; i++) { a[2*i] = (int)(s[i].X*26); a[2*i+1] = (int)(s[i].Y*26); } ink.CreateStroke(a, null); }
                dynamic ctx = reco.CreateRecognizerContext(); ctx.Strokes = ink.Strokes; int st = 0; 
                var t = Stopwatch.StartNew(); dynamic res = ctx.Recognize(ref st); Console.WriteLine($"com {w} -> {(res == null ? "null" : (string)res.TopString)} {t.ElapsedMilliseconds} ms"); } });
    } }
