using Avalonia;

namespace PS3QuickDiscDecryptor.Desktop;

/// <summary>Starts the Avalonia desktop application.</summary>
internal static class Program
{
    /// <summary>Starts the desktop lifetime on the application thread.</summary>
    /// <param name="args">The command-line arguments passed to Avalonia.</param>
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>Configures the Avalonia backend for the selected runtime.</summary>
    /// <returns>The configured Avalonia application builder.</returns>
    public static AppBuilder BuildAvaloniaApp()
    {
        AppBuilder builder = AppBuilder.Configure<App>();
#if PS3QDD_WIN32
        return builder.UseWin32().UseSkia();
#elif PS3QDD_X11
        return builder.UseX11().UseSkia();
#else
        return builder.UsePlatformDetect();
#endif
    }
}
