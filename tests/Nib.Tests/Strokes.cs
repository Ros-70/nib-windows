using Nib;

namespace Nib.Tests;

/// <summary>Made-up handwriting for the tests: no real notes are used.</summary>
public static class Strokes
{
    // x and y of each corner; the line stands on y = 1, small letters begin at 0.5.
    private static readonly Dictionary<char, string> Letters = new()
    {
        ['a'] = ".45 .6 .25 .5 .05 .7 .1 .95 .3 1 .45 .75 .45 .5 .46 .9 .55 1", ['b'] = ".05 0 .05 1 .06 .7 .3 .5 .48 .75 .3 1 .05 .95",
        ['c'] = ".45 .58 .25 .5 .04 .75 .25 1 .46 .92", ['d'] = ".42 .6 .22 .5 .03 .75 .2 1 .42 .85 .46 0 .46 .9 .52 1",
        ['e'] = ".05 .75 .42 .72 .38 .53 .2 .5 .04 .75 .22 1 .46 .93", ['f'] = ".42 .08 .28 0 .2 .2 .2 1|.02 .5 .4 .5",
        ['g'] = ".44 .6 .22 .5 .03 .75 .2 .98 .43 .8 .45 .5 .45 1.2 .25 1.4 .04 1.28", ['h'] = ".05 0 .05 1 .07 .7 .28 .5 .42 .65 .43 1",
        ['i'] = ".1 .5 .1 1|.1 .26 .12 .3", ['j'] = ".2 .5 .2 1.25 .05 1.38|.2 .26 .22 .3", ['k'] = ".05 0 .05 1|.38 .5 .06 .78 .4 1", ['l'] = ".1 0 .1 1",
        ['m'] = ".05 .5 .05 1 .06 .65 .2 .5 .32 .65 .32 1 .33 .65 .48 .5 .6 .65 .6 1", ['n'] = ".05 .5 .05 1 .07 .68 .28 .5 .42 .65 .43 1",
        ['o'] = ".25 .5 .04 .75 .25 1 .47 .75 .25 .5", ['p'] = ".05 .5 .05 1.4 .05 .65 .28 .5 .47 .75 .28 1 .05 .9", ['r'] = ".05 .5 .05 1 .07 .68 .22 .5 .36 .55",
        ['s'] = ".4 .56 .22 .5 .07 .6 .25 .75 .4 .88 .22 1 .04 .94", ['t'] = ".18 .15 .18 .9 .3 1 .4 .95|.02 .45 .38 .45", ['u'] = ".05 .5 .06 .85 .22 1 .42 .8 .43 .5 .43 1",
        ['v'] = ".03 .5 .22 1 .42 .5", ['w'] = ".03 .5 .16 1 .3 .6 .44 1 .58 .5", ['x'] = ".03 .5 .42 1|.42 .5 .03 1", ['y'] = ".05 .5 .22 .95|.43 .5 .22 1 .05 1.4", ['z'] = ".04 .5 .42 .5 .04 1 .44 1",
        ['0'] = ".3 0 .05 .5 .3 1 .55 .5 .3 0", ['1'] = ".05 .25 .25 0 .25 1", ['2'] = ".06 .2 .3 0 .5 .25 .05 1 .55 1", ['3'] = ".06 .1 .35 0 .45 .25 .2 .46 .5 .7 .3 1 .03 .9",
        ['4'] = ".35 0 0 .6 .6 .6|.45 .3 .45 1", ['5'] = ".1 0 .08 .45 .35 .4 .52 .7 .3 1 .03 .92|.1 0 .5 0", ['6'] = ".45 .05 .15 .4 .08 .8 .3 1 .5 .75 .3 .55 .1 .7",
        ['7'] = "0 0 .55 0 .2 1", ['8'] = ".45 .15 .25 0 .1 .2 .45 .7 .25 1 .06 .75 .45 .2", ['9'] = ".45 .2 .25 0 .05 .25 .25 .48 .45 .25 .42 1",
        ['A'] = "0 1 .32 0 .65 1|.14 .62 .5 .62", ['B'] = ".05 0 .05 1|.05 0 .4 .05 .42 .4 .05 .48 .5 .6 .45 .95 .05 1", ['C'] = ".58 .15 .3 0 .04 .5 .3 1 .6 .85", ['D'] = ".05 0 .05 1|.05 0 .5 .15 .55 .8 .05 1",
        ['E'] = ".05 0 .05 1|.05 0 .6 0|.05 .5 .5 .5|.05 1 .6 1", ['F'] = ".05 0 .05 1|.05 0 .6 0|.05 .5 .5 .5", ['G'] = ".58 .15 .3 0 .04 .5 .3 1 .58 .9 .58 .55 .35 .55", ['H'] = ".05 0 .05 1|.05 .5 .6 .5|.6 0 .6 1",
        ['I'] = ".2 0 .2 1", ['L'] = ".05 0 .05 1 .6 1", ['M'] = "0 1 .1 0 .4 .8 .7 0 .8 1", ['N'] = ".05 1 .05 0 .6 1 .6 0", ['O'] = ".3 0 .02 .5 .3 1 .6 .5 .3 0", ['P'] = ".05 0 .05 1|.05 0 .5 .1 .45 .5 .05 .55",
        ['R'] = ".05 0 .05 1|.05 0 .5 .1 .45 .48 .05 .52 .55 1", ['S'] = ".5 .12 .28 0 .08 .25 .5 .7 .28 1 .03 .88", ['T'] = "0 0 .7 0|.35 0 .35 1", ['W'] = "0 0 .2 1 .42 .2 .65 1 .85 0", ['Y'] = "0 0 .3 .5|.6 0 .3 .5 .3 1"
    };
    private const string Sharp = "kvwxyzAEFHILMNTWY1247|";

    /// <summary>Writes a word with letters of this height, standing on y. Shake makes it less perfect.</summary>
    public static List<InkStroke> Write(string text, float x, float y, float height, int seed = 1, float shake = 0f, float slant = 0f)
    {
        var random = new Random(seed);
        var all = new List<InkStroke>();
        long ms = 1_000;
        foreach (var c in text)
        {
            if (c == ' ') { x += height * 0.55f; continue; }
            var right = 0f;
            foreach (var part in Letters[c].Split('|'))
            {
                var n = part.Split(' ').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                var at = Enumerable.Range(0, n.Length / 2).Select(i => (X: n[2 * i] + (float)(random.NextDouble() - .5) * shake, Y: n[2 * i + 1] + (float)(random.NextDouble() - .5) * shake)).ToArray();
                right = Math.Max(right, at.Max(p => p.X));
                var points = new List<InkPoint>();
                for (var i = 0; i + 1 < at.Length; i++)
                {
                    var (a, b, d, e) = (at[Math.Max(0, i - 1)], at[i], at[i + 1], at[Math.Min(at.Length - 1, i + 2)]);
                    for (var k = i == 0 ? 0 : 1; k <= 8; k++)
                    {
                        var t = k / 8f;
                        float Curve(float p, float q, float r, float s) => Sharp.Contains(c) ? q + (r - q) * t
                            : .5f * (2 * q + (r - p) * t + (2 * p - 5 * q + 4 * r - s) * t * t + (3 * q - p - 3 * r + s) * t * t * t);
                        var py = Curve(a.Y, b.Y, d.Y, e.Y);
                        points.Add(new InkPoint(x + height * (Curve(a.X, b.X, d.X, e.X) + slant * (1 - py)), y - height + height * py, .5f, ms += 8));
                    }
                }
                all.Add(new InkStroke(unchecked((int)0xFF000000), 4f, [.. points]));
                ms += 120;
            }
            x += height * (right + .14f);
        }
        return all;
    }
}
