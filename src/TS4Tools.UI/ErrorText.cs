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

    private static PathRedactor? _fallback;

    /// <summary>
    /// The redactor in use: the one of the current <see cref="UseRedactor"/> scope, else <see cref="Fallback"/>.
    /// </summary>
    internal static PathRedactor Redactor => Override.Value ?? Fallback;

    /// <summary>
    /// The redactor outside a <see cref="UseRedactor"/> scope, for the whole process: <see cref="PathRedactor.Default"/>
    /// unless a <see cref="UseFallback"/> scope sets another one.
    /// </summary>
    internal static PathRedactor Fallback => Volatile.Read(ref _fallback) ?? PathRedactor.Default;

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
    /// <see cref="PathRedactor.Default"/>. Disposing the scope restores the earlier value. For tests: the UI test
    /// assembly sets <see cref="PathRedactor.None"/> once, so that its error text does not depend on where the tests run
    /// (the temp folder is below the profile on Windows).
    /// </summary>
    internal static IDisposable UseFallback(PathRedactor? redactor)
    {
        var previous = Interlocked.Exchange(ref _fallback, redactor);
        return new FallbackScope(previous);
    }

    private sealed class FallbackScope(PathRedactor? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Volatile.Write(ref _fallback, previous);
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
