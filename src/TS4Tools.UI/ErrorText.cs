// Source: no s4pi/s4pe equivalent. Legacy s4pe (legacy_references/Sims4Tools/s4pe/MainForm.cs) shows exception text as
//         it is. Added for GitHub issue 176: users paste error text into issues, and .NET puts full paths, with the
//         account name, into the messages of file exceptions.

using TS4Tools.Privacy;

namespace TS4Tools.UI;

/// <summary>
/// Turns exception text into text that the UI can show (status bar, dialogs, viewer panes, logs): the user profile
/// folder is shown as <c>~</c> (on Windows as <c>%USERPROFILE%</c>). Every place where exception text becomes
/// visible text goes through this class.
/// </summary>
internal static class ErrorText
{
    private static readonly AsyncLocal<PathRedactor?> Override = new();

    /// <summary>The innermost <see cref="UseFallback"/> scope that has not ended; null when there is none.</summary>
    private static FallbackScope? _fallback;

    /// <summary>Guards every change of <see cref="_fallback"/> and of the ended flag of the scopes.</summary>
    private static readonly Lock FallbackGate = new();

    /// <summary>
    /// The redactor in use: the one of the current <see cref="UseRedactor"/> scope, else <see cref="Fallback"/>.
    /// </summary>
    internal static PathRedactor Redactor => Override.Value ?? Fallback;

    /// <summary>
    /// The redactor outside a <see cref="UseRedactor"/> scope, for the whole process: <see cref="PathRedactor.Default"/>
    /// unless a <see cref="UseFallback"/> scope sets another one.
    /// </summary>
    internal static PathRedactor Fallback => Volatile.Read(ref _fallback)?.Redactor ?? PathRedactor.Default;

    /// <summary>The message of <paramref name="exception"/>, redacted.</summary>
    public static string Of(Exception exception) => Redactor.RedactMessage(exception);

    /// <summary>The message of <paramref name="exception"/>, redacted; <paramref name="ifNull"/> when there is no exception.</summary>
    public static string Of(Exception? exception, string ifNull) =>
        exception is null ? ifNull : Redactor.RedactMessage(exception);

    /// <summary>
    /// <see cref="Exception.ToString"/> of <paramref name="exception"/> (type, message, inner exceptions, stack traces),
    /// redacted. For logs.
    /// </summary>
    public static string Full(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Redactor.Redact(exception.ToString());
    }

    /// <summary>
    /// <paramref name="text"/> with the user profile folder replaced. Use it for text that holds exception text
    /// already (a stored error message), or for a whole error text that mixes a path with an exception message.
    /// </summary>
    public static string Redact(string? text) => Redactor.Redact(text);

    /// <summary>
    /// Uses <paramref name="redactor"/> in this asynchronous flow until the scope is disposed. For tests: they can use a
    /// fake profile folder without changing process-wide state.
    /// </summary>
    internal static IDisposable UseRedactor(PathRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        var previous = Override.Value;
        Override.Value = redactor;
        return new Scope(previous);
    }

    /// <summary>
    /// Sets <see cref="Fallback"/> for the whole process until the scope is disposed; null gives
    /// <see cref="PathRedactor.Default"/>. Scopes are meant to end in reverse order; disposing the innermost one restores
    /// the value of the nearest earlier scope that has not ended. A scope that ends while a later one is still open
    /// changes nothing at once, and is skipped when the later one ends (so the fallback never stays at the value of a
    /// scope that has ended). Scopes are safe to start and end from any thread: one lock guards every change. For
    /// tests: the UI test assembly sets <see cref="PathRedactor.None"/> once, so that its error text does not depend
    /// on where the tests run (the temp folder is below the profile on Windows).
    /// </summary>
    internal static IDisposable UseFallback(PathRedactor? redactor)
    {
        lock (FallbackGate)
        {
            var scope = new FallbackScope(redactor) { Previous = _fallback };
            Volatile.Write(ref _fallback, scope);
            return scope;
        }
    }

    private sealed class FallbackScope(PathRedactor? redactor) : IDisposable
    {
        private bool _disposed;

        public PathRedactor? Redactor { get; } = redactor;

        public FallbackScope? Previous { get; set; }

        public void Dispose()
        {
            lock (FallbackGate)
            {
                if (_disposed) return;
                _disposed = true;
                // Restore only when this scope is still the current one; otherwise a later scope is open and keeps its value.
                if (!ReferenceEquals(_fallback, this)) return;
                var restore = Previous;
                while (restore is { _disposed: true }) restore = restore.Previous;
                Volatile.Write(ref _fallback, restore);
            }
        }
    }

    private sealed class Scope(PathRedactor? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Override.Value = previous;
        }
    }
}
