using System.Text.Json;

namespace Nib;

public enum Tool { Pen, Highlighter, Tape, Eraser, Shape, Text, Table, Select }

/// <summary>A saved pen: its kind, colour and thickness in dp.</summary>
public sealed record PenPreset(Kind Pen, int Color, float Width);

/// <summary>The chosen tool and each tool's colour and size, remembered in a small file. Sizes are in dp.</summary>
public sealed class Tools
{
    /// <summary>What is kept between uses. New settings get their usual value when an older file is read.</summary>
    public sealed class Kept
    {
        public bool FingerDraws { get; set; }
        public bool FastInk { get; set; } = true;
        public bool TidyShapes { get; set; } = true;
        public bool RestingEraser { get; set; } = true;
        public int RestTime { get; set; } = 500;
        public int RestLightness { get; set; } = 60;
        public bool EraserParts { get; set; }
        public int EraserSize { get; set; } = 10;
        public float UsualPressure { get; set; } = 0.35f;
        public Kind Pen { get; set; } = Kind.Pen;
        public int PenColor { get; set; } = unchecked((int)0xFF000000);
        public float PenWidth { get; set; } = 2.2f;
        public PenPreset[] Presets { get; set; } = Standard;
        public bool TextPanel { get; set; } = true;
        public string LibraryView { get; set; } = "Grid";
        public Dictionary<long, int> LastPage { get; set; } = [];
        /// <summary>Where Nib's window was: left, top, width, height.</summary>
        public double[]? Window { get; set; }
        public bool Maximized { get; set; } = true;
    }

    private static readonly PenPreset[] Standard =
    [
        new(Kind.Pen, unchecked((int)0xFF000000), 2.2f), new(Kind.Pen, unchecked((int)0xFF1546A0), 2.2f), new(Kind.Pen, unchecked((int)0xFFC62828), 2.2f),
        new(Kind.Fountain, unchecked((int)0xFF16264D), 3f), new(Kind.Pencil, unchecked((int)0xFF424242), 2.4f), new(Kind.Brush, unchecked((int)0xFF000000), 6f),
        new(Kind.Pen, unchecked((int)0xFF2E7D32), 4.5f), new(Kind.Dashed, unchecked((int)0xFF616161), 2.2f)
    ];

    private readonly string? file;
    public Kept Set { get; private set; } = new();
    /// <summary>After any change of the tool or its look.</summary>
    public event Action? Changed;

    public Tools(string? file = null)
    {
        this.file = file;
        if (file == null || !File.Exists(file)) return;
        try { Set = JsonSerializer.Deserialize<Kept>(File.ReadAllBytes(file)) ?? new(); } catch (Exception e) when (e is JsonException or IOException) { }
        if (Set.Presets is not { Length: 8 }) Set.Presets = Standard;
        if (!Set.Pen.IsPen()) Set.Pen = Kind.Pen;
    }

    public Tool Tool { get; private set; } = Tool.Pen;
    public void Choose(Tool tool) { Tool = tool; Changed?.Invoke(); }

    /// <summary>Changes a setting and keeps it.</summary>
    public void Change(Action<Kept> how)
    {
        how(Set);
        Save();
        Changed?.Invoke();
    }

    public void Save()
    {
        if (file == null) return;
        try { SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(Set)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private int learned;
    /// <summary>How hard this person usually writes with this pen; pens differ a lot. Learned while writing.</summary>
    public void LearnPressure(float ofStroke)
    {
        if (ofStroke <= 0f) return;
        Set.UsualPressure += (ofStroke - Set.UsualPressure) * 0.05f;
        if (++learned % 10 == 0) Save();
    }
    /// <summary>Up to here a touch is light.</summary>
    public float LightLimit => Set.UsualPressure * (0.35f + 0.6f * Set.RestLightness / 100f);
    /// <summary>From here on, the resting eraser is a pen again.</summary>
    public float PressLimit => Math.Max(Set.UsualPressure, LightLimit * 1.2f);
}
