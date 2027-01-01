using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.UI.Input.Inking;

namespace Nib;

/// <summary>Windows has no English handwriting recognition yet; it can be added in Settings.</summary>
public sealed class NoEnglishHandwritingException() : Exception("English handwriting is not installed in Windows");

/// <summary>
/// Windows' own handwriting recognizer, which works without the internet. It is called through the interface for desktop
/// programs, which takes hints and gives guesses for a whole line.
/// </summary>
public sealed class WindowsInkReader : ILineReader
{
    /// <summary>A ruled line on paper is about 11 mm high; the recognizer counts in hundredths of a millimetre.</summary>
    private const float LineHeight = 1092f;
    private static readonly Guid InkDisp = new("937C1A34-151D-4610-9CA6-A8CC9BDB5D83"), Guide = new("8770D941-A63A-4671-A375-2855A18EBA73"), Rectangle = new("43FB1553-AD74-4EE8-88E4-3E6DAAC915DB");

    private readonly dynamic recognizer;
    public string Name { get; }
    /// <summary>Tells the recognizer where the ruled line is.</summary>
    public bool UseGuide { get; init; }
    /// <summary>Tells the recognizer what stands before.</summary>
    public bool UseBefore { get; init; }

    private WindowsInkReader(dynamic recognizer) { this.recognizer = recognizer; Name = recognizer.Name; }

    /// <summary>English of any country; American first, because that is what Nib uses on Android too.</summary>
    public static ILineReader Open() => Open(false, false);
    public static ILineReader Open(bool guide, bool before)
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
            if (best != null) return new WindowsInkReader(best) { UseGuide = guide, UseBefore = before };
        }
        catch (COMException) { }
        return StoreReader.TryOpen() ?? throw new NoEnglishHandwritingException();
    }

    public IReadOnlyList<string> Read(InkPoint[][] strokes, float lineHeight, float pageWidth, string before)
    {
        var scale = LineHeight / lineHeight;
        dynamic ink = Activator.CreateInstance(Type.GetTypeFromCLSID(InkDisp, true)!)!;
        dynamic context = recognizer.CreateRecognizerContext();
        try
        {
            foreach (var s in strokes)
            {
                var packed = new int[s.Length * 2];
                for (var i = 0; i < s.Length; i++) { packed[2 * i] = (int)(s[i].X * scale); packed[2 * i + 1] = (int)(s[i].Y * scale); }
                ink.CreateStroke(packed, null);
            }
            if (UseGuide)
            {
                var rule = MathF.Round(strokes.Max(s => s.Max(p => p.Y)) / lineHeight);
                dynamic guide = Activator.CreateInstance(Type.GetTypeFromCLSID(Guide, true)!)!;
                dynamic box = guide.WritingBox ?? Activator.CreateInstance(Type.GetTypeFromProgID("msinkaut.InkRectangle", true)!)!;
                (box.Top, box.Left, box.Bottom, box.Right) = ((int)((rule - 1) * LineHeight), 0, (int)(rule * LineHeight), (int)(pageWidth * scale));
                guide.WritingBox = box;
                guide.DrawnBox = box;
                guide.Rows = 1;
                guide.Columns = 0;
                context.Guide = guide;
            }
            if (UseBefore) context.PrefixText = before;
            context.Strokes = ink.Strokes;
            context.EndInkInput();
            var status = 0;
            dynamic? result = context.Recognize(ref status);
            if (result == null) return [];
            dynamic others = result.AlternatesFromSelection(0, -1, 6);
            var guesses = new List<string>();
            for (var i = 0; i < (int)others.Count; i++) guesses.Add((string)others.Item(i).String);
            return guesses;
        }
        finally
        {
            Marshal.FinalReleaseComObject(context);
            Marshal.FinalReleaseComObject(ink);
        }
    }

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

        public IReadOnlyList<string> Read(InkPoint[][] strokes, float lineHeight, float pageWidth, string before)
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
