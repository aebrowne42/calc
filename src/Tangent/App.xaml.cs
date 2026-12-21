using System.Windows;

namespace Tangent;

public sealed class AppOptions
{
    public bool Fresh { get; set; }
    public string? Keys { get; set; }
    public string? Shot { get; set; }
    public bool ScreenOnly { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

public partial class App : Application
{
    public static AppOptions Options { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        var a = e.Args;
        for (int i = 0; i < a.Length; i++)
        {
            switch (a[i])
            {
                case "--fresh": Options.Fresh = true; break;
                case "--keys" when i + 1 < a.Length: Options.Keys = a[++i]; break;
                case "--shot" when i + 1 < a.Length: Options.Shot = a[++i]; break;
                case "--screen-only": Options.ScreenOnly = true; break;
                case "--size" when i + 1 < a.Length:
                {
                    var p = a[++i].Split('x');
                    if (p.Length == 2 && double.TryParse(p[0], out var w) && double.TryParse(p[1], out var h))
                    {
                        Options.Width = w;
                        Options.Height = h;
                    }
                    break;
                }
            }
        }
        base.OnStartup(e);
    }
}
