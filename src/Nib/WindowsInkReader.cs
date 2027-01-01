using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.UI.Input.Inking;

namespace Nib;

/// <summary>Windows has no English handwriting recognition yet; it can be added in Settings.</summary>
public sealed class NoEnglishHandwritingException() : Exception("English handwriting is not installed in Windows");

/// <summary>
/// Windows' own handwriting recognizer, which works without the internet. It is called through the interface for desktop
/// programs, which gives guesses for a whole line. Hints about the ruled line and the words before made no difference in tests, so none are given.
/// </summary>
public sealed class WindowsInkReader : ILineReader
{
    /// <summary>A ruled line on paper is about 11 mm high; the recognizer counts in hundredths of a millimetre.</summary>
    private const float LineHeight = 1092f;
    private static readonly Guid InkDisp = new("937C1A34-151D-4610-9CA6-A8CC9BDB5D83");

    private readonly dynamic recognizer;
    public string Name { get; }

    private WindowsInkReader(dynamic recognizer) { this.recognizer = recognizer; Name = recognizer.Name; }

    /// <summary>English of any country; American first, because that is what Nib uses on Android too.</summary>
    public static ILineReader Open()
    {
        try
        {
            dynamic all = Activator.CreateInstance(Type.GetTypeFromProgID("msinkaut.InkRecognizers", true)!)!;
            dynamic? best = null;
            for (var i = 0; i < (int)all.Count; i++)
            {
                dynamic one = all.Item(i);
                if (((string)one.Name).Contains("Gesture") || ((Array)one.Languages).Cast<object>().Select(Convert.ToInt32).ToList() is not { Count: > 0 } languages) continue;
                if (languages.Contains(1033)) { best = one; break; }
                if (languages.Any(l => (l & 0x3FF) == 9)) best ??= one;
            }
            if (best != null) return new WindowsInkReader(best);
        }
        catch (COMException) { }
        return StoreReader.TryOpen() ?? throw new NoEnglishHandwritingException();
    }

    public IReadOnlyList<string> Read(InkPoint[][] strokes, float lineHeight)
    {
        var scale = LineHeight / lineHeight;
        // Windows drops letters made of perfectly straight lines ("MINT" became ":"), as no hand draws them. An unsteadiness of
        // a thirtieth of a millimetre, far less than any pen's own, prevents that.
        int Hand(float v, int i) => (int)MathF.Round(v * scale + 3f * MathF.Sin(i * 2.4f));
        // Everything is handed back to Windows at once, not at some later time when it may be closing.
        var used = new Stack<object>();
        dynamic Mine(dynamic? o) { if (o is not null) used.Push(o); return o!; }
        dynamic ink = Mine(Activator.CreateInstance(Type.GetTypeFromCLSID(InkDisp, true)!)!);
        dynamic context = Mine(recognizer.CreateRecognizerContext());
        try
        {
            foreach (var s in strokes)
            {
                var packed = new int[s.Length * 2];
                for (var i = 0; i < s.Length; i++) { packed[2 * i] = Hand(s[i].X, i); packed[2 * i + 1] = Hand(s[i].Y, i + 7); }
                Mine(ink.CreateStroke(packed, null));
            }
            dynamic all = Mine(ink.Strokes);
            context.Strokes = all;
            context.EndInkInput();
            var status = 0;
            dynamic? result = Mine(context.Recognize(ref status));
            if (result == null) return [];
            dynamic others = Mine(result.AlternatesFromSelection(0, -1, 6));
            var guesses = new List<string>();
            for (var i = 0; i < (int)others.Count; i++) guesses.Add((string)Mine(others.Item(i)).String);
            return guesses;
        }
        finally
        {
            while (used.TryPop(out var o)) if (Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o);
        }
    }

    public void Dispose() => Marshal.FinalReleaseComObject(recognizer);

    /// <summary>The same recognizer through the newer interface, in case the other one is ever missing.</summary>
    private sealed class StoreReader(InkRecognizerContainer container) : ILineReader
    {
        public static ILineReader? TryOpen()
        {
            try
            {
                var c = new InkRecognizerContainer();
                if (c.GetRecognizers().FirstOrDefault(r => r.Name.Contains("English")) is not { } english) return null;
                c.SetDefaultRecognizer(english);
                return new StoreReader(c);
            }
            catch (Exception e) when (e is COMException or InvalidCastException or NullReferenceException) { return null; }
        }

        public void Dispose() { }

        public IReadOnlyList<string> Read(InkPoint[][] strokes, float lineHeight)
        {
            var scale = 40f / lineHeight;
            var all = new InkStrokeContainer();
            var builder = new InkStrokeBuilder();
            foreach (var s in strokes) all.AddStroke(builder.CreateStrokeFromInkPoints([.. s.Select(p => new Windows.UI.Input.Inking.InkPoint(new Point(p.X * scale, p.Y * scale), 0.5f))], Matrix3x2.Identity));
            var words = container.RecognizeAsync(all, InkRecognitionTarget.All).AsTask().GetAwaiter().GetResult();
            return [string.Join(" ", words.Select(w => w.GetTextCandidates().FirstOrDefault() ?? ""))];
        }
    }

    public static ILineReader? OpenStoreReader() => StoreReader.TryOpen();
}
