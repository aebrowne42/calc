using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tangent.Engine;

namespace Tangent.Core;

public enum LineStyle { Line, Thick, Dotted, ShadeAbove, ShadeBelow }

public sealed class FunctionSlot
{
    public List<string> Tokens { get; set; } = [];
    public bool Enabled { get; set; } = true;
    public LineStyle Style { get; set; }

    [JsonIgnore] public string Text => string.Concat(Tokens);
    [JsonIgnore] public bool IsEmpty => Tokens.Count == 0 || string.IsNullOrWhiteSpace(Text);

    private string? _cachedText;
    private Node? _cached;
    private bool _error;

    /// <summary>The parsed body, or null when empty or not valid.</summary>
    public Node? Parsed
    {
        get
        {
            Refresh();
            return _cached;
        }
    }

    public bool HasError
    {
        get
        {
            Refresh();
            return _error;
        }
    }

    private void Refresh()
    {
        string text = Text;
        if (text == _cachedText) return;
        _cachedText = text;
        _cached = null;
        _error = false;
        if (string.IsNullOrWhiteSpace(text)) return;
        try { _cached = Parser.ParseExpression(text); }
        catch (CalcError) { _error = true; }
    }
}

public sealed class Settings
{
    public Notation Notation { get; set; } = Notation.Normal;
    public int Fix { get; set; } = -1;
    public bool Degrees { get; set; }
    public bool DotMode { get; set; }
    public bool DarkScreen { get; set; }
    public bool Axes { get; set; } = true;
    public int Grid { get; set; } = 0;        // 0 off, 1 dots, 2 lines
    public bool Labels { get; set; } = true;
    public bool Coords { get; set; } = true;
}

public sealed class HistoryItem
{
    public List<string> Entry { get; set; } = [];
    public string Result { get; set; } = "";
    public bool IsError { get; set; }
}

public sealed class AppState
{
    public Dictionary<string, double> Vars { get; set; } = new();
    public FunctionSlot[] Y { get; set; } = [.. Enumerable.Range(0, 10).Select(_ => new FunctionSlot())];
    public Settings Settings { get; set; } = new();
    public List<HistoryItem> History { get; set; } = [];
    public List<List<string>> Entries { get; set; } = [];
    public double[]? ZoomMemory { get; set; }

    public static readonly Dictionary<string, double> Defaults = new()
    {
        ["Xmin"] = -10, ["Xmax"] = 10, ["Xscl"] = 1,
        ["Ymin"] = -10, ["Ymax"] = 10, ["Yscl"] = 1,
        ["Xres"] = 1, ["TblStart"] = 0, ["ΔTbl"] = 1,
    };

    public void EnsureDefaults()
    {
        foreach (var (k, v) in Defaults)
            if (!Vars.ContainsKey(k) || !double.IsFinite(Vars[k])) Vars[k] = v;
        if (Y.Length != 10)
        {
            var y = Enumerable.Range(0, 10).Select(_ => new FunctionSlot()).ToArray();
            for (int i = 0; i < Math.Min(10, Y.Length); i++) y[i] = Y[i];
            Y = y;
        }
    }

    // ------------------------------------------------------------ persistence

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tangent", "state.json");

    public static AppState Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppState>(File.ReadAllText(path), Json);
                if (s is not null)
                {
                    s.EnsureDefaults();
                    return s;
                }
            }
        }
        catch (Exception)
        {
            // A damaged state file should never stop the calculator from starting.
        }
        var fresh = new AppState();
        fresh.EnsureDefaults();
        return fresh;
    }

    public void Save(string path)
    {
        if (History.Count > 100) History.RemoveRange(0, History.Count - 100);
        if (Entries.Count > 100) Entries.RemoveRange(0, Entries.Count - 100);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }
}
