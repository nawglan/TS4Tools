using Xunit;

// The UI tests share one process-wide Avalonia dispatcher. BitmapLifetimeTests starts a headless session that
// rebinds it to the session's thread; a test in another class touching Dispatcher.UIThread at that moment rebinds
// it elsewhere and the session setup fails with "The calling thread cannot access this object because a different
// thread owns it" (seen on the Windows CI runner). Running the classes one at a time removes the race; the whole
// suite takes about a second either way.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
