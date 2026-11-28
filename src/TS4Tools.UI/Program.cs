using Avalonia;
using TS4Tools.UI.Services;

namespace TS4Tools.UI;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Last record of an exception that ends the process (any thread, including start-up, before the
        // dispatcher handlers in App exist). Subscribed for the life of the process, so never removed.
        AppDomain.CurrentDomain.UnhandledException += OnProcessUnhandledException;

        // Settings are read with async file I/O. Main must stay synchronous ([STAThread] is lost
        // across awaits in an async Main), so we wait for the load here, before any UI thread or
        // synchronization context exists - there is nothing to block and no deadlock risk.
        // Source: legacy_references/Sims4Tools/s4pe/Properties/Settings.settings (loaded at startup)
        SettingsService.InitializeAsync().GetAwaiter().GetResult();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void OnProcessUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        CrashLog.Write("AppDomain.UnhandledException", e.ExceptionObject as Exception, e.IsTerminating);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
