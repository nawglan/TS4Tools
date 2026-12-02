using TS4Tools.Privacy;
using Xunit;

// The UI tests share one process-wide Avalonia dispatcher. BitmapLifetimeTests starts a headless session that
// rebinds it to the session's thread; a test in another class touching Dispatcher.UIThread at that moment rebinds
// it elsewhere and the session setup fails with "The calling thread cannot access this object because a different
// thread owns it" (seen on the Windows CI runner). Running the classes one at a time removes the race; the whole
// suite takes about a second either way.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace TS4Tools.UI.Tests
{
    /// <summary>Process-wide settings of the UI test assembly, made before any test runs.</summary>
    internal static class TestAssemblySetup
    {
        /// <summary>
        /// Error text of the UI hides nothing in this assembly. Outside a test, it hides the real user profile, and
        /// the temp folder that the tests use is below the profile on Windows (and so is a checkout below the home
        /// folder): a test that asserts error text with a real path would change with the machine. Tests of the
        /// redaction use a fake profile with <see cref="ErrorText.UseRedactor"/>. The scope is kept for the life of
        /// the process.
        /// </summary>
        [ModuleInitializer]
        internal static void Initialize() => _fallbackScope = ErrorText.UseFallback(PathRedactor.None);

        private static IDisposable? _fallbackScope;
    }
}
