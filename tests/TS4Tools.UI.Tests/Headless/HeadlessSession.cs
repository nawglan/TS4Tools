using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using SkiaSharp;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Runs a test in a headless Avalonia session, and makes the test images that such a test needs.
/// </summary>
/// <remarks>
/// Two applications start the session. <see cref="PlainApp"/> draws with Skia and has no theme: enough for real
/// bitmaps and for windows that nobody measures. <see cref="ThemedApp"/> adds the theme and the font of the app, so
/// that controls measure as in the app (the layout tests need it).
/// </remarks>
internal static class HeadlessSession
{
    /// <summary>Entry point of a session that draws with Skia, with no theme.</summary>
    public sealed class PlainApp : Application
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<PlainApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>Entry point of a session with the app's theme and font, so controls measure as in the app.</summary>
    public sealed class ThemedApp : Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ThemedApp>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>
    /// Entry point of a session with the app's theme, font and DataGrid theme, as App.axaml loads them: the grid then
    /// has its template and its rows, so a test can click a row.
    /// </summary>
    public sealed class GridApp : Application
    {
        public override void Initialize()
        {
            Styles.Add(new FluentTheme());
            Styles.Add(new StyleInclude(new Uri("avares://TS4Tools.UI.Tests/"))
            {
                Source = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml"),
            });
        }

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<GridApp>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>Runs <paramref name="test"/> on the thread of a new session of <typeparamref name="TApp"/>.</summary>
    public static async Task RunAsync<TApp>(Func<Task> test) where TApp : Application
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(TApp));
        try
        {
            // Through the overload for a Func<Task<TResult>>, which waits for the test to end. A Func<Task> binds to
            // Dispatch<TResult>(Func<TResult>) with TResult = Task: that returns as soon as the test reaches its first
            // await that does not complete at once, and the rest of the test, with its assertions, never counts.
            await session.Dispatch(async () =>
            {
                await test();
                return true;
            }, CancellationToken.None);
        }
        finally
        {
            // The code after the await can run inline on the session's own thread (xUnit v3 installs no
            // synchronization context that would move it elsewhere). Disposing the session there waits for that
            // thread to finish, which never happens, so dispose from a thread-pool thread instead.
            await Task.Run(session.Dispose);
        }
    }

    /// <summary>Runs <paramref name="test"/> on the thread of a new session of <typeparamref name="TApp"/>.</summary>
    public static Task RunAsync<TApp>(Action test) where TApp : Application => RunAsync<TApp>(() =>
    {
        test();
        return Task.CompletedTask;
    });

    /// <summary>A PNG image of one color.</summary>
    public static byte[] Png(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
