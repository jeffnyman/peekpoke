using Avalonia;

namespace PeekPoke.Desktop;

internal static class Program
{
    // Nothing from Avalonia may be touched before this runs.
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // The visual designer looks for this by name.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
